using Flow4Tech.Relatorios.Domain;
using FsCheck;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0308: the pure classification of the menu engineering matrix (no I/O).</summary>
public sealed class EngenhariaDeCardapioRulesTests
{
    private static EntradaDeCardapio P(string nome, long qtd, long receita, long custo, bool completo = true) =>
        new(Guid.CreateVersion7(), nome, qtd, receita, custo, completo);

    [Fact]
    public void The_four_quadrants_come_from_popularity_and_unit_margin()
    {
        // N=4, total 100 units; popular means >= 17.5 units. Weighted average margin = 9600/100 = 96 per unit.
        var matriz = EngenhariaDeCardapio.Classificar([
            P("Popular", 40, 6000, 4000),   // margin 2000 -> 50 per unit
            P("Vaca", 40, 5000, 4000),      // margin 1000 -> 25 per unit
            P("Abacaxi", 10, 9000, 3000),   // margin 6000 -> 600 per unit
            P("Cao", 10, 1000, 400),        // margin 600 -> 60 per unit
        ]);

        var por = matriz.Produtos.ToDictionary(p => p.ProdutoNome, p => p.Quadrante);
        Assert.Equal(Quadrante.VacaLeiteira, por["Popular"]);
        Assert.Equal(Quadrante.VacaLeiteira, por["Vaca"]);
        Assert.Equal(Quadrante.Abacaxi, por["Abacaxi"]);
        Assert.Equal(Quadrante.Cao, por["Cao"]);
        Assert.Equal(96L, matriz.MargemMediaUnitariaCentavos);
    }

    [Fact]
    public void A_popular_product_above_the_average_margin_is_a_star()
    {
        var matriz = EngenhariaDeCardapio.Classificar([P("A", 50, 10_000, 2000), P("B", 50, 5000, 4000)]);

        Assert.Equal(Quadrante.Estrela, matriz.Produtos.Single(p => p.ProdutoNome == "A").Quadrante);
        Assert.Equal(Quadrante.VacaLeiteira, matriz.Produtos.Single(p => p.ProdutoNome == "B").Quadrante);
    }

    [Fact]
    public void A_single_product_is_popular_and_sits_on_the_average_so_it_is_a_star()
    {
        var unico = Assert.Single(EngenhariaDeCardapio.Classificar([P("Só", 3, 3000, 900)]).Produtos);

        Assert.Equal((Quadrante.Estrela, 10_000L, 700L), (unico.Quadrante, unico.ParticipacaoPontosBase, unico.MargemUnitariaCentavos));
    }

    [Fact]
    public void A_share_exactly_at_seventy_percent_of_the_even_share_is_popular_and_one_unit_less_is_not()
    {
        // N=2, even share 50%, threshold 35% of the units. 7 of 20 = 35% -> popular; 6 of 19 (31.6%) is not.
        var noLimiar = EngenhariaDeCardapio.Classificar([P("A", 7, 700, 0), P("B", 13, 1300, 0)]);
        Assert.NotEqual(Quadrante.Cao, noLimiar.Produtos.Single(p => p.ProdutoNome == "A").Quadrante);
        Assert.NotEqual(Quadrante.Abacaxi, noLimiar.Produtos.Single(p => p.ProdutoNome == "A").Quadrante);

        var abaixo = EngenhariaDeCardapio.Classificar([P("A", 6, 600, 0), P("B", 13, 1300, 0)]);
        Assert.Contains(abaixo.Produtos.Single(p => p.ProdutoNome == "A").Quadrante, new[] { Quadrante.Cao, Quadrante.Abacaxi });
    }

    [Fact]
    public void A_margin_exactly_on_the_average_counts_as_high()
    {
        var matriz = EngenhariaDeCardapio.Classificar([P("A", 5, 1000, 500), P("B", 5, 1000, 500)]);

        Assert.All(matriz.Produtos, p => Assert.Equal(Quadrante.Estrela, p.Quadrante));
    }

    [Fact]
    public void A_product_without_a_complete_cost_never_gets_a_margin_and_does_not_move_the_matrix()
    {
        var sem = P("Água", 99, 5000, 0, completo: false);
        var com = P("Pizza", 2, 6000, 1000);

        var matriz = EngenhariaDeCardapio.Classificar([sem, com]);

        Assert.Equal(["Pizza"], matriz.Produtos.Select(p => p.ProdutoNome));
        Assert.Equal(10_000L, matriz.Produtos[0].ParticipacaoPontosBase);
        var fora = Assert.Single(matriz.SemFicha);
        Assert.Equal(("Água", 99L, 5000L), (fora.ProdutoNome, fora.Quantidade, fora.ReceitaCentavos));
    }

    [Fact]
    public void Without_any_complete_cost_the_matrix_is_empty_and_has_no_average()
    {
        var matriz = EngenhariaDeCardapio.Classificar([P("A", 1, 100, 0, completo: false)]);

        Assert.Empty(matriz.Produtos);
        Assert.Null(matriz.MargemMediaUnitariaCentavos);
        Assert.Single(matriz.SemFicha);
        Assert.Null(EngenhariaDeCardapio.Classificar([]).MargemMediaUnitariaCentavos);
    }

    [Property]
    public bool Every_product_lands_in_exactly_one_place_and_the_shares_cover_the_whole(NonEmptyArray<(PositiveInt Qtd, PositiveInt Receita, NonNegativeInt Custo, bool Completo)> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var entradas = linhas.Get.Select((l, i) => P($"P{i}", l.Qtd.Get, l.Receita.Get, l.Custo.Get, l.Completo)).ToList();

        var matriz = EngenhariaDeCardapio.Classificar(entradas);

        var particao = matriz.Produtos.Count + matriz.SemFicha.Count == entradas.Count
            && matriz.SemFicha.Count == entradas.Count(e => !e.CustoCompleto)
            && matriz.Produtos.All(p => entradas.Single(e => e.ProdutoId == p.ProdutoId).CustoCompleto);
        var soma = matriz.Produtos.Sum(p => p.ParticipacaoPontosBase);
        var participacao = matriz.Produtos.Count == 0 || Math.Abs(soma - 10_000) <= matriz.Produtos.Count;
        var estrelaTemMargemAlta = matriz.Produtos.Where(p => p.Quadrante is Quadrante.Estrela or Quadrante.Abacaxi)
            .All(p => matriz.MargemMediaUnitariaCentavos is { } media && p.MargemUnitariaCentavos >= media - 1);
        return particao && participacao && estrelaTemMargemAlta;
    }
}
