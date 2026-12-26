using System.Net;
using System.Text.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0325: the kitchen queue built from the comanda events, through the real routes and the real outbox (same fixture as the comandas: real PostgreSQL, application credential with RLS). Covers one order
/// per station, repeated delivery, transfer and merge before and after the kitchen read the round, undo, change and cancellation, the switch that turns the queue on, permissions and the stream.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record ItemDaFilaBody(Guid Id, string ProdutoNome, int Quantidade, List<string> Opcoes, string? Observacao, int? Assento, string Etapa, DateTimeOffset EtapaEm, bool Alterado, bool? Ciente, string? MotivoDaRecusa = null, string? TextoDaRecusa = null);

    private sealed record PedidoDaFilaBody(Guid Id, long Versao, Guid? PracaId, Guid ComandaId, int ComandaNumero, string ComandaIdentificacao, string? Mesa, Guid GarcomId, string GarcomNome, DateTimeOffset EnviadoEm, DateTimeOffset? ReenviadoEm, List<ItemDaFilaBody> Itens);

    private sealed record FilaBody(bool UsaFila, long Versao, int TempoAlvoMinutos, string Etapas, DateTimeOffset Agora, List<PracaBody> Pracas, List<PedidoDaFilaBody> Pedidos, bool TemMais);

    private sealed record Preparo(Tokens T, PracaBody Cozinha, PracaBody Bar, ProdutoBody Prato, ProdutoBody Chopp, ProdutoBody Agua);

    private static async Task<FilaBody> FilaAsync(HttpClient client, string token, Guid? praca = null) =>
        await BodyAsync<FilaBody>(await SendAsync(client, HttpMethod.Get, "/cozinha/fila" + (praca is { } p ? $"?pracaId={p:D}" : string.Empty), token), HttpStatusCode.OK);

    /// <summary>Delivers every comanda event, whether this call or the host's own worker takes it.</summary>
    private async Task EntregarParaACozinhaAsync(Api api)
    {
        for (var i = 0; i < 200; i++)
        {
            await EntregarAsync(api);
            if (await CountAsync("outbox_eventos WHERE tipo LIKE 'comanda.%' AND processado_em IS NULL") == 0)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("the comanda events were not delivered");
    }

    /// <summary>Two stations (kitchen is the default, the chopp goes to the bar, the water passes by neither) and the queue on.</summary>
    private async Task<Preparo> PrepararCozinhaAsync(Api api, HttpClient client, bool ligar = true)
    {
        var t = await SeedAsync(api);
        var cozinha = await CriarPracaAsync(client, t.Dono, "Cozinha");
        var bar = await CriarPracaAsync(client, t.Dono, "Bar");
        var prato = await CreateProductAsync(client, t.Dono, "PRATO", "Prato", 3000);
        var chopp = await CreateProductAsync(client, t.Dono, "CHOPP", "Chopp", 1000);
        var agua = await CreateProductAsync(client, t.Dono, "AGUA", "Agua", 500);
        await DestinoAsync(client, t.Dono, $"categorias/{chopp.CategoriaId:D}", new { modo = "praca", pracaId = bar.Id });
        await DestinoAsync(client, t.Dono, $"produtos/{agua.Id:D}", new { modo = "nao-passa" });
        if (ligar)
        {
            await SetOptionAsync(client, t.Dono, "cozinha.fila-de-preparo", "true");
        }

        return new Preparo(t, cozinha, bar, prato, chopp, agua);
    }

    private static async Task<RodadaBody> RodadaAsync(HttpClient client, string token, Guid comanda, int versao, params Guid[] produtos) =>
        await BodyAsync<RodadaBody>(
            await SendAsync(client, HttpMethod.Post, $"/comandas/{comanda:D}/rodadas", token, new { rodadaId = NewRoundId(), versao, itens = produtos.Select(p => new { produtoId = p, quantidade = 1, observacao = "sem gelo" }) }),
            HttpStatusCode.Created);

    [Fact]
    public async Task A_round_becomes_one_order_per_station_and_delivering_it_again_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var mesa = await CreateTableAsync(client, p.T.Dono, "12");
        var comanda = await OpenAsync(client, p.T.Garcom, new { mesaId = mesa.Id });
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Chopp.Id, p.Agua.Id, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);

        var fila = await FilaAsync(client, p.T.Dono);

        Assert.Equal((true, 15, "completa", false), (fila.UsaFila, fila.TempoAlvoMinutos, fila.Etapas, fila.TemMais));
        Assert.Equal(["Cozinha", "Bar"], fila.Pracas.Select(x => x.Nome));
        Assert.Equal(2, fila.Pedidos.Count);
        var naCozinha = fila.Pedidos.Single(x => x.PracaId == p.Cozinha.Id);
        var noBar = fila.Pedidos.Single(x => x.PracaId == p.Bar.Id);
        Assert.Equal((comanda.Id, comanda.Numero, "12", "12", Garcom, "Garcom", rodada.EnviadaEm), (naCozinha.ComandaId, naCozinha.ComandaNumero, naCozinha.ComandaIdentificacao, naCozinha.Mesa, naCozinha.GarcomId, naCozinha.GarcomNome, naCozinha.EnviadoEm));
        Assert.Equal([(rodada.Itens[0].Id, "Prato", 1, "sem gelo", "novo", false), (rodada.Itens[3].Id, "Prato", 1, "sem gelo", "novo", false)], naCozinha.Itens.Select(i => (i.Id, i.ProdutoNome, i.Quantidade, i.Observacao, i.Etapa, i.Alterado)).ToArray());
        Assert.Equal([rodada.Itens[1].Id], noBar.Itens.Select(i => i.Id));
        Assert.Equal([noBar.Id], (await FilaAsync(client, p.T.Dono, p.Bar.Id)).Pedidos.Select(x => x.Id));
        Assert.Equal([("entregue", true)], await QueryAsync(OrgA, UnitA, $"SELECT etapa, pedido_id IS NULL FROM itens_de_preparo WHERE item_id = '{rodada.Itens[2].Id:D}'", r => (r.GetString(0), r.GetBoolean(1))));

        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);

        var depois = await FilaAsync(client, p.T.Dono);
        Assert.Equal((fila.Versao, 4L, 2L), (depois.Versao, await CountAsync("itens_de_preparo"), await CountAsync("pedidos_de_preparo")));
        Assert.Equal(fila.Pedidos.Select(x => (x.Id, x.Versao)), depois.Pedidos.Select(x => (x.Id, x.Versao)));
    }

    [Fact]
    public async Task A_unit_without_the_queue_stores_nothing_and_turning_it_on_does_not_bring_old_rounds_in()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client, ligar: false);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var antiga = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        Assert.Equal((0L, 0L, false), (await CountAsync("itens_de_preparo"), await CountAsync("filas_de_preparo"), (await FilaAsync(client, p.T.Dono)).UsaFila));

        await SetOptionAsync(client, p.T.Dono, "cozinha.fila-de-preparo", "true");
        var nova = await RodadaAsync(client, p.T.Garcom, comanda.Id, antiga.ComandaVersao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);

        Assert.Equal([nova.Itens.Single().Id], (await FilaAsync(client, p.T.Dono)).Pedidos.SelectMany(x => x.Itens).Select(i => i.Id));
    }

    [Fact]
    public async Task Without_any_station_the_order_still_shows_with_no_station()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var prato = await CreateProductAsync(client, t.Dono, "PRATO", "Prato", 3000);
        await SetOptionAsync(client, t.Dono, "cozinha.fila-de-preparo", "true");
        var comanda = await OpenAsync(client, t.Garcom);
        await RodadaAsync(client, t.Garcom, comanda.Id, comanda.Versao, prato.Id, prato.Id);
        await EntregarParaACozinhaAsync(api);

        var pedido = Assert.Single((await FilaAsync(client, t.Dono)).Pedidos);

        Assert.Equal(((Guid?)null, 2), (pedido.PracaId, pedido.Itens.Count));
    }

    [Fact]
    public async Task Changing_undoing_and_cancelling_reach_the_order_and_what_had_started_waits_to_be_acknowledged()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var comanda = await OpenAsync(client, p.T.Dono);
        var primeira = await RodadaAsync(client, p.T.Dono, comanda.Id, comanda.Versao, p.Prato.Id, p.Prato.Id);
        var desfeita = await RodadaAsync(client, p.T.Dono, comanda.Id, primeira.ComandaVersao, p.Prato.Id);
        var comecada = await RodadaAsync(client, p.T.Dono, comanda.Id, desfeita.ComandaVersao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var antes = (await FilaAsync(client, p.T.Dono)).Versao;
        await SqlAsync(OrgA, UnitA, $"UPDATE itens_de_preparo SET etapa = 'em-preparo', iniciado_em = now() WHERE item_id = '{comecada.Itens.Single().Id:D}'");

        async Task<int> VersaoAsync() => await VersionOfAsync(comanda.Id);
        using var quantidade = await AlterItemAsync(client, p.T.Dono, comanda.Id, primeira.Itens[0].Id, await VersaoAsync(), 3, "sem gelo");
        using var nota = await AlterItemAsync(client, p.T.Dono, comanda.Id, primeira.Itens[1].Id, await VersaoAsync(), 1, "bem passado");
        using var desfazer = await UndoAsync(client, p.T.Dono, comanda.Id, desfeita.Id, await VersaoAsync());
        using var desfazerComecada = await UndoAsync(client, p.T.Dono, comanda.Id, comecada.Id, await VersaoAsync());
        Assert.All(new[] { quantidade, nota, desfazer, desfazerComecada }, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        await EntregarParaACozinhaAsync(api);

        var fila = await FilaAsync(client, p.T.Dono);
        Assert.True(fila.Versao > antes);
        Assert.Equal(
            [(primeira.Itens[0].Id, 3, "sem gelo", "novo", true, null), (primeira.Itens[1].Id, 1, "bem passado", "novo", true, null), (comecada.Itens.Single().Id, 1, "sem gelo", "cancelado", false, (bool?)false)],
            fila.Pedidos.SelectMany(x => x.Itens).Select(i => (i.Id, i.Quantidade, i.Observacao, i.Etapa, i.Alterado, i.Ciente)).ToArray());
        Assert.Equal(0L, await CountAsync($"itens_de_preparo WHERE item_id = '{desfeita.Itens.Single().Id:D}'"));

        using var cancelar = await CancelAsync(client, p.T.Dono, comanda.Id, primeira.Itens[0].Id, await VersaoAsync(), "cliente-desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(["cancelado", "novo"], (await FilaAsync(client, p.T.Dono)).Pedidos[0].Itens.Select(i => i.Etapa));
        using var inteira = await CancelComandaAsync(client, p.T.Dono, comanda.Id, await VersaoAsync());
        Assert.Equal(HttpStatusCode.OK, inteira.StatusCode);
        await EntregarParaACozinhaAsync(api);

        Assert.All((await FilaAsync(client, p.T.Dono)).Pedidos.SelectMany(x => x.Itens), i => Assert.Equal(("cancelado", (bool?)false), (i.Etapa, i.Ciente)));
        // Acknowledged: the cancelled items leave the queue.
        await SqlAsync(OrgA, UnitA, "UPDATE itens_de_preparo SET ciente = true WHERE etapa = 'cancelado'");
        Assert.Empty((await FilaAsync(client, p.T.Dono)).Pedidos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_transfer_and_a_merge_keep_every_item_once_whether_or_not_the_kitchen_had_read_the_rounds(bool leuAntes)
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var x = await OpenAsync(client, p.T.Dono);
        var y = await OpenAsync(client, p.T.Dono);
        var rodada = await RodadaAsync(client, p.T.Dono, x.Id, x.Versao, p.Prato.Id, p.Prato.Id, p.Chopp.Id, p.Agua.Id);
        if (leuAntes)
        {
            await EntregarParaACozinhaAsync(api);
        }

        var ids = rodada.Itens.Select(i => i.Id).ToList();
        var pedidosAntes = leuAntes ? (await FilaAsync(client, p.T.Dono)).Pedidos.Select(q => q.Id).ToList() : [];

        // One dish and the water go to Y: the order of the kitchen splits in two.
        await BodyAsync<MovimentoBody>(await TransferAsync(client, p.T.Dono, x.Id, rodada.ComandaVersao, y.Id, y.Versao, ids[0], ids[3]), HttpStatusCode.OK);
        if (leuAntes)
        {
            await EntregarParaACozinhaAsync(api);
            Assert.Equal(
                new[] { (x.Id, (Guid?)p.Cozinha.Id, ids[1]), (x.Id, p.Bar.Id, ids[2]), (y.Id, p.Cozinha.Id, ids[0]) }.Order(),
                (await FilaAsync(client, p.T.Dono)).Pedidos.Select(q => (q.ComandaId, q.PracaId, q.Itens.Single().Id)).Order());
        }

        // Then X joins Y: everything is in Y, still one line per item.
        await BodyAsync<MovimentoBody>(await MergeAsync(client, p.T.Dono, y.Id, await VersionOfAsync(y.Id), x.Id, await VersionOfAsync(x.Id)), HttpStatusCode.OK);
        await EntregarParaACozinhaAsync(api);

        var fila = await FilaAsync(client, p.T.Dono);
        Assert.All(fila.Pedidos, q => Assert.Equal((y.Id, y.Numero), (q.ComandaId, q.ComandaNumero)));
        Assert.Equal(new[] { (ids[0], (Guid?)p.Cozinha.Id), (ids[1], p.Cozinha.Id), (ids[2], p.Bar.Id) }.Order(), fila.Pedidos.SelectMany(q => q.Itens.Select(i => (i.Id, q.PracaId))).Order());
        Assert.All(fila.Pedidos.SelectMany(q => q.Itens), i => Assert.Equal(("novo", false), (i.Etapa, i.Alterado)));
        Assert.Equal((4L, 4L), (await CountAsync("itens_de_preparo"), await CountAsync($"itens_de_preparo WHERE comanda_id = '{y.Id:D}'")));
        if (leuAntes)
        {
            // What moved together kept its order: the station sees the same card with another comanda on it.
            Assert.Subset(fila.Pedidos.Select(q => q.Id).ToHashSet(), pedidosAntes.ToHashSet());
        }

        // The events in the opposite order, and again, end in the same place.
        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL, ocorrido_em = now() - (ocorrido_em - timestamptz '2020-01-01') WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(fila.Versao, (await FilaAsync(client, p.T.Dono)).Versao);
    }

    [Fact]
    public async Task Moving_the_comanda_to_another_table_tells_the_stations_and_a_new_name_or_waiter_is_always_the_current_one()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var (de, para) = (await CreateTableAsync(client, p.T.Dono, "1"), await CreateTableAsync(client, p.T.Dono, "2"));
        var comanda = await OpenAsync(client, p.T.Dono, new { mesaId = de.Id });
        await RodadaAsync(client, p.T.Dono, comanda.Id, comanda.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var antes = (await FilaAsync(client, p.T.Dono)).Pedidos.Single();

        using var trocar = await SendAsync(client, HttpMethod.Post, $"/comandas/{comanda.Id:D}/trocar-mesa", p.T.Dono, new { mesaId = para.Id, versao = await VersionOfAsync(comanda.Id) });
        Assert.Equal(HttpStatusCode.OK, trocar.StatusCode);
        await EntregarParaACozinhaAsync(api);
        using var garcom = await ChangeWaiterAsync(client, p.T.Dono, comanda.Id, await VersionOfAsync(comanda.Id), Garcom);
        using var nome = await RenameAsync(client, p.T.Dono, comanda.Id, await VersionOfAsync(comanda.Id), "Aniversario");
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (garcom.StatusCode, nome.StatusCode));

        var depois = (await FilaAsync(client, p.T.Dono)).Pedidos.Single();

        Assert.True(depois.Versao > antes.Versao);
        Assert.Equal((antes.Id, "2", "Aniversario", Garcom), (depois.Id, depois.Mesa, depois.ComandaIdentificacao, depois.GarcomId));
    }

    [Fact]
    public async Task The_queue_needs_its_permission_shows_no_money_and_belongs_to_one_unit_of_one_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var comanda = await OpenAsync(client, p.T.Garcom);
        await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        // The ready-made profile of the kitchen sees the queue and nothing of the comandas.
        var modelo = ModelosDePerfil.Todos.Single(m => m.Chave == "cozinha");
        var daCozinha = await GivePermissionsAsync(api, Mudo, modelo.Nome, [.. ModelosDePerfil.Regras(modelo)]);

        Assert.Single((await FilaAsync(client, daCozinha)).Pedidos);
        using var comandas = await SendAsync(client, HttpMethod.Get, "/comandas", daCozinha);
        Assert.Equal(HttpStatusCode.Forbidden, comandas.StatusCode);
        foreach (var rota in new[] { "/cozinha/fila", "/cozinha/fluxo" })
        {
            using var semPermissao = await SendAsync(client, HttpMethod.Get, rota, p.T.Supervisor);
            using var semSessao = await SendAsync(client, HttpMethod.Get, rota, null);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (semPermissao.StatusCode, semSessao.StatusCode));
        }

        using var resposta = await SendAsync(client, HttpMethod.Get, "/cozinha/fila", daCozinha);
        var texto = await resposta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("entavos", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("preco", texto, StringComparison.OrdinalIgnoreCase);

        var deB = await FilaAsync(client, p.T.DonoB);
        Assert.Equal((0L, false), (deB.Versao, deB.UsaFila));
        Assert.Empty(deB.Pedidos);
        Assert.Empty((await FilaAsync(client, p.T.DonoB, p.Cozinha.Id)).Pedidos);
        Assert.Empty(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM itens_de_preparo UNION ALL SELECT 1 FROM pedidos_de_preparo UNION ALL SELECT 1 FROM filas_de_preparo", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync(OrgA, UnitA, "SELECT conrelid::regclass::text FROM pg_constraint WHERE contype = 'f' AND conrelid IN ('itens_de_preparo'::regclass, 'pedidos_de_preparo'::regclass) AND confrelid IN ('comandas'::regclass, 'rodadas'::regclass, 'itens_comanda'::regclass)", r => r.GetString(0)));
    }

    [Fact]
    public async Task The_stream_starts_with_what_is_on_the_queue_and_tells_each_order_that_changes_for_its_station()
    {
        await using var api = StreamApi();
        using var client = api.CreateClient();
        var p = await PrepararCozinhaAsync(api, client);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var primeira = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var fila = await FilaAsync(client, p.T.Dono);

        using var tudo = await SseClient.ConnectAsync(client, p.T.Dono, path: "/cozinha/fluxo");
        using var bar = await SseClient.ConnectAsync(client, p.T.Dono, path: $"/cozinha/fluxo?pracaId={p.Bar.Id:D}");
        using var deB = await SseClient.ConnectAsync(client, p.T.DonoB, path: "/cozinha/fluxo");
        Assert.Equal(fila.Versao, tudo.Resync.Json.GetProperty("versao").GetInt64());
        Assert.Equal([(fila.Pedidos.Single().Id, fila.Versao)], Versoes(tudo.Resync.Json));
        Assert.Empty(Versoes(bar.Resync.Json));
        Assert.Empty(Versoes(deB.Resync.Json));

        var segunda = await RodadaAsync(client, p.T.Garcom, comanda.Id, primeira.ComandaVersao, p.Prato.Id, p.Chopp.Id);
        await EntregarParaACozinhaAsync(api);
        var agora = await FilaAsync(client, p.T.Dono);
        var novos = agora.Pedidos.Where(x => x.EnviadoEm == segunda.EnviadaEm).ToList();
        var (a, b) = (await ProximoPedidoAsync(tudo), await ProximoPedidoAsync(tudo));
        Assert.Equal(novos.Select(x => (x.Id, x.Versao)).Order(), new[] { a, b }.Order());
        Assert.Equal(novos.Single(x => x.PracaId == p.Bar.Id).Id, (await ProximoPedidoAsync(bar)).Id);

        // An order that leaves the queue is told too, so the screen takes it off.
        using var desfazer = await UndoAsync(client, p.T.Garcom, comanda.Id, primeira.Id, segunda.ComandaVersao);
        Assert.Equal(HttpStatusCode.OK, desfazer.StatusCode);
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(fila.Pedidos.Single().Id, (await ProximoPedidoAsync(tudo)).Id);
        Assert.DoesNotContain((await FilaAsync(client, p.T.Dono)).Pedidos, x => x.Id == fila.Pedidos.Single().Id);

        static List<(Guid Id, long Versao)> Versoes(JsonElement resync) => [.. resync.GetProperty("pedidos").EnumerateArray().Select(x => (x.GetProperty("pedidoId").GetGuid(), x.GetProperty("versao").GetInt64()))];
        static async Task<(Guid Id, long Versao)> ProximoPedidoAsync(SseClient sse)
        {
            var frame = await sse.NextAsync();
            Assert.Equal("pedido", frame.Event);
            return (frame.Json.GetProperty("pedidoId").GetGuid(), frame.Json.GetProperty("versao").GetInt64());
        }
    }

    [Fact]
    public async Task A_session_revoked_ends_the_kitchen_stream()
    {
        await using var api = new Api(_appConnection, configure: services =>
        {
            services.RemoveAll<FluxoOptions>();
            services.AddSingleton(new FluxoOptions { Intervalo = TimeSpan.FromMilliseconds(100), Revalidacao = TimeSpan.FromMilliseconds(300) });
        });
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var token = await GivePermissionsAsync(api, Mudo, "Cozinha", Allow("cozinha:ver-fila"));
        using var stream = await SseClient.ConnectAsync(client, token, path: "/cozinha/fluxo");

        await SqlAsync(OrgA, UnitA, $"UPDATE sessoes SET revogada_em = now(), revogada_motivo = 'teste' WHERE conta_id = '{Mudo:D}'");

        // Any keep-alive that was on its way may still come; then the stream ends.
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            while (true)
            {
                Assert.Null((await stream.NextAsync()).Event);
            }
        });
        Assert.NotNull(t.Dono);
    }
}
