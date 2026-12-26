using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Cozinha.Application;

public enum ResultadoDePraca
{
    Ok,

    Invalido,

    /// <summary>Unknown station, product or category, or one of another organization (RLS makes them the same).</summary>
    NaoEncontrada,

    /// <summary>The name is already taken in the organization.</summary>
    EmUso,

    /// <summary>The station is the default of a unit: another one has to take its place before it is retired.</summary>
    EhPadrao,
}

/// <summary>A station as the active unit sees it.</summary>
public sealed record PracaNaUnidade(Praca Praca, bool NaUnidade, bool Padrao);

public sealed record ResultadoDaPraca(ResultadoDePraca Resultado, PracaNaUnidade? Praca = null);

/// <summary>What is set for a product or category (null: it inherits), and what it inherits when nothing is set, as the active unit resolves it.</summary>
public sealed record DestinoDoAlvo(DestinoDefinido? Definido, DestinoResolvido Herdado);

public sealed record ResultadoDoDestino(ResultadoDePraca Resultado, DestinoDoAlvo? Destino = null);

/// <summary>
/// The stations of the organization, the ones the active unit works with, and where each product is prepared. Who may call is the route's job (<c>cozinha:configurar-pracas</c>, decided by the one engine).
/// Each write is ONE unit of work: the change and its audit record commit or roll back together. The unit comes from the session, never from the client.
/// </summary>
public sealed class GestaoDePracas(IUnitOfWork unitOfWork, IPracasStore store, ICardapioStore cardapio, IAuditLog audit, IClock clock)
{
    public const int LimiteDePracas = 30;

    public Task<IReadOnlyList<PracaNaUnidade>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => NaUnidadeAsync(request, ct), cancellationToken);
    }

    /// <summary>Creates a station and puts it to work in the active unit; the first one of the unit becomes its default.</summary>
    public Task<ResultadoDaPraca> CriarAsync(IRequestContext request, string? nome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (RegrasDePraca.Nome(nome) is not { } limpo)
                {
                    return new ResultadoDaPraca(ResultadoDePraca.Invalido);
                }

                var org = request.Organization;
                await store.TravarAsync(org.OrganizationId, ct);
                var todas = await store.ListarAsync(org.OrganizationId, ct);
                if (NomeEmUso(todas, limpo, null))
                {
                    return new ResultadoDaPraca(ResultadoDePraca.EmUso);
                }

                if (todas.Count >= LimiteDePracas)
                {
                    return new ResultadoDaPraca(ResultadoDePraca.Invalido);
                }

                var ordem = Math.Min(RegrasDePraca.OrdemMaxima, todas.Select(p => p.Ordem).DefaultIfEmpty(0).Max() + 1);
                var praca = new Praca(EntityId.New().Value, limpo, ordem, true);
                await store.InserirAsync(org.OrganizationId, praca, clock.UtcNow, ct);
                var unidade = await store.DaUnidadeAsync(org.OrganizationId, org.UnitId, ct);
                var padrao = unidade.Padrao ?? praca.Id;
                await store.DefinirDaUnidadeAsync(org.OrganizationId, org.UnitId, [.. unidade.Ativas, praca.Id], padrao, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = CozinhaAuditActions.PracaCriar, ObjectType = "praca", ObjectId = praca.Id.ToString("D"), After = Retrato(praca) }, ct);
                return new ResultadoDaPraca(ResultadoDePraca.Ok, new PracaNaUnidade(praca, true, padrao == praca.Id));
            },
            cancellationToken);
    }

    /// <summary>Renames, reorders, retires or brings back a station. Retiring takes it out of every unit at once; products sent to it fall back to the default of each unit.</summary>
    public Task<ResultadoDaPraca> AlterarAsync(IRequestContext request, Guid pracaId, string? nome, int ordem, bool ativa, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (RegrasDePraca.Nome(nome) is not { } limpo || !RegrasDePraca.OrdemValida(ordem))
                {
                    return new ResultadoDaPraca(ResultadoDePraca.Invalido);
                }

                var org = request.Organization;
                await store.TravarAsync(org.OrganizationId, ct);
                var todas = await store.ListarAsync(org.OrganizationId, ct);
                if (todas.FirstOrDefault(p => p.Id == pracaId) is not { } antes)
                {
                    return new ResultadoDaPraca(ResultadoDePraca.NaoEncontrada);
                }

                if (NomeEmUso(todas, limpo, pracaId))
                {
                    return new ResultadoDaPraca(ResultadoDePraca.EmUso);
                }

                if (antes.Ativa && !ativa && await store.EhPadraoAsync(org.OrganizationId, pracaId, ct))
                {
                    return new ResultadoDaPraca(ResultadoDePraca.EhPadrao);
                }

                var nova = new Praca(pracaId, limpo, ordem, ativa);
                await store.AlterarAsync(org.OrganizationId, nova, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = CozinhaAuditActions.PracaAlterar, ObjectType = "praca", ObjectId = pracaId.ToString("D"), Before = Retrato(antes), After = Retrato(nova) }, ct);
                return new ResultadoDaPraca(ResultadoDePraca.Ok, (await NaUnidadeAsync(request, ct)).Single(p => p.Praca.Id == pracaId));
            },
            cancellationToken);
    }

    /// <summary>Says which stations the active unit works with and which one is its default (one of them; none only when the list is empty).</summary>
    public Task<ResultadoDePraca> DefinirDaUnidadeAsync(IRequestContext request, IReadOnlyCollection<Guid>? pracaIds, Guid? padraoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var escolhidas = (pracaIds ?? []).Distinct().ToList();
                if (pracaIds is null || (padraoId is null) != (escolhidas.Count == 0) || (padraoId is { } p && !escolhidas.Contains(p)))
                {
                    return ResultadoDePraca.Invalido;
                }

                var org = request.Organization;
                await store.TravarAsync(org.OrganizationId, ct);
                var ativas = (await store.ListarAsync(org.OrganizationId, ct)).Where(x => x.Ativa).ToDictionary(x => x.Id, x => x.Nome);
                if (escolhidas.Exists(id => !ativas.ContainsKey(id)))
                {
                    return ResultadoDePraca.NaoEncontrada;
                }

                var antes = await store.DaUnidadeAsync(org.OrganizationId, org.UnitId, ct);
                await store.DefinirDaUnidadeAsync(org.OrganizationId, org.UnitId, escolhidas, padraoId, ct);
                var entrada = new AuditEntry
                {
                    Action = CozinhaAuditActions.PracasDaUnidade,
                    ObjectType = "unidade",
                    ObjectId = org.UnitId.ToString("D"),
                    Before = RetratoDaUnidade(antes.Ativas, antes.Padrao, ativas),
                    After = RetratoDaUnidade(escolhidas, padraoId, ativas),
                };
                await audit.RecordAsync(request, entrada, ct);
                return ResultadoDePraca.Ok;
            },
            cancellationToken);
    }

    public Task<ResultadoDoDestino> DestinoAsync(IRequestContext request, AlvoDoDestino alvo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(alvo);
        return unitOfWork.ExecuteAsync(request, async ct => await LerDestinoAsync(request, alvo, ct) is { } d ? new ResultadoDoDestino(ResultadoDePraca.Ok, d.Destino) : new ResultadoDoDestino(ResultadoDePraca.NaoEncontrada), cancellationToken);
    }

    /// <summary>Sets where a product (or the products of a category) is prepared. <paramref name="destino"/> null: inherit again.</summary>
    public Task<ResultadoDoDestino> DefinirDestinoAsync(IRequestContext request, AlvoDoDestino alvo, DestinoDefinido? destino, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(alvo);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                await store.TravarAsync(org, ct);
                if (await LerDestinoAsync(request, alvo, ct) is not { } lido)
                {
                    return new ResultadoDoDestino(ResultadoDePraca.NaoEncontrada);
                }

                var pracas = await store.ListarAsync(org, ct);
                if (destino?.PracaId is { } praca && !pracas.Any(p => p.Id == praca && p.Ativa))
                {
                    return new ResultadoDoDestino(ResultadoDePraca.NaoEncontrada);
                }

                if (lido.Destino.Definido != destino)
                {
                    await store.DefinirDestinoAsync(org, alvo, destino, request.UserId, clock.UtcNow, ct);
                    var entrada = new AuditEntry
                    {
                        Action = CozinhaAuditActions.DestinoDefinir,
                        ObjectType = alvo.EhCategoria ? "categoria" : "produto",
                        ObjectId = alvo.Id.ToString("D"),
                        Before = RetratoDoDestino(lido.Nome, lido.Destino.Definido, pracas),
                        After = RetratoDoDestino(lido.Nome, destino, pracas),
                    };
                    await audit.RecordAsync(request, entrada, ct);
                }

                return new ResultadoDoDestino(ResultadoDePraca.Ok, lido.Destino with { Definido = destino });
            },
            cancellationToken);
    }

    private static bool NomeEmUso(IEnumerable<Praca> todas, string nome, Guid? exceto) =>
        todas.Any(p => p.Id != exceto && string.Equals(p.Nome, nome, StringComparison.OrdinalIgnoreCase));

    private static JsonObject Retrato(Praca p) => new() { ["nome"] = p.Nome, ["ordem"] = p.Ordem, ["ativa"] = p.Ativa };

    private static JsonObject RetratoDaUnidade(IEnumerable<Guid> pracas, Guid? padrao, Dictionary<Guid, string> nomes) => new()
    {
        ["pracas"] = string.Join(", ", pracas.Select(id => nomes.GetValueOrDefault(id, string.Empty)).Order(StringComparer.Ordinal)),
        ["padrao"] = padrao is { } p ? nomes.GetValueOrDefault(p) : null,
    };

    private static JsonObject RetratoDoDestino(string nome, DestinoDefinido? destino, IReadOnlyList<Praca> pracas) => new()
    {
        ["nome"] = nome,
        ["destino"] = destino is null ? "herdar" : destino.PracaId is { } id ? pracas.FirstOrDefault(p => p.Id == id)?.Nome : "nao-passa",
    };

    private async Task<IReadOnlyList<PracaNaUnidade>> NaUnidadeAsync(IRequestContext request, CancellationToken ct)
    {
        var org = request.Organization;
        var unidade = await store.DaUnidadeAsync(org.OrganizationId, org.UnitId, ct);
        return [.. (await store.ListarAsync(org.OrganizationId, ct)).Select(p => new PracaNaUnidade(p, unidade.Ativas.Contains(p.Id), unidade.Padrao == p.Id))];
    }

    /// <summary>The target by name with its destination, or null when the menu does not have it.</summary>
    private async Task<(string Nome, DestinoDoAlvo Destino)?> LerDestinoAsync(IRequestContext request, AlvoDoDestino alvo, CancellationToken ct)
    {
        var org = request.Organization;
        string nome;
        Guid categoriaId;
        if (alvo.EhCategoria)
        {
            categoriaId = alvo.Id;
            nome = string.Empty;
        }
        else if (await cardapio.AcharProdutoAsync(org.OrganizationId, org.UnitId, alvo.Id, ct) is { } produto)
        {
            (nome, categoriaId) = (produto.Nome, produto.CategoriaId);
        }
        else
        {
            return null;
        }

        if (await cardapio.AcharCategoriaAsync(org.OrganizationId, categoriaId, ct) is not { } categoria)
        {
            return null;
        }

        var daCategoria = new AlvoDoDestino(categoria.Id, true);
        var doPai = categoria.CategoriaPaiId is { } pai ? new AlvoDoDestino(pai, true) : null;
        List<AlvoDoDestino> alvos = [alvo, daCategoria];
        if (doPai is not null)
        {
            alvos.Add(doPai);
        }

        var definidos = await store.DestinosAsync(org.OrganizationId, alvos, ct);
        var unidade = await store.DaUnidadeAsync(org.OrganizationId, org.UnitId, ct);
        var herdado = RegrasDePraca.Resolver(null, alvo.EhCategoria ? null : definidos.GetValueOrDefault(daCategoria), doPai is null ? null : definidos.GetValueOrDefault(doPai), unidade);
        return (alvo.EhCategoria ? categoria.Nome : nome, new DestinoDoAlvo(definidos.GetValueOrDefault(alvo), herdado));
    }
}
