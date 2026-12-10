using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0236: the pure rules of the daily summary (no I/O, no database).</summary>
public sealed class RelatoriosResumoRulesTests
{
    [Fact]
    public void The_sections_come_in_catalog_order_without_repeats_and_an_unknown_one_refuses_everything()
    {
        Assert.Equal(["vendas", "caixa"], RegrasDoResumoDoDia.Normalizar(["caixa", "vendas", "caixa"]));
        Assert.Empty(RegrasDoResumoDoDia.Normalizar([])!);
        Assert.Null(RegrasDoResumoDoDia.Normalizar(["vendas", "clientes"]));
        Assert.Null(RegrasDoResumoDoDia.Normalizar(null));
    }

    [Fact]
    public void The_comparison_weeks_are_the_same_weekday_one_to_four_weeks_before()
    {
        var dia = new DateOnly(2026, 12, 8);

        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 24), new DateOnly(2026, 11, 17), new DateOnly(2026, 11, 10)], RegrasDoResumoDoDia.SemanasAnteriores(dia));
        Assert.All(RegrasDoResumoDoDia.SemanasAnteriores(dia), semana => Assert.Equal(dia.DayOfWeek, semana.DayOfWeek));
    }

    [Theory]
    [InlineData(new long[] { 3300, 1100, 0, 0 }, 1100L)]
    [InlineData(new long[] { 1, 0, 0, 0 }, 0L)]
    [InlineData(new long[] { 2, 0, 0, 0 }, 1L)]
    [InlineData(new long[] { -2, 0, 0, 0 }, -1L)]
    [InlineData(new long[] { 0, 0, 0, 0 }, 0L)]
    public void The_four_week_average_counts_an_empty_week_as_zero_and_rounds_halves_away_from_zero(long[] semanas, long esperada) =>
        Assert.Equal(esperada, RegrasDoResumoDoDia.Media(semanas));

    [Fact]
    public void Only_a_day_that_already_ended_is_summarized()
    {
        var hoje = new DateOnly(2026, 12, 8);

        Assert.True(RegrasDoResumoDoDia.DiaFechado(hoje.AddDays(-1), hoje));
        Assert.False(RegrasDoResumoDoDia.DiaFechado(hoje, hoje));
        Assert.False(RegrasDoResumoDoDia.DiaFechado(hoje.AddDays(1), hoje));
    }
}
