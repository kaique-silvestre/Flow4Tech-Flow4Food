using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0367: what to order, by supplier, through the real routes (same fixture as the stock items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string APedir = "/compras/a-pedir";

    private sealed record AChegarNaTela(Guid CompraId, long Numero, DateTimeOffset? PrevistoPara, decimal QuantidadeNaBase, bool Rascunho);

    private sealed record ItemAPedirNaTela(Guid InsumoId, string Insumo, string UnidadeBase, decimal Disponivel, decimal Minimo, int? DuraDias, decimal? Quantidade, string? Medida, decimal? QuantidadeNaBase, List<AChegarNaTela> AChegar);

    private sealed record GrupoNaTela(Guid FornecedorId, string Fornecedor, ProximoNaTela? ProximoPedido, List<ItemAPedirNaTela> Itens);

    private sealed record APedirNaTela(List<GrupoNaTela> Fornecedores, List<ItemAPedirNaTela> SemFornecedor, List<ItemAPedirNaTela> JaPedidos);

    private static async Task<APedirNaTela> APedirAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, APedir, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<APedirNaTela>())!;
    }

    private static object ComCaixa(string nome) => new { nome, categoria = "Bebidas", unidadeBase = "un", controlaEstoque = true, embalagens = new[] { new { nome = "Fardo", quantidade = 24m }, new { nome = "Caixa", quantidade = 12m } } };

    private static Task MinimoAsync(HttpClient client, string token, Guid insumo, decimal valor, int versao = 0) =>
        RegrarAsync(client, token, insumo, new { tipo = "fixo", valor, versao });

    private Task MovimentoAntigoAsync(Guid insumo, string tipo, decimal quantidade, int diasAtras) =>
        AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            """
            INSERT INTO estoque_movimentos (id, organizacao_id, unidade_id, insumo_id, sequencia, tipo, quantidade, valor_centavos, saldo_quantidade, saldo_valor_centavos, motivo, chave, usuario_id, criado_em)
            VALUES (gen_random_uuid(), @org, @unidade, @insumo, (SELECT COALESCE(MAX(sequencia), 0) + 1 FROM estoque_movimentos WHERE insumo_id = @insumo), @tipo, @quantidade, 0, 0, 0, 'Passado', gen_random_uuid()::text, @quem, now() - make_interval(days => @dias))
            """,
            ("org", OrgA),
            ("unidade", UnitA),
            ("insumo", insumo),
            ("tipo", tipo),
            ("quantidade", quantidade),
            ("quem", DonoA),
            ("dias", diasAtras)));

    [Fact]
    public async Task Items_below_the_minimum_come_by_supplier_with_the_deadline_and_the_ones_without_supplier_apart()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        Assert.Equal((0, 0, 0), await APedirAsync(client, tokens.Estoquista) is var vazia ? (vazia.Fornecedores.Count, vazia.SemFornecedor.Count, vazia.JaPedidos.Count) : default);

        var agua = await CreateAsync(client, tokens.Estoquista, ComCaixa("Água"));
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var gelo = await CreateAsync(client, tokens.Estoquista, Novo("Gelo"));
        var cheio = await CreateAsync(client, tokens.Estoquista, Novo("Cheio"));
        var semRotina = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { limao.Id, gelo.Id } });
        var comRotina = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Zé das Bebidas", insumoIds = new[] { agua.Id, gelo.Id, cheio.Id }, rotina = new { diasDeEntrega = TodosOsDias, antecedenciaDias = 0 } });
        await EntradaAsync(client, tokens.Estoquista, agua.Id, 3);
        await EntradaAsync(client, tokens.Estoquista, cheio.Id, 50);
        foreach (var insumo in new[] { agua, limao, sal, gelo, cheio })
        {
            await MinimoAsync(client, tokens.Estoquista, insumo.Id, 10);
        }

        var lista = await APedirAsync(client, tokens.Estoquista);

        // The one with a deadline first; the full item is nowhere; several suppliers without a choice count as none.
        Assert.Equal([comRotina.Id, semRotina.Id], lista.Fornecedores.Select(f => f.FornecedorId));
        Assert.Equal((0, null), (lista.Fornecedores[0].ProximoPedido!.EmDias, lista.Fornecedores[1].ProximoPedido));
        Assert.Equal(["Gelo", "Sal"], lista.SemFornecedor.Select(i => i.Insumo));
        Assert.Empty(lista.JaPedidos);

        // Never bought: the smallest package. 17 missing are two boxes of 12. Without consumption nobody says how long it lasts.
        var item = Assert.Single(lista.Fornecedores[0].Itens);
        Assert.Equal((agua.Id, 3m, 10m, null, 2m, "Caixa", 24m), (item.InsumoId, item.Disponivel, item.Minimo, item.DuraDias, item.Quantidade!.Value, item.Medida, item.QuantidadeNaBase!.Value));
        Assert.Equal((20m, null), Assert.Single(lista.Fornecedores[1].Itens) is var l ? (l.Quantidade!.Value, l.Medida) : default);

        // Choosing whom to buy from takes the item to that supplier; silencing the warning takes it off the list.
        await PreferirAsync(client, tokens.Estoquista, gelo.Id, comRotina.Id);
        using (var silenciar = await SendAsync(client, HttpMethod.Put, $"{Rota}/{sal.Id}/alerta/silencio", tokens.Estoquista, new { silenciado = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, silenciar.StatusCode);
        }

        lista = await APedirAsync(client, tokens.Estoquista);
        Assert.Equal(["Água", "Gelo"], lista.Fornecedores[0].Itens.Select(i => i.Insumo));
        Assert.Empty(lista.SemFornecedor);
    }

    [Fact]
    public async Task What_is_still_to_arrive_is_discounted_also_after_a_part_came_and_comes_back_when_the_purchase_is_cancelled()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var agua = await CreateAsync(client, tokens.Estoquista, ComCaixa("Água"));
        var f = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { agua.Id } });
        await MinimoAsync(client, tokens.Estoquista, agua.Id, 50);

        async Task<ItemAPedirNaTela> Pendente() => Assert.Single(Assert.Single((await APedirAsync(client, tokens.Estoquista)).Fornecedores).Itens);

        // 100 missing: nine boxes.
        Assert.Equal((9m, "Caixa"), await Pendente() is var i ? (i.Quantidade!.Value, i.Medida) : default);

        // 48 on the way, in packs of 24: 52 left are three packs, the measure of the last purchase.
        var parte = await ComprarAsync(client, tokens.Estoquista, Agendada(f.Id, agua.Id, 2, 1000, "Fardo"));
        var item = await Pendente();
        Assert.Equal((3m, "Fardo", 72m), (item.Quantidade!.Value, item.Medida, item.QuantidadeNaBase!.Value));
        Assert.Equal((parte.Id, parte.Numero, 48m), Assert.Single(item.AChegar) is var c ? (c.CompraId, c.Numero, c.QuantidadeNaBase) : default);

        // Another 72 cover the rest: already ordered, with both purchases.
        var resto = await ComprarAsync(client, tokens.Estoquista, Agendada(f.Id, agua.Id, 3, 1500, "Fardo"));
        var lista = await APedirAsync(client, tokens.Estoquista);
        Assert.Empty(lista.Fornecedores);
        var pedido = Assert.Single(lista.JaPedidos);
        Assert.Null(pedido.Quantidade);
        Assert.Equal([parte.Numero, resto.Numero], pedido.AChegar.Select(x => x.Numero));

        // One pack of the first came: 24 in stock, 24 + 72 on the way, 76 missing: still covered.
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(parte.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } });
        await EntregarEventosAsync(api);
        pedido = Assert.Single((await APedirAsync(client, tokens.Estoquista)).JaPedidos);
        Assert.Equal([24m, 72m], pedido.AChegar.Select(x => x.QuantidadeNaBase));

        // Without the second one, 76 - 24 = 52 are missing again.
        await AcaoAsync(client, tokens.Dono, Cancelamento(resto.Id), new { motivo = "Fornecedor sem estoque" });
        item = await Pendente();
        Assert.Equal((24m, 3m, "Fardo"), (item.Disponivel, item.Quantidade!.Value, item.Medida));

        // Nothing else will come of the first: the whole 76 are missing.
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(parte.Id), new { chave = Guid.NewGuid(), observacao = "Não vem mais", encerrar = true });
        item = await Pendente();
        Assert.Empty(item.AChegar);
        Assert.Equal(4m, item.Quantidade);
    }

    [Fact]
    public async Task The_consumption_of_the_last_28_days_sets_the_quantity_and_how_long_the_stock_lasts()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { limao.Id } });
        await EntradaAsync(client, tokens.Estoquista, limao.Id, 25);
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE estoque_movimentos SET criado_em = now() - interval '60 days'"));
        await MovimentoAntigoAsync(limao.Id, "saida-venda", -500, 30);
        await MovimentoAntigoAsync(limao.Id, "saida-venda", -200, 20);
        await MovimentoAntigoAsync(limao.Id, "saida-cortesia", -40, 10);
        await MovimentoAntigoAsync(limao.Id, "saida-brinde", -20, 5);
        await MovimentoAntigoAsync(limao.Id, "saida-consumo", -20, 2);
        await MovimentoAntigoAsync(limao.Id, "saida-perda", -100, 2);
        await MovimentoAntigoAsync(limao.Id, "transferencia-saida", -35, 1);
        await MinimoAsync(client, tokens.Estoquista, limao.Id, 25);

        async Task<ItemAPedirNaTela> Lido() => Assert.Single(Assert.Single((await APedirAsync(client, tokens.Estoquista)).Fornecedores).Itens);

        // 280 in 28 days: 10 a day. 25 last two days; five days are 50, more than the 25 missing.
        Assert.Equal((25m, 2, 50m), await Lido() is var i ? (i.Disponivel, i.DuraDias!.Value, i.Quantidade!.Value) : default);

        // A reversed exit is not consumption: 140 less are 5 a day.
        await MovimentoAntigoAsync(limao.Id, "saida-venda", -140, 3);
        Assert.Equal(1, (await Lido()).DuraDias);
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            """
            INSERT INTO estoque_movimentos (id, organizacao_id, unidade_id, insumo_id, sequencia, tipo, quantidade, valor_centavos, saldo_quantidade, saldo_valor_centavos, motivo, chave, usuario_id, criado_em, estorna_id)
            SELECT gen_random_uuid(), organizacao_id, unidade_id, insumo_id, 100, 'estorno', 140, 0, 0, 0, 'Desfeito', 'desfeito', usuario_id, now(), id FROM estoque_movimentos WHERE quantidade = -140
            """));
        Assert.Equal(2, (await Lido()).DuraDias);
    }

    [Fact]
    public async Task What_to_order_needs_session_and_permission_and_stays_in_its_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        await MinimoAsync(client, tokens.Estoquista, limao.Id, 5);
        using (var anonimo = await SendAsync(client, HttpMethod.Get, APedir, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        async Task Negado(string token)
        {
            using var negado = await SendAsync(client, HttpMethod.Get, APedir, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        await Negado(tokens.Garcom);
        await Negado(await PerfilAsync(api, "So ve o estoque", "estoque:ver", "fornecedor:ver"));

        Assert.Equal(limao.Id, Assert.Single((await APedirAsync(client, tokens.Dono)).SemFornecedor).InsumoId);
        Assert.Empty((await APedirAsync(client, tokens.DonoB)).SemFornecedor);
    }

    [Fact]
    public async Task Whoever_buys_but_may_not_see_the_stock_does_not_learn_how_much_there_is()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await SeedAsync(api);

        using var negado = await SendAsync(client, HttpMethod.Get, APedir, await PerfilAsync(api, Garcom, "So compra", "compra:criar", "fornecedor:ver"));

        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
    }
}
