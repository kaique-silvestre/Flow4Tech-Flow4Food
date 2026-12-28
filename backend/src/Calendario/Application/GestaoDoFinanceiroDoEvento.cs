using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Calendario.Application;

[PermissionCatalog]
public static class EventoPermissions
{
    /// <summary>See the money side of an event: costs, cover charge and result.</summary>
    public const string VerResultado = "evento:ver-resultado";

    /// <summary>Fill in the money side of an event.</summary>
    public const string EditarFinanceiro = "evento:editar-financeiro";
}

[AuditCatalog]
public static class EventoAuditActions
{
    public const string AlterarFinanceiro = "evento:alterar-financeiro";

    /// <summary>One date of a series went back to the values of the series.</summary>
    public const string RemoverFinanceiroDaData = "evento:remover-financeiro-da-data";

    /// <summary>A cost of an event became a bill to pay (the creation of the bill has its own record in Financeiro).</summary>
    public const string GerarConta = "evento:gerar-conta";
}

/// <summary>Port: the stored money side of the events. Runs inside a unit of work; never filters on the organization (RLS does).</summary>
public interface IFinanceiroDoEventoStore
{
    /// <summary>Holds the calendar item until the end of the unit of work, so a split or an edit of the series and a write of its values never cross. False when it does not exist.</summary>
    Task<bool> TravarItemAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Everything stored for the item: the default (no date) and one per date with values of its own.</summary>
    Task<IReadOnlyList<FinanceiroDoEvento>> ListarAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>The same for several items at once.</summary>
    Task<IReadOnlyList<FinanceiroDoEvento>> ListarDosItensAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>Writes the row of (item, date): a new one when <paramref name="versaoEsperada"/> is 0, otherwise the stored one if it still has that version. False when someone got there first.</summary>
    Task<bool> GravarAsync(Guid organizationId, FinanceiroDoEvento financeiro, int versaoEsperada, Guid autor, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Hands a stored row to another item and date.</summary>
    Task MoverAsync(Guid organizationId, Guid id, Guid itemId, DateOnly? dataOriginal, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The bills generated from the costs of the item, on every occurrence.</summary>
    Task<IReadOnlyList<ContaDoCusto>> ContasAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Remembers the bill of a cost on an occurrence; it takes the place of the one before (which was cancelled).</summary>
    Task VincularContaAsync(Guid organizationId, Guid itemId, ContaDoCusto conta, Guid autor, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Hands the bills of one occurrence to another item and date; a cost that already has one there keeps it.</summary>
    Task MoverContasAsync(Guid organizationId, Guid itemId, DateOnly? dataOriginal, Guid paraItem, DateOnly? paraData, CancellationToken cancellationToken);

    /// <summary>The kinds and the acts already used by the events of the unit, so the same thing is written the same way.</summary>
    Task<SugestoesDoEvento> SugestoesAsync(Guid organizationId, Guid unidadeId, CancellationToken cancellationToken);
}

public sealed record SugestoesDoEvento(IReadOnlyList<string> Tipos, IReadOnlyList<string> Atracoes);

public sealed record DadosDoCusto(Guid? Id, string? Descricao, long? PrevistoCentavos, long? RealCentavos);

public sealed record DadosDoFinanceiro(string? Tipo, string? Atracao, IReadOnlyList<DadosDoCusto> Custos, long? CouvertCentavos, Guid? ProdutoId, long? ConsumacaoMinimaCentavos, int Versao);

/// <summary>A cost turned into a bill: <paramref name="ValorCentavos"/> is what the person saw, refused when the cost no longer says that.</summary>
public sealed record DadosDaContaDoCusto(Guid CustoId, long ValorCentavos, DateOnly VenceEm, Guid CategoriaId);

/// <summary>The bill of a cost as Financeiro has it now. <paramref name="Conta"/> null = it exists, but this person may not see bills (or it belongs to another unit).</summary>
public sealed record ContaVista(Guid CustoId, bool Viva, ContaDaLista? Conta);

/// <summary>Where the values shown come from: nothing stored, the event itself, the series, or this date alone.</summary>
public enum OrigemDoFinanceiro
{
    Nenhuma,

    Evento,

    Serie,

    Data,
}

/// <summary>
/// The money side as the screen reads it. <paramref name="Motivo"/> says why the event cannot carry it (<see cref="RegrasDoFinanceiroDoEvento"/>); no value goes out then. <paramref name="Versao"/> is the
/// one of the row this scope writes: 0 while it has none of its own.
/// </summary>
public sealed record VisaoDoFinanceiro(Guid ItemId, DateOnly? Data, bool Recorrente, string? Motivo, OrigemDoFinanceiro Origem, FinanceiroDoEvento? Financeiro, string? ProdutoNome, int Versao, SugestoesDoEvento Sugestoes, IReadOnlyList<ContaVista> Contas);

public enum ResultadoDoFinanceiro
{
    Ok,

    NaoEncontrado,

    Invalido,

    VersaoDesatualizada,

    /// <summary>The event cannot carry money; the view says why.</summary>
    NaoAceita,

    /// <summary>The caller may edit the event but not create bills.</summary>
    Negado,

    /// <summary>The change would drop a cost whose bill still stands: cancel the bill first, or the same cost could be billed twice.</summary>
    CustoComConta,
}

public sealed record RespostaDoFinanceiro(ResultadoDoFinanceiro Resultado, VisaoDoFinanceiro? Visao = null);

/// <summary>
/// The money side of the events (F4-0361, ticket of phase 8): type, act, costs, cover charge. The common read of the calendar never carries it: these are routes of their own, behind
/// <see cref="EventoPermissions"/>. A series has a default and any date may have its own values; changing one never touches the other. A cost of one date may become a bill to pay (F4-0362).
/// </summary>
public sealed class GestaoDoFinanceiroDoEvento(IUnitOfWork unitOfWork, GestaoDoCalendario calendario, IFinanceiroDoEventoStore store, ICardapioStore cardapio, GestaoDeContasAPagar contas, IPermissaoDoCalendario permissoes, IAuditLog audit, IClock clock)
{
    /// <summary>The word of Financeiro for a bill that no longer counts.</summary>
    private const string ContaCancelada = "cancelada";

    private static readonly SugestoesDoEvento SemSugestoes = new([], []);

    /// <summary>The values in force on <paramref name="data"/> (an original date of the series), or the default of the series without it. A plain event takes no date.</summary>
    public Task<RespostaDoFinanceiro> ObterAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (falha, alvo) = await AlvoAsync(request, itemId, data, ct);
                return falha is { } f
                    ? f
                    : new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo!, data, await store.ListarAsync(request.Organization.OrganizationId, itemId, ct), ct));
            },
            cancellationToken);
    }

    /// <summary>Replaces the values of one date (<paramref name="data"/>) or the default of the series / the plain event (null). The other scope stays as it is.</summary>
    public Task<RespostaDoFinanceiro> SalvarAsync(IRequestContext request, Guid itemId, DateOnly? data, DadosDoFinanceiro dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarItemAsync(org, itemId, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado);
                }

                var (falha, alvo) = await AlvoAsync(request, itemId, data, ct);
                if (falha is not null)
                {
                    return falha;
                }

                var gravados = await store.ListarAsync(org, itemId, ct);
                var antes = gravados.FirstOrDefault(f => f.DataOriginal == data);
                if ((antes?.Versao ?? 0) != dados.Versao)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.VersaoDesatualizada);
                }

                var vigente = RegrasDoFinanceiroDoEvento.Efetivo(gravados, data);
                var serie = alvo!.Item.Recorrencia is not null;
                if (Montar(itemId, data, dados, antes, vigente, aceitaReal: !serie || data is not null) is not { } novo
                    || (novo.CouvertProdutoId is { } produto && await cardapio.AcharProdutoAsync(org, request.Organization.UnitId, produto, ct) is null))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Invalido);
                }

                if (await PerdeContaAsync(request, alvo, data, gravados, novo.Custos, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.CustoComConta);
                }

                if (!await store.GravarAsync(org, novo, dados.Versao, request.UserId, clock.UtcNow, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.VersaoDesatualizada);
                }

                await audit.RecordAsync(request, new AuditEntry { Action = EventoAuditActions.AlterarFinanceiro, ObjectType = "calendario_item", ObjectId = itemId.ToString("D"), Before = Retrato(antes), After = Retrato(novo) }, ct);
                return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo, data, await store.ListarAsync(org, itemId, ct), ct));
            },
            cancellationToken);
    }

    /// <summary>One date of a series goes back to the values of the series.</summary>
    public Task<RespostaDoFinanceiro> RemoverDaDataAsync(IRequestContext request, Guid itemId, DateOnly data, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarItemAsync(org, itemId, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado);
                }

                var (falha, alvo) = await AlvoAsync(request, itemId, data, ct);
                if (falha is not null)
                {
                    return falha;
                }

                var gravados = await store.ListarAsync(org, itemId, ct);
                if (gravados.FirstOrDefault(f => f.DataOriginal == data) is not { } antes)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado);
                }

                if (antes.Versao != versao)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.VersaoDesatualizada);
                }

                if (await PerdeContaAsync(request, alvo!, data, gravados, gravados.FirstOrDefault(f => f.DataOriginal is null)?.Custos ?? [], ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.CustoComConta);
                }

                await store.RemoverAsync(org, antes.Id, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = EventoAuditActions.RemoverFinanceiroDaData, ObjectType = "calendario_item", ObjectId = itemId.ToString("D"), Before = Retrato(antes) }, ct);
                return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo!, data, await store.ListarAsync(org, itemId, ct), ct));
            },
            cancellationToken);
    }

    /// <summary>
    /// The cost becomes a bill to pay of the unit, once per cost and date: the calendar item is locked, so a second touch finds the first bill and answers with it. A bill cancelled in Financeiro no longer
    /// counts. The amount is the one stored. The route asks for the event; the right to create bills is asked here.
    /// </summary>
    public Task<RespostaDoFinanceiro> GerarContaAsync(IRequestContext request, Guid itemId, DateOnly? data, DadosDaContaDoCusto dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await permissoes.PodeAsync(request, FinanceiroPermissions.CriarConta, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Negado);
                }

                if (!await store.TravarItemAsync(org, itemId, ct))
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado);
                }

                var (falha, alvo) = await AlvoAsync(request, itemId, data, ct);
                if (falha is not null)
                {
                    return falha;
                }

                // A series has no day to pay: the bill belongs to one of its dates.
                var gravados = await store.ListarAsync(org, itemId, ct);
                if ((alvo!.Item.Recorrencia is not null && data is null) || RegrasDoFinanceiroDoEvento.Efetivo(gravados, data)?.Custos.FirstOrDefault(c => c.Id == dados.CustoId) is not { } custo)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Invalido);
                }

                if ((await ContasVivasAsync(request, [.. (await store.ContasAsync(org, itemId, ct)).Where(c => c.DataOriginal == data && c.CustoId == custo.Id)], ct)).Count > 0)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo, data, gravados, ct));
                }

                if (custo.APagarCentavos is not { } valor)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Invalido);
                }

                if (valor != dados.ValorCentavos)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.VersaoDesatualizada);
                }

                var excecao = data is null ? null : alvo.Excecoes.FirstOrDefault(e => e.DataOriginal == data && e.Editada);
                var descricao = RegrasDoFinanceiroDoEvento.DescricaoDaConta(custo.Descricao, excecao?.Titulo ?? alvo.Item.Titulo, excecao?.Data ?? data ?? alvo.Item.Data);
                if (await contas.CriarAsync(request, new NovaContaAPagar(descricao, dados.CategoriaId, valor, dados.VenceEm), ct) is not { Resultado: ResultadoDaConta.Ok, Contas: [var criada] })
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Invalido);
                }

                await store.VincularContaAsync(org, itemId, new ContaDoCusto(custo.Id, data, criada.Conta.Id), request.UserId, clock.UtcNow, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = EventoAuditActions.GerarConta,
                        ObjectType = "calendario_item",
                        ObjectId = itemId.ToString("D"),
                        After = new JsonObject
                        {
                            ["dataOcorrencia"] = data?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            ["custoId"] = custo.Id.ToString("D"),
                            ["contaId"] = criada.Conta.Id.ToString("D"),
                            ["valorCentavos"] = valor,
                        },
                    },
                    ct);
                return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo, data, gravados, ct));
            },
            cancellationToken);
    }

    /// <summary>Of these, the ones whose bill still stands (open or paid).</summary>
    private async Task<IReadOnlyList<ContaDoCusto>> ContasVivasAsync(IRequestContext request, IReadOnlyList<ContaDoCusto> geradas, CancellationToken ct)
    {
        var vivas = (await contas.PorIdsAsync(request, [.. geradas.Select(g => g.ContaId)], ct)).Where(c => c.Situacao != ContaCancelada).Select(c => c.Conta.Id).ToHashSet();
        return [.. geradas.Where(g => vivas.Contains(g.ContaId))];
    }

    /// <summary>True when <paramref name="ficam"/>, the costs left in this scope, drop one whose bill stands on a date that uses the scope: that date itself, or every date of the series without values of its own.</summary>
    private async Task<bool> PerdeContaAsync(IRequestContext request, ItemComExcecoes alvo, DateOnly? data, IReadOnlyList<FinanceiroDoEvento> gravados, IReadOnlyList<CustoDoEvento> ficam, CancellationToken ct)
    {
        var item = alvo.Item;
        var daSerie = item.Recorrencia is not null && data is null;
        var saem = (await store.ContasAsync(request.Organization.OrganizationId, item.Id, ct))
            .Where(c => ficam.All(f => f.Id != c.CustoId) && (daSerie ? c.DataOriginal is { } dia && UsaASerie(dia) : c.DataOriginal == data))
            .ToList();
        return saem.Count > 0 && (await ContasVivasAsync(request, saem, ct)).Count > 0;

        bool UsaASerie(DateOnly dia) =>
            gravados.All(f => f.DataOriginal != dia)
            && RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, dia)
            && !alvo.Excecoes.Any(e => e.DataOriginal == dia && e.Pulada);
    }

    /// <summary>The bills of the costs of this occurrence. Only who may see bills gets the bill itself; the others learn that it exists, which is what keeps them from asking for a second one.</summary>
    private async Task<IReadOnlyList<ContaVista>> ContasVistasAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken ct)
    {
        var geradas = (await store.ContasAsync(request.Organization.OrganizationId, itemId, ct)).Where(c => c.DataOriginal == data).ToList();
        if (geradas.Count == 0)
        {
            return [];
        }

        var ve = await permissoes.PodeAsync(request, FinanceiroPermissions.VerContas, ct);
        var porId = (await contas.PorIdsAsync(request, [.. geradas.Select(g => g.ContaId)], ct)).ToDictionary(c => c.Conta.Id);
        return
        [
            .. geradas.Select(g =>
            {
                var c = porId[g.ContaId];
                return new ContaVista(g.CustoId, c.Situacao != ContaCancelada, ve && c.Conta.UnidadeId == request.Organization.UnitId ? c : null);
            }),
        ];
    }

    /// <summary>The item the caller may see, on a date it really has; or why not (the view of a refusal carries the reason and no value).</summary>
    internal async Task<(RespostaDoFinanceiro? Falha, ItemComExcecoes? Alvo)> AlvoAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken ct)
    {
        if (await calendario.AcharVisivelAsync(request, itemId, ct) is not { } achado)
        {
            return (new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado), null);
        }

        var item = achado.Item;
        var excecao = data is null ? null : achado.Excecoes.FirstOrDefault(e => e.DataOriginal == data);
        if (data is { } dia && (item.Recorrencia is null || excecao is { Pulada: true } || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, dia)))
        {
            return (new RespostaDoFinanceiro(ResultadoDoFinanceiro.Invalido), null);
        }

        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        return RegrasDoFinanceiroDoEvento.Motivo(item, excecao, unidade) is { } motivo
            ? (new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoAceita, new VisaoDoFinanceiro(itemId, data, item.Recorrencia is not null, motivo, OrigemDoFinanceiro.Nenhuma, null, null, 0, SemSugestoes, [])), null)
            : (null, achado);
    }

    private async Task<VisaoDoFinanceiro> VisaoAsync(IRequestContext request, ItemComExcecoes alvo, DateOnly? data, IReadOnlyList<FinanceiroDoEvento> gravados, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var serie = alvo.Item.Recorrencia is not null;
        var vigente = RegrasDoFinanceiroDoEvento.Efetivo(gravados, data);
        var origem = vigente is null ? OrigemDoFinanceiro.Nenhuma : !serie ? OrigemDoFinanceiro.Evento : vigente.DataOriginal is null ? OrigemDoFinanceiro.Serie : OrigemDoFinanceiro.Data;
        var produto = vigente?.CouvertProdutoId is { } id ? await cardapio.AcharProdutoAsync(org, request.Organization.UnitId, id, ct) : null;
        return new VisaoDoFinanceiro(
            alvo.Item.Id,
            data,
            serie,
            null,
            origem,
            vigente,
            produto?.Nome,
            gravados.FirstOrDefault(f => f.DataOriginal == data)?.Versao ?? 0,
            await store.SugestoesAsync(org, request.Organization.UnitId, ct),
            await ContasVistasAsync(request, alvo.Item.Id, data, ct));
    }

    private static FinanceiroDoEvento? Montar(Guid itemId, DateOnly? data, DadosDoFinanceiro dados, FinanceiroDoEvento? antes, FinanceiroDoEvento? vigente, bool aceitaReal)
    {
        var conhecidos = (vigente?.Custos ?? []).Select(c => c.Id).ToHashSet();
        return RegrasDoFinanceiroDoEvento.Texto(dados.Tipo, RegrasDoFinanceiroDoEvento.TipoMaximo, out var tipo)
            && RegrasDoFinanceiroDoEvento.Texto(dados.Atracao, RegrasDoFinanceiroDoEvento.AtracaoMaxima, out var atracao)
            && RegrasDoFinanceiroDoEvento.Valor(dados.CouvertCentavos)
            && RegrasDoFinanceiroDoEvento.Valor(dados.ConsumacaoMinimaCentavos)
            && RegrasDoFinanceiroDoEvento.Custos([.. dados.Custos.Select(c => (c.Id, c.Descricao, c.PrevistoCentavos, c.RealCentavos))], conhecidos, aceitaReal, () => EntityId.New().Value) is { } custos
                ? new FinanceiroDoEvento(antes?.Id ?? EntityId.New().Value, itemId, data, tipo, atracao, dados.CouvertCentavos, dados.ProdutoId, dados.ConsumacaoMinimaCentavos, custos, (antes?.Versao ?? 0) + 1)
                : null;
    }

    private static JsonObject? Retrato(FinanceiroDoEvento? f) => f is null
        ? null
        : new()
        {
            ["dataOcorrencia"] = f.DataOriginal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["tipo"] = f.Tipo,
            ["atracao"] = f.Atracao,
            ["couvertCentavos"] = f.CouvertCentavos,
            ["produtoId"] = f.CouvertProdutoId?.ToString("D"),
            ["consumacaoMinimaCentavos"] = f.ConsumacaoMinimaCentavos,
            ["custos"] = new JsonArray([.. f.Custos.Select(c => (JsonNode)new JsonObject { ["id"] = c.Id.ToString("D"), ["descricao"] = c.Descricao, ["previstoCentavos"] = c.PrevistoCentavos, ["realCentavos"] = c.RealCentavos })]),
            ["versao"] = f.Versao,
        };
}

/// <summary>What the calendar does to the stored values when a series is split, or an event starts or stops repeating: nothing typed for a date that still exists is lost.</summary>
internal static class FinanceiroNaSerie
{
    /// <summary>"This and the following" became the item <paramref name="novo"/>: it takes a copy of the default and the values of the dates from <paramref name="ocorrencia"/> on; the old series keeps its past.</summary>
    public static async Task DividirAsync(IFinanceiroDoEventoStore store, Guid org, Guid itemAntigo, ItemDoCalendario novo, DateOnly ocorrencia, Guid autor, DateTimeOffset now, CancellationToken ct)
    {
        var gravados = await store.ListarAsync(org, itemAntigo, ct);
        var daData = gravados.FirstOrDefault(f => f.DataOriginal == ocorrencia);
        var datasComConta = (await store.ContasAsync(org, itemAntigo, ct)).Select(c => c.DataOriginal).Distinct().ToList();
        if (novo.Recorrencia is null)
        {
            await store.MoverContasAsync(org, itemAntigo, ocorrencia, novo.Id, null, ct);
        }

        if (novo.Recorrencia is null && daData is not null)
        {
            await store.MoverAsync(org, daData.Id, novo.Id, null, ct);
            return;
        }

        if (gravados.FirstOrDefault(f => f.DataOriginal is null) is { } padrao)
        {
            _ = await store.GravarAsync(org, padrao with { Id = EntityId.New().Value, ItemId = novo.Id, Versao = 1 }, 0, autor, now, ct);
        }

        if (novo.Recorrencia is null)
        {
            return;
        }

        var seguintes = gravados.Where(f => f.DataOriginal > ocorrencia).ToList();
        foreach (var f in seguintes)
        {
            await store.MoverAsync(org, f.Id, novo.Id, f.DataOriginal, ct);
        }

        foreach (var dia in datasComConta.Where(d => d > ocorrencia))
        {
            await store.MoverContasAsync(org, itemAntigo, dia, novo.Id, dia, ct);
        }

        // The first date may have moved to another day: its values and bills go with it, unless that day already has its own.
        var destino = seguintes.Any(f => f.DataOriginal == novo.Data) || datasComConta.Any(d => d > ocorrencia && d == novo.Data) ? ocorrencia : novo.Data;
        await store.MoverContasAsync(org, itemAntigo, ocorrencia, novo.Id, destino, ct);
        if (daData is not null)
        {
            await store.MoverAsync(org, daData.Id, novo.Id, destino, ct);
        }
    }

    /// <summary>The item was rewritten whole and started or stopped repeating.</summary>
    public static async Task ConverterAsync(IFinanceiroDoEventoStore store, Guid org, ItemDoCalendario antes, ItemDoCalendario depois, Guid autor, DateTimeOffset now, CancellationToken ct)
    {
        if ((antes.Recorrencia is null) == (depois.Recorrencia is null))
        {
            return;
        }

        // The bills follow the date that is left, or the first one of the new series.
        var (de, para) = depois.Recorrencia is null ? ((DateOnly?)depois.Data, (DateOnly?)null) : (null, depois.Data);
        await store.MoverContasAsync(org, depois.Id, de, depois.Id, para, ct);

        var gravados = await store.ListarAsync(org, depois.Id, ct);
        var padrao = gravados.FirstOrDefault(f => f.DataOriginal is null);
        var daData = gravados.FirstOrDefault(f => f.DataOriginal == depois.Data);
        if (depois.Recorrencia is null)
        {
            // Only one date is left: its own values win over the default.
            if (daData is not null)
            {
                if (padrao is not null)
                {
                    await store.RemoverAsync(org, padrao.Id, ct);
                }

                await store.MoverAsync(org, daData.Id, depois.Id, null, ct);
            }

            return;
        }

        // What was really spent belongs to the first date, not to every one of the new series.
        if (padrao is { RealCentavos: not null })
        {
            if (daData is null)
            {
                _ = await store.GravarAsync(org, padrao with { Id = EntityId.New().Value, DataOriginal = depois.Data, Versao = 1 }, 0, autor, now, ct);
            }

            _ = await store.GravarAsync(org, padrao with { Custos = RegrasDoFinanceiroDoEvento.SemReais(padrao.Custos), Versao = padrao.Versao + 1 }, padrao.Versao, autor, now, ct);
        }
    }
}
