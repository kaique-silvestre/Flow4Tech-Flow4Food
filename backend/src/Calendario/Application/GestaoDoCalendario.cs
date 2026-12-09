using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Calendario.Application;

[PermissionCatalog]
public static class CalendarioPermissions
{
    /// <summary>See events and tasks.</summary>
    public const string Ver = "calendario:ver";

    /// <summary>Create, edit and delete events and tasks (any of them, including marking any task done).</summary>
    public const string Gerenciar = "calendario:gerenciar";

    /// <summary>Mark done the tasks the caller is responsible for (whoever also manages may mark any).</summary>
    public const string ConcluirTarefa = "calendario:concluir-tarefa";
}

[AuditCatalog]
public static class CalendarioAuditActions
{
    public const string Criar = "calendario:criar";

    public const string Alterar = "calendario:alterar";

    public const string Excluir = "calendario:excluir";

    public const string ConcluirTarefa = "calendario:concluir-tarefa";
}

/// <summary>Port: asks the one authorization engine for the caller (adapted in Api). Decides WHAT the handler may do, not whether the route runs.</summary>
public interface IPermissaoDoCalendario
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>An item with the exceptions already materialized for its series.</summary>
public sealed record ItemComExcecoes(ItemDoCalendario Item, IReadOnlyList<ExcecaoDoCalendario> Excecoes);

/// <summary>Port: the calendar of the current organization. Runs inside a unit of work; never filters on the organization (RLS does).</summary>
public interface ICalendarioStore
{
    /// <summary>The live items that may have an occurrence in the window (units: the unit or the whole organization), with their exceptions.</summary>
    Task<IReadOnlyList<ItemComExcecoes>> ListarAsync(Guid organizationId, DateOnly de, DateOnly ate, Guid? unidadeId, Guid? responsavelId, CancellationToken cancellationToken);

    /// <summary>A live item with its exceptions.</summary>
    Task<ItemComExcecoes?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, ItemDoCalendario item, Guid autor, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Rewrites the item and its responsible people when the stored version is <paramref name="versaoEsperada"/>; false otherwise.</summary>
    Task<bool> AtualizarAsync(Guid organizationId, ItemDoCalendario item, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task ExcluirAsync(Guid organizationId, Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Creates or replaces the exception of one occurrence; an exception that says nothing (not skipped, not edited, not done) is removed.</summary>
    Task GravarExcecaoAsync(Guid organizationId, Guid itemId, ExcecaoDoCalendario excecao, CancellationToken cancellationToken);

    /// <summary>Drops the exceptions the given original dates left behind.</summary>
    Task RemoverExcecoesAsync(Guid organizationId, Guid itemId, IReadOnlyCollection<DateOnly> datas, CancellationToken cancellationToken);

    /// <summary>How many of the accounts exist in the organization.</summary>
    Task<int> ContasExistentesAsync(Guid organizationId, IReadOnlyCollection<Guid> contaIds, CancellationToken cancellationToken);

}

public enum ResultadoDoCalendario
{
    Ok,

    NaoEncontrado,

    /// <summary>Data that does not make an event, a task, a series or an occurrence.</summary>
    Invalido,

    VersaoDesatualizada,

    /// <summary>The caller may not do this to this item (marking a task they are not responsible for).</summary>
    Negado,
}

/// <summary>How far an edit or a delete reaches in a series.</summary>
public enum EscopoDaSerie
{
    /// <summary>Every occurrence (and the only choice for an item that does not repeat).</summary>
    Todas,

    /// <summary>Only the occurrence of <c>DataOcorrencia</c>.</summary>
    Esta,

    /// <summary>The occurrence of <c>DataOcorrencia</c> and every later one.</summary>
    EstaESeguintes,
}

public sealed record DadosDoItem(
    string? Tipo,
    string? Titulo,
    string? Descricao,
    DateOnly? Data,
    bool DiaInteiro,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    string? Cor,
    bool? DaOrganizacao,
    Recorrencia? Recorrencia,
    IReadOnlyList<Guid>? Responsaveis);

public sealed record RespostaDoItem(ResultadoDoCalendario Resultado, ItemDoCalendario? Item = null);

public sealed record ConsultaDoCalendario(IReadOnlyList<OcorrenciaDoCalendario> Ocorrencias);

/// <summary>
/// Events and tasks with recurrence. Occurrences are computed on read inside the requested window; an exception row exists only for an occurrence that was skipped, edited or completed. Who may
/// call is the route's job (and, for marking a task, the handler's); each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDoCalendario(IUnitOfWork unitOfWork, ICalendarioStore store, IAuditLog audit, IClock clock, IPermissaoDoCalendario permissoes, AgendaDaUnidade agenda)
{
    /// <summary>The occurrences in [<paramref name="de"/>, <paramref name="ate"/>] (at most <see cref="RegrasDoCalendario.JanelaMaximaEmDias"/> days); null when the window is not valid.</summary>
    public async Task<ConsultaDoCalendario?> ConsultarAsync(IRequestContext request, DateOnly de, DateOnly ate, bool soUnidadeAtiva, Guid? responsavelId, string? tipo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ate < de || ate.DayNumber - de.DayNumber >= RegrasDoCalendario.JanelaMaximaEmDias || (tipo is not null && RegrasDoCalendario.Tipo(tipo) is null))
        {
            return null;
        }

        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var local = await agenda.HoraLocalAsync(org, unidade, clock.UtcNow, cancellationToken);
        var hoje = DateOnly.FromDateTime(local);
        var agora = TimeOnly.FromDateTime(local);
        var filtro = RegrasDoCalendario.Tipo(tipo);
        var itens = await unitOfWork.ExecuteAsync(request, ct => store.ListarAsync(org, de, ate, soUnidadeAtiva ? unidade : null, responsavelId, ct), cancellationToken);
        return new ConsultaDoCalendario([
            .. itens
                .Where(i => filtro is null || i.Item.Tipo == filtro)
                .SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, de, ate, hoje, agora))
                .OrderBy(o => o.Data)
                .ThenBy(o => o.HoraInicio ?? TimeOnly.MinValue)
                .ThenBy(o => o.Titulo, StringComparer.Ordinal),
        ]);
    }

    public async Task<ItemDoCalendario?> ObterAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await unitOfWork.ExecuteAsync(request, ct => store.AcharAsync(request.Organization.OrganizationId, id, ct), cancellationToken))?.Item;
    }

    public Task<RespostaDoItem> CriarAsync(IRequestContext request, DadosDoItem dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        if (Montar(EntityId.New().Value, 1, dados, dados.Data, Unidade(request, dados, UnidadeAtiva(request))) is not { } novo)
        {
            return Task.FromResult(new RespostaDoItem(ResultadoDoCalendario.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await ReferenciasValidasAsync(request.Organization.OrganizationId, novo, ct))
                {
                    return new RespostaDoItem(ResultadoDoCalendario.Invalido);
                }

                await store.InserirAsync(request.Organization.OrganizationId, novo, request.UserId, clock.UtcNow, ct);
                await RegistrarAsync(request, CalendarioAuditActions.Criar, novo.Id, null, Retrato(novo), ct);
                return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
            },
            cancellationToken);
    }

    /// <summary>
    /// Edits per <paramref name="escopo"/>. <c>Esta</c> keeps the series' responsible people, color, unit and repetition (only what the occurrence shows changes); <c>EstaESeguintes</c> ends the old
    /// series the day before and starts a new one from the data given (its repetition is the one in <paramref name="dados"/>); <c>Todas</c> rewrites the series.
    /// </summary>
    public Task<RespostaDoItem> AlterarAsync(IRequestContext request, Guid id, DadosDoItem dados, EscopoDaSerie escopo, DateOnly? dataOcorrencia, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.AcharAsync(org, id, ct) is not { } atual)
                {
                    return new RespostaDoItem(ResultadoDoCalendario.NaoEncontrado);
                }

                if (atual.Item.Versao != versao)
                {
                    return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
                }

                var item = atual.Item;
                var serie = item.Recorrencia is not null;
                if (serie && escopo != EscopoDaSerie.Todas && (dataOcorrencia is not { } d || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, d)))
                {
                    return new RespostaDoItem(ResultadoDoCalendario.Invalido);
                }

                if (!serie || escopo == EscopoDaSerie.Todas || (escopo == EscopoDaSerie.EstaESeguintes && dataOcorrencia == item.Data))
                {
                    return await AlterarTodasAsync(request, atual, dados, ct);
                }

                var ocorrencia = dataOcorrencia!.Value;
                return escopo == EscopoDaSerie.Esta
                    ? await AlterarEstaAsync(request, atual, dados, ocorrencia, ct)
                    : await AlterarEstaESeguintesAsync(request, atual, dados, ocorrencia, ct);
            },
            cancellationToken);
    }

    /// <summary>Deletes per <paramref name="escopo"/>; <c>Esta</c> skips one occurrence (the series stays). Returns <see cref="ResultadoDoCalendario.Ok"/> or why not.</summary>
    public Task<ResultadoDoCalendario> ExcluirAsync(IRequestContext request, Guid id, EscopoDaSerie escopo, DateOnly? dataOcorrencia, int? versao = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.AcharAsync(org, id, ct) is not { } atual)
                {
                    return ResultadoDoCalendario.NaoEncontrado;
                }

                var item = atual.Item;
                if (versao is { } esperada && item.Versao != esperada)
                {
                    return ResultadoDoCalendario.VersaoDesatualizada;
                }

                var serie = item.Recorrencia is not null;
                if (serie && escopo != EscopoDaSerie.Todas && (dataOcorrencia is not { } d || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, d)))
                {
                    return ResultadoDoCalendario.Invalido;
                }

                var antes = Retrato(item);
                if (!serie || escopo == EscopoDaSerie.Todas || (escopo == EscopoDaSerie.EstaESeguintes && dataOcorrencia == item.Data))
                {
                    await store.ExcluirAsync(org, id, clock.UtcNow, ct);
                    await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "todas", null), ct);
                    return ResultadoDoCalendario.Ok;
                }

                var ocorrencia = dataOcorrencia!.Value;
                if (escopo == EscopoDaSerie.Esta)
                {
                    await store.GravarExcecaoAsync(org, id, new ExcecaoDoCalendario(ocorrencia, true, false, null, null, null, null, null, null, false), ct);
                    await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "esta", ocorrencia), ct);
                    return ResultadoDoCalendario.Ok;
                }

                if (!await EncerrarAntesDeAsync(org, atual, ocorrencia, ct))
                {
                    return ResultadoDoCalendario.VersaoDesatualizada;
                }

                await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "esta-e-seguintes", ocorrencia), ct);
                return ResultadoDoCalendario.Ok;
            },
            cancellationToken);
    }

    /// <summary>Marks (or unmarks) a task done on <paramref name="data"/>, the day of the occurrence (any day for a task that does not repeat). Only the responsible people, or who manages the calendar.</summary>
    public Task<ResultadoDoCalendario> ConcluirAsync(IRequestContext request, Guid id, DateOnly? data, bool concluida, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.AcharAsync(org, id, ct) is not { } atual || atual.Item.Tipo != RegrasDoCalendario.Tarefa)
                {
                    return ResultadoDoCalendario.NaoEncontrado;
                }

                var item = atual.Item;
                if (!item.Responsaveis.Contains(request.UserId) && !await permissoes.PodeAsync(request, CalendarioPermissions.Gerenciar, ct))
                {
                    return ResultadoDoCalendario.Negado;
                }

                var antes = Retrato(item);
                if (item.Recorrencia is null)
                {
                    if (!await store.AtualizarAsync(org, item with { Concluida = concluida, Versao = item.Versao + 1 }, item.Versao, clock.UtcNow, ct))
                    {
                        return ResultadoDoCalendario.VersaoDesatualizada;
                    }
                }
                else
                {
                    if (data is not { } dia || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, dia))
                    {
                        return ResultadoDoCalendario.Invalido;
                    }

                    var anterior = atual.Excecoes.FirstOrDefault(e => e.DataOriginal == dia) ?? new ExcecaoDoCalendario(dia, false, false, null, null, null, null, null, null, false);
                    await store.GravarExcecaoAsync(org, id, anterior with { Concluida = concluida }, ct);
                }

                var depois = Retrato(item);
                depois["concluida"] = concluida;
                depois["dataOcorrencia"] = data?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                await RegistrarAsync(request, CalendarioAuditActions.ConcluirTarefa, id, antes, depois, ct);
                return ResultadoDoCalendario.Ok;
            },
            cancellationToken);
    }

    private async Task<RespostaDoItem> AlterarTodasAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        if (Montar(atual.Item.Id, atual.Item.Versao + 1, dados, dados.Data, Unidade(request, dados, atual.Item.UnidadeId)) is not { } novo || novo.Tipo != atual.Item.Tipo || !await ReferenciasValidasAsync(org, novo, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        // Completion of a plain task survives an edit; a series keeps no completion on the item.
        novo = novo with { Concluida = novo.Recorrencia is null && atual.Item.Recorrencia is null && atual.Item.Concluida };
        if (!await store.AtualizarAsync(org, novo, atual.Item.Versao, clock.UtcNow, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
        }

        // An exception whose date the series no longer produces would show nothing: drop it.
        var orfas = atual.Excecoes.Where(e => !RegrasDoCalendario.EhOcorrencia(novo.Data, novo.Recorrencia, e.DataOriginal)).Select(e => e.DataOriginal).ToList();
        if (orfas.Count > 0)
        {
            await store.RemoverExcecoesAsync(org, novo.Id, orfas, ct);
        }

        await RegistrarAsync(request, CalendarioAuditActions.Alterar, novo.Id, Retrato(atual.Item), Escopo(Retrato(novo), "todas", null), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
    }

    private async Task<RespostaDoItem> AlterarEstaAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, DateOnly ocorrencia, CancellationToken ct)
    {
        var item = atual.Item;
        var novo = Montar(item.Id, item.Versao, dados with { Recorrencia = item.Recorrencia, Cor = item.Cor, Responsaveis = item.Responsaveis, Tipo = item.Tipo }, item.Data, item.UnidadeId);
        if (novo is null)
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        var data = dados.Data ?? ocorrencia;
        var anterior = atual.Excecoes.FirstOrDefault(e => e.DataOriginal == ocorrencia);
        await store.GravarExcecaoAsync(
            request.Organization.OrganizationId,
            item.Id,
            new ExcecaoDoCalendario(ocorrencia, false, true, novo.Titulo, novo.Descricao, data, novo.DiaInteiro, novo.HoraInicio, novo.HoraFim, anterior?.Concluida ?? false),
            ct);
        await RegistrarAsync(request, CalendarioAuditActions.Alterar, item.Id, Retrato(item), Escopo(Retrato(novo with { Data = data }), "esta", ocorrencia), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, item);
    }

    private async Task<RespostaDoItem> AlterarEstaESeguintesAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, DateOnly ocorrencia, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        if (Montar(EntityId.New().Value, 1, dados, dados.Data ?? ocorrencia, Unidade(request, dados, atual.Item.UnidadeId)) is not { } novo || novo.Tipo != atual.Item.Tipo || !await ReferenciasValidasAsync(org, novo, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        if (!await EncerrarAntesDeAsync(org, atual, ocorrencia, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
        }

        // Completions are the work people did: they follow the occurrences the new series still produces.
        var concluidas = atual.Excecoes.Where(e => e.DataOriginal >= ocorrencia && e.Concluida && !e.Pulada && RegrasDoCalendario.EhOcorrencia(novo.Data, novo.Recorrencia, e.DataOriginal)).ToList();
        if (novo.Recorrencia is null && concluidas.Count > 0)
        {
            novo = novo with { Concluida = true };
        }

        await store.InserirAsync(org, novo, request.UserId, clock.UtcNow, ct);
        if (novo.Recorrencia is not null)
        {
            foreach (var e in concluidas)
            {
                await store.GravarExcecaoAsync(org, novo.Id, new ExcecaoDoCalendario(e.DataOriginal, false, false, null, null, null, null, null, null, true), ct);
            }
        }

        await RegistrarAsync(request, CalendarioAuditActions.Alterar, atual.Item.Id, Retrato(atual.Item), Escopo(Retrato(novo), "esta-e-seguintes", ocorrencia), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
    }

    /// <summary>The series stops the day before <paramref name="ocorrencia"/> (a count becomes an end date) and the exceptions from it on go away with the occurrences they belonged to.</summary>
    private async Task<bool> EncerrarAntesDeAsync(Guid org, ItemComExcecoes atual, DateOnly ocorrencia, CancellationToken ct)
    {
        var item = atual.Item;
        var encerrada = item with { Recorrencia = item.Recorrencia! with { TerminaEm = ocorrencia.AddDays(-1), Ocorrencias = null }, Versao = item.Versao + 1 };
        if (!await store.AtualizarAsync(org, encerrada, item.Versao, clock.UtcNow, ct))
        {
            return false;
        }

        var depois = atual.Excecoes.Where(e => e.DataOriginal >= ocorrencia).Select(e => e.DataOriginal).ToList();
        if (depois.Count > 0)
        {
            await store.RemoverExcecoesAsync(org, item.Id, depois, ct);
        }

        return true;
    }

    private async Task<bool> ReferenciasValidasAsync(Guid org, ItemDoCalendario item, CancellationToken ct) =>
        item.Responsaveis.Count == 0 || await store.ContasExistentesAsync(org, [.. item.Responsaveis], ct) == item.Responsaveis.Count;

    /// <summary>The unit comes from the session, never from the client: an item is the active unit's, or the whole organization's when the data says so.</summary>
    private static Guid? UnidadeAtiva(IRequestContext request) => request.Organization.UnitId == Guid.Empty ? null : request.Organization.UnitId;

    /// <summary>The unit of an item: the organization when asked, the active unit when asked, and otherwise what it had.</summary>
    private static Guid? Unidade(IRequestContext request, DadosDoItem dados, Guid? atual) => dados.DaOrganizacao switch
    {
        true => null,
        false => UnidadeAtiva(request),
        null => atual,
    };

    private static ItemDoCalendario? Montar(Guid id, int versao, DadosDoItem dados, DateOnly? data, Guid? unidade)
    {
        var responsaveis = (dados.Responsaveis ?? []).Distinct().ToList();
        if (data is not { } dia
            || RegrasDoCalendario.Tipo(dados.Tipo) is not { } tipo
            || RegrasDoCalendario.Titulo(dados.Titulo) is not { } titulo
            || !RegrasDoCalendario.Descricao(dados.Descricao, out var descricao)
            || !RegrasDoCalendario.Cor(dados.Cor, out var cor)
            || !RegrasDoCalendario.Horas(dados.DiaInteiro, dados.HoraInicio, dados.HoraFim)
            || !RegrasDoCalendario.Recorrencia(dados.Recorrencia, dia)
            || responsaveis.Count > RegrasDoCalendario.ResponsaveisMaximo)
        {
            return null;
        }

        return new ItemDoCalendario(id, tipo, titulo, descricao, dia, dados.DiaInteiro, dados.HoraInicio, dados.HoraFim, cor, unidade, dados.Recorrencia, false, responsaveis, versao);
    }

    private Task RegistrarAsync(IRequestContext request, string action, Guid id, JsonObject? antes, JsonObject? depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = action, ObjectType = "calendario_item", ObjectId = id.ToString("D"), Before = antes, After = depois }, ct);

    private static JsonObject Escopo(JsonObject retrato, string escopo, DateOnly? ocorrencia)
    {
        retrato["escopo"] = escopo;
        retrato["dataOcorrencia"] = ocorrencia?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return retrato;
    }

    private static JsonObject Retrato(ItemDoCalendario i) => new()
    {
        ["tipo"] = i.Tipo,
        ["titulo"] = i.Titulo,
        ["data"] = i.Data.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["diaInteiro"] = i.DiaInteiro,
        ["horaInicio"] = i.HoraInicio?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        ["horaFim"] = i.HoraFim?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        ["unidadeId"] = i.UnidadeId?.ToString("D"),
        ["frequencia"] = i.Recorrencia?.Frequencia,
        ["intervalo"] = i.Recorrencia?.Intervalo,
        ["terminaEm"] = i.Recorrencia?.TerminaEm?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["ocorrencias"] = i.Recorrencia?.Ocorrencias,
        ["concluida"] = i.Concluida,
        ["responsaveis"] = new JsonArray([.. i.Responsaveis.Order().Select(r => (JsonNode)r.ToString("D"))]),
        ["versao"] = i.Versao,
    };
}
