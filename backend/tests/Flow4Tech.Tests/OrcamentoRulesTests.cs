using Flow4Tech.Financeiro.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0370: the pure rules of the budget by category (bands, percentage, month, which groups take a budget).</summary>
public sealed class OrcamentoRulesTests
{
    [Theory]
    [InlineData(0, 10_000, 0, 0)]
    [InlineData(7_999, 10_000, 79, 0)]
    [InlineData(8_000, 10_000, 80, 80)]
    [InlineData(9_999, 10_000, 99, 80)]
    [InlineData(10_000, 10_000, 100, 100)]
    [InlineData(15_050, 10_000, 150, 100)]
    [InlineData(2, 3, 66, 0)]
    public void The_band_starts_on_the_exact_cent_and_the_percentage_never_says_a_band_before_it(long gasto, long orcado, int percentual, int faixa) =>
        Assert.Equal((percentual, faixa), (RegrasDeOrcamento.Percentual(gasto, orcado), RegrasDeOrcamento.Faixa(gasto, orcado)));

    [Property]
    public bool Band_and_percentage_agree_and_spending_more_never_lowers_the_band(int gasto, int orcado, int mais)
    {
        long g = Math.Abs((long)gasto), o = Math.Abs((long)orcado) + 1, m = Math.Abs((long)mais);
        var faixa = RegrasDeOrcamento.Faixa(g, o);
        var percentual = RegrasDeOrcamento.Percentual(g, o);
        return faixa == (percentual >= 100 ? 100 : percentual >= 80 ? 80 : 0) && RegrasDeOrcamento.Faixa(g + m, o) >= faixa;
    }

    [Property]
    public bool Every_day_of_a_month_names_the_same_month(ushort dias)
    {
        var dia = new DateOnly(2026, 1, 1).AddDays(dias);
        var mes = RegrasDeOrcamento.Mes(dia);
        return mes.Day == 1 && mes <= dia && dia <= RegrasDeOrcamento.UltimoDia(dia) && RegrasDeOrcamento.UltimoDia(dia).AddDays(1) == mes.AddMonths(1);
    }

    [Fact]
    public void Only_operating_expenses_take_a_budget()
    {
        Assert.Equal(
            ["pessoal", "ocupacao", "utilidades", "servicos", "marketing", "software", "financeiras", "outras"],
            PlanoDeContas.Grupos(PlanoDeContas.Despesa).Where(g => RegrasDeOrcamento.GrupoOrcavel(PlanoDeContas.Despesa, g)));
        Assert.False(RegrasDeOrcamento.GrupoOrcavel(PlanoDeContas.Receita, PlanoDeContas.GrupoReceitas));
    }

    [Fact]
    public void Without_a_budget_only_the_spending_is_said()
    {
        var sem = new LinhaDoOrcamento(Guid.NewGuid(), "Limpeza", "outras", true, null, 500);
        Assert.Equal((null, null, 0), (sem.FaltaCentavos, sem.Percentual, sem.Faixa));
        var estourada = sem with { OrcadoCentavos = 400 };
        Assert.Equal((-100L, 125, 100), (estourada.FaltaCentavos!.Value, estourada.Percentual!.Value, estourada.Faixa));
    }
}
