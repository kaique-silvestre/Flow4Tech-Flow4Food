using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Pagamentos.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0301: the pure rules of the operator settlement: net plus fee is the gross, the fee rounds once half away from zero, a business-day term never lands on a weekend, a refund lowers the gross.</summary>
public sealed class RepasseRulesTests
{
    private static readonly DateOnly Segunda = new(2027, 1, 4);

    [Property]
    public bool Net_plus_fee_is_always_the_gross_and_the_net_is_never_negative(uint bruto, ushort taxaBp, ushort fixa)
    {
        long b = bruto;
        var bp = taxaBp % 10_001;
        long f = fixa;
        var taxa = RegrasDeRepasse.Taxa(b, bp, f);
        var liquido = RegrasDeRepasse.Liquido(b, bp, f);
        return liquido + taxa == b && liquido >= 0 && taxa >= 0 && taxa <= b;
    }

    [Property]
    public bool A_business_day_term_lands_on_a_weekday_after_exactly_that_many_business_days(ushort dia, byte dias)
    {
        var venda = new DateOnly(2026, 1, 1).AddDays(dia % 2000);
        var n = dias % 40;
        var devido = RegrasDeRepasse.Vencimento(venda, n, true);
        var uteis = Enumerable.Range(1, devido.DayNumber - venda.DayNumber).Count(i => venda.AddDays(i).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
        return devido.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && devido >= venda && (n == 0 ? uteis <= 1 : uteis == n);
    }

    [Property]
    public bool A_calendar_term_is_plain_day_addition(ushort dia, byte dias) =>
        RegrasDeRepasse.Vencimento(new DateOnly(2026, 1, 1).AddDays(dia % 2000), dias, false) == new DateOnly(2026, 1, 1).AddDays(dia % 2000).AddDays(dias);

    [Property]
    public bool A_refund_never_raises_the_gross_and_never_goes_below_zero(uint bruto, uint estorno)
    {
        var depois = RegrasDeRepasse.BrutoApos(bruto, estorno);
        return depois >= 0 && depois <= bruto && (estorno >= bruto ? depois == 0 : depois == (long)bruto - estorno);
    }

    [Theory]
    [InlineData(10_000, 250, 0, 250)]
    [InlineData(10_001, 250, 0, 250)]
    [InlineData(10_020, 250, 0, 251)]
    [InlineData(10_000, 199, 50, 249)]
    [InlineData(100, 0, 500, 100)]
    [InlineData(0, 300, 100, 0)]
    public void The_fee_rounds_the_percentage_once_half_away_from_zero_and_never_passes_the_gross(long bruto, int bp, long fixa, long esperado) =>
        Assert.Equal(esperado, RegrasDeRepasse.Taxa(bruto, bp, fixa));

    [Fact]
    public void Business_days_skip_the_weekend_and_a_weekend_sale_with_no_term_lands_on_monday()
    {
        Assert.Equal(new DateOnly(2027, 1, 5), RegrasDeRepasse.Vencimento(Segunda, 1, true));
        Assert.Equal(new DateOnly(2027, 1, 11), RegrasDeRepasse.Vencimento(new DateOnly(2027, 1, 8), 1, true));
        Assert.Equal(new DateOnly(2027, 1, 11), RegrasDeRepasse.Vencimento(new DateOnly(2027, 1, 9), 0, true));
        Assert.Equal(new DateOnly(2027, 1, 9), RegrasDeRepasse.Vencimento(new DateOnly(2027, 1, 8), 1, false));
        Assert.Equal(new DateOnly(2027, 1, 4), RegrasDeRepasse.Vencimento(Segunda, 0, true));
    }

    [Fact]
    public void The_difference_is_what_came_minus_what_was_expected()
    {
        Assert.Equal(-50, RegrasDeRepasse.Diferenca(950, 1_000));
        Assert.Equal(20, RegrasDeRepasse.Diferenca(1_020, 1_000));
    }

    [Fact]
    public void The_method_settings_are_bounded_and_only_card_voucher_or_an_operator_generates_a_receivable()
    {
        Assert.Equal(new RepasseDoMetodo("Stone", 250, 30, 30, false), RegrasDeMetodo.RepasseValido(" Stone ", 250, 30, 30, false));
        Assert.Null(RegrasDeMetodo.RepasseValido(null, 10_001, 0, 0, false));
        Assert.Null(RegrasDeMetodo.RepasseValido(null, 0, -1, 0, false));
        Assert.Null(RegrasDeMetodo.RepasseValido(null, 0, 0, 366, false));
        Assert.Null(RegrasDeMetodo.RepasseValido("a", 0, 0, 0, false));
        Assert.Null(RegrasDeMetodo.RepasseValido(new string('x', 41), 0, 0, 0, false));
        Assert.True(RegrasDeMetodo.GeraRepasse("credito", null));
        Assert.True(RegrasDeMetodo.GeraRepasse("vale-refeicao", RepasseDoMetodo.Nenhum));
        Assert.True(RegrasDeMetodo.GeraRepasse(null, new RepasseDoMetodo("Stone", 0, 0, 0, false)));
        Assert.False(RegrasDeMetodo.GeraRepasse(null, RepasseDoMetodo.Nenhum));
        Assert.False(RegrasDeMetodo.GeraRepasse("pix", new RepasseDoMetodo("Stone", 0, 0, 0, false)));
        Assert.False(RegrasDeMetodo.GeraRepasse("dinheiro", null));
    }
}
