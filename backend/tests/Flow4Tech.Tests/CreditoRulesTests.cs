using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0149: the edges of the store credit and voucher rules, as worked examples (the sequences are in <see cref="CreditoPropertyTests"/>). No I/O.</summary>
public sealed class CreditoRulesTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 28);

    private static readonly Voucher Vale = new(Guid.Empty, Guid.Empty, Guid.Empty, 1000, 600, null, "fidelidade", Guid.Empty, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData("conta-credito", true, false, 0, true)]
    [InlineData("conta-credito", true, false, 1, false)]
    [InlineData("conta-credito", false, false, 0, false)]
    [InlineData("conta-credito", true, true, 0, false)]
    [InlineData("vale", false, true, 0, true)]
    [InlineData("vale", false, true, 1, false)]
    [InlineData("vale", false, false, 0, false)]
    [InlineData("vale", true, true, 0, false)]
    [InlineData("pix", false, false, 1, true)]
    [InlineData("pix", true, false, 0, false)]
    [InlineData("pix", false, true, 0, false)]
    [InlineData(null, false, false, 0, true)]
    public void A_line_carries_exactly_what_its_method_needs(string? chave, bool cliente, bool voucher, long gorjeta, bool valida) =>
        Assert.Equal(valida, RegrasDeCredito.LinhaValida(chave, cliente ? Guid.CreateVersion7() : null, voucher ? Guid.CreateVersion7() : null, gorjeta));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100_000_000, true)]
    [InlineData(100_000_001, false)]
    public void A_settlement_or_voucher_goes_from_one_cent_to_the_typo_guard(long valor, bool valido) => Assert.Equal(valido, RegrasDeCredito.ValorValido(valor));

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(100_000_000, true)]
    [InlineData(100_000_001, false)]
    public void A_limit_goes_from_zero_to_the_typo_guard(long limite, bool valido) => Assert.Equal(valido, new ContaDeFiado(Guid.Empty, 5, 3).ComLimite(limite) is not null);

    [Fact]
    public void A_sale_takes_from_one_cent_to_all_that_is_left()
    {
        var conta = new ContaDeFiado(Guid.Empty, 1000, 400);

        Assert.Null(conta.Vender(0));
        Assert.Equal(401, conta.Vender(1)!.DividaCentavos);
        Assert.Equal(1000, conta.Vender(600)!.DividaCentavos);
        Assert.Null(conta.Vender(601));
        Assert.Equal(600, conta.DisponivelCentavos);
        Assert.Equal(0, new ContaDeFiado(Guid.Empty, 100, 400).DisponivelCentavos);
    }

    [Fact]
    public void The_debt_goes_down_from_one_cent_to_all_of_it()
    {
        var conta = new ContaDeFiado(Guid.Empty, 1000, 400);

        Assert.Null(conta.Abater(0));
        Assert.Equal(399, conta.Abater(1)!.DividaCentavos);
        Assert.Equal(0, conta.Abater(400)!.DividaCentavos);
        Assert.Null(conta.Abater(401));
    }

    [Fact]
    public void A_voucher_is_spent_from_one_cent_to_its_balance_and_given_back_up_to_what_was_issued()
    {
        Assert.Null(Vale.Usar(0, Hoje));
        Assert.Equal(599, Vale.Usar(1, Hoje)!.SaldoCentavos);
        Assert.Equal(0, Vale.Usar(600, Hoje)!.SaldoCentavos);
        Assert.Null(Vale.Usar(601, Hoje));
        Assert.Null(Vale.Devolver(0));
        Assert.Equal(601, Vale.Devolver(1)!.SaldoCentavos);
        Assert.Equal(1000, Vale.Devolver(400)!.SaldoCentavos);
        Assert.Null(Vale.Devolver(401));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void The_last_day_of_a_voucher_is_still_valid(int dias, bool vencido)
    {
        var vale = Vale with { Validade = Hoje.AddDays(dias) };

        Assert.Equal(vencido, vale.Vencido(Hoje));
        Assert.Equal(vencido, vale.Usar(1, Hoje) is null);
        Assert.NotNull(vale.Devolver(1));
    }
}
