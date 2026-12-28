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
                        [.. (vigente?.Custos ?? []).Select(c => new CustoParaResultado(c.Descricao, c.PrevistoCentavos, c.RealCentavos))],
                        vigente?.CouvertProdutoId,
                        [.. naMesmaHora]));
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

    private static (DateOnly Data, TimeOnly Inicio, TimeOnly Fim) Tupla(HorarioDoEvento h) => (h.Dia, h.Inicio, h.Fim);
}
