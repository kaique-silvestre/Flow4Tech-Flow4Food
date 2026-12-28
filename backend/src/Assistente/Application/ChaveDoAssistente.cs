using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Assistente.Application;

public enum ResultadoDaChave
{
    Ok,

    Invalido,

    /// <summary>The server has no master key to protect a key with.</summary>
    Indisponivel,

    /// <summary>Nothing stored to reuse (or it does not open any more): the key must be pasted.</summary>
    SemChave,

    /// <summary>The notice in force was not accepted for this provider.</summary>
    AceiteNecessario,

    /// <summary>Someone changed it while the provider was answering.</summary>
    Mudou,

    /// <summary>The provider said no: see the failure.</summary>
    Recusada,
}

public sealed record RespostaDaChave(ResultadoDaChave Resultado, FalhaDoProvedor? Falha = null);

public sealed record RespostaDoTeste(ResultadoDaChave Resultado, IReadOnlyList<ModeloDeIa> Modelos, FalhaDoProvedor? Falha = null);

/// <summary>What the caller asks to be used. <c>Chave</c> null keeps the stored one. <c>AvisoVersao</c>: the notice on the screen the person accepted, null when nothing was accepted.</summary>
public sealed record SalvarChave(bool DaUnidade, string? Provedor, string? Chave, string? Modelo, int? AvisoVersao);

/// <summary><c>Efetiva</c>: what the active unit works with.</summary>
public sealed record SituacaoDaChave(bool Disponivel, ConfiguracaoDeIa? DaOrganizacao, ConfiguracaoDeIa? DaUnidade)
{
    public ChaveDeIa? Efetiva => RegrasDaChave.Efetiva(DaOrganizacao, DaUnidade);
}

/// <summary>
/// The AI key of the house (F4-0372, ADR-043): the organization's, which every unit uses, a unit's own, or a unit without AI. Who may call is the route's job (<c>ia:configurar-chave</c>); the unit comes from the
/// session. The provider is always called OUTSIDE the unit of work, so a slow provider never holds a database transaction; what was read before the call is checked again before writing.
/// </summary>
public sealed class ChaveDoAssistente(IUnitOfWork unitOfWork, IChavesDeIaStore store, ICofreDeChaves cofre, IEnumerable<IProvedorDeIa> provedores, IAuditLog audit, IClock clock)
{
    public IReadOnlyList<IProvedorDeIa> Provedores { get; } = [.. provedores];

    public Task<SituacaoDaChave> SituacaoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(request, async ct => new SituacaoDaChave(cofre.Disponivel, await store.LerAsync(org, null, ct), await store.LerAsync(org, unit, ct)), cancellationToken);
    }

    /// <summary>Tests a key and says which models it may use. Nothing is stored and nothing of the house is sent.</summary>
    public async Task<RespostaDoTeste> TestarAsync(IRequestContext request, bool daUnidade, string? provedorId, string? digitada, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (resultado, provedor, chave, _) = await PrepararAsync(request, daUnidade, provedorId, digitada, cancellationToken);
        if (provedor is null || chave is null)
        {
            return new RespostaDoTeste(resultado, []);
        }

        var lista = await provedor.ListarModelosAsync(chave, cancellationToken);
        return lista.Falha is { } falha ? new RespostaDoTeste(ResultadoDaChave.Recusada, [], falha) : new RespostaDoTeste(ResultadoDaChave.Ok, lista.Modelos);
    }

    public async Task<RespostaDaChave> SalvarAsync(IRequestContext request, SalvarChave dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        if (string.IsNullOrWhiteSpace(dados.Modelo) || dados.Modelo.Length > RegrasDaChave.TamanhoDoModelo)
        {
            return new RespostaDaChave(ResultadoDaChave.Invalido);
        }

        var (resultado, provedor, chave, antes) = await PrepararAsync(request, dados.DaUnidade, dados.Provedor, dados.Chave, cancellationToken);
        if (provedor is null || chave is null)
        {
            return new RespostaDaChave(resultado);
        }

        var aceitar = RegrasDaChave.PrecisaAceitar(antes?.Chave, provedor.Id, AvisoDeEnvio.Versao);
        if (aceitar && dados.AvisoVersao != AvisoDeEnvio.Versao)
        {
            return new RespostaDaChave(ResultadoDaChave.AceiteNecessario);
        }

        // The name shown for the model is the provider's, never the client's.
        var lista = await provedor.ListarModelosAsync(chave, cancellationToken);
        var modelo = lista.Modelos.FirstOrDefault(m => m.Id == dados.Modelo);
        var falha = lista.Falha ?? (modelo is null ? FalhaDoProvedor.ModeloRecusado : await provedor.ConferirAsync(chave, modelo.Id, cancellationToken));
        if (falha is not null)
        {
            return new RespostaDaChave(ResultadoDaChave.Recusada, falha);
        }

        var org = request.Organization.OrganizationId;
        Guid? unidade = dados.DaUnidade ? request.Organization.UnitId : null;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(org, ct);
                var agora = await store.LerAsync(org, unidade, ct);
                if (!Igual(antes, agora))
                {
                    return new RespostaDaChave(ResultadoDaChave.Mudou);
                }

                var now = clock.UtcNow;
                var anterior = agora?.Chave;
                var nova = new ChaveDeIa(
                    provedor.Id,
                    cofre.Guardar(org, unidade, chave),
                    RegrasDaChave.Final(chave),
                    modelo!.Id,
                    modelo.Nome,
                    aceitar ? AvisoDeEnvio.Versao : anterior!.AvisoVersao,
                    aceitar ? request.UserId : anterior!.AceitoPor,
                    aceitar ? now : anterior!.AceitoEm);
                await store.GravarAsync(org, new ConfiguracaoDeIa(unidade, nova), request.UserId, now, ct);
                if (aceitar)
                {
                    await AuditarAsync(request, AssistenteAuditActions.AceitarAviso, unidade, null, new JsonObject { ["provedor"] = nova.Provedor, ["avisoVersao"] = nova.AvisoVersao }, ct);
                }

                var acao = anterior is null ? AssistenteAuditActions.CadastrarChave : dados.Chave is null ? AssistenteAuditActions.TrocarModelo : AssistenteAuditActions.TrocarChave;
                await AuditarAsync(request, acao, unidade, Retrato(agora), Retrato(new ConfiguracaoDeIa(unidade, nova)), ct);
                return new RespostaDaChave(ResultadoDaChave.Ok);
            },
            cancellationToken);
    }

    /// <summary>Forgets the key for good. In a unit it also takes back "without AI": the unit follows the organization again. Nothing there: nothing happens.</summary>
    public Task RemoverAsync(IRequestContext request, bool daUnidade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        Guid? unidade = daUnidade ? request.Organization.UnitId : null;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(org, ct);
                if (await store.LerAsync(org, unidade, ct) is not { } antes)
                {
                    return false;
                }

                await store.RemoverAsync(org, unidade, ct);
                await AuditarAsync(request, antes.SemIa ? AssistenteAuditActions.LigarNaUnidade : AssistenteAuditActions.RemoverChave, unidade, Retrato(antes), null, ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>The active unit works without AI, whatever the organization has. A key of its own is forgotten.</summary>
    public Task DesligarNaUnidadeAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(org, ct);
                var antes = await store.LerAsync(org, unidade, ct);
                if (antes is { SemIa: true })
                {
                    return false;
                }

                var nova = new ConfiguracaoDeIa(unidade, null);
                await store.GravarAsync(org, nova, request.UserId, clock.UtcNow, ct);
                await AuditarAsync(request, AssistenteAuditActions.DesligarNaUnidade, unidade, Retrato(antes), Retrato(nova), ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>The provider and the key to call it with: the one typed now or, when none was, the one stored for the same provider.</summary>
    private async Task<(ResultadoDaChave Resultado, IProvedorDeIa? Provedor, string? Chave, ConfiguracaoDeIa? Atual)> PrepararAsync(
        IRequestContext request, bool daUnidade, string? provedorId, string? digitada, CancellationToken cancellationToken)
    {
        var provedor = Provedores.FirstOrDefault(p => p.Id == provedorId);
        var chave = RegrasDaChave.Ler(digitada);
        if (provedor is null || (digitada is not null && chave is null))
        {
            return (ResultadoDaChave.Invalido, null, null, null);
        }

        if (!cofre.Disponivel)
        {
            return (ResultadoDaChave.Indisponivel, null, null, null);
        }

        var org = request.Organization.OrganizationId;
        Guid? unidade = daUnidade ? request.Organization.UnitId : null;
        var atual = await unitOfWork.ExecuteAsync(request, ct => store.LerAsync(org, unidade, ct), cancellationToken);
        if (chave is null && atual?.Chave is { } guardada && guardada.Provedor == provedor.Id)
        {
            chave = cofre.Abrir(org, unidade, guardada.Cifrada);
        }

        return chave is null ? (ResultadoDaChave.SemChave, null, null, atual) : (ResultadoDaChave.Ok, provedor, chave, atual);
    }

    private static bool Igual(ConfiguracaoDeIa? a, ConfiguracaoDeIa? b) =>
        (a is null) == (b is null) && (a?.Chave is null) == (b?.Chave is null)
        && (a?.Chave is not { } x || b?.Chave is not { } y || (x.Cifrada.Span.SequenceEqual(y.Cifrada.Span) && x.Modelo == y.Modelo));

    private static JsonObject? Retrato(ConfiguracaoDeIa? c) => c switch
    {
        null => null,
        { Chave: null } => new JsonObject { ["semIa"] = true },
        { Chave: { } k } => new JsonObject { ["provedor"] = k.Provedor, ["final"] = k.Final, ["modelo"] = k.Modelo, ["avisoVersao"] = k.AvisoVersao },
    };

    private Task AuditarAsync(IRequestContext request, string acao, Guid? unidade, JsonObject? antes, JsonObject? depois, CancellationToken cancellationToken) =>
        audit.RecordAsync(
            request,
            new AuditEntry
            {
                Action = acao,
                ObjectType = unidade is null ? "ia-da-organizacao" : "ia-da-unidade",
                ObjectId = (unidade ?? request.Organization.OrganizationId).ToString("D"),
                Before = antes,
                After = depois,
            },
            cancellationToken);
}
