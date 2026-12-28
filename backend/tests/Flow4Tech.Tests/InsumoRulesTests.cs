using System.Globalization;
using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Tests;

public sealed class InsumoRulesTests
{
    [Theory]
    [InlineData("  Chope  ", "Chope")]
    [InlineData("Gi", "Gi")]
    [InlineData("G", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Name_is_trimmed_and_has_two_characters_at_least(string? input, string? expected) => Assert.Equal(expected, RegrasDeInsumo.Nome(input));

    [Fact]
    public void Name_category_and_packaging_name_have_a_ceiling()
    {
        Assert.NotNull(RegrasDeInsumo.Nome(new string('a', 80)));
        Assert.Null(RegrasDeInsumo.Nome(new string('a', 81)));
        Assert.NotNull(RegrasDeInsumo.Categoria(new string('a', 60)));
        Assert.Null(RegrasDeInsumo.Categoria(new string('a', 61)));
        Assert.Equal("A", RegrasDeInsumo.Categoria(" A "));
        Assert.Null(RegrasDeInsumo.Categoria(" "));
        Assert.Null(RegrasDeInsumo.Categoria(null));
        Assert.NotNull(RegrasDeInsumo.Embalagens("un", [new(new string('a', 40), 2m)]));
        Assert.Null(RegrasDeInsumo.Embalagens("un", [new(new string('a', 41), 2m)]));
    }

    [Theory]
    [InlineData("un", true)]
    [InlineData("g", true)]
    [InlineData("ml", true)]
    [InlineData("kg", false)]
    [InlineData(null, false)]
    public void Base_unit_is_unit_gram_or_millilitre(string? unit, bool valid) => Assert.Equal(valid, RegrasDeInsumo.UnidadeValida(unit));

    [Theory]
    [InlineData(null, true, null)]
    [InlineData("  ", true, null)]
    [InlineData(" 78912345 ", true, "78912345")]
    [InlineData("78912345678901", true, "78912345678901")]
    [InlineData("7891234", false, null)]
    [InlineData("789123456789012", false, null)]
    [InlineData("78912345a", false, null)]
    public void Barcode_is_optional_and_holds_8_to_14_digits(string? input, bool valid, string? expected)
    {
        Assert.Equal(valid, RegrasDeInsumo.CodigoDeBarras(input, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData("g", "kg", 1000)]
    [InlineData("ml", "L", 1000)]
    [InlineData("g", "g", 1)]
    [InlineData("un", null, 1)]
    [InlineData("un", "  ", 1)]
    public void A_unit_of_the_same_kind_converts_to_the_base(string baseUnit, string? unit, int factor) => Assert.Equal(factor, Conversoes.Fator(baseUnit, unit));

    [Theory]
    [InlineData("g", "L")]
    [InlineData("ml", "kg")]
    [InlineData("un", "kg")]
    public void A_unit_of_another_kind_does_not_convert(string baseUnit, string unit) => Assert.Null(Conversoes.Fator(baseUnit, unit));

    [Theory]
    [InlineData("3", 2, null, "2625")]
    [InlineData("0", 1, null, "187.5")]
    [InlineData("1", 4, null, "1500")]
    [InlineData("3", null, "750", "3000")]
    [InlineData("0", null, "0.001", "0.001")]
    [InlineData("1000000", 4, null, "750000750")]
    public void Closed_bottles_and_the_open_one_add_up(string closed, int? quarters, string? ml, string expected) =>
        Assert.Equal(Dec(expected), ContagemDeGarrafas.Total("ml", 750m, Dec(closed), new GarrafaAberta(quarters, ml is null ? null : Dec(ml))));

    [Theory]
    [InlineData("ml", "3", 0, null)]
    [InlineData("ml", "3", 5, null)]
    [InlineData("ml", "3", null, null)]
    [InlineData("ml", "3", 2, "100")]
    [InlineData("ml", "3", null, "0")]
    [InlineData("ml", "3", null, "750.001")]
    [InlineData("ml", "3", null, "1.0001")]
    [InlineData("ml", "2.5", 2, null)]
    [InlineData("ml", "-1", 2, null)]
    [InlineData("ml", "1000001", 2, null)]
    [InlineData("g", "3", 2, null)]
    [InlineData("un", "3", 2, null)]
    public void An_open_bottle_out_of_the_rules_is_no_count(string unit, string closed, int? quarters, string? ml) =>
        Assert.Null(ContagemDeGarrafas.Total(unit, 750m, Dec(closed), new GarrafaAberta(quarters, ml is null ? null : Dec(ml))));

    private static decimal Dec(string valor) => decimal.Parse(valor, CultureInfo.InvariantCulture);

    [Fact]
    public void Packaging_quantities_are_stored_in_the_base_unit()
    {
        var packs = RegrasDeInsumo.Embalagens("g", [new(" Saco ", 5m, "kg"), new("Pacote", 500m)]);

        Assert.Equal([new Embalagem("Saco", 5000m), new Embalagem("Pacote", 500m)], packs!);
        Assert.Empty(RegrasDeInsumo.Embalagens("g", null)!);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.0001")]
    [InlineData("1000000.001")]
    public void A_packaging_quantity_must_be_positive_bounded_and_have_three_decimals_at_most(string quantity) =>
        Assert.Null(RegrasDeInsumo.Embalagens("un", [new("Caixa", decimal.Parse(quantity, CultureInfo.InvariantCulture))]));

    [Fact]
    public void Packaging_limits_are_inclusive()
    {
        Assert.NotNull(RegrasDeInsumo.Embalagens("un", [new("Caixa", 1_000_000m)]));
        Assert.NotNull(RegrasDeInsumo.Embalagens("un", [new("Caixa", 0.001m)]));
        Assert.NotNull(RegrasDeInsumo.Embalagens("un", [.. Enumerable.Range(1, 10).Select(i => new NovaEmbalagem($"P{i}", 2m))]));
        Assert.Null(RegrasDeInsumo.Embalagens("un", [.. Enumerable.Range(1, 11).Select(i => new NovaEmbalagem($"P{i}", 2m))]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("kg")]
    [InlineData("ML")]
    [InlineData("un")]
    public void A_packaging_needs_a_name_that_is_not_a_unit(string name) => Assert.Null(RegrasDeInsumo.Embalagens("un", [new(name, 2m)]));

    [Fact]
    public void Packaging_names_do_not_repeat_and_the_unit_must_fit()
    {
        Assert.Null(RegrasDeInsumo.Embalagens("un", [new("Caixa", 12m), new("caixa", 6m)]));
        Assert.Null(RegrasDeInsumo.Embalagens("un", [new("Caixa", 12m, "kg")]));
        Assert.Null(RegrasDeInsumo.Embalagens("un", [null!]));
    }

    [Theory]
    [InlineData("1000", 2500, "g", 2500L)]
    [InlineData("3", 1000, "un", 333L)]
    [InlineData("2", 5, "un", 3L)]
    [InlineData("0", 100, "un", null)]
    [InlineData("-1", 100, "un", null)]
    [InlineData("10", -1, "un", null)]
    [InlineData("10", 0, "un", 0L)]
    public void Average_cost_is_the_ratio_rounded_once_per_unit_kilo_or_litre(string quantity, int value, string unit, long? expected) =>
        Assert.Equal(expected, CustoMedio.Centavos(decimal.Parse(quantity, CultureInfo.InvariantCulture), value, unit));

    [Theory]
    [InlineData("un", "un")]
    [InlineData("g", "kg")]
    [InlineData("ml", "L")]
    public void Average_cost_names_its_unit(string baseUnit, string per) => Assert.Equal(per, CustoMedio.Por(baseUnit));
}
