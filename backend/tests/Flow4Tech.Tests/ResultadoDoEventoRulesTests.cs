using Flow4Tech.Relatorios.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0363: the pure rules of the result of an event (its window, the cover charge apart, planned against real).</summary>
public sealed class ResultadoDoEventoRulesTests
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly TimeZoneInfo NovaYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly Guid Chope = Guid.Parse("0197c000-0000-7000-8000-000000000001");
    private static readonly Guid Couvert = Guid.Parse("0197c000-0000-7000-8000-000000000002");

    private static DateTimeOffset Utc(int ano, int mes, int dia, int hora, int minuto = 0) => new(ano, mes, dia, hora, minuto, 0, TimeSpan.Zero);

    [Fact]
    public void The_window_is_on_the_wall_clock_of_the_unit_and_crosses_midnight()
    {
        var virada = JanelaDoEvento.De(new DateOnly(2026, 12, 31), new TimeOnly(20, 0), new TimeOnly(2, 30), SaoPaulo);
        Assert.Equal((Utc(2026, 12, 31, 23), Utc(2027, 1, 1, 5, 30)), (virada.Desde, virada.Ate));
        var noite = JanelaDoEvento.De(new DateOnly(2026, 12, 31), new TimeOnly(20, 0), new TimeOnly(23, 0), SaoPaulo);
        Assert.Equal((Utc(2026, 12, 31, 23), Utc(2027, 1, 1, 2)), (noite.Desde, noite.Ate));
    }

    [Fact]
    public void A_clock_change_during_the_event_keeps_every_hour_that_happened()
    {
        // 1 Nov 2026, 02:00 goes back to 01:00: 20:00 to 01:30 lasts until the SECOND 01:30.
        var volta = JanelaDoEvento.De(new DateOnly(2026, 10, 31), new TimeOnly(20, 0), new TimeOnly(1, 30), NovaYork);
        Assert.Equal((Utc(2026, 11, 1, 0), Utc(2026, 11, 1, 6, 30)), (volta.Desde, volta.Ate));

        // 8 Mar 2026, 02:00 jumps to 03:00: an end at 02:30 is the moment of the jump.
        var salto = JanelaDoEvento.De(new DateOnly(2026, 3, 7), new TimeOnly(20, 0), new TimeOnly(2, 30), NovaYork);
        Assert.Equal((Utc(2026, 3, 8, 1), Utc(2026, 3, 8, 7)), (salto.Desde, salto.Ate));
    }

    /// <summary>For any day and hours, in a zone with clock changes: the window is never empty, never longer than a day (and the hour that repeats), and an ordinary instant inside it reads inside on the wall clock.</summary>
    [Property]
    public bool The_window_holds_exactly_the_wall_clock_hours_of_the_event(ushort dias, ushort inicio, ushort fim, ushort minuto)
    {
        var dia = new DateOnly(2024, 1, 1).AddDays(dias % 2000);
        var (de, ate) = (TimeOnly.MinValue.AddMinutes(inicio % 1440), TimeOnly.MinValue.AddMinutes(fim % 1440));
        var janela = JanelaDoEvento.De(dia, de, ate, NovaYork);
        var (local, termino) = (dia.ToDateTime(de), (ate > de ? dia : dia.AddDays(1)).ToDateTime(ate));

        var instante = dia.ToDateTime(TimeOnly.MinValue).AddMinutes(minuto % 2880);
        var comum = !NovaYork.IsInvalidTime(instante) && !NovaYork.IsAmbiguousTime(instante) && !NovaYork.IsInvalidTime(local) && !NovaYork.IsInvalidTime(termino);
        var em = comum ? new DateTimeOffset(instante, NovaYork.GetUtcOffset(instante)) : default;

        return janela.Ate > janela.Desde
            && janela.Ate - janela.Desde <= TimeSpan.FromHours(25)
            && (!comum || (em >= janela.Desde && em < janela.Ate) == (instante >= local && instante < termino));
    }

    /// <summary>However the cover charge is chosen, consumption and cover charge add up to everything sold: no cent counted twice or lost.</summary>
    [Property]
    public bool The_cover_charge_is_apart_and_never_counted_twice(ushort[] valores, byte qual)
    {
        var produtos = valores.Select((v, i) => new ProdutoDaJanela(Guid.NewGuid(), $"P{i}", (v % 5) + 1, v, v / 3, v % 2 == 0)).ToList();
        var couvert = produtos.Count == 0 || qual == 0 ? (Guid?)null : produtos[qual % produtos.Count].ProdutoId;

        var vendas = RegrasDoResultadoDoEvento.Vendas(produtos, couvert);

        return vendas.ConsumoCentavos + vendas.CouvertCentavos == produtos.Sum(p => p.LiquidoCentavos)
            && vendas.CouvertCentavos == (produtos.FirstOrDefault(p => p.ProdutoId == couvert)?.LiquidoCentavos ?? 0)
            && vendas.CustoDoVendidoCentavos == produtos.Sum(p => p.CustoCentavos);
    }

    [Fact]
    public void The_real_cost_wins_over_the_planned_one_cost_by_cost()
    {
        var custos = RegrasDoResultadoDoEvento.Custos([(80_000, 90_000), (20_000, null), (null, 5_000)]);
        Assert.Equal(new CustosDoResultado(100_000, 95_000, 115_000, 1), custos);
        Assert.Equal(new CustosDoResultado(20_000, null, 20_000, 1), RegrasDoResultadoDoEvento.Custos([(20_000, null)]));

        var vendas = RegrasDoResultadoDoEvento.Vendas([new(Chope, "Chope", 10, 200_000, 60_000, true), new(Couvert, "Couvert", 20, 30_000, 0, false)], Couvert);
        Assert.Equal(new VendasDoResultado(200_000, 30_000, 20, 60_000, 0), vendas);
        Assert.Equal(55_000, RegrasDoResultadoDoEvento.Resultado(vendas, custos));
        Assert.Equal(1, RegrasDoResultadoDoEvento.Vendas([new(Chope, "Chope", 10, 200_000, 0, false)], null).ProdutosSemCusto);
    }
}
