using Flow4Tech.Compras.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0365: the last purchase price against the average of the earlier ones, always in the base unit.</summary>
public sealed class PrecoDeCompraRulesTests
{
    private static readonly DateTimeOffset Hoje = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Fornecedor = Guid.Parse("0365f000-0000-7000-8000-000000000001");
    private static readonly Guid Insumo = Guid.Parse("0365f000-0000-7000-8000-000000000002");

    [Fact]
    public void The_first_purchase_has_a_price_and_nothing_to_compare_with()
    {
        var unica = RegrasDePreco.Comparar([Compra(1, 0, 10m, 500)])!;

        Assert.Equal((50m, null, null, 50m, 1), (unica.Ultima.PorBase, unica.Media, unica.Variacao, unica.Menor, unica.Compras));
        Assert.False(RegrasDePreco.Subiu(unica, 1));
        Assert.Null(RegrasDePreco.Comparar([]));
        Assert.False(RegrasDePreco.Subiu(null, 1));
    }

    [Fact]
    public void The_average_takes_each_earlier_purchase_once_whatever_its_size()
    {
        var c = RegrasDePreco.Comparar([Compra(3, 0, 1m, 180), Compra(1, 20, 1000m, 100_000), Compra(2, 10, 1m, 200)])!;

        Assert.Equal((150m, 20m, 100m, 3, 3L), (c.Media!.Value, c.Variacao!.Value, c.Menor, c.Compras, c.Ultima.Numero));
    }

    [Fact]
    public void Only_the_180_days_before_the_last_purchase_make_the_average()
    {
        Assert.Equal(100m, RegrasDePreco.Comparar([Compra(1, 180, 1m, 100), Compra(2, 0, 1m, 150)])!.Media);
        Assert.Null(RegrasDePreco.Comparar([Compra(1, 181, 1m, 100), Compra(2, 0, 1m, 150)])!.Media);
        Assert.Equal(200m, RegrasDePreco.Comparar([Compra(1, 200, 1m, 100), Compra(2, 100, 1m, 200), Compra(3, 0, 1m, 200)])!.Media);
    }

    [Theory]
    [InlineData(10, 11, 30, false)] // exactly 10%, with a price that is a repeating decimal
    [InlineData(1000, 1101, 30, true)]
    [InlineData(100, 90, 1, false)]
    public void Only_beyond_the_limit_is_a_rise(long antes, long depois, int quantidade, bool subiu) =>
        Assert.Equal(subiu, RegrasDePreco.Subiu(RegrasDePreco.Comparar([Compra(1, 5, quantidade, antes), Compra(2, 0, quantidade, depois)]), 10));

    [Fact]
    public void Goods_given_for_free_have_no_price()
    {
        var c = RegrasDePreco.Comparar([Compra(1, 9, 1m, 100), Compra(2, 5, 1m, 0), Compra(3, 1, 1m, 120), Compra(4, 0, 1m, 0)])!;

        Assert.Equal((3L, 100m, 100m, 2), (c.Ultima.Numero, c.Media!.Value, c.Menor, c.Compras));
        Assert.Null(RegrasDePreco.CompararNaCompra([Compra(1, 9, 1m, 100), Compra(2, 5, 1m, 0)], Id(2)));
    }

    [Fact]
    public void A_purchase_is_judged_by_what_came_before_it()
    {
        var compras = new[] { Compra(1, 9, 1m, 100), Compra(2, 5, 1m, 150), Compra(3, 0, 1m, 90) };

        Assert.Equal(50m, RegrasDePreco.CompararNaCompra(compras, Id(2))!.Variacao);
        Assert.Null(RegrasDePreco.CompararNaCompra(compras, Id(1))!.Variacao);
        Assert.Null(RegrasDePreco.CompararNaCompra(compras, Id(9)));
        // Same instant: the number decides.
        Assert.Equal(100m, RegrasDePreco.CompararNaCompra([Compra(8, 0, 1m, 200), Compra(7, 0, 1m, 100)], Id(8))!.Variacao);
    }

    [Property(Arbitrary = [typeof(Precos)], MaxTest = 500)]
    public bool The_packaging_never_changes_the_comparison((long Antes, long Depois, int Embalagem) c)
    {
        // The same goods bought loose or by the package: the quantity in the base unit and the money grow together.
        var solto = RegrasDePreco.Comparar([Compra(1, 5, 1m, c.Antes), Compra(2, 0, 1m, c.Depois)])!;
        var fechado = RegrasDePreco.Comparar([Compra(1, 5, c.Embalagem, c.Antes * c.Embalagem), Compra(2, 0, 1m, c.Depois)])!;
        return solto.Variacao == fechado.Variacao && solto.Media == fechado.Media;
    }

    [Property(Arbitrary = [typeof(Precos)], MaxTest = 500)]
    public bool A_price_that_did_not_go_up_never_warns((long Antes, long Depois, int Embalagem) c)
    {
        var (menor, maior) = (Math.Min(c.Antes, c.Depois), Math.Max(c.Antes, c.Depois));
        return !RegrasDePreco.Subiu(RegrasDePreco.Comparar([Compra(1, 5, c.Embalagem, maior), Compra(2, 0, c.Embalagem, menor)]), 1);
    }

    private static Guid Id(int numero) => new(numero, 0, 0, new byte[8]);

    private static PrecoDaCompra Compra(int numero, int diasAtras, decimal quantidade, long valor) => new(Id(numero), numero, Fornecedor, Insumo, Hoje.AddDays(-diasAtras), quantidade, valor);

    private static class Precos
    {
        public static Arbitrary<(long Antes, long Depois, int Embalagem)> Casos() =>
            (from antes in Gen.Choose(1, 1_000_000)
             from depois in Gen.Choose(1, 1_000_000)
             from embalagem in Gen.Choose(1, 50_000)
             select ((long)antes, (long)depois, embalagem)).ToArbitrary();
    }
}
