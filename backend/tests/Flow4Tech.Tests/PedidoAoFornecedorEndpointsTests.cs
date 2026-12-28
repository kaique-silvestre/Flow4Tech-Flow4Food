using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0368: the order to the supplier, from draft to receipt, through the real routes (same fixture as the stock items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Pedidos = "/compras/pedidos";

    private static string DoPedido(Guid compra, string passo = "") => $"{Compras}/{compra}/pedido{passo}";

    private static object ItemPedido(Guid insumoId, decimal quantidade, string? medida = null, long? valorTotalCentavos = null) => new { insumoId, quantidade, medida, valorTotalCentavos };

    private static object Pedir(Guid fornecedorId, params object[] itens) => new { fornecedorId, chave = Guid.NewGuid(), previstoPara = Previsto, itens };

    private static async Task<CompraNaTela> PedirAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Pedidos, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompraNaTela>())!;
    }

    private static async Task<CompraNaTela> AlterarPedidoAsync(HttpClient client, string token, Guid compra, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Put, DoPedido(compra), token, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompraNaTela>())!;
    }

    private static Task<CompraNaTela> EnviarAsync(HttpClient client, string token, CompraNaTela compra) =>
        AcaoAsync(client, token, DoPedido(compra.Id, "/envio"), new { versao = compra.Versao });

    private static object ChegouUm(int? versao = null, long? valorTotalCentavos = null) =>
        new { chave = Guid.NewGuid(), versao, itens = new[] { new { linha = 1, quantidade = 1m, valorTotalCentavos } } };

    [Fact]
    public async Task An_order_is_written_sent_confirmed_and_received_like_any_scheduled_purchase()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var agua = await CreateAsync(client, tokens.Estoquista, ComCaixa("Água"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });

        var corpo = Pedir(fornecedor.Id, ItemPedido(agua.Id, 2, "Fardo", 9600));
        var rascunho = await PedirAsync(client, tokens.Estoquista, corpo);
        Assert.Equal(("agendada", "rascunho", "rascunho", 1, null, 9600L), (rascunho.Tipo, rascunho.Situacao, rascunho.Pedido, rascunho.Versao, rascunho.EnviadoEm, rascunho.TotalCentavos!.Value));
        using (var repetido = await SendAsync(client, HttpMethod.Post, Pedidos, tokens.Estoquista, corpo))
        {
            Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
            Assert.Equal(rascunho.Id, (await repetido.Content.ReadFromJsonAsync<CompraNaTela>())!.Id);
        }

        // Only what was sent is confirmed.
        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(rascunho.Id, "/confirmacao"), tokens.Estoquista, new { versao = 1 }, HttpStatusCode.Conflict, "situacao-nao-permite");
        var enviado = await EnviarAsync(client, tokens.Estoquista, rascunho);
        Assert.Equal(("aguardando", "enviado", 1, true), (enviado.Situacao, enviado.Pedido, enviado.Versao, enviado.EnviadoEm is not null));

        // Touching twice sends once.
        Assert.Equal(enviado.EnviadoEm, (await EnviarAsync(client, tokens.Estoquista, rascunho)).EnviadoEm);
        var confirmado = await AcaoAsync(client, tokens.Estoquista, DoPedido(rascunho.Id, "/confirmacao"), new { versao = 1 });
        Assert.Equal(("aguardando", "confirmado", enviado.EnviadoEm), (confirmado.Situacao, confirmado.Pedido, confirmado.EnviadoEm));

        var parcial = await AcaoAsync(client, tokens.Estoquista, Recebimentos(rascunho.Id), ChegouUm(versao: 1));
        Assert.Equal(("parcial", "confirmado", 4800L), (parcial.Situacao, parcial.Pedido, parcial.RecebidoCentavos!.Value));

        // Goods came in: the contents no longer change.
        await AssertErrorAsync(client, HttpMethod.Put, DoPedido(rascunho.Id), tokens.Estoquista, new { versao = 1, itens = new[] { ItemPedido(agua.Id, 9, "Fardo", 1) } }, HttpStatusCode.Conflict, "situacao-nao-permite");
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(rascunho.Id), ChegouUm());
        Assert.Equal(48m, Assert.Single(await ListAsync(client, tokens.Estoquista)).Saldo!.Quantidade);
        Assert.Equal(["pedido-compra:criar", "pedido-compra:enviar", "pedido-compra:confirmar", "compra:receber", "compra:receber"], await AcoesAsync(rascunho.Id));
    }

    [Fact]
    public async Task A_draft_is_not_expected_nor_received_nor_matched_with_a_note_until_it_is_sent()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 25m, medida = "kg" } } });
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var entrega = new DateTimeOffset(CamEntrega, new TimeOnly(15, 0), TimeSpan.Zero);
        var rascunho = await PedirAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), previstoPara = entrega, itens = new[] { ItemPedido(farinha.Id, 2, "Saco", 36000) } });
        var arquivo = ArquivoNfe(NfeDeExemplo.Xml(itens: [new("F-1", "FARINHA", "SC", 2, 360m)]));
        var importar = Confirmar(arquivo, [(1, farinha.Id, 2m, "Saco")], rascunho.Id);

        Assert.Empty(await CamSistemaAsync(client, tokens.Dono, "&camadas=entregas"));
        Assert.Empty((await LerNotaAsync(client, tokens.Estoquista, arquivo)).Pendentes);
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, importar, HttpStatusCode.Conflict, "situacao-nao-permite");
        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(rascunho.Id), tokens.Estoquista, ChegouUm(), HttpStatusCode.Conflict, "situacao-nao-permite");

        await EnviarAsync(client, tokens.Estoquista, rascunho);

        // A newer order without the item of the note stays behind the one that has it, once the supplier's code is known.
        await EnviarAsync(client, tokens.Estoquista, await PedirAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens = new[] { ItemPedido(sal.Id, 1) } }));
        await LembrarFarinhaAsync();
        Assert.Equal(rascunho.Id, Assert.Single(await CamSistemaAsync(client, tokens.Dono, "&camadas=entregas")).OrigemId);
        Assert.Equal(rascunho.Id, (await LerNotaAsync(client, tokens.Estoquista, arquivo)).Pendentes[0].Id);
        using var recebida = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, importar);
        Assert.Equal(HttpStatusCode.Created, recebida.StatusCode);
        Assert.Equal((rascunho.Id, "recebida", 36000L), await recebida.Content.ReadFromJsonAsync<CompraNaTela>() is { } c ? (c.Id, c.Situacao, c.RecebidoCentavos!.Value) : default);

        async Task LembrarFarinhaAsync()
        {
            var outra = Confirmar(ArquivoNfe(NfeDeExemplo.Xml(48999, [new("F-1", "FARINHA", "SC", 1, 180m)])), [(1, farinha.Id, 1m, "Saco")]);
            using var response = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, outra);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Fact]
    public async Task Changing_an_order_already_sent_takes_it_back_to_draft_and_saving_the_same_does_not()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var enviado = await EnviarAsync(client, tokens.Estoquista, await PedirAsync(client, tokens.Estoquista, Pedir(fornecedor.Id, ItemPedido(limao.Id, 10, null, 500))));

        // The same contents, the value left for the server to repeat.
        var igual = await AlterarPedidoAsync(client, tokens.Estoquista, enviado.Id, new { versao = 1, previstoPara = Previsto, itens = new[] { ItemPedido(limao.Id, 10) } });
        Assert.Equal(("enviado", 1), (igual.Pedido, igual.Versao));

        var mudado = await AlterarPedidoAsync(client, tokens.Estoquista, enviado.Id, new { versao = 1, itens = new[] { ItemPedido(sal.Id, 3, null, 90), ItemPedido(limao.Id, 20) } });
        Assert.Equal(("rascunho", "rascunho", 2, null, enviado.EnviadoEm), (mudado.Situacao, mudado.Pedido, mudado.Versao, mudado.PrevistoPara, mudado.EnviadoEm));

        // Twice the lemons cost twice as much.
        Assert.Equal([("Sal", 3m, 90L), ("Limão", 20m, 1000L)], mudado.Itens.Select(i => (i.Insumo, i.Quantidade, i.ValorTotalCentavos!.Value)));
        Assert.Equal(["pedido-compra:criar", "pedido-compra:enviar", "pedido-compra:alterar"], await AcoesAsync(enviado.Id));

        // Whoever still looks at the old version neither sends, changes nor receives by it.
        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(enviado.Id, "/envio"), tokens.Estoquista, new { versao = 1 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await AssertErrorAsync(client, HttpMethod.Put, DoPedido(enviado.Id), tokens.Estoquista, new { versao = 1, itens = new[] { ItemPedido(limao.Id, 1) } }, HttpStatusCode.Conflict, "versao-desatualizada");
        await EnviarAsync(client, tokens.Estoquista, mudado);
        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(enviado.Id), tokens.Estoquista, ChegouUm(versao: 1), HttpStatusCode.Conflict, "versao-desatualizada");

        // The supplier has a version of it: it is cancelled with a reason, not thrown away.
        var deNovo = await AlterarPedidoAsync(client, tokens.Estoquista, enviado.Id, new { versao = 2, itens = new[] { ItemPedido(limao.Id, 1) } });
        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(enviado.Id, "/descarte"), tokens.Estoquista, new { versao = deNovo.Versao }, HttpStatusCode.Conflict, "situacao-nao-permite");
        Assert.Equal("cancelada", (await AcaoAsync(client, tokens.Dono, Cancelamento(enviado.Id), new { motivo = "Desistimos" })).Situacao);
    }

    [Fact]
    public async Task Of_a_change_and_a_receipt_at_the_same_time_one_wins_and_the_other_is_a_conflict()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });

        for (var vez = 0; vez < 6; vez++)
        {
            var pedido = await EnviarAsync(client, tokens.Estoquista, await PedirAsync(client, tokens.Estoquista, Pedir(fornecedor.Id, ItemPedido(limao.Id, 10, null, 500))));
            var alterar = SendAsync(client, HttpMethod.Put, DoPedido(pedido.Id), tokens.Estoquista, new { versao = 1, itens = new[] { ItemPedido(limao.Id, 30, null, 1500) } });
            var receber = SendAsync(client, HttpMethod.Post, Recebimentos(pedido.Id), tokens.Estoquista, ChegouUm(versao: 1));
            using var alterou = await alterar;
            using var recebeu = await receber;

            var ganhou = alterou.StatusCode == HttpStatusCode.OK;
            Assert.Equal(ganhou ? HttpStatusCode.Conflict : HttpStatusCode.OK, recebeu.StatusCode);
            Assert.Equal(ganhou ? HttpStatusCode.OK : HttpStatusCode.Conflict, alterou.StatusCode);
            var depois = (await ListaDeComprasAsync(client, tokens.Estoquista)).Compras.Single(c => c.Id == pedido.Id);
            Assert.Equal(ganhou ? ("rascunho", 30m, 0L) : ("parcial", 10m, 50L), (depois.Situacao, depois.Itens[0].Quantidade, depois.RecebidoCentavos!.Value));
        }

        // Two people changing the same version: one of them.
        var disputado = await PedirAsync(client, tokens.Estoquista, Pedir(fornecedor.Id, ItemPedido(limao.Id, 10, null, 500)));
        var respostas = await Task.WhenAll(Enumerable.Range(1, 4).Select(n => SendAsync(client, HttpMethod.Put, DoPedido(disputado.Id), tokens.Estoquista, new { versao = 1, itens = new[] { ItemPedido(limao.Id, 100 + n) } })));
        Assert.Equal((1, 3), (respostas.Count(r => r.StatusCode == HttpStatusCode.OK), respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict)));
        foreach (var r in respostas)
        {
            r.Dispose();
        }
    }

    [Fact]
    public async Task A_line_without_a_value_takes_the_last_price_and_one_never_bought_asks_for_it_on_arrival()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var agua = await CreateAsync(client, tokens.Estoquista, ComCaixa("Água"));
        var novo = await CreateAsync(client, tokens.Estoquista, Novo("Novidade"));
        var alvorada = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var outro = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Outro" });
        await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = alvorada.Id, chave = Guid.NewGuid(), itens = new[] { ItemPedido(agua.Id, 1, "Caixa", 1200) } });
        await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = outro.Id, chave = Guid.NewGuid(), itens = new[] { ItemPedido(agua.Id, 1, "Caixa", 6000) } });

        // R$ 1,00 each at this supplier, though the last one paid was R$ 5,00 at another.
        var pedido = await PedirAsync(client, tokens.Estoquista, Pedir(alvorada.Id, ItemPedido(agua.Id, 2, "Fardo"), ItemPedido(novo.Id, 5)));
        Assert.Equal([(4800L, false), (0L, true)], pedido.Itens.Select(i => (i.ValorTotalCentavos!.Value, i.SemPreco)));

        await EnviarAsync(client, tokens.Estoquista, pedido);
        await AssertErrorAsync(client, HttpMethod.Post, Recebimentos(pedido.Id), tokens.Estoquista, new { chave = Guid.NewGuid(), itens = new[] { new { linha = 2, quantidade = 5m } } }, HttpStatusCode.BadRequest, "valor-nao-informado");
        var recebida = await AcaoAsync(client, tokens.Estoquista, Recebimentos(pedido.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 2m, valorTotalCentavos = (long?)null }, new { linha = 2, quantidade = 5m, valorTotalCentavos = (long?)1500 } } });
        Assert.Equal(("recebida", 6300L), (recebida.Situacao, recebida.RecebidoCentavos!.Value));
    }

    [Fact]
    public async Task A_draft_counts_as_ordered_but_is_told_apart_and_throwing_it_away_brings_the_need_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var agua = await CreateAsync(client, tokens.Estoquista, ComCaixa("Água"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { agua.Id } });
        await MinimoAsync(client, tokens.Estoquista, agua.Id, 10);
        var pedido = await PedirAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), itens = new[] { ItemPedido(agua.Id, 2, "Caixa") } });

        var lista = await APedirAsync(client, tokens.Estoquista);
        Assert.Empty(lista.Fornecedores);
        Assert.Equal((pedido.Id, true), Assert.Single(Assert.Single(lista.JaPedidos).AChegar) is var c ? (c.CompraId, c.Rascunho) : default);

        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(pedido.Id, "/descarte"), tokens.Estoquista, new { versao = 9 }, HttpStatusCode.Conflict, "versao-desatualizada");
        var descartado = await AcaoAsync(client, tokens.Estoquista, DoPedido(pedido.Id, "/descarte"), new { versao = 1 });
        Assert.Equal("cancelada", descartado.Situacao);
        Assert.Equal("cancelada", (await AcaoAsync(client, tokens.Estoquista, DoPedido(pedido.Id, "/descarte"), new { versao = 1 })).Situacao);
        Assert.Single((await APedirAsync(client, tokens.Estoquista)).Fornecedores);
        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(pedido.Id, "/envio"), tokens.Estoquista, new { versao = 1 }, HttpStatusCode.Conflict, "situacao-nao-permite");
        Assert.Equal(["pedido-compra:criar", "pedido-compra:descartar"], await AcoesAsync(pedido.Id));
    }

    [Fact]
    public async Task A_scheduled_purchase_that_is_not_an_order_stays_as_it_was()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var agendada = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor.Id, limao.Id, 10m, 0));

        Assert.Equal(("aguardando", null, null, false), (agendada.Situacao, agendada.Pedido, agendada.EnviadoEm, agendada.Itens[0].SemPreco));
        foreach (var passo in new[] { "/envio", "/confirmacao", "/descarte" })
        {
            await AssertErrorAsync(client, HttpMethod.Post, DoPedido(agendada.Id, passo), tokens.Estoquista, new { versao = 1 }, HttpStatusCode.Conflict, "situacao-nao-permite");
        }

        await AssertErrorAsync(client, HttpMethod.Put, DoPedido(agendada.Id), tokens.Estoquista, new { versao = 1, itens = new[] { ItemPedido(limao.Id, 1) } }, HttpStatusCode.Conflict, "situacao-nao-permite");
        Assert.Equal("parcial", (await AcaoAsync(client, tokens.Estoquista, Recebimentos(agendada.Id), ChegouUm())).Situacao);

        // The database itself keeps the lines of what is not a draft.
        await Assert.ThrowsAnyAsync<Exception>(() => AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "DELETE FROM compra_itens")));
    }

    [Fact]
    public async Task An_order_with_bad_contents_is_refused_without_any_effect()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var inativo = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Parado" });
        var pedido = await PedirAsync(client, tokens.Estoquista, Pedir(fornecedor.Id, ItemPedido(limao.Id, 10, null, 500)));
        var doInativo = await PedirAsync(client, tokens.Estoquista, Pedir(inativo.Id, ItemPedido(limao.Id, 10, null, 500)));
        using (var desativar = await SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{inativo.Id}", tokens.Estoquista, new { nome = "Parado", ativo = false, versao = 1 }))
        {
            Assert.Equal(HttpStatusCode.OK, desativar.StatusCode);
        }

        foreach (var itens in new object[][] { [], [ItemPedido(limao.Id, 0)], [ItemPedido(limao.Id, 1, "Caixa")], [ItemPedido(limao.Id, 1, null, -1)], [ItemPedido(Guid.NewGuid(), 1)], [.. Enumerable.Repeat(ItemPedido(limao.Id, 1), 101)] })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Pedidos, tokens.Estoquista, Pedir(fornecedor.Id, itens), HttpStatusCode.BadRequest, "invalido");
            await AssertErrorAsync(client, HttpMethod.Put, DoPedido(pedido.Id), tokens.Estoquista, new { versao = 1, itens }, HttpStatusCode.BadRequest, "invalido");
        }

        await AssertErrorAsync(client, HttpMethod.Put, DoPedido(pedido.Id), tokens.Estoquista, new { versao = 1, previstoPara = "1999-01-01T00:00:00Z", itens = new[] { ItemPedido(limao.Id, 1) } }, HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(client, HttpMethod.Post, Pedidos, tokens.Estoquista, Pedir(inativo.Id, ItemPedido(limao.Id, 1)), HttpStatusCode.Conflict, "fornecedor-inativo");
        await AssertErrorAsync(client, HttpMethod.Post, DoPedido(doInativo.Id, "/envio"), tokens.Estoquista, new { versao = 1 }, HttpStatusCode.Conflict, "fornecedor-inativo");
        Assert.Equal(2, (await ListaDeComprasAsync(client, tokens.Estoquista)).Compras.Count);
        Assert.Equal(["pedido-compra:criar"], await AcoesAsync(pedido.Id));
    }

    [Fact]
    public async Task Orders_need_session_and_permission_hide_prices_and_stay_in_their_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada" });
        var pedido = await PedirAsync(client, tokens.Estoquista, Pedir(fornecedor.Id, ItemPedido(limao.Id, 10, null, 500)));
        var rotas = new (HttpMethod Method, string Path, object Body)[]
        {
            (HttpMethod.Post, Pedidos, Pedir(fornecedor.Id, ItemPedido(limao.Id, 1))),
            (HttpMethod.Put, DoPedido(pedido.Id), new { versao = 1, itens = new[] { ItemPedido(limao.Id, 1) } }),
            (HttpMethod.Post, DoPedido(pedido.Id, "/descarte"), new { versao = 1 }),
            (HttpMethod.Post, DoPedido(pedido.Id, "/envio"), new { versao = 1 }),
            (HttpMethod.Post, DoPedido(pedido.Id, "/confirmacao"), new { versao = 1 }),
        };

        // Buying is not enough to write an order, nor is writing one to send it.
        var soCompra = await PerfilAsync(api, Garcom, "So compra", "fornecedor:ver", "compra:criar", "compra:receber");
        var soEscreve = await PerfilAsync(api, "So escreve", "fornecedor:ver", "pedido-compra:criar");
        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var negado = await SendAsync(client, method, path, soCompra, body);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            await AssertErrorAsync(client, method, path, tokens.DonoB, body, HttpStatusCode.NotFound, "nao-encontrado");
        }

        foreach (var (method, path, body) in rotas[3..])
        {
            using var negado = await SendAsync(client, method, path, soEscreve, body);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        var semPreco = await AlterarPedidoAsync(client, soEscreve, pedido.Id, new { versao = 1, itens = new[] { ItemPedido(limao.Id, 20) } });
        Assert.Equal((null, null, false), (semPreco.TotalCentavos, semPreco.Itens[0].ValorTotalCentavos, semPreco.Itens[0].SemPreco));
        Assert.Equal(1000, Assert.Single((await ListaDeComprasAsync(client, tokens.Dono)).Compras).TotalCentavos);
    }
}
