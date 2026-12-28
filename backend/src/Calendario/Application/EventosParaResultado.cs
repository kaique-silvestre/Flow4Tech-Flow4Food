using Flow4Tech.Calendario.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Calendario.Application;

public sealed record CustoParaResultado(string Descricao, long? PrevistoCentavos, long? RealCentavos);

/// <summary>When one event happens on the wall clock of its unit; an end that is not after the start is on the next day.</summary>
public sealed record HorarioDoEvento(DateOnly Dia, TimeOnly Inicio, TimeOnly Fim);

/// <summary>What the result of one event needs from the calendar. <paramref name="NaMesmaHora"/>: titles of the other events of the unit the caller may see that share some moment with it.</summary>
public sealed record EventoParaResultado(
    HorarioDoEvento Horario,
    TimeZoneInfo Fuso,
    IReadOnlyList<CustoParaResultado> Custos,
    Guid? CouvertProdutoId,
    IReadOnlyList<string> NaMesmaHora);

/// <summary><paramref name="Motivo"/>: why the event cannot carry money (<see cref="ResultadoDoFinanceiro.NaoAceita"/>).</summary>
public sealed record RespostaDoEventoParaResultado(ResultadoDoFinanceiro Resultado, string? Motivo = null, EventoParaResultado? Evento = null);

/// <summary>One event of a period with a money side. <paramref name="NaMesmaHora"/>: it shares some moment with another event the caller may see.</summary>
public sealed record EventoDoPeriodo(Guid ItemId, string Titulo, string? Tipo, string? Atracao, HorarioDoEvento Horario, IReadOnlyList<CustoParaResultado> Custos, Guid? CouvertProdutoId, bool NaMesmaHora);

/// <summary>The contract the reports read the events by (F4-0363): never the items themselves, and always through the same visibility and refusals as the money side of the event.</summary>
public sealed class EventosParaResultado(IUnitOfWork unitOfWork, GestaoDoCalendario calendario, GestaoDoFinanceiroDoEvento financeiro, ICalendarioStore store, IFinanceiroDoEventoStore valores, AgendaDaUnidade agenda, IClock clock)
{
    /// <summary>One event of the active unit. A repeating one needs <paramref name="data"/>, the original date of the occurrence.</summary>
    public Task<RespostaDoEventoParaResultado> LerAsync(IRequestContext request, Guid itemId, DateOnly? data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (falha, alvo) = await financeiro.AlvoAsync(request, itemId, data, ct);
                if (falha is not null)
                {
                    return new RespostaDoEventoParaResultado(falha.Resultado, falha.Visao?.Motivo);
                }

                if (alvo!.Item.Recorrencia is not null && data is null)
                {
                    return new RespostaDoEventoParaResultado(ResultadoDoFinanceiro.Invalido);
                }

                var excecao = alvo.Excecoes.FirstOrDefault(e => e.DataOriginal == data);
                var horario = excecao is { Editada: true }
                    ? new HorarioDoEvento(excecao.Data ?? excecao.DataOriginal, excecao.HoraInicio!.Value, excecao.HoraFim!.Value)
                    : new HorarioDoEvento(data ?? alvo.Item.Data, alvo.Item.HoraInicio!.Value, alvo.Item.HoraFim!.Value);
                var vigente = RegrasDoFinanceiroDoEvento.Efetivo(await valores.ListarAsync(org, itemId, ct), data);
                var vizinhos = await calendario.SoVisiveisAsync(request, await store.ListarAsync(org, horario.Dia.AddDays(-1), horario.Dia.AddDays(1), unidade, null, ct), ct);
                var naMesmaHora = Horarios(vizinhos, unidade, horario.Dia.AddDays(-1), horario.Dia.AddDays(1))
                    .Where(o => (o.ItemId != itemId || o.DataOriginal != (data ?? alvo.Item.Data)) && RegrasDoCalendario.NaMesmaHora(Tupla(o.Horario), Tupla(horario)))
                    .Select(o => o.Titulo)
                    .Distinct(StringComparer.Ordinal);
                return new RespostaDoEventoParaResultado(
                    ResultadoDoFinanceiro.Ok,
                    null,
                    new EventoParaResultado(
                        horario,
                        await agenda.FusoAsync(org, unidade, clock.UtcNow, ct),
                        Custos(vigente),
                        vigente?.CouvertProdutoId,
                        [.. naMesmaHora]));
            },
            cancellationToken);
    }

    /// <summary>The events of the active unit the caller may see that start in [<paramref name="de"/>, <paramref name="ate"/>] and have a money side filled in (F4-0364): a meeting on the calendar is not one of them.</summary>
    public Task<(TimeZoneInfo Fuso, IReadOnlyList<EventoDoPeriodo> Eventos)> ListarAsync(IRequestContext request, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync<(TimeZoneInfo, IReadOnlyList<EventoDoPeriodo>)>(
            request,
            async ct =>
            {
                // One day more on each side: an event across midnight shares hours with the ones of the next day.
                var (antes, depois) = (Dias(de, -1), Dias(ate, 1));
                var itens = await calendario.SoVisiveisAsync(request, await store.ListarAsync(org, antes, depois, unidade, null, ct), ct);
                var todos = Horarios(itens, unidade, antes, depois).ToList();
                var gravados = (await valores.ListarDosItensAsync(org, [.. todos.Select(o => o.ItemId).Distinct()], ct)).ToLookup(f => f.ItemId);
                var recorrentes = itens.Where(i => i.Item.Recorrencia is not null).Select(i => i.Item.Id).ToHashSet();
                return (
                    await agenda.FusoAsync(org, unidade, clock.UtcNow, ct),
                    [
                        .. from o in todos
                           where o.Horario.Dia >= de && o.Horario.Dia <= ate
                           let vigente = RegrasDoFinanceiroDoEvento.Efetivo([.. gravados[o.ItemId]], recorrentes.Contains(o.ItemId) ? o.DataOriginal : null)
                           where vigente is not null
                           select new EventoDoPeriodo(
                               o.ItemId,
                               o.Titulo,
                               vigente.Tipo,
                               vigente.Atracao,
                               o.Horario,
                               Custos(vigente),
                               vigente.CouvertProdutoId,
                               todos.Any(x => (x.ItemId != o.ItemId || x.DataOriginal != o.DataOriginal) && RegrasDoCalendario.NaMesmaHora(Tupla(x.Horario), Tupla(o.Horario)))),
                    ]);
            },
            cancellationToken);
    }

    /// <summary>
    /// Which of these hours had no event of the house (F4-0364): of the unit or of the whole organization, with hours that touch them or for the whole day (a holiday is not an ordinary day). Personal items do not
    /// count, so the answer is the same whoever asks.
    /// </summary>
    public Task<IReadOnlyList<HorarioDoEvento>> SemEventoAsync(OrganizationContext unidade, IReadOnlyCollection<HorarioDoEvento> horarios, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(horarios);
        if (horarios.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<HorarioDoEvento>>([]);
        }

        var (de, ate) = (Dias(horarios.Min(h => h.Dia), -1), Dias(horarios.Max(h => h.Dia), 1));
        return unitOfWork.ExecuteAsync<IReadOnlyList<HorarioDoEvento>>(
            unidade,
            async ct =>
            {
                var ocorrencias = (await store.ListarAsync(unidade.OrganizationId, de, ate, unidade.UnitId, null, ct))
                    .Where(i => i.Item.Tipo == RegrasDoCalendario.Evento && i.Item.Visibilidade != RegrasDoCalendario.VisibilidadePessoal)
                    .SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, de, ate, de, TimeOnly.MinValue))
                    .ToList();
                return [.. horarios.Where(h => !ocorrencias.Any(o => RegrasDoCalendario.Ocupa(o, Tupla(h))))];
            },
            cancellationToken);
    }

    /// <summary>When every event of the unit that starts in [<paramref name="de"/>, <paramref name="ate"/>] happens, for a routine of the platform: only hours, whoever the event belongs to.</summary>
    public Task<(TimeZoneInfo Fuso, IReadOnlyList<HorarioDoEvento> Horarios)> HorariosAsync(OrganizationContext unidade, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        return unitOfWork.ExecuteAsync<(TimeZoneInfo, IReadOnlyList<HorarioDoEvento>)>(
            unidade,
            async ct => (
                await agenda.FusoAsync(unidade.OrganizationId, unidade.UnitId, clock.UtcNow, ct),
                [.. Horarios(await store.ListarAsync(unidade.OrganizationId, de, ate, unidade.UnitId, null, ct), unidade.UnitId, de, ate).Select(o => o.Horario).Distinct()]),
            cancellationToken);
    }

    private static IEnumerable<(Guid ItemId, DateOnly DataOriginal, string Titulo, HorarioDoEvento Horario)> Horarios(IReadOnlyList<ItemComExcecoes> itens, Guid unidade, DateOnly de, DateOnly ate) =>
        from i in itens
        where i.Item.Tipo == RegrasDoCalendario.Evento && i.Item.UnidadeId == unidade
        from o in RegrasDoCalendario.Materializar(i.Item, i.Excecoes, de, ate, de, TimeOnly.MinValue)
        where !o.DiaInteiro && o.HoraInicio is not null && o.HoraFim is not null
        select (o.ItemId, o.DataOriginal, o.Titulo, new HorarioDoEvento(o.Data, o.HoraInicio!.Value, o.HoraFim!.Value));

    private static List<CustoParaResultado> Custos(FinanceiroDoEvento? f) => [.. (f?.Custos ?? []).Select(c => new CustoParaResultado(c.Descricao, c.PrevistoCentavos, c.RealCentavos))];

    /// <summary>Never past the ends of the calendar, whatever the dates of the request.</summary>
    private static DateOnly Dias(DateOnly dia, int dias) => DateOnly.FromDayNumber(Math.Clamp(dia.DayNumber + dias, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));

    private static (DateOnly Data, TimeOnly Inicio, TimeOnly Fim) Tupla(HorarioDoEvento h) => (h.Dia, h.Inicio, h.Fim);
}
