using System.Text.Json.Nodes;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Cozinha.Application;

public enum ResultadoDeImpressora
{
    Ok,

    Invalido,

    /// <summary>Unknown printer or station, or one of another unit or organization.</summary>
    NaoEncontrada,

    /// <summary>The name is already taken in the unit.</summary>
    EmUso,
}

/// <summary>What the caller asks a printer to be. <c>PracaIds</c> empty: every station.</summary>
public sealed record DadosDaImpressora(string? Nome, int Largura, IReadOnlyCollection<Guid>? PracaIds, bool Ativa);

/// <summary>The printers of the unit and the stations they can be given.</summary>
public sealed record ImpressorasDaUnidade(IReadOnlyList<ImpressoraDaUnidade> Impressoras, IReadOnlyList<Praca> Pracas);

public sealed record ResultadoDaImpressora(ResultadoDeImpressora Resultado, ImpressoraDaUnidade? Impressora = null);

/// <summary>The printers of the active unit. Who may call is the route's job (<c>impressora:gerenciar</c>). Each write and its audit record are one unit of work; the unit comes from the session.</summary>
public sealed class GestaoDeImpressoras(IUnitOfWork unitOfWork, IImpressaoStore store, IPracasStore pracas, IAvisos avisos, IAuditLog audit, IClock clock)
{
    public const int LimiteDeImpressoras = 20;

    public Task<ImpressorasDaUnidade> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(request, async ct => new ImpressorasDaUnidade(await store.ListarAsync(org, unit, ct), await PracasDaUnidadeAsync(org, unit, ct)), cancellationToken);
    }

    /// <summary>Registers a printer (<paramref name="impressoraId"/> null) or changes one.</summary>
    public Task<ResultadoDaImpressora> SalvarAsync(IRequestContext request, Guid? impressoraId, DadosDaImpressora dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                // A printer is called by the same rule as a station.
                if (RegrasDePraca.Nome(dados.Nome) is not { } nome || !RegrasDeImpressao.LarguraValida(dados.Largura) || dados.PracaIds is null)
                {
                    return new ResultadoDaImpressora(ResultadoDeImpressora.Invalido);
                }

                var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
                await store.TravarImpressorasAsync(org, unit, ct);
                var todas = await store.ListarAsync(org, unit, ct);
                var antes = todas.FirstOrDefault(i => i.Impressora.Id == impressoraId)?.Impressora;
                if (impressoraId is not null && antes is null)
                {
                    return new ResultadoDaImpressora(ResultadoDeImpressora.NaoEncontrada);
                }

                // A station the printer already served may have been retired meanwhile: keeping it is no mistake.
                var nomes = (await pracas.ListarAsync(org, ct)).ToDictionary(p => p.Id);
                var escolhidas = dados.PracaIds.ToHashSet();
                if (escolhidas.Any(id => !nomes.TryGetValue(id, out var p) || (!p.Ativa && antes?.Pracas.Contains(id) != true)))
                {
                    return new ResultadoDaImpressora(ResultadoDeImpressora.NaoEncontrada);
                }

                if (todas.Any(i => i.Impressora.Id != impressoraId && string.Equals(i.Impressora.Nome, nome, StringComparison.OrdinalIgnoreCase)))
                {
                    return new ResultadoDaImpressora(ResultadoDeImpressora.EmUso);
                }

                if (antes is null && todas.Count >= LimiteDeImpressoras)
                {
                    return new ResultadoDaImpressora(ResultadoDeImpressora.Invalido);
                }

                var nova = new Impressora(antes?.Id ?? EntityId.New().Value, nome, dados.Largura, dados.Ativa, escolhidas);
                await store.GravarAsync(org, unit, nova, clock.UtcNow, ct);
                if (!nova.Ativa && await store.FecharAlertaAsync(org, nova.Id, ct) is { } alerta)
                {
                    await avisos.ResolverAsync(request.Organization, ImpressaoDePreparo.Fato(alerta), ct);
                }

                var entrada = new AuditEntry
                {
                    Action = antes is null ? CozinhaAuditActions.ImpressoraCriar : CozinhaAuditActions.ImpressoraAlterar,
                    ObjectType = "impressora",
                    ObjectId = nova.Id.ToString("D"),
                    Before = antes is null ? null : Retrato(antes, nomes),
                    After = Retrato(nova, nomes),
                };
                await audit.RecordAsync(request, entrada, ct);
                return new ResultadoDaImpressora(ResultadoDeImpressora.Ok, (await store.ListarAsync(org, unit, ct)).Single(i => i.Impressora.Id == nova.Id));
            },
            cancellationToken);
    }

    private static JsonObject Retrato(Impressora i, Dictionary<Guid, Praca> pracas) => new()
    {
        ["nome"] = i.Nome,
        ["largura"] = i.Largura,
        ["ativa"] = i.Ativa,
        ["pracas"] = i.Pracas.Count == 0 ? "todas" : string.Join(", ", i.Pracas.Select(id => pracas[id].Nome).Order(StringComparer.Ordinal)),
    };

    private async Task<IReadOnlyList<Praca>> PracasDaUnidadeAsync(Guid org, Guid unit, CancellationToken ct)
    {
        var daUnidade = await pracas.DaUnidadeAsync(org, unit, ct);
        return [.. (await pracas.ListarAsync(org, ct)).Where(p => daUnidade.Ativas.Contains(p.Id))];
    }
}
