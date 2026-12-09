using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0203: which limit applies to an item in a unit.</summary>
public sealed class AlertaRulesTests
{
    [Theory]
    [InlineData("fixo", 5, null, 20, 5)]
    [InlineData("fixo", 0, 100, 20, 0)]
    [InlineData("percentual", 30, 200, 20, 60)]
    [InlineData("geral", null, 200, 20, 40)]
    public void The_limit_comes_from_the_item_rule_or_else_from_the_general_percentage(string tipo, int? valor, int? ideal, int geral, int limite) =>
        Assert.Equal(limite, RegrasDeAlerta.Limite(new RegraDeAlerta(tipo, valor, ideal), geral));

    [Theory]
    [InlineData(null, 20)]
    [InlineData(200, 0)]
    public void The_general_rule_needs_an_ideal_stock_and_a_percentage(int? ideal, int geral) =>
        Assert.Null(RegrasDeAlerta.Limite(new RegraDeAlerta("geral", null, ideal), geral));
}
