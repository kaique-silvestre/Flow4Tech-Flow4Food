using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0304: the pure rules of the DRE by the chart of accounts.</summary>
public sealed class RelatoriosDreRulesTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("caixa", true)]
    [InlineData("competencia", true)]
    [InlineData("Caixa", false)]
    [InlineData("", false)]
    public void Only_the_two_regimes_are_valid(string? regime, bool esperado) => Assert.Equal(esperado, RegrasDeDre.RegimeValido(regime));

    [Fact]
    public void The_year_before_keeps_the_dates_and_29_february_becomes_28()
    {
        Assert.Equal((new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31)), RegrasDeDre.PeriodoDoAnoAnterior(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)));
        Assert.Equal(new DateOnly(2023, 2, 28), RegrasDeDre.PeriodoDoAnoAnterior(new DateOnly(2024, 2, 29), new DateOnly(2024, 2, 29)).De);
    }

    [Fact]
    public void Gross_revenue_is_the_table_price_and_the_cost_and_deduction_groups_are_not_operating_expenses()
    {
        Assert.Equal(7_600, RegrasDeDre.ReceitaBruta(6_600, 700, 300));
        Assert.False(RegrasDeDre.EhDespesaOperacional("cmv"));
        Assert.False(RegrasDeDre.EhDespesaOperacional("deducoes"));
        Assert.True(RegrasDeDre.EhDespesaOperacional("pessoal"));
    }
}
