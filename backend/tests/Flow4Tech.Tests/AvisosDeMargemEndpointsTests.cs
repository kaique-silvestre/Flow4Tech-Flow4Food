using System.Net;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0357: a cost that rises, a price, a recipe or a target that changes tells who sees the margin that products started to leave little, through the real routes, the outbox and the bell: one notice per unit, once per
/// fall whatever is redelivered and in whatever order, and none any more when the products are back at their target.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string LucroBaixo = "margem.produto-abaixo";
    private const string EventosDaMargem = "(tipo IN ('estoque.movimentado', 'estoque.margem-a-reavaliar') OR tipo LIKE 'cardapio.%')";

    private static async Task<List<AvAviso>> AvisosDeLucroAsync(HttpClient client, string token) =>
        [.. (await AvisosDeAsync(client, token)).Itens.Where(i => i.Tipo == LucroBaixo && !i.Resolvida)];

    private Task<List<string>> EmQuedaAsync() =>
        QueryAsync("SELECT p.nome FROM margem_quedas q JOIN produtos p ON p.organizacao_id = q.organizacao_id AND p.id = q.produto_id ORDER BY p.nome", r => r.GetString(0));

    private async Task<Guid> InsumoPorNomeAsync(string nome) => (await QueryAsync($"SELECT id FROM insumos WHERE nome = '{nome}'", r => r.GetGuid(0))).Single();

    /// <summary>Everything the watch listens to goes out again in the opposite order, as after crashes and retries: the oldest news comes last.</summary>
    private async Task ReentregarAoContrarioAsync(Api api)
    {
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, $"UPDATE outbox_eventos SET processado_em = NULL, falhou_em = NULL, ocorrido_em = timestamptz '2050-01-01Z' - (ocorrido_em - timestamptz '2000-01-01Z') WHERE {EventosDaMargem}"));
        Assert.True(await EntregarEventosAsync(api) > 0);
        Assert.Equal(0, await ContarLinhasAsync($"outbox_eventos WHERE processado_em IS NULL AND {EventosDaMargem}"));
    }

    private static async Task PrecoDaPizzaAsync(HttpClient client, string token, Guid pizza, long precoCentavos)
    {
        using var r = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}/preco-unidade", token, new { precoCentavos });
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
    }

    private static Task<Lancado> EntrarPorAsync(HttpClient client, string token, Guid insumo, decimal quantidade, long valor) =>
        EntrarAsync(client, token, insumo, new { quantidade, valorTotalCentavos = valor, motivo = "Compra sem nota", chave = Guid.NewGuid() });

    [Fact]
    public async Task A_dearer_purchase_tells_once_who_sees_the_margin_and_the_notice_goes_away_at_the_target()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor da margem", Permite("margem:ver"));
        var (pizza, _, _, _, _) = await PizzaAsync(client, t.Dono);
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, leitor));

        // The dough is only in the pizza through a sub-recipe: it goes from 1 to 4 cents a gram, and the pizza from 15,00 to 30,00.
        var massa = await InsumoPorNomeAsync("Massa");
        var fornecedor = await FornecedorAsync(client, t.Dono, new { nome = "Moinho Sul" });
        _ = await ComprarAsync(client, t.Dono, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "vista", itens = new[] { new { insumoId = massa, quantidade = 1000m, valorTotalCentavos = 7000L } } });
        Assert.Equal("abaixo", (await MargensAsync(client, leitor)).Produtos.Single(p => p.ProdutoId == pizza).Situacao);
        // Nothing of it ran with the purchase.
        Assert.Empty(await EmQuedaAsync());

        await EntregarEventosAsync(api);
        var aviso = Assert.Single(await AvisosDeLucroAsync(client, leitor));
        Assert.Equal(("cardapio", "atencao", "acao", "Lucro abaixo do alvo", "Pizza passou a dar pouco lucro.", "/salao/cardapio?aba=lucro"), (aviso.Area, aviso.Gravidade, aviso.Natureza, aviso.Titulo, aviso.Texto, aviso.Link));
        Assert.Single(await AvisosDeLucroAsync(client, t.Dono));
        Assert.Empty(await AvisosDeLucroAsync(client, t.Garcom));
        Assert.Empty(await AvisosDeLucroAsync(client, t.DonoB));

        // Read once, it stays read: neither the redelivery nor one more rise in the same fall tells again.
        using (var lido = await SendAsync(client, HttpMethod.Post, "/avisos/lidos", leitor, new { }))
        {
            Assert.Equal(HttpStatusCode.OK, lido.StatusCode);
        }

        await ReentregarAoContrarioAsync(api);
        await EntrarPorAsync(client, t.Dono, massa, 1000m, 9000);
        await EntregarEventosAsync(api);
        var mesmo = Assert.Single(await AvisosDeLucroAsync(client, leitor));
        Assert.Equal((aviso.Id, true), (mesmo.Id, mesmo.Lida));

        await PrecoDaPizzaAsync(client, t.Dono, pizza, 9000);
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, leitor));
        Assert.Empty(await EmQuedaAsync());
        await ReentregarAoContrarioAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, leitor));

        // Another fall is news again, in the same line of the bell.
        await PrecoDaPizzaAsync(client, t.Dono, pizza, 3000);
        await EntregarEventosAsync(api);
        Assert.False(Assert.Single(await AvisosDeLucroAsync(client, leitor)).Lida);
        Assert.Equal(1, await ContarLinhasAsync($"avisos WHERE tipo = '{LucroBaixo}' AND usuario_id = '{SemCusto:D}'"));
    }

    [Fact]
    public async Task The_notice_counts_the_products_and_only_another_fall_makes_it_new()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, pratos, _, queijo) = await PizzaAsync(client, t.Dono);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 50m } } });
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, t.Dono));

        // Both leave 50%: a target of 60% for the parent category reaches the pizza through its subcategory.
        await DefinirAlvoAsync(client, t.Dono, $"categorias/{pratos}", 60);
        await EntregarEventosAsync(api);
        var dois = Assert.Single(await AvisosDeLucroAsync(client, t.Dono));
        Assert.Equal("2 produtos passaram a dar pouco lucro.", dois.Texto);
        using (var lido = await SendAsync(client, HttpMethod.Post, "/avisos/lidos", t.Dono, new { }))
        {
            Assert.Equal(HttpStatusCode.OK, lido.StatusCode);
        }

        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 40);
        await EntregarEventosAsync(api);
        var um = Assert.Single(await AvisosDeLucroAsync(client, t.Dono));
        Assert.Equal((dois.Id, "Água passou a dar pouco lucro.", true), (um.Id, um.Texto, um.Lida));

        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", null);
        await EntregarEventosAsync(api);
        var denovo = Assert.Single(await AvisosDeLucroAsync(client, t.Dono));
        Assert.Equal(("2 produtos passaram a dar pouco lucro.", false), (denovo.Texto, denovo.Lida));

        // Off the menu and without a recipe there is no margin to watch.
        using (var desligar = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{pizza}", t.Dono, new { codigo = "10", nome = "Pizza", precoCentavos = 3000, categoriaId = pratos, ativo = false, indisponivel = false, versao = 2 }))
        {
            Assert.True(desligar.IsSuccessStatusCode, await desligar.Content.ReadAsStringAsync());
        }

        using (var semFicha = await SendAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", t.Dono, new { rendimento = 1m, versao = 1, itens = Array.Empty<object>() }))
        {
            Assert.True(semFicha.IsSuccessStatusCode, await semFicha.Content.ReadAsStringAsync());
        }

        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, t.Dono));
        Assert.Empty(await EmQuedaAsync());
    }

    [Fact]
    public async Task A_small_change_of_cost_is_left_alone_until_the_changes_add_up()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _, _, queijo) = await PizzaAsync(client, t.Dono);
        await DefinirAlvoAsync(client, t.Dono, $"produtos/{pizza}", 50);
        await EntregarEventosAsync(api);

        // The cheese goes from 5,00 to 5,10 cents: 2%, enough to leave the pizza under its target on the screen, not to tell anyone.
        await EntrarPorAsync(client, t.Dono, queijo, 1000m, 5200);
        await EntregarEventosAsync(api);
        await ReentregarAoContrarioComSoMovimentosAsync(api);
        Assert.Equal("abaixo", (await MargensAsync(client, t.Dono)).Produtos.Single(p => p.ProdutoId == pizza).Situacao);
        Assert.Empty(await AvisosDeLucroAsync(client, t.Dono));

        // To 5,20: each step is small, but it is 4% since the pizza was last judged.
        await EntrarPorAsync(client, t.Dono, queijo, 2000m, 10_600);
        await EntregarEventosAsync(api);
        Assert.Single(await AvisosDeLucroAsync(client, t.Dono));
    }

    /// <summary>Only the movements: a recipe or a price delivered again judges the product whatever the size of the change.</summary>
    private async Task ReentregarAoContrarioComSoMovimentosAsync(Api api)
    {
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo = 'estoque.movimentado'"));
        Assert.True(await EntregarEventosAsync(api) > 0);
    }

    [Fact]
    public async Task An_unknown_cost_tells_nothing_and_the_fall_it_hid_is_told_when_the_item_is_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (_, _, _, _, queijo) = await PizzaAsync(client, t.Dono);
        var massa = await InsumoPorNomeAsync("Massa");
        await EntregarEventosAsync(api);

        // Without cheese the cost of the pizza is not known, and the dough gets four times dearer meanwhile.
        _ = await SairAsync(api, queijo, 1000m);
        await EntrarPorAsync(client, t.Dono, massa, 1000m, 7000);
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, t.Dono));

        // The cheese comes back at the very price it had.
        await EntrarPorAsync(client, t.Dono, queijo, 1000m, 5000);
        await EntregarEventosAsync(api);
        var aviso = Assert.Single(await AvisosDeLucroAsync(client, t.Dono));

        // Running out again is not being back at the target, nor is its return another fall.
        _ = await SairAsync(api, queijo, 1000m);
        await EntrarPorAsync(client, t.Dono, massa, 1000m, 9000);
        await EntregarEventosAsync(api);
        await EntrarPorAsync(client, t.Dono, queijo, 1000m, 5000);
        await EntregarEventosAsync(api);
        Assert.Equal(aviso, Assert.Single(await AvisosDeLucroAsync(client, t.Dono)));
    }

    [Fact]
    public async Task With_the_area_off_nobody_is_told_and_switching_it_on_or_moving_the_target_of_the_house_judges_everything()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (_, _, _, _, queijo) = await PizzaAsync(client, t.Dono);
        await MudarAlvoDaCasaAsync(client, t.Dono, 60);
        await using (var desligada = api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFuncionalidades, NenhumaArea>())))
        {
            Assert.True(await desligada.Services.GetRequiredService<OutboxDispatcher>().DispatchAsync(new OrganizationContext(OrgA, UnitA)) > 0);
        }

        Assert.Equal((0, 0), (await ContarLinhasAsync($"avisos WHERE tipo = '{LucroBaixo}'"), await ContarLinhasAsync("margem_unidades")));
        Assert.Equal(0, await ContarLinhasAsync($"outbox_eventos WHERE processado_em IS NULL AND {EventosDaMargem}"));

        // Any sale is enough, even one that moves no cost.
        _ = await SairAsync(api, queijo, 100m);
        await EntregarEventosAsync(api);
        Assert.Single(await AvisosDeLucroAsync(client, t.Dono));

        await MudarAlvoDaCasaAsync(client, t.Dono, 40);
        _ = await SairAsync(api, queijo, 100m);
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDeLucroAsync(client, t.Dono));
    }

    private static async Task MudarAlvoDaCasaAsync(HttpClient client, string token, int percentual)
    {
        using var r = await SendAsync(client, HttpMethod.Put, "/configuracoes/estoque.margem-minima", token, new { camada = "organizacao", valor = $"{percentual}" });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    [Fact]
    public async Task Each_unit_is_judged_with_its_own_cost_and_price()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _, _, queijo) = await PizzaAsync(client, t.Dono);
        var praia = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Praia')", ("u", praia), ("o", OrgA)));
        var massa = await InsumoPorNomeAsync("Massa");
        // The other unit pays twice for the cheese: 25,00 of cost for the 30,00 of the menu.
        _ = await api.Services.GetRequiredService<Flow4Tech.Estoque.Application.LivroDeEstoque>().LancarAsync(
            new FakeRequest(DonoA, new OrganizationContext(OrgA, praia)),
            [
                new Flow4Tech.Estoque.Application.LancamentoDeEntrada(praia, massa, "t:massa", "Compra", "entrada-manual", 1000m, 1000),
                new Flow4Tech.Estoque.Application.LancamentoDeEntrada(praia, queijo, "t:queijo", "Compra", "entrada-manual", 1000m, 10_000),
            ]);
        await EntregarEventosAsync(api);
        Assert.Equal([praia], await QueryAsync("SELECT unidade_id FROM margem_quedas", r => r.GetGuid(0)));

        // A price of this unit alone changes nothing there.
        await PrecoDaPizzaAsync(client, t.Dono, pizza, 1600);
        await EntregarEventosAsync(api);
        Assert.Equal(2, await ContarLinhasAsync("margem_quedas"));
        Assert.Equal(2, await ContarLinhasAsync($"avisos WHERE tipo = '{LucroBaixo}' AND usuario_id = '{DonoA:D}' AND resolvida_em IS NULL"));
    }
}
