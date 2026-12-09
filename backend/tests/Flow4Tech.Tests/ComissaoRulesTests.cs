using Flow4Tech.Equipe.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0226: the pure rules of the commission of a closed comanda (base, rounding, proportional reversal).</summary>
public sealed class ComissaoRulesTests
{
    [Theory]
    [InlineData(2000, 200, 180, false, true, 1800)]
    [InlineData(2000, 200, 180, true, true, 1980)]
    [InlineData(2000, 200, 180, false, false, 2000)]
    [InlineData(2000, 200, 180, true, false, 2180)]
    [InlineData(100, 500, 0, false, true, 0)]
    [InlineData(0, 0, 0, true, true, 0)]
    public void The_base_takes_the_discounts_off_and_adds_the_fee_only_when_the_rule_says_so(long consumo, long desconto, long taxa, bool incluirTaxa, bool abater, long esperado) =>
        Assert.Equal(esperado, RegrasDeComissao.Base(consumo, desconto, taxa, incluirTaxa, abater));

    [Theory]
    [InlineData(1800, 10, 180)]
    [InlineData(1005, 10, 101)]
    [InlineData(1004, 10, 100)]
    [InlineData(1, 50, 1)]
    [InlineData(1000, 7.5, 75)]
    [InlineData(1000, 0, 0)]
    public void The_commission_rounds_half_up_in_cents(long baseCentavos, double percentual, long esperado) =>
        Assert.Equal(esperado, RegrasDeComissao.Valor(baseCentavos, (decimal)percentual));

    [Theory]
    [InlineData(200, 0, 500, 2200, 45)]
    [InlineData(200, 45, 1700, 2200, 155)]
    [InlineData(200, 190, 1700, 2200, 10)]
    [InlineData(200, 0, 9999, 2200, 200)]
    [InlineData(200, 0, 0, 2200, 0)]
    [InlineData(200, 0, 500, 0, 0)]
    public void A_refund_takes_off_in_proportion_and_never_more_than_what_stands(long original, long revertido, long estornado, long total, long esperado) =>
        Assert.Equal(esperado, RegrasDeComissao.Reducao(original, revertido, estornado, total));

    [Theory]
    [InlineData("  ajuste da gorjeta ", "ajuste da gorjeta")]
    [InlineData("ab", null)]
    [InlineData(null, null)]
    public void A_reason_is_trimmed_and_has_three_to_two_hundred_characters(string? texto, string? esperado) => Assert.Equal(esperado, RegrasDeComissao.Motivo(texto));
}

public sealed class ComissaoPropertyTests
{
    [Property(MaxTest = 500)]
    public bool Refunds_in_any_order_never_take_off_more_than_the_original(int original, int[] parcelas)
    {
        var (valor, total) = (Math.Abs((long)original % 1_000_000), 1_000_000L);
        long revertido = 0;
        foreach (var parcela in parcelas ?? [])
        {
            revertido += RegrasDeComissao.Reducao(valor, revertido, Math.Abs((long)parcela % 1_500_000), total);
        }

        return revertido >= 0 && revertido <= valor;
    }
}
