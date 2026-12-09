using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0200: the comanda reserves what the recipe takes, the closing writes it off (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Bloqueio = "/configuracoes/estoque.bloquear-sem-estoque";

    [Fact]
    public async Task A_launch_reserves_and_freezes_and_editing_cancelling_and_undoing_give_the_reservation_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, borda) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var sal = await CreateAsync(client, tokens.Dono, new { nome = "Sal", categoria = "X", unidadeBase = "g", controlaEstoque = false });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 200m }, new { insumoId = sal.Id, quantidade = 5m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/opcoes/{borda}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await VincularGrupoAsync(client, tokens.Dono, pizza);

        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var rodada = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 2, opcaoIds = new[] { borda } }, new { produtoId = agua, quantidade = 1 });

        Assert.Equal((1000m, 600m, 400m), await SaldoAsync(client, tokens.Dono, queijo));
        var item = rodada.Itens[0].Id;
        Assert.Equal([(queijo, 600m, true), (sal.Id, 10m, false)], await ConsumosCongeladosAsync(item));
        Assert.Equal([(3000L, true, 2)], await CustoCongeladoAsync(item));
        Assert.Empty(await ConsumosCongeladosAsync(rodada.Itens[1].Id));

        // A later change of the recipe never reaches what was sold: the edit scales what was frozen.
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = queijo, quantidade = 1m } } });
        await OkAsync(client, $"/comandas/{comanda}/itens/{item}/alterar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), quantidade = 3 });
        Assert.Equal((1000m, 900m, 100m), await SaldoAsync(client, tokens.Dono, queijo));
        await OkAsync(client, $"/comandas/{comanda}/itens/{item}/alterar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), quantidade = 1 });
        Assert.Equal((1000m, 300m, 700m), await SaldoAsync(client, tokens.Dono, queijo));
        await OkAsync(client, $"/comandas/{comanda}/itens/{item}/cancelar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), motivo = "cliente-desistiu" });
        Assert.Equal((1000m, 0m, 1000m), await SaldoAsync(client, tokens.Dono, queijo));

        var outra = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 4 });
        Assert.Equal((1000m, 4m, 996m), await SaldoAsync(client, tokens.Dono, queijo));
        await OkAsync(client, $"/comandas/{comanda}/rodadas/{outra.Id}/desfazer", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda) });
        Assert.Equal((1000m, 0m, 1000m), await SaldoAsync(client, tokens.Dono, queijo));

        await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 5 });
        await OkAsync(client, $"/comandas/{comanda}/cancelar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda), motivo = "cliente-desistiu" });
        Assert.Equal((1000m, 0m, 1000m), await SaldoAsync(client, tokens.Dono, queijo));
        Assert.Empty(await QueryAsync("SELECT 1 FROM estoque_movimentos WHERE tipo LIKE 'saida-%'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Closing_writes_off_once_keeping_courtesy_and_gift_apart_and_a_manager_gives_a_sold_item_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", tokens.Dono, new { fundoCentavos = 0 });

        var origem = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var rodada = await LancadaAsync(client, tokens.Dono, origem, new { produtoId = pizza, quantidade = 1 }, new { produtoId = pizza, quantidade = 2 }, new { produtoId = pizza, quantidade = 3 });
        var (vendida, cortesia, brinde) = (rodada.Itens[0].Id, rodada.Itens[1].Id, rodada.Itens[2].Id);
        await OkAsync(client, $"/comandas/{origem}/itens/{cortesia}/cortesia", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, origem), motivo = "aniversário" });
        await OkAsync(client, $"/comandas/{origem}/itens/{brinde}/brinde", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, origem), motivo = "promoção da casa" });

        // Separating and merging move the item with its reservation: nothing is duplicated or lost.
        await OkAsync(client, $"/comandas/{origem}/itens/separar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, origem), itemIds = new[] { vendida } });
        var nova = (await QueryAsync($"SELECT comanda_id FROM itens_comanda WHERE id = '{vendida:D}'", r => r.GetGuid(0))).Single();
        Assert.Equal((1000m, 600m, 400m), await SaldoAsync(client, tokens.Dono, queijo));
        await OkAsync(client, $"/comandas/{origem}/juntar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, origem), origemId = nova, origemVersao = await VersaoAsync(client, tokens.Dono, nova) });
        Assert.Equal((1000m, 600m, 400m), await SaldoAsync(client, tokens.Dono, queijo));

        var devolver = $"/comandas/itens/{vendida}/devolver-estoque";
        var motivo = new { motivo = "voltou fechada" };
        await AssertErrorAsync(client, HttpMethod.Post, devolver, tokens.Dono, motivo, HttpStatusCode.Conflict, "nao-baixado");

        var conta = await ContaAsync(client, tokens.Dono, origem);
        await OkAsync(client, $"/comandas/{origem}/pagamentos", tokens.Dono, new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = conta.SaldoCentavos, versao = conta.Versao });
        await OkAsync(client, $"/comandas/{origem}/fechar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, origem) });

        Assert.Equal((400m, 0m, 400m), await SaldoAsync(client, tokens.Dono, queijo));
        var saidas = await QueryAsync("SELECT tipo, quantidade, origem_id FROM estoque_movimentos WHERE tipo LIKE 'saida-%' ORDER BY quantidade DESC", r => (r.GetString(0), r.GetDecimal(1), r.GetGuid(2)));
        Assert.Equal([("saida-venda", -100m, vendida), ("saida-cortesia", -200m, cortesia), ("saida-brinde", -300m, brinde)], saidas);
        var extrato = await LerAsync<ExtratoComItem>(client, $"{Rota}/{queijo}/movimentos", tokens.Dono);
        Assert.Equal([brinde, cortesia, vendida], extrato.Movimentos.Where(m => m.Tipo.StartsWith("saida-", StringComparison.Ordinal)).OrderBy(m => m.Quantidade).Select(m => m.ItemDeComandaId!.Value));

        await AssertStatusAsync(client, devolver, tokens.Garcom, motivo, HttpStatusCode.Forbidden);
        await AssertStatusAsync(client, devolver, tokens.DonoB, motivo, HttpStatusCode.NotFound);
        await AssertStatusAsync(client, devolver, "token-invalido", motivo, HttpStatusCode.Unauthorized);
        await AssertErrorAsync(client, HttpMethod.Post, devolver, tokens.Dono, new { motivo = "x" }, HttpStatusCode.BadRequest, "invalido");
        await OkAsync(client, devolver, tokens.Dono, motivo);
        await AssertErrorAsync(client, HttpMethod.Post, devolver, tokens.Dono, motivo, HttpStatusCode.Conflict, "ja-devolvido");
        Assert.Equal((500m, 0m, 500m), await SaldoAsync(client, tokens.Dono, queijo));
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'comanda:devolver-estoque'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task With_blocking_on_only_one_of_two_comandas_gets_the_last_unit_and_nothing_deadlocks()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var pao = await InsumoComSaldoAsync(client, tokens.Dono, "Pão", 1m, 100);
        var carne = await InsumoComSaldoAsync(client, tokens.Dono, "Carne", 100m, 100);
        // The two products take the same items, written in opposite orders.
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = pao, quantidade = 1m }, new { insumoId = carne, quantidade = 1m } } });
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = carne, quantidade = 1m }, new { insumoId = pao, quantidade = 1m } } });
        await BloquearAsync(client, tokens.Dono, "true");

        var primeira = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var segunda = await AbrirAsync(client, tokens.Dono, "Mesa 2");
        var respostas = await Task.WhenAll(
            RodadaAsync(client, tokens.Dono, primeira, 1, new { produtoId = pizza, quantidade = 1 }),
            RodadaAsync(client, tokens.Dono, segunda, 1, new { produtoId = agua, quantidade = 1 }));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], respostas.Select(r => r.StatusCode).Order());
        var recusa = (await respostas.Single(r => r.StatusCode == HttpStatusCode.Conflict).Content.ReadFromJsonAsync<RecusaPorEstoque>())!;
        Assert.Equal("sem-estoque", recusa.Codigo);
        Assert.Matches("^(Pizza|Água)$", Assert.Single(recusa.SemEstoque!));
        Assert.Equal((1m, 1m, 0m), await SaldoAsync(client, tokens.Dono, pao));
        Assert.Single(await QueryAsync("SELECT 1 FROM itens_comanda", r => r.GetInt32(0)));

        // The refusal changed nothing, and raising a quantity past the stock or repeating is refused the same way.
        var (com, sem) = respostas[0].StatusCode == HttpStatusCode.Created ? (primeira, segunda) : (segunda, primeira);
        Assert.Equal(1, await VersaoAsync(client, tokens.Dono, sem));
        var item = (await QueryAsync("SELECT id FROM itens_comanda", r => r.GetGuid(0))).Single();
        await AssertErrorAsync(client, HttpMethod.Post, $"/comandas/{com}/itens/{item}/alterar", tokens.Dono, new { versao = 2, quantidade = 2 }, HttpStatusCode.Conflict, "sem-estoque");
        await AssertErrorAsync(client, HttpMethod.Post, $"/comandas/{com}/rodadas/repetir", tokens.Dono, new { rodadaId = Guid.CreateVersion7(), versao = 2 }, HttpStatusCode.Conflict, "sem-estoque");

        // Off again (the default): the sale goes through and the available stock goes negative.
        await BloquearAsync(client, tokens.Dono, "false");
        var comandas = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            comandas.Add(await AbrirAsync(client, tokens.Dono, $"Balcão {i}"));
        }

        var muitas = await Task.WhenAll(comandas.Select((comanda, i) => RodadaAsync(client, tokens.Dono, comanda, 1, new { produtoId = i % 2 == 0 ? pizza : agua, quantidade = 1 })));
        Assert.All(muitas, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal((1m, 7m, -6m), await SaldoAsync(client, tokens.Dono, pao));
    }

    private sealed record ComandaCriada(Guid Id, int Versao);

    private sealed record ContaLida(long SaldoCentavos, int Versao);

    private sealed record ItemLancado(Guid Id);

    private sealed record RodadaLancada(Guid Id, List<ItemLancado> Itens);

    private sealed record RecusaPorEstoque(string Codigo, List<string>? SemEstoque);

    private sealed record MovimentoComItem(string Tipo, decimal Quantidade, Guid? ItemDeComandaId);

    private sealed record ExtratoComItem(List<MovimentoComItem> Movimentos);

    private static async Task BloquearAsync(HttpClient client, string token, string valor)
    {
        using var response = await SendAsync(client, HttpMethod.Put, Bloqueio, token, new { camada = "organizacao", valor, motivo = "teste" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<Guid> InsumoComSaldoAsync(HttpClient client, string token, string nome, decimal quantidade, long pago)
    {
        var insumo = await CreateAsync(client, token, new { nome, categoria = "X", unidadeBase = "g" });
        await EntrarAsync(client, token, insumo.Id, new { quantidade, valorTotalCentavos = pago, motivo = "Doação", chave = Guid.NewGuid() });
        return insumo.Id;
    }

    private static async Task VincularGrupoAsync(HttpClient client, string token, Guid produto)
    {
        var grupo = (await LerAsync<List<GrupoLido>>(client, "/cardapio/grupos-opcao", token)).Single();
        using var response = await SendAsync(client, HttpMethod.Put, $"/cardapio/produtos/{produto}/grupos-opcao", token, new { grupoIds = new[] { grupo.Id } });
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
    }

    private static async Task OkAsync(HttpClient client, string path, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, token, body);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task AssertStatusAsync(HttpClient client, string path, string token, object body, HttpStatusCode expected)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, token, body);
        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<Guid> AbrirAsync(HttpClient client, string token, string identificacao)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/comandas", token, new { identificacao });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ComandaCriada>())!.Id;
    }

    private static Task<ContaLida> ContaAsync(HttpClient client, string token, Guid comanda) => LerAsync<ContaLida>(client, $"/comandas/{comanda}/conta", token);

    private static async Task<int> VersaoAsync(HttpClient client, string token, Guid comanda) => (await ContaAsync(client, token, comanda)).Versao;

    private static Task<HttpResponseMessage> RodadaAsync(HttpClient client, string token, Guid comanda, int versao, params object[] itens) =>
        SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/rodadas", token, new { rodadaId = Guid.CreateVersion7(), versao, itens });

    private static async Task<RodadaLancada> LancadaAsync(HttpClient client, string token, Guid comanda, params object[] itens)
    {
        using var response = await RodadaAsync(client, token, comanda, await VersaoAsync(client, token, comanda), itens);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<RodadaLancada>())!;
    }

    private static async Task<(decimal Quantidade, decimal Reservado, decimal Disponivel)> SaldoAsync(HttpClient client, string token, Guid insumo)
    {
        var saldo = (await ListAsync(client, token)).Single(i => i.Id == insumo).Saldo!;
        return (saldo.Quantidade, saldo.Reservado, saldo.Disponivel);
    }

    private Task<List<(Guid, decimal, bool)>> ConsumosCongeladosAsync(Guid item) =>
        QueryAsync($"SELECT insumo_id, quantidade, controla_estoque FROM item_consumos WHERE item_id = '{item:D}' ORDER BY quantidade DESC", r => (r.GetGuid(0), r.GetDecimal(1), r.GetBoolean(2)));

    private Task<List<(long, bool, int)>> CustoCongeladoAsync(Guid item) =>
        QueryAsync($"SELECT custo_centavos, custo_completo, ficha_quantidade FROM itens_comanda WHERE id = '{item:D}'", r => (r.GetInt64(0), r.GetBoolean(1), r.GetInt32(2)));
}
