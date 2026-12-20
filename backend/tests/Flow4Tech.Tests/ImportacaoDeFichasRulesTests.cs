using Flow4Tech.Estoque.Application;

namespace Flow4Tech.Tests;

/// <summary>F4-0253: the pure rules of the recipes sheet (a number as typed, the unit, the quantity in the base unit without rounding).</summary>
public sealed class ImportacaoDeFichasRulesTests
{
    [Theory]
    [InlineData("0,2", "0.2")]
    [InlineData("0.1250", "0.125")]
    [InlineData("1,500", "1.5")]
    [InlineData("12.5", "12.5")]
    [InlineData("150", "150")]
    [InlineData(" 1,5000 ", "1.5")]
    [InlineData("0,00125", "0.00125")]
    public void A_plain_number_is_read_with_its_decimals_untouched(string texto, string esperado) =>
        Assert.Equal((decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), MotivoDoNumero.Ok), ModeloDaImportacaoDeFichas.Numero(texto));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    [InlineData("1,")]
    [InlineData("-1")]
    [InlineData("1e3")]
    [InlineData("0,123456789")]
    public void Anything_else_is_not_a_number(string texto) => Assert.Equal((null, MotivoDoNumero.Invalido), ModeloDaImportacaoDeFichas.Numero(texto));

    [Theory]
    [InlineData("1.500")]
    [InlineData("0.125")]
    [InlineData("2.000")]
    public void A_dot_with_exactly_three_digits_is_ambiguous_as_in_the_stock_import(string texto) => Assert.Equal((null, MotivoDoNumero.Ambiguo), ModeloDaImportacaoDeFichas.Numero(texto));

    [Theory]
    [InlineData("KG", "kg")]
    [InlineData(" Un ", "un")]
    [InlineData("l", "L")]
    [InlineData("ML", "ml")]
    [InlineData("", "")]
    [InlineData("xicara", null)]
    public void The_unit_is_spelled_as_the_domain_spells_it(string texto, string? esperado) => Assert.Equal(esperado, ModeloDaImportacaoDeFichas.Unidades(texto));

    [Theory]
    [InlineData("g", "0.2", "kg", "200")]
    [InlineData("g", "0.0125", "kg", "12.5")]
    [InlineData("ml", "1.5", "L", "1500")]
    [InlineData("un", "0.5", "", "0.5")]
    [InlineData("g", "150", "", "150")]
    public void The_quantity_goes_to_the_base_unit(string baseDoInsumo, string quantidade, string unidade, string esperado)
    {
        var r = ModeloDaImportacaoDeFichas.ParaBase(baseDoInsumo, "Item", decimal.Parse(quantidade, System.Globalization.CultureInfo.InvariantCulture), unidade);
        Assert.Equal((MotivoDaQuantidade.Nenhum, null), (r.Motivo, r.Mensagem));
        Assert.Equal(decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), r.Base);
    }

    [Theory]
    [InlineData("g", "0.0005", "g", MotivoDaQuantidade.CasasDemais)]
    [InlineData("un", "0.0125", "un", MotivoDaQuantidade.CasasDemais)]
    [InlineData("g", "2000", "kg", MotivoDaQuantidade.AcimaDoLimite)]
    [InlineData("un", "1", "kg", MotivoDaQuantidade.UnidadeIncompativel)]
    [InlineData("g", "1", "L", MotivoDaQuantidade.UnidadeIncompativel)]
    [InlineData("g", "0", "g", MotivoDaQuantidade.NaoPositiva)]
    public void A_quantity_the_stock_cannot_keep_exactly_is_refused_with_a_typed_reason(string baseDoInsumo, string quantidade, string unidade, MotivoDaQuantidade esperado)
    {
        var r = ModeloDaImportacaoDeFichas.ParaBase(baseDoInsumo, "Item", decimal.Parse(quantidade, System.Globalization.CultureInfo.InvariantCulture), unidade);
        Assert.Null(r.Base);
        Assert.Equal(esperado, r.Motivo);
        Assert.False(string.IsNullOrWhiteSpace(r.Mensagem));
    }
}
