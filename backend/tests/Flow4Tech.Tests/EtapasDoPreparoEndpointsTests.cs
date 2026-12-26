using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0326: the steps people give to an order and to an item, through the real routes (same fixture as the comandas: real PostgreSQL, application credential with RLS). Covers the whole way and back, mixed
/// orders, two simultaneous touches, a repeated action, short steps, each permission, another organization, the audit and the append-only history.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record EtapaErroBody(string Codigo, string? EtapaAtual);

    private static Task<HttpResponseMessage> EtapaAsync(HttpClient client, string? token, string alvo, string acao, string de, Guid? acaoId = null) =>
        SendAsync(client, HttpMethod.Post, $"/cozinha/{alvo}/{acao}", token, new { acaoId = acaoId ?? Guid.CreateVersion7(), de });

    private static async Task<PedidoDaFilaBody> MudarAsync(HttpClient client, string token, string alvo, string acao, string de, Guid? acaoId = null) =>
        await BodyAsync<PedidoDaFilaBody>(await EtapaAsync(client, token, alvo, acao, de, acaoId), HttpStatusCode.OK);

    private static async Task EtapaRecusadaAsync(HttpClient client, string token, string alvo, string acao, string de, HttpStatusCode status, string codigo, string? atual = null, Guid? acaoId = null)
    {
        using var r = await EtapaAsync(client, token, alvo, acao, de, acaoId);
        Assert.Equal((status, new EtapaErroBody(codigo, atual)), (r.StatusCode, (await r.Content.ReadFromJsonAsync<EtapaErroBody>())!));
    }

    /// <summary>One order of the kitchen with two dishes.</summary>
    private async Task<(Preparo P, PedidoDaFilaBody Pedido, RodadaBody Rodada)> PedidoDeDoisPratosAsync(Api api, HttpClient client)
    {
        var p = await PrepararCozinhaAsync(api, client);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        return (p, (await FilaAsync(client, p.T.Dono)).Pedidos.Single(), rodada);
    }

    [Fact]
    public async Task An_order_goes_all_the_way_and_back_and_leaves_the_queue_when_delivered()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, _) = await PedidoDeDoisPratosAsync(api, client);
        var alvo = $"pedidos/{pedido.Id:D}";

        var comecado = await MudarAsync(client, p.T.Dono, alvo, "comecar", "novo");
        Assert.True(comecado.Versao > pedido.Versao);
        Assert.All(comecado.Itens, i => Assert.Equal("em-preparo", i.Etapa));
        Assert.All((await MudarAsync(client, p.T.Dono, alvo, "voltar", "em-preparo")).Itens, i => Assert.Equal("novo", i.Etapa));
        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "pronto", "novo", HttpStatusCode.Conflict, "nao-permitida", "novo");
        await MudarAsync(client, p.T.Dono, alvo, "comecar", "novo");
        Assert.All((await MudarAsync(client, p.T.Dono, alvo, "pronto", "em-preparo")).Itens, i => Assert.Equal("pronto", i.Etapa));
        Assert.Single((await FilaAsync(client, p.T.Dono)).Pedidos);
        await MudarAsync(client, p.T.Dono, alvo, "entregue", "pronto");
        Assert.Empty((await FilaAsync(client, p.T.Dono)).Pedidos);

        // Delivered by mistake: it can come back for five minutes.
        await MudarAsync(client, p.T.Dono, alvo, "voltar", "entregue");
        Assert.Single((await FilaAsync(client, p.T.Dono)).Pedidos);
        await MudarAsync(client, p.T.Dono, alvo, "entregue", "pronto");
        await SqlAsync(OrgA, UnitA, "UPDATE itens_de_preparo SET etapa_em = now() - interval '6 minutes'");
        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "voltar", "entregue", HttpStatusCode.Conflict, "nao-permitida", "entregue");

        Assert.Equal(
            ["em-preparo", "novo", "em-preparo", "pronto", "entregue", "pronto", "entregue"],
            await QueryAsync(OrgA, UnitA, "SELECT depois->>'etapa' FROM auditoria_registros WHERE acao = 'preparo:etapa-mudar' AND resultado = 'sucesso' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Equal(14L, await CountAsync("transicoes_de_preparo"));
        Assert.Equal([true], await QueryAsync(OrgA, UnitA, "SELECT DISTINCT iniciado_em <= pronto_em AND pronto_em <= entregue_em FROM itens_de_preparo", r => r.GetBoolean(0)));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => SqlAsync(OrgA, UnitA, "UPDATE transicoes_de_preparo SET para = 'novo'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => SqlAsync(OrgA, UnitA, "DELETE FROM transicoes_de_preparo"));
    }

    [Fact]
    public async Task An_item_moves_alone_and_the_order_follows_the_one_furthest_behind()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var (primeiro, segundo) = (rodada.Itens[0].Id, rodada.Itens[1].Id);

        await MudarAsync(client, p.T.Dono, $"itens/{primeiro:D}", "comecar", "novo");
        Assert.Equal(["em-preparo", "novo"], (await FilaAsync(client, p.T.Dono)).Pedidos.Single().Itens.Select(i => i.Etapa));
        // The order is still "novo": moving it starts only the item that was behind.
        await EtapaRecusadaAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "pronto", "em-preparo", HttpStatusCode.Conflict, "etapa-mudou", "novo");
        await MudarAsync(client, p.T.Dono, $"itens/{primeiro:D}", "pronto", "em-preparo");
        Assert.Equal(["pronto", "em-preparo"], (await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "comecar", "novo")).Itens.Select(i => i.Etapa));

        // The comanda cancels the one in preparation: only the other one is left to deliver.
        using var cancelar = await CancelAsync(client, p.T.Garcom, pedido.ComandaId, segundo, await VersionOfAsync(pedido.ComandaId), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        await EtapaRecusadaAsync(client, p.T.Dono, $"itens/{segundo:D}", "pronto", "em-preparo", HttpStatusCode.Conflict, "etapa-mudou", "cancelado");
        Assert.Equal(["entregue", "cancelado"], (await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "entregue", "pronto")).Itens.Select(i => i.Etapa));
        // It stays until the station acknowledges the cancellation.
        Assert.Single((await FilaAsync(client, p.T.Dono)).Pedidos);
    }

    [Fact]
    public async Task A_cancelled_item_stays_until_the_station_says_it_saw_it_once_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var (primeiro, segundo) = (rodada.Itens[0].Id, rodada.Itens[1].Id);
        async Task<HttpResponseMessage> CienteAsync(string? token, Guid item) => await SendAsync(client, HttpMethod.Post, $"/cozinha/itens/{item:D}/ciente", token);

        // Not cancelled: there is nothing to have seen.
        using (var cedo = await CienteAsync(p.T.Dono, primeiro))
        {
            Assert.Equal((HttpStatusCode.Conflict, new EtapaErroBody("nao-permitida", "novo")), (cedo.StatusCode, (await cedo.Content.ReadFromJsonAsync<EtapaErroBody>())!));
        }

        foreach (var item in new[] { primeiro, segundo })
        {
            using var cancelar = await CancelAsync(client, p.T.Garcom, pedido.ComandaId, item, await VersionOfAsync(pedido.ComandaId), "cliente-desistiu");
            Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        }

        await EntregarParaACozinhaAsync(api);
        Assert.All((await FilaAsync(client, p.T.Dono)).Pedidos.Single().Itens, i => Assert.Equal(("cancelado", false), (i.Etapa, i.Ciente)));

        // Who does not see the queue may not say it; another organization has no such item.
        using (var mudo = await CienteAsync(p.T.Mudo, primeiro))
        {
            Assert.Equal(HttpStatusCode.Forbidden, mudo.StatusCode);
        }

        using (var fora = await CienteAsync(p.T.DonoB, primeiro))
        {
            Assert.Equal(HttpStatusCode.NotFound, fora.StatusCode);
        }

        // Seeing the queue is enough.
        var soVe = await GivePermissionsAsync(api, Mudo, "So ve a fila", [new(RuleEffect.Allow, "cozinha:ver-fila")]);
        var visto = await BodyAsync<PedidoDaFilaBody>(await CienteAsync(soVe, primeiro), HttpStatusCode.OK);
        Assert.Equal([true, false], visto.Itens.Select(i => i.Ciente));
        Assert.Single((await FilaAsync(client, p.T.Dono)).Pedidos);

        var vezes = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ => await BodyAsync<PedidoDaFilaBody>(await CienteAsync(p.T.Dono, segundo), HttpStatusCode.OK)));
        Assert.Single(vezes.Select(v => v.Versao).Distinct());
        Assert.Empty((await FilaAsync(client, p.T.Dono)).Pedidos);
        Assert.Equal(
            [primeiro.ToString("D"), segundo.ToString("D")],
            await QueryAsync(OrgA, UnitA, "SELECT depois->>'itemId' FROM auditoria_registros WHERE acao = 'preparo:cancelamento-ciente' AND resultado = 'sucesso' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task An_order_sent_again_goes_to_the_top_marked_once_per_request_and_only_while_there_is_something_to_prepare()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, primeiro, _) = await PedidoDeDoisPratosAsync(api, client);
        var outra = await OpenAsync(client, p.T.Garcom);
        _ = await RodadaAsync(client, p.T.Garcom, outra.Id, outra.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var segundo = (await FilaAsync(client, p.T.Dono)).Pedidos[1];
        async Task<HttpResponseMessage> ReenviarAsync(string token, Guid pedido, Guid acaoId) => await SendAsync(client, HttpMethod.Post, $"/cozinha/pedidos/{pedido:D}/reenviar", token, new { acaoId });

        using (var semPermissao = await ReenviarAsync(p.T.Mudo, segundo.Id, Guid.CreateVersion7()))
        {
            Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        }

        using (var fora = await ReenviarAsync(p.T.DonoB, segundo.Id, Guid.CreateVersion7()))
        {
            Assert.Equal(HttpStatusCode.NotFound, fora.StatusCode);
        }

        await MudarAsync(client, p.T.Dono, $"pedidos/{segundo.Id:D}", "comecar", "novo");
        var acao = Guid.CreateVersion7();
        var vezes = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ => await BodyAsync<PedidoDaFilaBody>(await ReenviarAsync(p.T.Dono, segundo.Id, acao), HttpStatusCode.OK)));
        Assert.Single(vezes.Select(v => v.Versao).Distinct());
        Assert.NotNull(vezes[0].ReenviadoEm);
        Assert.Equal("em-preparo", vezes[0].Itens.Single().Etapa);
        Assert.Equal([segundo.Id, primeiro.Id], (await FilaAsync(client, p.T.Dono)).Pedidos.Select(o => o.Id));
        Assert.Equal(1L, await CountAsync("reenvios_de_preparo"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'preparo:pedido-reenviar' AND resultado = 'sucesso'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => SqlAsync(OrgA, UnitA, "DELETE FROM reenvios_de_preparo"));

        // The id belongs to that order; a new one sends it again; ready, there is nothing to send.
        using (var trocado = await ReenviarAsync(p.T.Dono, primeiro.Id, acao))
        {
            Assert.Equal(HttpStatusCode.BadRequest, trocado.StatusCode);
        }

        using (var vazio = await ReenviarAsync(p.T.Dono, primeiro.Id, Guid.Empty))
        {
            Assert.Equal(HttpStatusCode.BadRequest, vazio.StatusCode);
        }

        _ = await BodyAsync<PedidoDaFilaBody>(await ReenviarAsync(p.T.Dono, segundo.Id, Guid.CreateVersion7()), HttpStatusCode.OK);
        Assert.Equal(2L, await CountAsync("reenvios_de_preparo"));
        await MudarAsync(client, p.T.Dono, $"pedidos/{segundo.Id:D}", "pronto", "em-preparo");
        using var pronto = await ReenviarAsync(p.T.Dono, segundo.Id, Guid.CreateVersion7());
        Assert.Equal((HttpStatusCode.Conflict, new EtapaErroBody("nao-permitida", "pronto")), (pronto.StatusCode, (await pronto.Content.ReadFromJsonAsync<EtapaErroBody>())!));
    }

    [Fact]
    public async Task Of_two_simultaneous_touches_one_wins_and_repeating_an_action_does_not_repeat_its_effect()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var alvo = $"pedidos/{pedido.Id:D}";

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => EtapaAsync(client, p.T.Dono, alvo, "comecar", "novo")));
        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        foreach (var perdeu in respostas.Where(r => r.StatusCode != HttpStatusCode.OK))
        {
            Assert.Equal((HttpStatusCode.Conflict, new EtapaErroBody("etapa-mudou", "em-preparo")), (perdeu.StatusCode, (await perdeu.Content.ReadFromJsonAsync<EtapaErroBody>())!));
        }

        foreach (var r in respostas)
        {
            r.Dispose();
        }

        // The same action sent again (the answer was lost), also at once: one effect, the same answer.
        var acao = Guid.CreateVersion7();
        var iguais = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => MudarAsync(client, p.T.Dono, alvo, "pronto", "em-preparo", acao)));
        Assert.Single(iguais.Select(i => i.Versao).Distinct());
        await MudarAsync(client, p.T.Dono, alvo, "voltar", "pronto");
        Assert.All((await MudarAsync(client, p.T.Dono, alvo, "pronto", "em-preparo", acao)).Itens, i => Assert.Equal("em-preparo", i.Etapa));
        Assert.Equal(2L, await CountAsync($"transicoes_de_preparo WHERE acao_id = '{acao:D}'"));
        // The id of an action belongs to it: another target or another action with it is refused.
        await EtapaRecusadaAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "pronto", "em-preparo", HttpStatusCode.BadRequest, "invalido", acaoId: acao);
        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "voltar", "em-preparo", HttpStatusCode.BadRequest, "invalido", acaoId: acao);
        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "pronto", "em-preparo", HttpStatusCode.BadRequest, "invalido", acaoId: Guid.Empty);
        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "pronto", "assado", HttpStatusCode.BadRequest, "invalido");
    }

    [Fact]
    public async Task With_the_short_steps_an_order_goes_from_new_to_ready()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, _) = await PedidoDeDoisPratosAsync(api, client);
        await SetOptionAsync(client, p.T.Dono, "cozinha.etapas", "curta");
        var alvo = $"pedidos/{pedido.Id:D}";

        await EtapaRecusadaAsync(client, p.T.Dono, alvo, "comecar", "novo", HttpStatusCode.Conflict, "nao-permitida", "novo");
        Assert.All((await MudarAsync(client, p.T.Dono, alvo, "pronto", "novo")).Itens, i => Assert.Equal("pronto", i.Etapa));
        Assert.All((await MudarAsync(client, p.T.Dono, alvo, "voltar", "pronto")).Itens, i => Assert.Equal("novo", i.Etapa));
    }

    [Fact]
    public async Task Each_step_needs_its_permission_and_another_organization_finds_no_order()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var (p, pedido, rodada) = await PedidoDeDoisPratosAsync(api, client);
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "garcom");
        var garcom = await GivePermissionsAsync(api, Mudo, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]);

        async Task NegadoAsync(string token, string acao, string de)
        {
            foreach (var alvo in new[] { $"pedidos/{pedido.Id:D}", $"itens/{rodada.Itens[0].Id:D}" })
            {
                using var r = await EtapaAsync(client, token, alvo, acao, de);
                Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            }
        }

        await NegadoAsync(garcom, "comecar", "novo");
        await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "comecar", "novo");
        await NegadoAsync(garcom, "pronto", "em-preparo");
        await NegadoAsync(garcom, "voltar", "em-preparo");
        await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "pronto", "em-preparo");
        await NegadoAsync(garcom, "voltar", "pronto");
        // The waiter delivers, and takes back their own slip.
        await MudarAsync(client, garcom, $"pedidos/{pedido.Id:D}", "entregue", "pronto");
        await MudarAsync(client, garcom, $"pedidos/{pedido.Id:D}", "voltar", "entregue");

        using var semSessao = await EtapaAsync(client, null, $"pedidos/{pedido.Id:D}", "entregue", "pronto");
        Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        // An action id the other organization already used is a new one here: it takes effect, and nothing tells it was used.
        var acaoDeB = Guid.CreateVersion7();
        await SqlAsync(
            OrgB,
            UnitB,
            $"""
            WITH pedido AS (INSERT INTO pedidos_de_preparo (id, organizacao_id, unidade_id, comanda_id, rodada_id, enviado_em, versao)
                            VALUES (gen_random_uuid(), '{OrgB}', '{UnitB}', gen_random_uuid(), gen_random_uuid(), now(), 1) RETURNING id)
            INSERT INTO transicoes_de_preparo (id, organizacao_id, unidade_id, acao_id, acao, alvo_id, pedido_id, item_id, de, para, usuario_id, em)
            SELECT gen_random_uuid(), '{OrgB}', '{UnitB}', '{acaoDeB}', 'voltar', id, id, gen_random_uuid(), 'pronto', 'em-preparo', gen_random_uuid(), now() FROM pedido
            """);
        Assert.All((await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "voltar", "pronto", acaoDeB)).Itens, i => Assert.Equal("em-preparo", i.Etapa));
        await MudarAsync(client, p.T.Dono, $"pedidos/{pedido.Id:D}", "pronto", "em-preparo");

        await EtapaRecusadaAsync(client, p.T.DonoB, $"pedidos/{pedido.Id:D}", "entregue", "pronto", HttpStatusCode.NotFound, "nao-encontrado");
        await EtapaRecusadaAsync(client, p.T.DonoB, $"itens/{rodada.Itens[0].Id:D}", "entregue", "pronto", HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Single(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM transicoes_de_preparo", r => r.GetInt32(0)));
        Assert.Equal(["pronto", "pronto"], (await FilaAsync(client, p.T.Dono)).Pedidos.Single().Itens.Select(i => i.Etapa));
    }
}
