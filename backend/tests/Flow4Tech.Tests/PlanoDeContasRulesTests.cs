using Flow4Tech.Financeiro.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0297: the pure rules of the chart of accounts and of the split of a bill among units.</summary>
public sealed class PlanoDeContasRulesTests
{
    [Fact]
    public void The_default_plan_has_unique_names_and_every_category_sits_in_a_group_of_its_type()
    {
        Assert.Equal(PlanoDeContas.Padrao.Count, PlanoDeContas.Padrao.Select(p => p.Nome).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(PlanoDeContas.Padrao, p => Assert.True(PlanoDeContas.GrupoValido(p.Tipo, p.Grupo), p.Nome));
        Assert.All(PlanoDeContas.Padrao, p => Assert.NotNull(RegrasDeContaAPagar.NomeDeCategoria(p.Nome)));
        Assert.Contains(PlanoDeContas.Padrao, p => p.Tipo == PlanoDeContas.Receita);
        Assert.Contains(PlanoDeContas.Padrao, p => p is { Tipo: PlanoDeContas.Despesa, Nome: "Pessoal" });
    }

    [Theory]
    [InlineData("despesa", "cmv", true)]
    [InlineData("despesa", "receitas", false)]
    [InlineData("receita", "receitas", true)]
    [InlineData("receita", "cmv", false)]
    [InlineData("outro", "outras", false)]
    [InlineData(null, "outras", false)]
    [InlineData("despesa", null, false)]
    public void A_group_belongs_to_one_type_only(string? tipo, string? grupo, bool esperado) =>
        Assert.Equal(esperado, PlanoDeContas.GrupoValido(tipo, grupo));

    [Fact]
    public void The_remainder_of_a_split_goes_to_the_first_shares_one_cent_at_a_time()
    {
        Assert.Equal([3_334L, 3_333L, 3_333L], RateioDeConta.Ratear(10_000, [3_334, 3_333, 3_333]));
        Assert.Equal([6_001L, 4_000L], RateioDeConta.Ratear(10_001, [6_000, 4_000]));
        Assert.Equal([1L, 1L, 0L], RateioDeConta.Ratear(2, [3_334, 3_333, 3_333]));
        Assert.Equal([0L], RateioDeConta.Ratear(0, [10_000]));
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 9_999 })]
    [InlineData(new[] { 5_000, 5_001 })]
    [InlineData(new[] { 10_001 })]
    [InlineData(new[] { 0, 10_000 })]
    [InlineData(new[] { -1, 10_001 })]
    public void Percentages_that_do_not_add_up_to_exactly_100_are_refused(int[] percentuais)
    {
        Assert.False(RateioDeConta.Valido(percentuais));
        Assert.Null(RateioDeConta.Ratear(1_000, percentuais));
    }

    [Fact]
    public void A_negative_amount_or_more_than_twenty_units_is_refused()
    {
        Assert.Null(RateioDeConta.Ratear(-1, [10_000]));
        Assert.False(RateioDeConta.Valido([.. Enumerable.Repeat(1, 21).Concat([10_000 - 21])]));
    }
}

public static class RateiosGeradores
{
    /// <summary>An amount and 1..20 valid shares that add up to exactly 10000.</summary>
    public static Arbitrary<(long Valor, int[] Percentuais)> Rateios() =>
        (from n in Gen.Choose(1, RateioDeConta.MaximoDeUnidades)
         from valor in Gen.Choose(0, 2_000_000_000)
         from cortes in Gen.ArrayOf(Gen.Choose(1, RateioDeConta.Total - 1), n - 1)
         let pontos = cortes.Distinct().Order().ToArray()
         let partes = pontos.Zip(pontos.Skip(1).Append(RateioDeConta.Total), (a, b) => b - a).Prepend(pontos.Length == 0 ? RateioDeConta.Total : pontos[0]).ToArray()
         select ((long)valor, partes)).ToArbitrary();
}

public sealed class RateioDeContaPropertyTests
{
    [Property(Arbitrary = [typeof(RateiosGeradores)], MaxTest = 1000)]
    public bool The_split_always_adds_up_to_the_exact_amount_and_the_remainder_is_at_most_one_cent_per_share((long Valor, int[] Percentuais) r)
    {
        if (!RateioDeConta.Valido(r.Percentuais))
        {
            return true;
        }

        var partes = RateioDeConta.Ratear(r.Valor, r.Percentuais)!;
        var piso = r.Percentuais.Select(p => r.Valor * p / RateioDeConta.Total).ToArray();
        return partes.Count == r.Percentuais.Length && partes.Sum() == r.Valor && partes.Zip(piso, (p, f) => p - f).All(d => d is 0 or 1);
    }
}
