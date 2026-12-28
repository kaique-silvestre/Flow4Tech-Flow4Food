using System.Globalization;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0367: the pure rules of what to order (how much is missing, whole packages, how long the stock lasts) and of the average consumption.</summary>
public sealed class ReposicaoRulesTests
{
    private static readonly DateTimeOffset Agora = DateTimeOffset.Parse("2026-12-28T12:00:00Z", CultureInfo.InvariantCulture);

    [Theory]
    // available, minimum, per day, to arrive, package, packages
    [InlineData(4, 10, 0, 0, 1, 16)] // twice the minimum
    [InlineData(4, 10, 6, 0, 1, 30)] // five days are more
    [InlineData(4, 10, 6, 0, 12, 3)] // 30 in boxes of 12
    [InlineData(4, 10, 6, 6, 12, 2)] // 24 left, exactly two boxes
    [InlineData(4, 10, 6, 7, 12, 2)] // 23 left
    [InlineData(-3, 10, 0, 0, 1, 23)] // a negative balance is owed too
    [InlineData(0, 0, 0, 0, 12, 1)] // over, with nothing to go by
    public void The_suggestion_is_what_is_missing_in_whole_packages(int disponivel, int minimo, int porDia, int aReceber, int embalagem, int esperado) =>
        Assert.Equal(esperado, RegrasDeReposicao.Embalagens(disponivel, minimo, porDia, aReceber, embalagem));

    [Theory]
    [InlineData(4, 10, 6, 30)]
    [InlineData(4, 10, 6, 99)]
    [InlineData(0, 0, 0, 1)]
    public void Nothing_is_suggested_when_what_is_coming_covers_it(int disponivel, int minimo, int porDia, int aReceber) =>
        Assert.Null(RegrasDeReposicao.Embalagens(disponivel, minimo, porDia, aReceber, 12));

    [Property(MaxTest = 1000)]
    public bool The_suggestion_is_never_below_what_is_needed_nor_a_whole_package_above_it(int disponivel, uint minimo, uint saidas, byte dias, uint aReceber, ushort embalagem)
    {
        // Thousandths of the base unit, so packages and balances are not whole numbers.
        var (tem, min, chega, porEmbalagem) = (disponivel / 1000m, minimo / 1000m, aReceber / 1000m, (embalagem + 1) / 1000m);
        var porDia = saidas / 1000m / ((dias % 28) + 1);
        var necessario = RegrasDeReposicao.Necessario(tem, min, porDia, chega);

        if (RegrasDeReposicao.Embalagens(tem, min, porDia, chega, porEmbalagem) is not { } n)
        {
            return necessario == 0 && chega > 0;
        }

        return n >= 1
            && decimal.Truncate(n) == n
            && n * porEmbalagem >= necessario
            && (n == 1 || (n - 1) * porEmbalagem < necessario)
            && (n * porEmbalagem) + chega >= (2 * min) - tem
            && (n * porEmbalagem) + chega >= 5 * porDia;
    }

    [Theory]
    [InlineData(10, 4, 2)]
    [InlineData(3, 4, 0)]
    [InlineData(-3, 4, 0)]
    [InlineData(1_000_000, 1, 999)]
    [InlineData(10, 0, null)]
    [InlineData(0, 0, null)]
    public void How_long_it_lasts_is_in_whole_days_and_unknown_without_consumption(int disponivel, int porDia, int? esperado) =>
        Assert.Equal(esperado, RegrasDeReposicao.DuraDias(disponivel, porDia));

    [Property(MaxTest = 500)]
    public bool Any_stock_and_consumption_give_an_answer_in_range(decimal disponivel, decimal porDia)
    {
        var (tem, gasta) = (disponivel % 1_000_000_000_000m, Math.Abs(porDia % 1_000_000_000m));
        return RegrasDeReposicao.DuraDias(tem, gasta) is var dias && (gasta == 0 ? dias is null : dias is >= 0 and <= RegrasDeReposicao.MaximoDeDias);
    }

    [Fact]
    public void The_average_is_over_28_days_or_the_days_the_item_is_known_and_never_divides_by_zero()
    {
        Assert.Equal(10m, ConsumoMedio.PorDia(280, Agora.AddDays(-90), Agora));
        Assert.Equal(70m, ConsumoMedio.PorDia(280, Agora.AddDays(-4), Agora));
        Assert.Equal(280m, ConsumoMedio.PorDia(280, Agora.AddMinutes(-1), Agora));
        Assert.Equal(280m, ConsumoMedio.PorDia(280, Agora, Agora));
        Assert.Equal(0m, ConsumoMedio.PorDia(0, Agora.AddDays(-4), Agora));
        Assert.Equal(0m, ConsumoMedio.PorDia(0, null, Agora));
    }
}
