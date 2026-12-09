using Flow4Tech.Equipe.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0225: the pure rules of a collaborator and of the commission percentage.</summary>
public sealed class ColaboradorRulesTests
{
    [Theory]
    [InlineData("  Maria Souza ", "Maria Souza")]
    [InlineData("Jo", "Jo")]
    public void A_name_is_trimmed_and_kept(string typed, string expected) => Assert.Equal(expected, RegrasDeColaborador.Nome(typed));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("A")]
    public void A_missing_or_too_short_name_is_refused(string? typed) => Assert.Null(RegrasDeColaborador.Nome(typed));

    [Fact]
    public void A_name_over_eighty_characters_is_refused() => Assert.Null(RegrasDeColaborador.Nome(new string('a', 81)));

    [Theory]
    [InlineData("Garcom", "garcom")]
    [InlineData(" COZINHA ", "cozinha")]
    public void A_role_is_matched_ignoring_case(string typed, string expected) => Assert.Equal(expected, RegrasDeColaborador.Funcao(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("chefe")]
    public void An_unknown_role_is_refused(string? typed) => Assert.Null(RegrasDeColaborador.Funcao(typed));

    [Theory]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(12.5, true)]
    [InlineData(100, true)]
    [InlineData(100.01, false)]
    [InlineData(-0.01, false)]
    [InlineData(12.345, false)]
    public void A_percentage_is_zero_to_one_hundred_with_two_decimals(double typed, bool valid) => Assert.Equal(valid, RegrasDeComissao.PercentualValido((decimal)typed));

    [Fact]
    public void The_waiter_exception_wins_over_the_rule_even_when_it_is_zero()
    {
        Assert.Equal(0m, RegrasDeComissao.Aplicavel(0m, 10m));
        Assert.Equal(7.5m, RegrasDeComissao.Aplicavel(7.5m, 10m));
        Assert.Equal(10m, RegrasDeComissao.Aplicavel(null, 10m));
    }
}
