using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Cardapio.Application;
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
}

/// <summary>Port: the stored money side of the events. Runs inside a unit of work; never filters on the organization (RLS does).</summary>
public interface IFinanceiroDoEventoStore
{
    /// <summary>Holds the calendar item until the end of the unit of work, so a split or an edit of the series and a write of its values never cross. False when it does not exist.</summary>
    Task<bool> TravarItemAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Everything stored for the item: the default (no date) and one per date with values of its own.</summary>
    Task<IReadOnlyList<FinanceiroDoEvento>> ListarAsync(Guid organizationId, Guid itemId, CancellationToken cancellationToken);

    /// <summary>Writes the row of (item, date): a new one when <paramref name="versaoEsperada"/> is 0, otherwise the stored one if it still has that version. False when someone got there first.</summary>
    Task<bool> GravarAsync(Guid organizationId, FinanceiroDoEvento financeiro, int versaoEsperada, Guid autor, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Hands a stored row to another item and date.</summary>
    Task MoverAsync(Guid organizationId, Guid id, Guid itemId, DateOnly? dataOriginal, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The kinds and the acts already used by the events of the unit, so the same thing is written the same way.</summary>
    Task<SugestoesDoEvento> SugestoesAsync(Guid organizationId, Guid unidadeId, CancellationToken cancellationToken);
}

public sealed record SugestoesDoEvento(IReadOnlyList<string> Tipos, IReadOnlyList<string> Atracoes);

public sealed record DadosDoCusto(Guid? Id, string? Descricao, long? PrevistoCentavos, long? RealCentavos);

public sealed record DadosDoFinanceiro(string? Tipo, string? Atracao, IReadOnlyList<DadosDoCusto> Custos, long? CouvertCentavos, Guid? ProdutoId, long? ConsumacaoMinimaCentavos, int Versao);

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
public sealed record VisaoDoFinanceiro(Guid ItemId, DateOnly? Data, bool Recorrente, string? Motivo, OrigemDoFinanceiro Origem, FinanceiroDoEvento? Financeiro, string? ProdutoNome, int Versao, SugestoesDoEvento Sugestoes);

public enum ResultadoDoFinanceiro
{
    Ok,

    NaoEncontrado,

    Invalido,

    VersaoDesatualizada,

    /// <summary>The event cannot carry money; the view says why.</summary>
    NaoAceita,
}

public sealed record RespostaDoFinanceiro(ResultadoDoFinanceiro Resultado, VisaoDoFinanceiro? Visao = null);

/// <summary>
/// The money side of the events (F4-0361, ticket of phase 8): type, act, costs, cover charge. The common read of the calendar never carries it: these are routes of their own, behind
/// <see cref="EventoPermissions"/>. A series has a default and any date may have its own values; changing one never touches the other.
/// </summary>
public sealed class GestaoDoFinanceiroDoEvento(IUnitOfWork unitOfWork, GestaoDoCalendario calendario, IFinanceiroDoEventoStore store, ICardapioStore cardapio, IAuditLog audit, IClock clock)
{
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

                if ((await store.ListarAsync(org, itemId, ct)).FirstOrDefault(f => f.DataOriginal == data) is not { } antes)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoEncontrado);
                }

                if (antes.Versao != versao)
                {
                    return new RespostaDoFinanceiro(ResultadoDoFinanceiro.VersaoDesatualizada);
                }

                await store.RemoverAsync(org, antes.Id, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = EventoAuditActions.RemoverFinanceiroDaData, ObjectType = "calendario_item", ObjectId = itemId.ToString("D"), Before = Retrato(antes) }, ct);
                return new RespostaDoFinanceiro(ResultadoDoFinanceiro.Ok, await VisaoAsync(request, alvo!, data, await store.ListarAsync(org, itemId, ct), ct));
            },
            cancellationToken);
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
            ? (new RespostaDoFinanceiro(ResultadoDoFinanceiro.NaoAceita, new VisaoDoFinanceiro(itemId, data, item.Recorrencia is not null, motivo, OrigemDoFinanceiro.Nenhuma, null, null, 0, SemSugestoes)), null)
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
            await store.SugestoesAsync(org, request.Organization.UnitId, ct));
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

        // The first date may have moved to another day: its values go with it, unless that day already has its own.
        if (daData is not null)
        {
            await store.MoverAsync(org, daData.Id, novo.Id, seguintes.Any(f => f.DataOriginal == novo.Data) ? ocorrencia : novo.Data, ct);
        }
    }

    /// <summary>The item was rewritten whole and started or stopped repeating.</summary>
    public static async Task ConverterAsync(IFinanceiroDoEventoStore store, Guid org, ItemDoCalendario antes, ItemDoCalendario depois, Guid autor, DateTimeOffset now, CancellationToken ct)
    {
        if ((antes.Recorrencia is null) == (depois.Recorrencia is null))
        {
            return;
        }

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
