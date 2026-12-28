using System.Net;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0356: target margin and what each product leaves, through the real routes (same fixture as the items and the recipes).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Margem = "/cardapio/margem";

    private sealed record AlvoLido(int Percentual, string Origem, Guid? CategoriaId);

    private sealed record PesaMais(Guid InsumoId, string Nome, long CustoCentavos);

    private sealed record MargemLida(Guid ProdutoId, string Nome, string Situacao, long PrecoCentavos, long? CustoCentavos, long? LucroCentavos, decimal? MargemPercentual, AlvoLido Alvo, AlvoLido Herdado, PesaMais? MaisPesa);

    private sealed record CategoriaLida(Guid Id, string Nome, AlvoLido Alvo, AlvoLido Herdado);

    private sealed record MargensLidas(int AlvoDaCasa, List<MargemLida> Produtos, List<CategoriaLida> Categorias);

    private static Task<MargensLidas> MargensAsync(HttpClient client, string token) => LerAsync<MargensLidas>(client, Margem, token);

    private static async Task DefinirAlvoAsync(HttpClient client, string token, string alvo, int? percentual)
    {
        using var r = await SendAsync(client, HttpMethod.Put, $"{Margem}/alvos/{alvo}", token, new { percentual });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    /// <summary>The pizza of the menu (30,00) in a subcategory, made of dough (cost 5,00) and cheese (cost 10,00): it leaves 50%.</summary>
    private static async Task<(Guid Pizza, Guid Agua, Guid Pratos, Guid Pizzas, Guid Queijo)> PizzaAsync(HttpClient client, string token)
    {
        var (pizza, agua, _) = await CardapioAsync(client, token);
        var pratos = (await MargensAsync(client, token)).Categorias.Single().Id;
        var pizzas = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/categorias", token, new { nome = "Pizzas", categoriaPaiId = pratos });
        using var mover = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}", token, new { codigo = "10", nome = "Pizza", precoCentavos = 3000, categoriaId = pizzas, ativo = true, indisponivel = false, versao = 1 });
        Assert.True(mover.IsSuccessStatusCode, await mover.Content.ReadAsStringAsync());
        var massa = await CreateAsync(client, token, new { nome = "Massa", categoria = "X", unidadeBase = "g" });
        var queijo = await CreateAsync(client, token, new { nome = "Queijo", categoria = "X", unidadeBase = "g" });
        await EntrarAsync(client, token, massa.Id, new { quantidade = 1000m, valorTotalCentavos = 1000, motivo = "Doação", chave = Guid.NewGuid() });
        await EntrarAsync(client, token, queijo.Id, new { quantidade = 1000m, valorTotalCentavos = 5000, motivo = "Doação", chave = Guid.NewGuid() });
        var base1 = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", token, new { nome = "Massa pronta", medida = "g", rendimento = 500m, itens = new[] { new { insumoId = massa.Id, quantidade = 500m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", token, new { rendimento = 1m, versao = 0, itens = new object[] { new { receitaId = base1, quantidade = 500m }, new { insumoId = queijo.Id, quantidade = 200m } } });
        return (pizza, agua, pratos, pizzas, queijo.Id);
    }

    [Fact]
    public async Task Without_any_setup_each_product_is_measured_against_the_house_and_who_lacks_a_recipe_is_set_apart()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _, pizzas, queijo) = await PizzaAsync(client, t.Dono);

        var lido = await MargensAsync(client, t.Dono);

        Assert.Equal(30, lido.AlvoDaCasa);
        var casa = new AlvoLido(30, "casa", null);
        Assert.Equal(new MargemLida(pizza, "Pizza", "no-alvo", 3000, 1500, 1500, 50.0m, casa, casa, new PesaMais(queijo, "Queijo", 1000)), lido.Produtos.Single(p => p.ProdutoId == pizza));
        Assert.Equal(new MargemLida(agua, "Água", "sem-ficha", 500, null, null, null, casa, casa, null), lido.Produtos.Single(p => p.ProdutoId == agua));
        Assert.Equal(casa, lido.Categorias.Single(c => c.Id == pizzas).Alvo);
    }

    [Fact]
    public async Task The_closest_target_wins_inheriting_again_is_possible_and_the_recipe_screen_agrees()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, pratos, pizzas, _) = await PizzaAsync(client, t.Dono);
        async Task<(string, AlvoLido, AlvoLido, bool?)> PizzaAgora()
        {
            var p = (await MargensAsync(client, t.Dono)).Produtos.Single(x => x.ProdutoId == pizza);
            return (p.Situacao, p.Alvo, p.Herdado, (await PainelAsync(client, t.Dono)).Fichas.Single(f => f.Id == pizza).MargemBaixa);
        }

        await DefinirAlvoAsync(client, t.Dono, $"categorias/{pratos}", 60);
        var doPai = new AlvoLido(60, "categoria", pratos);
        Assert.Equal(("abaixo", doPai, doPai, true), await PizzaAgora());
        await DefinirAlvoAsync(client, t.Dono, $"categorias/{pizzas}", 51);
        var daSub = new AlvoLido(51, "categoria", pizzas);
        Assert.Equal(("abaixo", daSub, daSub, true), await PizzaAgora());
        Assert.Equal(doPai, (await MargensAsync(client, t.Dono)).Categorias.Single(c => c.Id == pizzas).Herdado);
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 50);
        Assert.Equal(("no-alvo", new AlvoLido(50, "produto", null), daSub, false), await PizzaAgora());
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", null);
        Assert.Equal(("abaixo", daSub, daSub, true), await PizzaAgora());
        // The same answer again changes nothing and is not audited twice.
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", null);

        foreach (var percentual in new[] { -1, 100 })
        {
            await AssertErrorAsync(client, HttpMethod.Put, $"{Margem}/alvos/produtos/{pizza}", t.Dono, new { percentual }, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Equal(
            [("categoria", "Pratos", null, "60"), ("categoria", "Pizzas", null, "51"), ("produto", "Pizza", null, "50"), ("produto", "Pizza", "50", null)],
            await QueryAsync(
                "SELECT objeto_tipo, depois->>'nome', antes->>'percentual', depois->>'percentual' FROM auditoria_registros WHERE acao = 'margem:definir-alvo' ORDER BY sequencia",
                r => (r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3))));
    }

    [Fact]
    public async Task An_item_never_bought_leaves_the_cost_incomplete_and_no_number_is_shown()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (_, agua, _, _, _) = await PizzaAsync(client, t.Dono);
        var garrafa = await CreateAsync(client, t.Dono, Novo("Garrafa"));
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = garrafa.Id, quantidade = 1m } } });

        var lida = (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == agua);

        Assert.Equal(("custo-incompleto", (long?)null, (long?)null, (decimal?)null, (PesaMais?)null), (lida.Situacao, lida.CustoCentavos, lida.LucroCentavos, lida.MargemPercentual, lida.MaisPesa));
    }

    [Fact]
    public async Task Each_unit_has_its_own_cost_and_price()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _, _, _) = await PizzaAsync(client, t.Dono);
        using var preco = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}/preco-unidade", t.Dono, new { precoCentavos = 2000 });
        Assert.True(preco.IsSuccessStatusCode);
        var outra = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Praia')", ("u", outra), ("o", OrgA)));

        var aqui = (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == pizza);
        var la = await api.Services.GetRequiredService<GestaoDeMargem>().PainelAsync(new FakeRequest(DonoA, new OrganizationContext(OrgA, outra)));

        Assert.Equal(("abaixo", 2000L, (decimal?)25.0m), (aqui.Situacao, aqui.PrecoCentavos, aqui.MargemPercentual));
        var daPizza = la.Produtos.Single(p => p.ProdutoId == pizza);
        // The other unit never bought anything and keeps the price of the menu.
        Assert.Equal((3000L, false, (decimal?)null), (daPizza.PrecoCentavos, daPizza.Avaliacao.Custo!.Completo, daPizza.Avaliacao.Margem));
    }

    [Fact]
    public async Task Margins_need_their_permission_and_another_organization_neither_sees_nor_sets_them()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _, pizzas, _) = await PizzaAsync(client, t.Dono);
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 70);

        foreach (var (metodo, rota, corpo) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, Margem, null),
            (HttpMethod.Put, $"{Margem}/alvos/produtos/{pizza}", new { percentual = 10 }),
            (HttpMethod.Put, $"{Margem}/alvos/categorias/{pizzas}", new { percentual = 10 }),
        })
        {
            using var anonimo = await SendAsync(client, metodo, rota, null, corpo);
            using var garcom = await SendAsync(client, metodo, rota, t.Garcom, corpo);
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (anonimo.StatusCode, garcom.StatusCode));
        }

        var deFora = await MargensAsync(client, t.DonoB);
        Assert.Equal((0, 0), (deFora.Produtos.Count, deFora.Categorias.Count));
        await AssertErrorAsync(client, HttpMethod.Put, $"{Margem}/alvos/produtos/{pizza}", t.DonoB, new { percentual = 10 }, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Margem}/alvos/categorias/{pizzas}", t.DonoB, new { percentual = 10 }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(new AlvoLido(70, "produto", null), (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == pizza).Alvo);
    }
}
