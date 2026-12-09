using Flow4Tech.Compras.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0201: the pure rules of a supplier.</summary>
public sealed class FornecedorRulesTests
{
    [Theory]
    [InlineData("11.222.333/0001-81", "11222333000181")]
    [InlineData("11222333000181", "11222333000181")]
    [InlineData("12.abc.345/01de-35", "12ABC34501DE35")]
    public void A_valid_cnpj_numeric_or_alphanumeric_is_kept_without_punctuation(string typed, string stored)
    {
        Assert.True(RegrasDeFornecedor.Cnpj(typed, out var cnpj));
        Assert.Equal(stored, cnpj);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void The_cnpj_is_optional(string? typed)
    {
        Assert.True(RegrasDeFornecedor.Cnpj(typed, out var cnpj));
        Assert.Null(cnpj);
    }

    [Theory]
    [InlineData("11222333000182")]
    [InlineData("11222333000191")]
    [InlineData("00000000000000")]
    [InlineData("1122233300018")]
    [InlineData("11222333#000181")]
    [InlineData("12ABC34501DE3A")]
    public void A_wrong_cnpj_is_refused(string typed) => Assert.False(RegrasDeFornecedor.Cnpj(typed, out _));

    [Fact]
    public void Name_and_optional_texts_are_trimmed_and_bounded()
    {
        Assert.Equal("Ambev", RegrasDeFornecedor.Nome("  Ambev "));
        Assert.Null(RegrasDeFornecedor.Nome("A"));
        Assert.Null(RegrasDeFornecedor.Nome(new string('a', 81)));
        Assert.True(RegrasDeFornecedor.Opcional(" ", 80, out var vazio));
        Assert.Null(vazio);
        Assert.True(RegrasDeFornecedor.Opcional(" Ana ", 3, out var nome));
        Assert.Equal("Ana", nome);
        Assert.False(RegrasDeFornecedor.Opcional("Anas", 3, out _));
    }
}
