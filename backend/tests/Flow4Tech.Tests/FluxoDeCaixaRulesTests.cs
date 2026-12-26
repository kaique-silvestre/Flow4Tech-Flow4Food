using Flow4Tech.Financeiro.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0303: the pure rules of the cash flow (periods, late items, balance walk, negative days).</summary>
public sealed class FluxoDeCaixaRulesTests
{
    private static readonly DateOnly Hoje = new(2027, 3, 10); // a Wednesday

    private static MovimentoDoFluxo Mov(DateOnly data, long valor, bool projetado) => new(data, valor, "x", null, "d", projetado);

    [Theory]
    [InlineData("2027-03-10", "semana", "2027-03-08")]
    [InlineData("2027-03-14", "semana", "2027-03-08")]
    [InlineData("2027-03-15", "semana", "2027-03-15")]
    [InlineData("2027-03-31", "mes", "2027-03-01")]
    public void A_period_starts_on_monday_or_on_the_first_of_the_month(string data, string agrupar, string esperado) =>
        Assert.Equal(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), RegrasDeFluxoDeCaixa.InicioDoPeriodo(DateOnly.Parse(data, System.Globalization.CultureInfo.InvariantCulture), agrupar));

    [Fact]
    public void A_late_item_is_expected_today_and_a_future_one_keeps_its_date()
    {
        Assert.Equal(Hoje, RegrasDeFluxoDeCaixa.DataProjetada(Hoje.AddDays(-9), Hoje));
        Assert.Equal(Hoje.AddDays(4), RegrasDeFluxoDeCaixa.DataProjetada(Hoje.AddDays(4), Hoje));
    }

    [Fact]
    public void Weeks_are_clipped_to_the_range_and_the_balance_walks_in_cents()
    {
        var fluxo = RegrasDeFluxoDeCaixa.Montar(
            Hoje.AddDays(-7), Hoje.AddDays(7), "semana", 10_000,
            [Mov(Hoje.AddDays(-3), 500, false), Mov(Hoje.AddDays(-2), -200, false), Mov(Hoje, -4_000, true), Mov(Hoje.AddDays(3), 700, true)],
            Hoje);
        Assert.Equal(10_000, fluxo.SaldoInicialCentavos);
        Assert.Equal(7_000, fluxo.SaldoFinalCentavos);
        Assert.Equal(Hoje.AddDays(-7), fluxo.Periodos[0].Inicio);
        Assert.Equal(Hoje.AddDays(7), fluxo.Periodos[^1].Fim);
        Assert.Equal((500L, 200L, 700L, 4_000L), (fluxo.Periodos.Sum(p => p.RealizadoEntradasCentavos), fluxo.Periodos.Sum(p => p.RealizadoSaidasCentavos), fluxo.Periodos.Sum(p => p.ProjetadoEntradasCentavos), fluxo.Periodos.Sum(p => p.ProjetadoSaidasCentavos)));
        Assert.Empty(fluxo.DiasNegativos);
    }

    [Fact]
    public void A_day_from_today_on_that_closes_below_zero_is_listed_and_marks_its_period_but_the_past_never_is()
    {
        var fluxo = RegrasDeFluxoDeCaixa.Montar(
            Hoje.AddDays(-2), Hoje.AddDays(5), "semana", 1_000,
            [Mov(Hoje.AddDays(-1), -3_000, false), Mov(Hoje.AddDays(2), 5_000, true)],
            Hoje);
        Assert.Equal([new DiaNegativoDoFluxo(Hoje, -2_000), new DiaNegativoDoFluxo(Hoje.AddDays(1), -2_000)], fluxo.DiasNegativos);
        Assert.Contains(fluxo.Periodos, p => p.DiaNegativo);
    }

    [Fact]
    public void Projected_lines_before_the_start_roll_into_the_opening_balance_when_the_period_starts_after_today()
    {
        var fluxo = RegrasDeFluxoDeCaixa.Montar(Hoje.AddDays(10), Hoje.AddDays(12), "mes", 1_000, [Mov(Hoje, -300, true), Mov(Hoje.AddDays(11), 50, true)], Hoje);
        Assert.Equal(700, fluxo.SaldoInicialCentavos);
        Assert.Equal(750, fluxo.SaldoFinalCentavos);
    }

    [Property]
    public bool The_closing_balance_is_the_opening_plus_every_line_in_the_range(int inicial, short[] valores)
    {
        var ate = Hoje.AddDays(40);
        var movimentos = valores.Select((v, i) => Mov(Hoje.AddDays((i % 41) - 5), v, i % 2 == 0 && (i % 41) - 5 >= 0)).ToList();
        var de = Hoje.AddDays(-5);
        var fluxo = RegrasDeFluxoDeCaixa.Montar(de, ate, "semana", inicial, movimentos, Hoje);
        return fluxo.SaldoFinalCentavos == inicial + movimentos.Sum(m => m.ValorCentavos)
            && fluxo.Periodos.Zip(fluxo.Periodos.Skip(1)).All(par => par.First.SaldoFinalCentavos == par.Second.SaldoInicialCentavos && par.First.Fim.AddDays(1) == par.Second.Inicio);
    }
}
