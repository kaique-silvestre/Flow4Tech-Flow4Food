using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0198: how a movement changes the pair (quantity, value in cents) a unit holds of one item.</summary>
public sealed class SaldoDeEstoqueTests
{
    private static Posicao P(decimal quantidade, long valor) => new(quantidade, valor);

    [Fact]
    public void An_entry_adds_quantity_and_the_paid_value() =>
        Assert.Equal(P(30, 700), RegrasDeSaldo.Entrar(P(10, 100), 20, 600));

    [Fact]
    public void An_entry_without_price_comes_in_at_the_average_cost() =>
        Assert.Equal(P(4, 133), RegrasDeSaldo.Entrar(P(3, 100), 1, null));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void An_entry_without_price_and_without_average_has_no_value(int quantidade) =>
        Assert.Equal(P(quantidade + 10, 0), RegrasDeSaldo.Entrar(P(quantidade, 0), 10, null));

    [Fact]
    public void Only_the_units_left_after_covering_a_negative_balance_carry_value() =>
        Assert.Equal(P(5, 50), RegrasDeSaldo.Entrar(P(-5, 0), 10, 100));

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void An_entry_that_does_not_leave_the_negative_has_no_value(int quantidade) =>
        Assert.Equal(P(quantidade - 8, 0), RegrasDeSaldo.Entrar(P(-8, 0), quantidade, 100));

    [Theory]
    [InlineData(1, 2, 67)]
    [InlineData(3, 0, 0)]
    [InlineData(4, -1, 0)]
    public void An_exit_takes_its_share_of_the_value(int saida, int resta, int valor) =>
        Assert.Equal(P(resta, valor), RegrasDeSaldo.Sair(P(3, 100), saida));

    [Fact]
    public void An_exit_from_nothing_has_no_value() => Assert.Equal(P(-3, 0), RegrasDeSaldo.Sair(P(-1, 0), 2));

    [Fact]
    public void Half_a_cent_rounds_away_from_zero()
    {
        Assert.Equal(P(1, 2), RegrasDeSaldo.Sair(P(2, 5), 1));
        Assert.Equal(P(3, 8), RegrasDeSaldo.Entrar(P(2, 5), 1, null));
    }

    [Fact]
    public void A_reversal_takes_back_exactly_what_the_movement_put() =>
        Assert.Equal(P(20, 600), RegrasDeSaldo.Estornar(P(30, 700), 10, 100));

    [Fact]
    public void A_reversal_after_consumption_never_leaves_value_without_quantity()
    {
        Assert.Equal(P(0, 0), RegrasDeSaldo.Estornar(P(10, 200), 10, 100));
        Assert.Equal(P(-2, 0), RegrasDeSaldo.Estornar(P(8, 200), 10, 100));
        Assert.Equal(P(1, 0), RegrasDeSaldo.Estornar(P(11, 50), 10, 100));
    }
}
