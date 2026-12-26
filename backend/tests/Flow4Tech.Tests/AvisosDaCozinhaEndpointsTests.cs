using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0329: what the waiter is told about the kitchen, and the refusal of an item, through the real routes, the real outbox and the real center of notices. Only the waiter of the comanda hears of it; a
/// notice stands exactly while its fact does; "acabou" takes the product off the menu of the unit only for who may.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record AvisoBody(Guid Id, string Tipo, string Natureza, string Titulo, string Texto, string? Link, bool Lida, bool Resolvida);

    private sealed record ContadoresBody(int Acoes, int Avisos);

    private sealed record SinoBody(ContadoresBody Contadores, List<AvisoBody> Itens);

    private static async Task<SinoBody> SinoAsync(HttpClient client, string token) => await BodyAsync<SinoBody>(await SendAsync(client, HttpMethod.Get, "/avisos", token), HttpStatusCode.OK);

    private static Task<HttpResponseMessage> RecusarAsync(HttpClient client, string? token, Guid item, string de, string? motivo, string? texto = null, Guid? acaoId = null) =>
        SendAsync(client, HttpMethod.Post, $"/cozinha/itens/{item:D}/recusar", token, new { acaoId = acaoId ?? Guid.CreateVersion7(), de, motivo, texto });

    private Task<string> PerfilDaCozinhaAsync(Api api)
    {
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "cozinha");
        return GivePermissionsAsync(api, Mudo, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]);
    }

    private static async Task<bool> AcabouAsync(HttpClient client, string token, Guid produto)
    {
        var produtos = await BodyAsync<List<ProdutoAcabouBody>>(await SendAsync(client, HttpMethod.Get, "/cardapio/produtos", token), HttpStatusCode.OK);
        return produtos.Single(p => p.Id == produto).AcabouNaUnidade;
    }

    private sealed record ProdutoAcabouBody(Guid Id, bool Indisponivel, bool AcabouNaUnidade);

    [Fact]
    public async Task A_ready_order_tells_only_its_waiter_until_it_is_delivered_or_taken_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var alvo = $"pedidos/{pedido.Id:D}";

        await MudarAsync(client, p.T.Dono, alvo, "comecar", "novo");
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "pronto", "em-preparo");
        Assert.Empty((await SinoAsync(client, p.T.Garcom)).Itens);
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[1].Id:D}", "pronto", "em-preparo");

        var sino = await SinoAsync(client, p.T.Garcom);
        var aviso = Assert.Single(sino.Itens);
        Assert.Equal(new ContadoresBody(0, 1), sino.Contadores);
        Assert.Equal(("cozinha.pedido-pronto", "aviso", $"/salao/comanda/{pedido.ComandaId:D}"), (aviso.Tipo, aviso.Natureza, aviso.Link));
        Assert.Equal($"Pedido pronto: comanda {pedido.ComandaNumero}", aviso.Titulo);
        Assert.EndsWith("1x Prato, 1x Prato", aviso.Texto, StringComparison.Ordinal);
        foreach (var outro in new[] { p.T.Garcom2, p.T.Supervisor, p.T.Dono })
        {
            Assert.Empty((await SinoAsync(client, outro)).Itens);
        }

        await MudarAsync(client, p.T.Dono, alvo, "entregue", "pronto");
        sino = await SinoAsync(client, p.T.Garcom);
        Assert.Equal((new ContadoresBody(0, 0), 0), (sino.Contadores, sino.Itens.Count));

        // Taken back and ready again: the waiter is told again, by the same notice.
        await MudarAsync(client, p.T.Dono, alvo, "voltar", "entregue");
        Assert.Equal(1, (await SinoAsync(client, p.T.Garcom)).Contadores.Avisos);
        await MudarAsync(client, p.T.Dono, alvo, "voltar", "pronto");
        Assert.Empty((await SinoAsync(client, p.T.Garcom)).Itens);
        Assert.Equal(1L, await CountAsync("avisos"));
    }

    [Fact]
    public async Task The_notice_goes_to_the_waiter_of_the_moment_and_the_last_cancellation_makes_the_rest_ready()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "comecar", "novo");
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "pronto", "em-preparo");
        await SqlAsync(OrgA, UnitA, $"UPDATE comandas SET garcom_id = '{Garcom2:D}' WHERE id = '{pedido.ComandaId:D}'");

        using var cancelar = await CancelAsync(client, p.T.Dono, pedido.ComandaId, rodada.Itens[1].Id, await VersionOfAsync(pedido.ComandaId), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);

        Assert.Equal("cozinha.pedido-pronto", Assert.Single((await SinoAsync(client, p.T.Garcom2)).Itens).Tipo);
        Assert.Empty((await SinoAsync(client, p.T.Garcom)).Itens);

        // The whole comanda is cancelled: nothing is left to fetch.
        using var resto = await CancelAsync(client, p.T.Dono, pedido.ComandaId, rodada.Itens[0].Id, await VersionOfAsync(pedido.ComandaId), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, resto.StatusCode);
        await EntregarParaACozinhaAsync(api);
        Assert.Empty((await SinoAsync(client, p.T.Garcom2)).Itens);
    }

    [Fact]
    public async Task A_refused_item_is_an_action_of_the_waiter_until_the_item_is_cancelled_or_the_kitchen_takes_it_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, _, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var cozinha = await PerfilDaCozinhaAsync(api);
        var item = rodada.Itens[0].Id;
        var acao = Guid.CreateVersion7();

        var recusado = await BodyAsync<PedidoDaFilaBody>(await RecusarAsync(client, cozinha, item, "novo", "outro", "  queimou  ", acao), HttpStatusCode.OK);
        Assert.Equal([("recusado", "outro", "queimou"), ("novo", null, null)], recusado.Itens.Select(i => (i.Etapa, i.MotivoDaRecusa, i.TextoDaRecusa)).ToArray());
        // The same touch again: one refusal, one Action.
        await BodyAsync<PedidoDaFilaBody>(await RecusarAsync(client, cozinha, item, "novo", "outro", "queimou", acao), HttpStatusCode.OK);
        var sino = await SinoAsync(client, p.T.Garcom);
        var aviso = Assert.Single(sino.Itens);
        Assert.Equal((new ContadoresBody(1, 0), "cozinha.item-recusado", "acao"), (sino.Contadores, aviso.Tipo, aviso.Natureza));
        Assert.EndsWith("1x Prato: queimou.", aviso.Texto, StringComparison.Ordinal);
        Assert.Empty((await SinoAsync(client, p.T.Garcom2)).Itens);
        Assert.False(await AcabouAsync(client, p.T.Dono, p.Prato.Id));

        await MudarAsync(client, cozinha, $"itens/{item:D}", "voltar", "recusado");
        Assert.Equal(new ContadoresBody(0, 0), (await SinoAsync(client, p.T.Garcom)).Contadores);

        await BodyAsync<PedidoDaFilaBody>(await RecusarAsync(client, cozinha, item, "novo", "problema"), HttpStatusCode.OK);
        Assert.Equal(new ContadoresBody(1, 0), (await SinoAsync(client, p.T.Garcom)).Contadores);
        var comanda = (await FilaAsync(client, p.T.Dono)).Pedidos.Single().ComandaId;
        using var cancelar = await CancelAsync(client, p.T.Garcom, comanda, item, await VersionOfAsync(comanda), "item-indisponivel");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(new ContadoresBody(0, 0), (await SinoAsync(client, p.T.Garcom)).Contadores);
        // The station refused it, so nobody has to tell the station.
        Assert.Equal([("cancelado", (bool?)true), ("novo", null)], (await FilaAsync(client, p.T.Dono)).Pedidos.Single().Itens.Select(i => (i.Etapa, i.Ciente)).ToArray());
        Assert.Equal(["outro", "problema"], await QueryAsync(OrgA, UnitA, "SELECT depois->>'motivo' FROM auditoria_registros WHERE acao = 'preparo:etapa-mudar' AND depois ? 'motivo' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task Refusing_because_it_ran_out_takes_the_product_off_the_menu_of_the_unit_only_for_who_may()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var semCardapio = await GivePermissionsAsync(api, Supervisor, "So prepara", [new(RuleEffect.Allow, "cozinha:ver-fila"), new(RuleEffect.Allow, "cozinha:marcar-pronto"), new(RuleEffect.Allow, "produto:ver")]);

        await BodyAsync<PedidoDaFilaBody>(await RecusarAsync(client, semCardapio, rodada.Itens[0].Id, "novo", "acabou"), HttpStatusCode.OK);
        Assert.False(await AcabouAsync(client, p.T.Dono, p.Prato.Id));

        var cozinha = await PerfilDaCozinhaAsync(api);
        await BodyAsync<PedidoDaFilaBody>(await RecusarAsync(client, cozinha, rodada.Itens[1].Id, "novo", "acabou"), HttpStatusCode.OK);
        Assert.True(await AcabouAsync(client, p.T.Dono, p.Prato.Id));
        Assert.Equal([UnitA], await QueryAsync(OrgA, UnitA, "SELECT unidade_id FROM produtos_acabou_na_unidade", r => r.GetGuid(0)));
        using (var lancar = await SendAsync(client, HttpMethod.Post, $"/comandas/{pedido.ComandaId:D}/rodadas", p.T.Garcom, new { rodadaId = NewRoundId(), versao = await VersionOfAsync(pedido.ComandaId), itens = new[] { new { produtoId = p.Prato.Id, quantidade = 1 } } }))
        {
            Assert.NotEqual(HttpStatusCode.Created, lancar.StatusCode);
        }

        // It is back: whoever may says so, once.
        var rota = $"/cardapio/produtos/{p.Prato.Id:D}/acabou";
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, rota, semCardapio, new { acabou = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Put, rota, p.T.DonoB, new { acabou = false })).StatusCode);
        Assert.True(await AcabouAsync(client, p.T.Dono, p.Prato.Id));
        for (var i = 0; i < 2; i++)
        {
            Assert.False((await BodyAsync<ProdutoAcabouBody>(await SendAsync(client, HttpMethod.Put, rota, cozinha, new { acabou = false }), HttpStatusCode.OK)).AcabouNaUnidade);
        }

        Assert.Equal(["true", "false"], await QueryAsync(OrgA, UnitA, "SELECT depois->>'acabouNaUnidade' FROM auditoria_registros WHERE acao = 'produto:acabou-na-unidade' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task A_refusal_needs_a_valid_reason_its_permission_and_an_item_that_is_still_to_be_made()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var item = rodada.Itens[0].Id;
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "garcom");
        var garcom = await GivePermissionsAsync(api, Mudo, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]);

        async Task RecusaAsync(string? token, string de, string? motivo, string? texto, HttpStatusCode status)
        {
            using var r = await RecusarAsync(client, token, item, de, motivo, texto);
            Assert.Equal(status, r.StatusCode);
        }

        await RecusaAsync(null, "novo", "acabou", null, HttpStatusCode.Unauthorized);
        await RecusaAsync(garcom, "novo", "acabou", null, HttpStatusCode.Forbidden);
        await RecusaAsync(p.T.DonoB, "novo", "acabou", null, HttpStatusCode.NotFound);
        await RecusaAsync(p.T.Dono, "novo", null, null, HttpStatusCode.BadRequest);
        await RecusaAsync(p.T.Dono, "novo", "preguica", null, HttpStatusCode.BadRequest);
        await RecusaAsync(p.T.Dono, "novo", "outro", "  ", HttpStatusCode.BadRequest);
        await RecusaAsync(p.T.Dono, "novo", "problema", new string('x', 201), HttpStatusCode.BadRequest);
        await RecusaAsync(p.T.Dono, "em-preparo", "acabou", null, HttpStatusCode.Conflict);
        await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "comecar", "novo");
        await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "pronto", "em-preparo");
        await RecusaAsync(p.T.Dono, "pronto", "acabou", null, HttpStatusCode.Conflict);
        Assert.Equal(0L, await CountAsync("transicoes_de_preparo WHERE acao = 'recusar'"));
        Assert.Equal(0L, await CountAsync("produtos_acabou_na_unidade"));
    }
}
