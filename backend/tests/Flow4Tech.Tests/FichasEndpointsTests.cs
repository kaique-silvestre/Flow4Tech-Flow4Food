using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0199: recipe sheets of products, options and sub-recipes through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Fichas = "/estoque/fichas";

    [Fact]
    public async Task The_screen_learns_the_recipe_permissions_of_the_owner()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var response = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", tokens.Dono);

        var corpo = (await response.Content.ReadFromJsonAsync<Permitidas>())!;
        Assert.Equal(["cardapio:custo-ver", "cardapio:ficha-editar", "cardapio:ficha-ver"], corpo.Permissoes.Where(p => p is "cardapio:custo-ver" or "cardapio:ficha-editar" or "cardapio:ficha-ver"));
    }

    [Fact]
    public async Task A_recipe_with_a_sub_recipe_shows_cost_margin_and_how_many_can_be_made()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, borda) = await CardapioAsync(client, tokens.Dono);
        var tomate = await CreateAsync(client, tokens.Dono, new { nome = "Tomate", categoria = "X", unidadeBase = "g" });
        var queijo = await CreateAsync(client, tokens.Dono, new { nome = "Queijo", categoria = "X", unidadeBase = "g" });
        await EntrarAsync(client, tokens.Dono, tomate.Id, new { quantidade = 1000m, valorTotalCentavos = 1000, motivo = "Doação", chave = Guid.NewGuid() });
        await EntrarAsync(client, tokens.Dono, queijo.Id, new { quantidade = 500m, valorTotalCentavos = 2500, motivo = "Doação", chave = Guid.NewGuid() });

        var molho = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, new { nome = "Molho", medida = "ml", rendimento = 1000m, itens = new[] { new { insumoId = tomate.Id, quantidade = 800m, perdaPercentual = 25m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new object[] { new { receitaId = molho, quantidade = 200m }, new { insumoId = queijo.Id, quantidade = 200m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/opcoes/{borda}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo.Id, quantidade = 100m } } });

        var painel = await PainelAsync(client, tokens.Dono);

        var daPizza = painel.Fichas.Single(f => f.Id == pizza);
        // 200 of tomato at 1 cent and 200 of cheese at 5 cents; sold at 3000; cheese is the shortest (500 / 200).
        Assert.Equal(("produto", 1, (int?)2, (long?)1200, false, (decimal?)60.0m, (bool?)false), (daPizza.Tipo, daPizza.Versao, daPizza.Producao, daPizza.CustoCentavos, daPizza.CustoIncompleto, daPizza.MargemPercentual, daPizza.MargemBaixa));
        Assert.Equal([200L, 1000L], daPizza.Itens.Select(i => i.CustoCentavos!.Value));
        var daBorda = painel.Fichas.Single(f => f.Id == borda);
        Assert.Equal(((int?)5, (long?)500, (decimal?)0.0m, (bool?)true), (daBorda.Producao, daBorda.CustoCentavos, daBorda.MargemPercentual, daBorda.MargemBaixa));
        var doMolho = painel.Fichas.Single(f => f.Id == molho);
        Assert.Equal(("Molho", (long?)1000, (int?)null), (doMolho.Nome, doMolho.CustoCentavos, doMolho.Producao));
        Assert.Equal(1000m, painel.Insumos.Single(i => i.Id == tomate.Id).Disponivel);

        // Everybody who sells sees how many can be made; a product without a recipe is simply absent.
        var producao = await ProducaoAsync(client, tokens.Garcom);
        Assert.Equal([new Producao(pizza, 2)], producao);
        Assert.DoesNotContain(producao, p => p.ProdutoId == agua);

        // What a sale takes, frozen later by the comanda: the product and its option together, times the quantity.
        var ficha = api.Services.GetRequiredService<GestaoDeFichas>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var vendas = await ficha.ConsumosAsync(request, [new ItemVendido(pizza, [borda], 2), new ItemVendido(agua, [], 1)]);
        Assert.Equal([(tomate.Id, 400m, true), (queijo.Id, 600m, true)], vendas[0].Consumos.OrderBy(c => c.Quantidade).Select(c => (c.InsumoId, c.Quantidade, c.ControlaEstoque)));
        Assert.Equal((3400L, true, true), (vendas[0].CustoCentavos, vendas[0].CustoCompleto, vendas[0].TemFicha));
        Assert.Equal((0, false), (vendas[1].Consumos.Count, vendas[1].TemFicha));

        Assert.Equal(["ficha:alterar", "ficha:alterar", "ficha:alterar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'ficha:%' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task A_cycle_between_sub_recipes_a_stale_version_and_bad_lines_change_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var sal = await CreateAsync(client, tokens.Dono, Novo("Sal"));
        static object Uma(string nome, object item) => new { nome, medida = "g", rendimento = 100m, itens = new[] { item } };
        var massa = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, Uma("Base", new { insumoId = sal.Id, quantidade = 1m }));
        var molho = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, Uma("Molho", new { receitaId = massa, quantidade = 1m }));
        var url = $"{Fichas}/receitas/{massa}";

        foreach (var usada in new[] { molho, massa })
        {
            await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Dono, new { nome = "Base", medida = "g", rendimento = 100m, versao = 1, itens = new[] { new { receitaId = usada, quantidade = 1m } } }, HttpStatusCode.Conflict, "ciclo");
        }

        await AssertErrorAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, Uma("MOLHO", new { insumoId = sal.Id, quantidade = 1m }), HttpStatusCode.Conflict, "nome-em-uso");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Dono, new { nome = "Base", medida = "g", rendimento = 100m, versao = 7, itens = new[] { new { insumoId = sal.Id, quantidade = 1m } } }, HttpStatusCode.Conflict, "versao-desatualizada");
        await AssertErrorAsync(client, HttpMethod.Put, url, tokens.Dono, new { versao = 1, itens = Array.Empty<object>() }, HttpStatusCode.Conflict, "receita-em-uso");
        foreach (var item in new object[] { new { insumoId = Guid.NewGuid(), quantidade = 1m }, new { receitaId = pizza, quantidade = 1m }, new { insumoId = sal.Id, quantidade = 0m }, new { quantidade = 1m } })
        {
            await AssertErrorAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { item } }, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Equal(2, (await PainelAsync(client, tokens.Dono)).Fichas.Count);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao LIKE 'ficha:%'", r => r.GetInt32(0))).Count);

        // Emptying a recipe removes it: first who uses it, then the one used.
        using var semMolho = await SendAsync(client, HttpMethod.Put, $"{Fichas}/receitas/{molho}", tokens.Dono, new { versao = 1, itens = Array.Empty<object>() });
        using var semBase = await SendAsync(client, HttpMethod.Put, url, tokens.Dono, new { versao = 1, itens = Array.Empty<object>() });
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (semMolho.StatusCode, semBase.StatusCode));
        Assert.Empty((await PainelAsync(client, tokens.Dono)).Fichas);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'ficha:remover'", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task A_screen_holding_a_removed_and_recreated_recipe_gets_the_stale_version_conflict()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, borda) = await CardapioAsync(client, tokens.Dono);
        var sal = await CreateAsync(client, tokens.Dono, Novo("Sal"));
        var pimenta = await CreateAsync(client, tokens.Dono, Novo("Pimenta"));
        var vazia = new { versao = 1, itens = Array.Empty<object>() };

        foreach (var alvo in new[] { $"{Fichas}/produtos/{pizza}", $"{Fichas}/opcoes/{borda}" })
        {
            // The screen reads version 1 here; meanwhile someone removes the recipe and creates it again.
            await GravarFichaAsync(client, HttpMethod.Put, alvo, tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = sal.Id, quantidade = 1m } } });
            using var removida = await SendAsync(client, HttpMethod.Put, alvo, tokens.Dono, vazia);
            Assert.Equal(HttpStatusCode.NoContent, removida.StatusCode);
            await GravarFichaAsync(client, HttpMethod.Put, alvo, tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = sal.Id, quantidade = 2m } } });
            var id = Guid.Parse(alvo[(alvo.LastIndexOf('/') + 1)..]);
            var depois = (await PainelAsync(client, tokens.Dono)).Fichas.Single(f => f.Id == id);

            await AssertErrorAsync(client, HttpMethod.Put, alvo, tokens.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = pimenta.Id, quantidade = 9m } } }, HttpStatusCode.Conflict, "versao-desatualizada");
            await AssertErrorAsync(client, HttpMethod.Put, alvo, tokens.Dono, vazia, HttpStatusCode.Conflict, "versao-desatualizada");

            // Nothing changed, and the screen that reads the new version saves normally (the version never goes back).
            var igual = (await PainelAsync(client, tokens.Dono)).Fichas.Single(f => f.Id == id);
            Assert.Equal(depois.Versao, igual.Versao);
            Assert.Equal([(sal.Id, 2m)], igual.Itens.Select(i => (i.InsumoId!.Value, i.Quantidade)));
            Assert.True(igual.Versao > 1);
            await GravarFichaAsync(client, HttpMethod.Put, alvo, tokens.Dono, new { rendimento = 1m, versao = igual.Versao, itens = new[] { new { insumoId = sal.Id, quantidade = 3m } } });
            Assert.Equal(igual.Versao + 1, (await PainelAsync(client, tokens.Dono)).Fichas.Single(f => f.Id == id).Versao);
            using var limpa = await SendAsync(client, HttpMethod.Put, alvo, tokens.Dono, new { versao = igual.Versao + 1, itens = Array.Empty<object>() });
            Assert.Equal(HttpStatusCode.NoContent, limpa.StatusCode);
        }
    }

    [Fact]
    public async Task Recipes_need_permission_hide_cost_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, borda) = await CardapioAsync(client, tokens.Dono);
        var sal = await CreateAsync(client, tokens.Dono, Novo("Sal"));
        await EntrarAsync(client, tokens.Dono, sal.Id, new { quantidade = 10m, valorTotalCentavos = 7770, motivo = "Doação", chave = Guid.NewGuid() });
        var itens = new[] { new { insumoId = sal.Id, quantidade = 1m } };
        var corpo = new { rendimento = 1m, versao = 0, itens };
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, corpo);
        var receita = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, new { nome = "Molho", medida = "g", rendimento = 1m, itens });
        var escritas = new (HttpMethod Method, string Path, object Body)[]
        {
            (HttpMethod.Put, $"{Fichas}/produtos/{pizza}", corpo),
            (HttpMethod.Put, $"{Fichas}/opcoes/{borda}", corpo),
            (HttpMethod.Post, $"{Fichas}/receitas", new { nome = "Outro", medida = "g", rendimento = 1m, itens }),
            (HttpMethod.Put, $"{Fichas}/receitas/{receita}", new { nome = "Molho", medida = "g", rendimento = 1m, versao = 1, itens }),
        };

        foreach (var (method, path, body) in escritas.Select(e => (e.Method, e.Path, (object?)e.Body)).Append((HttpMethod.Get, Fichas, null)).Append((HttpMethod.Get, "/estoque/producao", null)))
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        // The stock keeper reads recipes but does not edit them, and never sees what they cost.
        foreach (var (method, path, body) in escritas)
        {
            using var estoquista = await SendAsync(client, method, path, tokens.Estoquista, body);
            Assert.Equal(HttpStatusCode.Forbidden, estoquista.StatusCode);
        }

        using var garcom = await SendAsync(client, HttpMethod.Get, Fichas, tokens.Garcom);
        Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
        using var semCardapio = await SendAsync(client, HttpMethod.Get, "/estoque/producao", tokens.SemCusto);
        Assert.Equal(HttpStatusCode.Forbidden, semCardapio.StatusCode);
        Assert.All((await PainelAsync(client, tokens.Estoquista)).Fichas, f =>
        {
            Assert.Equal(((long?)null, (decimal?)null, (bool?)null), (f.CustoCentavos, f.MargemPercentual, f.MargemBaixa));
            Assert.All(f.Itens, i => Assert.Null(i.CustoCentavos));
        });
        Assert.Equal(777L, (await PainelAsync(client, tokens.Dono)).Fichas.Single(f => f.Id == pizza).CustoCentavos);

        var deFora = await PainelAsync(client, tokens.DonoB);
        Assert.Empty(deFora.Fichas);
        Assert.Empty(deFora.Insumos);
        Assert.Empty(await ProducaoAsync(client, tokens.DonoB));
        await AssertErrorAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.DonoB, corpo, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Fichas}/opcoes/{borda}", tokens.DonoB, corpo, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, $"{Fichas}/receitas/{receita}", tokens.DonoB, new { versao = 1, itens = Array.Empty<object>() }, HttpStatusCode.NotFound, "nao-encontrado");
        // Its own recipe cannot name another organization's item.
        await AssertErrorAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.DonoB, new { nome = "Meu", medida = "g", rendimento = 1m, itens }, HttpStatusCode.BadRequest, "invalido");
    }

    private sealed record Linha(Guid? InsumoId, Guid? ReceitaId, decimal Quantidade, decimal PerdaPercentual, long? CustoCentavos);

    private sealed record FichaLida(Guid Id, string Tipo, string? Nome, string? Medida, decimal Rendimento, int Versao, List<Linha> Itens, int? Producao, long? CustoCentavos, bool CustoIncompleto, decimal? MargemPercentual, bool? MargemBaixa);

    private sealed record InsumoDaFicha(Guid Id, string Nome, string UnidadeBase, bool ControlaEstoque, decimal Disponivel);

    private sealed record Painel(List<FichaLida> Fichas, List<InsumoDaFicha> Insumos);

    private sealed record Producao(Guid ProdutoId, int? Quantidade);

    private sealed record ComId(Guid Id);

    private sealed record GrupoLido(Guid Id, List<ComId> Opcoes);

    private static async Task<Guid> GravarFichaAsync(HttpClient client, HttpMethod method, string path, string token, object body)
    {
        using var response = await SendAsync(client, method, path, token, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ComId>())!.Id;
    }

    private static async Task<T> LerAsync<T>(HttpClient client, string path, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static Task<Painel> PainelAsync(HttpClient client, string token) => LerAsync<Painel>(client, Fichas, token);

    private static Task<List<Producao>> ProducaoAsync(HttpClient client, string token) => LerAsync<List<Producao>>(client, "/estoque/producao", token);

    /// <summary>A pizza (30,00) with a stuffed crust option (5,00) and a bottle of water, in organization A.</summary>
    private static async Task<(Guid Pizza, Guid Agua, Guid Borda)> CardapioAsync(HttpClient client, string token)
    {
        var categoria = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/categorias", token, new { nome = "Pratos" });
        var pizza = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/produtos", token, new { codigo = "10", nome = "Pizza", precoCentavos = 3000, categoriaId = categoria });
        var agua = await GravarFichaAsync(client, HttpMethod.Post, "/cardapio/produtos", token, new { codigo = "11", nome = "Água", precoCentavos = 500, categoriaId = categoria });
        using var grupo = await SendAsync(client, HttpMethod.Post, "/cardapio/grupos-opcao", token, new { nome = "Borda", minimo = 0, maximo = 1, opcoes = new[] { new { nome = "Recheada", precoCentavos = 500 } } });
        Assert.True(grupo.IsSuccessStatusCode);
        var lido = (await grupo.Content.ReadFromJsonAsync<GrupoLido>())!;
        return (pizza, agua, lido.Opcoes.Single().Id);
    }
}
