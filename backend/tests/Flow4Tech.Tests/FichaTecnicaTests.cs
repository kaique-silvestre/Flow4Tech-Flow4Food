using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0199: the pure rules of the recipe sheet.</summary>
public sealed class FichaTecnicaTests
{
    private static readonly Guid Tomate = Guid.NewGuid();
    private static readonly Guid Massa = Guid.NewGuid();
    private static readonly Guid Queijo = Guid.NewGuid();

    [Fact]
    public void Consumption_of_one_unit_goes_through_sub_recipes_yield_and_waste()
    {
        var molho = Nova(Guid.NewGuid(), 1000, Insumo(Tomate, 800, 25));
        var pizza = Nova(Guid.NewGuid(), 2, Receita(molho.Id, 300), Insumo(Massa, 500), Insumo(Tomate, 40));

        var consumos = RegrasDeFicha.Explodir(pizza, Mapa(molho, pizza));

        // 300 of sauce out of 1000, each 1000 taking 1000 of tomato; plus 40; all of it for 2 portions.
        Assert.Equal(2, consumos.Count);
        Assert.Equal(170m, consumos[Tomate]);
        Assert.Equal(250m, consumos[Massa]);
    }

    [Fact]
    public void A_sub_recipe_reached_twice_is_counted_both_times()
    {
        var baseDeTudo = Nova(Guid.NewGuid(), 1, Insumo(Tomate, 1));
        var meio = Nova(Guid.NewGuid(), 1, Receita(baseDeTudo.Id, 2));
        var prato = Nova(Guid.NewGuid(), 1, Receita(meio.Id, 3), Receita(baseDeTudo.Id, 5, 50));

        Assert.Equal(13.5m, RegrasDeFicha.Explodir(prato, Mapa(baseDeTudo, meio, prato))[Tomate]);
    }

    [Fact]
    public void A_cycle_is_found_directly_and_through_others()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var folha = Nova(c, 1, Insumo(Tomate, 1));

        Assert.True(RegrasDeFicha.TemCiclo(Mapa(Nova(a, 1, Receita(a, 1)))));
        Assert.True(RegrasDeFicha.TemCiclo(Mapa(Nova(a, 1, Receita(b, 1)), Nova(b, 1, Receita(c, 1)), Nova(c, 1, Receita(a, 1)))));
        // Using the same sub-recipe twice is not a cycle.
        Assert.False(RegrasDeFicha.TemCiclo(Mapa(Nova(a, 1, Receita(b, 1), Receita(c, 1)), Nova(b, 1, Receita(c, 1)), folha)));
    }

    [Theory]
    [InlineData(1, 1, 0, true)]
    [InlineData(0, 1, 0, false)]
    [InlineData(1, 0, 0, false)]
    [InlineData(1.0001, 1, 0, false)]
    [InlineData(1, 1.0001, 0, false)]
    [InlineData(1000000, 1000000, 90, true)]
    [InlineData(1000001, 1, 0, false)]
    [InlineData(1, 1000001, 0, false)]
    [InlineData(1, 1, -1, false)]
    [InlineData(1, 1, 90.01, false)]
    [InlineData(1, 1, 1.001, false)]
    public void Quantities_yield_and_waste_have_limits(double quantidade, double rendimento, double perda, bool valida) =>
        Assert.Equal(valida, RegrasDeFicha.Valida((decimal)rendimento, [Insumo(Tomate, (decimal)quantidade, (decimal)perda)]));

    [Fact]
    public void A_line_names_exactly_one_thing_once_and_there_are_at_most_fifty()
    {
        Assert.False(RegrasDeFicha.Valida(1, [new Componente(null, null, 1, 0)]));
        Assert.False(RegrasDeFicha.Valida(1, [new Componente(Tomate, Massa, 1, 0)]));
        Assert.False(RegrasDeFicha.Valida(1, [Insumo(Tomate, 1), Insumo(Tomate, 2)]));
        Assert.True(RegrasDeFicha.Valida(1, [.. Enumerable.Range(0, 50).Select(_ => Insumo(Guid.NewGuid(), 1))]));
        Assert.False(RegrasDeFicha.Valida(1, [.. Enumerable.Range(0, 51).Select(_ => Insumo(Guid.NewGuid(), 1))]));
    }

    [Fact]
    public void Possible_production_is_the_smallest_among_the_controlled_items()
    {
        var consumos = new Dictionary<Guid, decimal> { [Tomate] = 300, [Massa] = 250, [Queijo] = 1 };
        var estoque = new Dictionary<Guid, EstoqueDoInsumo> { [Tomate] = new(true, 1000, 0, 0), [Massa] = new(true, 600, 0, 0), [Queijo] = new(false, 0, 0, 0) };

        Assert.Equal(2, RegrasDeFicha.Producao(consumos, estoque));
        // Reserved is not available; a negative or missing balance makes nothing.
        estoque[Tomate] = new(true, 1000, 0, 800);
        Assert.Equal(0, RegrasDeFicha.Producao(consumos, estoque));
        estoque[Tomate] = new(true, -5, 0, 0);
        Assert.Equal(0, RegrasDeFicha.Producao(consumos, estoque));
        Assert.Equal(0, RegrasDeFicha.Producao(consumos, new Dictionary<Guid, EstoqueDoInsumo>()));
        // Nothing controlled limits nothing.
        Assert.Null(RegrasDeFicha.Producao(new Dictionary<Guid, decimal> { [Queijo] = 1 }, estoque));
    }

    [Fact]
    public void A_third_of_an_item_still_makes_three_and_the_number_is_capped()
    {
        var estoque = new Dictionary<Guid, EstoqueDoInsumo> { [Tomate] = new(true, 1, 0, 0) };

        Assert.Equal(3, RegrasDeFicha.Producao(new Dictionary<Guid, decimal> { [Tomate] = 1m / 3 }, estoque));
        estoque[Tomate] = new(true, 1_000_000_000, 0, 0);
        Assert.Equal(RegrasDeFicha.MaximoDeProducao, RegrasDeFicha.Producao(new Dictionary<Guid, decimal> { [Tomate] = 0.001m }, estoque));
    }

    [Fact]
    public void Cost_is_the_average_cost_of_what_is_consumed_rounded_once_and_says_when_something_is_missing()
    {
        var estoque = new Dictionary<Guid, EstoqueDoInsumo> { [Tomate] = new(true, 1000, 250, 0), [Massa] = new(true, 1000, 250, 0), [Queijo] = new(false, 0, 0, 0) };

        // 0.25 + 0.25 cents is half a cent: rounded once, away from zero. What is not controlled costs nothing.
        Assert.Equal(new CustoDaFicha(1, true), RegrasDeFicha.Custo(new Dictionary<Guid, decimal> { [Tomate] = 1, [Massa] = 1, [Queijo] = 5 }, estoque));
        estoque[Massa] = new(true, 0, 0, 0);
        Assert.Equal(new CustoDaFicha(100, false), RegrasDeFicha.Custo(new Dictionary<Guid, decimal> { [Tomate] = 400, [Massa] = 1 }, estoque));
        Assert.Equal(new CustoDaFicha(0, false), RegrasDeFicha.Custo(new Dictionary<Guid, decimal> { [Guid.NewGuid()] = 1 }, estoque));
    }

    [Theory]
    [InlineData(1000, 700, 30.0)]
    [InlineData(1000, 1200, -20.0)]
    [InlineData(300, 100, 66.7)]
    [InlineData(0, 100, null)]
    public void Margin_is_what_is_left_of_the_price(long preco, long custo, double? margem) =>
        Assert.Equal((decimal?)margem, RegrasDeFicha.Margem(preco, custo));

    private static Componente Insumo(Guid id, decimal quantidade, decimal perda = 0) => new(id, null, quantidade, perda);

    private static Componente Receita(Guid id, decimal quantidade, decimal perda = 0) => new(null, id, quantidade, perda);

    private static Ficha Nova(Guid id, decimal rendimento, params Componente[] itens) => new(id, TiposDeFicha.Receita, "R", "g", rendimento, 1, itens);

    private static Dictionary<Guid, Ficha> Mapa(params Ficha[] fichas) => fichas.ToDictionary(f => f.Id);
}
