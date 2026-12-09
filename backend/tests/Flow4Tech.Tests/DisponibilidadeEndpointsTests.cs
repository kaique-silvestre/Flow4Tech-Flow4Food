using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0204: the menu follows the stock through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    [Fact]
    public async Task The_last_portion_takes_the_product_off_and_giving_it_back_returns_it()
    {
        // The real host with the outbox worker: a reservation moves no stock, only its own event.
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, borda) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 400m, 5000);
        var recheio = await InsumoComSaldoAsync(client, tokens.Dono, "Recheio", 1m, 100);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 200m } } });

        // The add-on's recipe is separate: short of it, the product stays.
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/opcoes/{borda}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = recheio, quantidade = 2m } } });
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, pizza));

        var rodada = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 2 });
        await EsperarAsync(() => SemEstoqueAsync(client, tokens.Dono, pizza));
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, agua));
        using (var recusada = await RodadaAsync(client, tokens.Dono, comanda, await VersaoAsync(client, tokens.Dono, comanda), new { produtoId = pizza, quantidade = 1 }))
        {
            Assert.False(recusada.IsSuccessStatusCode);
        }

        await OkAsync(client, $"/comandas/{comanda}/itens/{rodada.Itens[0].Id}/cancelar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), motivo = "cliente-desistiu" });
        await EsperarAsync(async () => !await SemEstoqueAsync(client, tokens.Dono, pizza));
    }

    [Fact]
    public async Task A_movement_takes_the_product_off_and_a_replenishment_never_undoes_a_manual_acabou()
    {
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var farinha = await CreateAsync(client, tokens.Dono, Novo("Farinha"));
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = farinha.Id, quantidade = 1m } } });
        var entrada = await EntradaAsync(client, tokens.Dono, farinha.Id, 5m);
        await MarcarAcabouAsync(client, tokens.Dono, pizza);

        await DesfazerAsync(client, tokens.Dono, farinha.Id, entrada);
        await EsperarAsync(() => SemEstoqueAsync(client, tokens.Dono, pizza));
        await EntradaAsync(client, tokens.Dono, farinha.Id, 5m);
        await EsperarAsync(async () => !await SemEstoqueAsync(client, tokens.Dono, pizza));

        Assert.True((await ProdutoAsync(client, tokens.Dono, pizza)).Indisponivel);
    }

    [Fact]
    public async Task The_recipe_and_the_stock_control_of_an_item_are_followed_at_once_and_an_item_never_moved_takes_nothing_off()
    {
        // The worker is off: only the change itself can mark.
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var nunca = await CreateAsync(client, tokens.Dono, Novo("Orégano"));
        var pouco = await InsumoComSaldoAsync(client, tokens.Dono, "Tomate", 1m, 100);

        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = nunca.Id, quantidade = 1m } } });
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, agua));

        var molho = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, new { nome = "Molho", medida = "un", rendimento = 1m, versao = 0, itens = new[] { new { insumoId = pouco, quantidade = 1m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { receitaId = molho, quantidade = 1m } } });
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, pizza));

        // The sub-recipe now takes more than there is.
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/receitas/{molho}", tokens.Dono, new { nome = "Molho", medida = "un", rendimento = 1m, versao = 1, itens = new[] { new { insumoId = pouco, quantidade = 2m } } });
        Assert.True(await SemEstoqueAsync(client, tokens.Dono, pizza));

        var tomate = (await ListAsync(client, tokens.Dono)).Single(i => i.Id == pouco);
        await ControlarAsync(client, tokens.Dono, pouco, false, tomate.Versao);
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, pizza));
        await ControlarAsync(client, tokens.Dono, pouco, true, tomate.Versao + 1);
        Assert.True(await SemEstoqueAsync(client, tokens.Dono, pizza));

        using var removida = await SendAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = Array.Empty<object>() });
        Assert.True(removida.IsSuccessStatusCode);
        Assert.False(await SemEstoqueAsync(client, tokens.Dono, pizza));
    }

    [Fact]
    public async Task A_transfer_updates_the_menu_of_both_units()
    {
        await using var api = new Api(_appConnection, intervalo: null);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await OutrasUnidadesAsync();
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var farinha = await InsumoComSaldoAsync(client, tokens.Dono, "Farinha", 1m, 100);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = farinha, quantidade = 1m } } });

        // The destination starts marked, so the arrival has something to undo.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            "INSERT INTO produtos_sem_estoque (organizacao_id, unidade_id, produto_id, desde) VALUES (@o, @u, @p, now())",
            ("o", OrgA),
            ("u", Filial),
            ("p", pizza)));

        await TransferirAsync(client, tokens.Dono, farinha, Transferencia(Filial, 1m));
        await EsperarAsync(async () => await UnidadesSemEstoqueAsync(pizza) is [var u] && u == UnitA);
    }

    private Task<List<Guid>> UnidadesSemEstoqueAsync(Guid produto) => QueryAsync($"SELECT unidade_id FROM produtos_sem_estoque WHERE produto_id = '{produto:D}'", r => r.GetGuid(0));

    private static async Task ControlarAsync(HttpClient client, string token, Guid insumo, bool controla, int versao)
    {
        using var response = await SendAsync(client, HttpMethod.Put, $"{Rota}/{insumo}", token, new { nome = "Tomate", categoria = "X", controlaEstoque = controla, versao });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<ProdutoLido> ProdutoAsync(HttpClient client, string token, Guid produto)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/cardapio/produtos", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<ProdutoLido>>())!.Single(p => p.Id == produto);
    }

    private static async Task<bool> SemEstoqueAsync(HttpClient client, string token, Guid produto) => (await ProdutoAsync(client, token, produto)).SemEstoque;

    private static async Task MarcarAcabouAsync(HttpClient client, string token, Guid produto)
    {
        var p = await ProdutoAsync(client, token, produto);
        using var response = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{produto}", token, new { codigo = p.Codigo, nome = p.Nome, precoCentavos = p.PrecoCentavos, categoriaId = p.CategoriaId, ativo = true, indisponivel = true, versao = p.Versao });
        Assert.True(response.IsSuccessStatusCode);
    }

    private sealed record ProdutoLido(Guid Id, Guid CategoriaId, string Codigo, string Nome, long PrecoCentavos, int Versao, bool Indisponivel, bool SemEstoque);
}
