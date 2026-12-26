using System.Net;
using System.Text.Json;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Permissoes.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0331: printers, papers and the printing station, through the real routes and the real outbox (same fixture as the comandas: real PostgreSQL, application credential with RLS). Covers the automatic and
/// the manual paper, a paper going to ONE station once, the station that reconnects, the paper nobody confirmed with its notice, permissions and isolation by unit and organization.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record ImpressoraBody(Guid Id, string Nome, int Largura, bool Ativa, List<Guid> PracaIds, bool Conectada, DateTimeOffset? UltimaImpressaoEm);

    private sealed record ImpressorasBody(List<ImpressoraBody> Impressoras, List<PracaDaImpressoraBody> Pracas);

    private sealed record PracaDaImpressoraBody(Guid Id, string Nome, int Ordem);

    private sealed record FalhaBody(Guid TrabalhoId, Guid PedidoId, string ImpressoraNome, string? PracaNome, int ComandaNumero, string ComandaIdentificacao, string? Mesa, DateTimeOffset Desde);

    private sealed record ImpressaoBody(string Modo, List<ImpressoraBody> Impressoras, List<FalhaBody> Falhas, List<string> PracasSemImpressora);

    private sealed record LinhaDoPapelBody(string Texto, bool Grande);

    private sealed record PapelBody(Guid Id, int Tentativa, int Largura, int Colunas, List<LinhaDoPapelBody> Linhas);

    private static async Task<ImpressoraBody> CriarImpressoraAsync(HttpClient client, string token, string nome, params Guid[] pracas) =>
        await BodyAsync<ImpressoraBody>(await SendAsync(client, HttpMethod.Post, "/cozinha/impressoras", token, new { nome, largura = 80, pracaIds = pracas, ativa = true }), HttpStatusCode.Created);

    private static async Task<ImpressaoBody> ImpressaoAsync(HttpClient client, string token) =>
        await BodyAsync<ImpressaoBody>(await SendAsync(client, HttpMethod.Get, "/cozinha/impressao", token), HttpStatusCode.OK);

    private static Task<HttpResponseMessage> RetirarAsync(HttpClient client, string? token, Guid trabalho, Guid estacao) =>
        SendAsync(client, HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho:D}/retirar", token, new { estacaoId = estacao });

    private static async Task<HttpStatusCode> ConfirmarAsync(HttpClient client, string? token, Guid trabalho, Guid estacao, int tentativa = 1)
    {
        using var r = await SendAsync(client, HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho:D}/confirmar", token, new { estacaoId = estacao, tentativa });
        return r.StatusCode;
    }

    private static async Task<HttpStatusCode> ImprimirAsync(HttpClient client, string? token, Guid pedido)
    {
        using var r = await SendAsync(client, HttpMethod.Post, $"/cozinha/pedidos/{pedido:D}/imprimir", token);
        return r.StatusCode;
    }

    private static Task<SseClient> EstacaoAsync(HttpClient client, string token, Guid impressora, Guid estacao) =>
        SseClient.ConnectAsync(client, token, path: $"/cozinha/estacao/fluxo?impressoraId={impressora:D}&estacaoId={estacao:D}");

    private static List<(Guid Id, int Tentativa)> Trabalhos(JsonElement resync) => [.. resync.GetProperty("trabalhos").EnumerateArray().Select(Trabalho)];

    private static (Guid Id, int Tentativa) Trabalho(JsonElement t) => (t.GetProperty("id").GetGuid(), t.GetProperty("tentativa").GetInt32());

    private Task<List<(Guid Id, Guid Impressora, string Estado, int Tentativa)>> TrabalhosNoBancoAsync() =>
        QueryAsync(OrgA, UnitA, "SELECT id, impressora_id, estado, tentativa FROM trabalhos_de_impressao ORDER BY criado_em, id", r => (r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetInt32(3)));

    /// <summary>Makes every open paper older than the time the unit gives it, and runs the round.</summary>
    private async Task VencerAsync(Api api)
    {
        await SqlAsync(OrgA, UnitA, "UPDATE trabalhos_de_impressao SET enfileirado_em = enfileirado_em - interval '61 seconds' WHERE estado IN ('pendente', 'entregue')");
        await api.Services.GetRequiredService<ImpressaoDePreparo>().VencerAsync(CancellationToken.None);
    }

    /// <summary>The kitchen of the other tests, with a waiter who also sees it, as the ready-made profile does.</summary>
    private async Task<Preparo> PrepararImpressaoAsync(Api api, HttpClient client)
    {
        var p = await PrepararCozinhaAsync(api, client);
        return p with { T = p.T with { Garcom = await GivePermissionsAsync(api, Garcom, "Cozinha", Allow(CozinhaPermissions.VerFila)) } };
    }

    private async Task<(Preparo P, RodadaBody Rodada, ComandaBody Comanda)> PedidoAutomaticoAsync(Api api, HttpClient client, Func<Preparo, Task> impressoras)
    {
        var p = await PrepararImpressaoAsync(api, client);
        await impressoras(p);
        await SetOptionAsync(client, p.T.Dono, "cozinha.impressao", "automatica");
        var comanda = await OpenAsync(client, p.T.Garcom);
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Chopp.Id, p.Agua.Id);
        await EntregarParaACozinhaAsync(api);
        return (p, rodada, comanda);
    }

    [Fact]
    public async Task An_order_prints_once_on_each_printer_of_its_station_and_a_repeated_event_or_a_transfer_prints_nothing_more()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        ImpressoraBody quente = null!, balcao = null!;
        var (p, rodada, comanda) = await PedidoAutomaticoAsync(api, client, async x =>
        {
            quente = await CriarImpressoraAsync(client, x.T.Dono, "Quente", x.Cozinha.Id);
            balcao = await CriarImpressoraAsync(client, x.T.Dono, "Balcao");
        });

        // The dish on both, the chopp only on the one that serves every station, the water on none.
        Assert.Equal(new[] { quente.Id, balcao.Id, balcao.Id }.Order(), (await TrabalhosNoBancoAsync()).Select(t => t.Impressora).Order());

        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);
        var outra = await OpenAsync(client, p.T.Dono);
        await BodyAsync<MovimentoBody>(await TransferAsync(client, p.T.Dono, comanda.Id, rodada.ComandaVersao, outra.Id, outra.Versao, rodada.Itens[0].Id), HttpStatusCode.OK);
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(3, (await TrabalhosNoBancoAsync()).Count);

        var estacao = Guid.CreateVersion7();
        var trabalho = (await TrabalhosNoBancoAsync()).Single(t => t.Impressora == quente.Id).Id;
        var papel = await BodyAsync<PapelBody>(await RetirarAsync(client, p.T.Garcom, trabalho, estacao), HttpStatusCode.OK);
        Assert.Equal((trabalho, 1, 80, 48), (papel.Id, papel.Tentativa, papel.Largura, papel.Colunas));
        Assert.Equal(["COZINHA", $"Comanda #{comanda.Numero}", "1x Prato", "* sem gelo"], papel.Linhas.Where(l => l.Grande).Select(l => l.Texto));
        Assert.Contains(papel.Linhas, l => l.Texto == "Garçom: Garcom");
        Assert.DoesNotContain(papel.Linhas, l => l.Texto.Contains("R$", StringComparison.Ordinal) || l.Texto.Contains("30,00", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_paper_goes_to_one_station_and_one_that_reconnects_gets_what_it_did_not_confirm_and_never_a_confirmed_one()
    {
        await using var api = StreamApi();
        using var client = api.CreateClient();
        ImpressoraBody impressora = null!;
        var (p, rodada, comanda) = await PedidoAutomaticoAsync(api, client, async x => impressora = await CriarImpressoraAsync(client, x.T.Dono, "Quente", x.Cozinha.Id));
        var (a, b) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var trabalho = (await TrabalhosNoBancoAsync()).Single().Id;

        using (var primeira = await EstacaoAsync(client, p.T.Garcom, impressora.Id, a))
        {
            Assert.Equal([(trabalho, 1)], Trabalhos(primeira.Resync.Json));
            Assert.True((await ImpressaoAsync(client, p.T.Garcom)).Impressoras.Single().Conectada);

            // Many hands at once: one station gets it; the same station asking again gets the same paper.
            var maos = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => RetirarAsync(client, p.T.Garcom, trabalho, i % 2 == 0 ? a : b)));
            Assert.Equal((4, 4), (maos.Count(r => r.StatusCode == HttpStatusCode.OK), maos.Count(r => r.StatusCode == HttpStatusCode.Conflict)));
            Array.ForEach(maos, r => r.Dispose());
        }

        var (dona, outra) = (await QueryAsync(OrgA, UnitA, "SELECT estacao_id FROM trabalhos_de_impressao", r => r.GetGuid(0))).Single() == a ? (a, b) : (b, a);
        using (var volta = await EstacaoAsync(client, p.T.Garcom, impressora.Id, dona))
        using (var alheia = await EstacaoAsync(client, p.T.Garcom, impressora.Id, outra))
        {
            Assert.Equal([(trabalho, 1)], Trabalhos(volta.Resync.Json));
            Assert.Empty(Trabalhos(alheia.Resync.Json));
        }

        Assert.Equal(HttpStatusCode.Conflict, await ConfirmarAsync(client, p.T.Garcom, trabalho, outra));
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], new[] { await ConfirmarAsync(client, p.T.Garcom, trabalho, dona), await ConfirmarAsync(client, p.T.Garcom, trabalho, dona) });
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'impressao:confirmar'"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'impressao:retirar'"));
        using var tarde = await RetirarAsync(client, p.T.Garcom, trabalho, dona);
        Assert.Equal(HttpStatusCode.Conflict, tarde.StatusCode);
        Assert.NotNull((await ImpressaoAsync(client, p.T.Garcom)).Impressoras.Single().UltimaImpressaoEm);

        // The next order is announced while the station listens, once.
        using var aberta = await EstacaoAsync(client, p.T.Garcom, impressora.Id, dona);
        Assert.Empty(Trabalhos(aberta.Resync.Json));
        var nova = await RodadaAsync(client, p.T.Garcom, comanda.Id, rodada.ComandaVersao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var frame = await aberta.NextAsync();
        Assert.Equal(("trabalho", 1), (frame.Event, Trabalho(frame.Json).Tentativa));
        var segunda = await RodadaAsync(client, p.T.Garcom, comanda.Id, nova.ComandaVersao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        Assert.NotEqual(Trabalho(frame.Json).Id, Trabalho((await aberta.NextAsync()).Json).Id);
        Assert.NotEqual(nova.Id, segunda.Id);
    }

    [Fact]
    public async Task A_paper_nobody_confirms_fails_warns_the_manager_once_and_prints_again_only_when_asked_marked_as_a_second_copy()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        ImpressoraBody impressora = null!;
        var (p, rodada, comanda) = await PedidoAutomaticoAsync(api, client, async x => impressora = await CriarImpressoraAsync(client, x.T.Dono, "Quente", x.Cozinha.Id));
        const string Aviso = "avisos WHERE tipo = 'cozinha-impressao-falhou'";
        await api.Services.GetRequiredService<ImpressaoDePreparo>().VencerAsync(CancellationToken.None);
        Assert.Empty((await ImpressaoAsync(client, p.T.Garcom)).Falhas);

        await VencerAsync(api);
        await RodadaAsync(client, p.T.Garcom, comanda.Id, rodada.ComandaVersao, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        await VencerAsync(api);

        var falhas = (await ImpressaoAsync(client, p.T.Garcom)).Falhas;
        Assert.Equal([("Quente", "Cozinha", comanda.Numero), ("Quente", "Cozinha", comanda.Numero)], falhas.Select(f => (f.ImpressoraNome, f.PracaNome, f.ComandaNumero)));
        // Two papers, one printer that stopped: one notice for the owner, none for the waiter.
        Assert.Equal([("acao", DonoA, false)], await QueryAsync(OrgA, UnitA, $"SELECT natureza, usuario_id, resolvida_em IS NOT NULL FROM {Aviso}", r => (r.GetString(0), r.GetGuid(1), r.GetBoolean(2))));

        var estacao = Guid.CreateVersion7();
        using var vencido = await RetirarAsync(client, p.T.Garcom, falhas[0].TrabalhoId, estacao);
        Assert.Equal(HttpStatusCode.Conflict, vencido.StatusCode);
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], new[] { await ImprimirAsync(client, p.T.Garcom, falhas[0].PedidoId), await ImprimirAsync(client, p.T.Garcom, falhas[0].PedidoId) });
        var papel = await BodyAsync<PapelBody>(await RetirarAsync(client, p.T.Garcom, falhas[0].TrabalhoId, estacao), HttpStatusCode.OK);
        Assert.Equal((2, "2ª VIA"), (papel.Tentativa, papel.Linhas[0].Texto));

        // The answer of the first attempt says nothing about the second.
        Assert.Equal(HttpStatusCode.Conflict, await ConfirmarAsync(client, p.T.Garcom, papel.Id, estacao, tentativa: 1));
        // It came out after its time: it still counts, and the printer that confirms is fine again.
        await VencerAsync(api);
        Assert.Equal(HttpStatusCode.NoContent, await ConfirmarAsync(client, p.T.Garcom, papel.Id, estacao, tentativa: 2));
        Assert.Equal(0L, await CountAsync(Aviso + " AND resolvida_em IS NULL"));
        Assert.Equal([falhas[1].TrabalhoId], (await ImpressaoAsync(client, p.T.Garcom)).Falhas.Select(f => f.TrabalhoId));
        Assert.Equal(3L, await CountAsync("auditoria_registros WHERE acao = 'impressao:falhar'"));

        // It stops again: that is news. Switching the printer off settles it.
        Assert.Equal(HttpStatusCode.NoContent, await ImprimirAsync(client, p.T.Garcom, falhas[1].PedidoId));
        await VencerAsync(api);
        Assert.Equal(1L, await CountAsync(Aviso + " AND resolvida_em IS NULL"));
        using var desligar = await SendAsync(client, HttpMethod.Put, $"/cozinha/impressoras/{impressora.Id:D}", p.T.Dono, new { nome = "Quente", largura = 58, pracaIds = new[] { p.Cozinha.Id }, ativa = false });
        Assert.Equal(HttpStatusCode.OK, desligar.StatusCode);
        Assert.Equal(0L, await CountAsync(Aviso + " AND resolvida_em IS NULL"));
        Assert.Empty((await ImpressaoAsync(client, p.T.Garcom)).Falhas);
    }

    [Fact]
    public async Task On_request_an_order_prints_once_and_the_refusals_say_why()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararImpressaoAsync(api, client);
        await CriarImpressoraAsync(client, p.T.Dono, "Quente", p.Cozinha.Id);
        var comanda = await OpenAsync(client, p.T.Garcom);
        await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Chopp.Id);
        await EntregarParaACozinhaAsync(api);
        var pedidos = (await FilaAsync(client, p.T.Dono)).Pedidos;
        var (prato, chopp) = (pedidos.Single(x => x.PracaId == p.Cozinha.Id).Id, pedidos.Single(x => x.PracaId == p.Bar.Id).Id);
        async Task Recusado(Guid pedido, HttpStatusCode status, string codigo) => await RecusadoAsync(client, p.T.Garcom, HttpMethod.Post, $"/cozinha/pedidos/{pedido:D}/imprimir", null, status, codigo);

        await Recusado(prato, HttpStatusCode.Conflict, "impressao-desligada");
        await SetOptionAsync(client, p.T.Dono, "cozinha.impressao", "manual");
        Assert.Empty(await TrabalhosNoBancoAsync());
        await Recusado(chopp, HttpStatusCode.Conflict, "sem-impressora");
        await Recusado(Guid.CreateVersion7(), HttpStatusCode.NotFound, "nao-encontrada");
        var pedidas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ImprimirAsync(client, p.T.Garcom, prato)));
        Assert.Equal((1, 4), (pedidas.Count(s => s == HttpStatusCode.NoContent), pedidas.Count(s => s == HttpStatusCode.Conflict)));
        await Recusado(prato, HttpStatusCode.Conflict, "ja-impresso");
        Assert.Equal(("pendente", 1), (await TrabalhosNoBancoAsync()).Select(t => (t.Estado, t.Tentativa)).Single());
        Assert.Equal(("manual", "Bar"), ((await ImpressaoAsync(client, p.T.Garcom)).Modo, (await ImpressaoAsync(client, p.T.Garcom)).PracasSemImpressora.Single()));
    }

    private static async Task<HttpStatusCode> ReenviarAsync(HttpClient client, string token, Guid pedido, Guid? acaoId = null)
    {
        using var r = await SendAsync(client, HttpMethod.Post, $"/cozinha/pedidos/{pedido:D}/reenviar", token, new { acaoId = acaoId ?? Guid.CreateVersion7() });
        return r.StatusCode;
    }

    /// <summary>The papers of a kind, oldest first: the large lines that say what they are and what they ask for.</summary>
    private Task<List<string>> PapeisAsync(string tipo) =>
        QueryAsync(
            OrgA,
            UnitA,
            $"SELECT conteudo FROM trabalhos_de_impressao WHERE tipo = '{tipo}' ORDER BY criado_em, id",
            r => string.Join(" | ", r.GetString(0).Split('\n').Where(l => l.StartsWith('!') && !l.Contains("Comanda #", StringComparison.Ordinal)).Select(l => l[1..])));

    [Fact]
    public async Task An_order_sent_again_and_a_cancellation_print_one_marked_paper_each_and_only_what_they_are_about()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararImpressaoAsync(api, client);
        await CriarImpressoraAsync(client, p.T.Dono, "Quente", p.Cozinha.Id);
        await SetOptionAsync(client, p.T.Dono, "cozinha.impressao", "automatica");
        var comanda = await OpenAsync(client, p.T.Garcom);
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Prato.Id, p.Chopp.Id);
        await EntregarParaACozinhaAsync(api);
        var pedidos = (await FilaAsync(client, p.T.Dono)).Pedidos;
        var (pratos, chopp) = (pedidos.Single(x => x.PracaId == p.Cozinha.Id).Id, pedidos.Single(x => x.PracaId == p.Bar.Id).Id);

        // The same request many times is one paper; a new one is another; the bar has no printer.
        var acao = Guid.CreateVersion7();
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ReenviarAsync(client, p.T.Dono, pratos, acao))), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(["REENVIO | COZINHA | 1x Prato | * sem gelo | 1x Prato | * sem gelo"], await PapeisAsync("reenvio"));
        Assert.Equal(HttpStatusCode.OK, await ReenviarAsync(client, p.T.Dono, chopp));
        Assert.Single(await PapeisAsync("reenvio"));

        // What is already ready is not made twice.
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "comecar", "novo");
        await MudarAsync(client, p.T.Dono, $"itens/{rodada.Itens[0].Id:D}", "pronto", "em-preparo");
        Assert.Equal(HttpStatusCode.OK, await ReenviarAsync(client, p.T.Dono, pratos));
        Assert.Equal("REENVIO | COZINHA | 1x Prato | * sem gelo", (await PapeisAsync("reenvio"))[^1]);

        // Cancelled after it was sent, and a round undone before anyone touched it: whoever reads the paper is told of both, once even when the event comes again.
        using (var cancelar = await CancelAsync(client, p.T.Garcom, comanda.Id, rodada.Itens[1].Id, await VersionOfAsync(comanda.Id), "cliente-desistiu"))
        {
            Assert.Equal(HttpStatusCode.OK, cancelar.StatusCode);
        }

        await EntregarParaACozinhaAsync(api);
        var outra = await RodadaAsync(client, p.T.Garcom, comanda.Id, await VersionOfAsync(comanda.Id), p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        using (var desfazer = await UndoAsync(client, p.T.Garcom, comanda.Id, outra.Id, outra.ComandaVersao))
        {
            Assert.Equal(HttpStatusCode.OK, desfazer.StatusCode);
        }

        await EntregarParaACozinhaAsync(api);
        await SqlAsync(OrgA, UnitA, "UPDATE outbox_eventos SET processado_em = NULL WHERE tipo LIKE 'comanda.%'");
        await EntregarParaACozinhaAsync(api);
        Assert.Equal(Enumerable.Repeat("CANCELADO | COZINHA | 1x Prato | * sem gelo", 2), await PapeisAsync("cancelamento"));
        Assert.Equal(2, (await PapeisAsync("pedido")).Count);
    }

    [Fact]
    public async Task On_request_only_an_order_already_printed_gets_the_paper_of_a_resend_or_of_a_cancellation()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PrepararImpressaoAsync(api, client);
        await CriarImpressoraAsync(client, p.T.Dono, "Quente", p.Cozinha.Id);
        var comanda = await OpenAsync(client, p.T.Garcom);
        var rodada = await RodadaAsync(client, p.T.Garcom, comanda.Id, comanda.Versao, p.Prato.Id, p.Prato.Id, p.Prato.Id);
        await EntregarParaACozinhaAsync(api);
        var pedido = (await FilaAsync(client, p.T.Dono)).Pedidos.Single().Id;
        async Task CancelarAsync(int item)
        {
            using var r = await CancelAsync(client, p.T.Garcom, comanda.Id, rodada.Itens[item].Id, await VersionOfAsync(comanda.Id), "cliente-desistiu");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            await EntregarParaACozinhaAsync(api);
        }

        // Printing off, then on request and nothing printed yet: the screen is told, the paper is not.
        Assert.Equal(HttpStatusCode.OK, await ReenviarAsync(client, p.T.Dono, pedido));
        await SetOptionAsync(client, p.T.Dono, "cozinha.impressao", "manual");
        Assert.Equal(HttpStatusCode.OK, await ReenviarAsync(client, p.T.Dono, pedido));
        await CancelarAsync(0);
        Assert.Empty(await TrabalhosNoBancoAsync());

        Assert.Equal(HttpStatusCode.NoContent, await ImprimirAsync(client, p.T.Garcom, pedido));
        Assert.Equal(HttpStatusCode.OK, await ReenviarAsync(client, p.T.Dono, pedido));
        await CancelarAsync(1);
        Assert.Equal((1, 1, 1), ((await PapeisAsync("pedido")).Count, (await PapeisAsync("reenvio")).Count, (await PapeisAsync("cancelamento")).Count));

        // The slip of a cancellation is not the order: a printer that only has that one still gets the order when asked.
        await SqlAsync(OrgA, UnitA, "UPDATE trabalhos_de_impressao SET tipo = 'cancelamento'");
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], new[] { await ImprimirAsync(client, p.T.Garcom, pedido), await ImprimirAsync(client, p.T.Garcom, pedido) });
    }

    [Fact]
    public async Task Printers_are_registered_by_who_may_and_nothing_of_them_reaches_another_unit_or_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        ImpressoraBody impressora = null!;
        var (p, _, _) = await PedidoAutomaticoAsync(api, client, async x => impressora = await CriarImpressoraAsync(client, x.T.Dono, " Quente ", x.Cozinha.Id));
        var trabalho = (await TrabalhosNoBancoAsync()).Single().Id;
        var pedido = (await FilaAsync(client, p.T.Dono, p.Cozinha.Id)).Pedidos.Single().Id;
        var estacao = Guid.CreateVersion7();
        object Corpo(string nome = "Outra", int largura = 80, params Guid[] pracas) => new { nome, largura, pracaIds = pracas, ativa = true };
        var fluxo = $"/cozinha/estacao/fluxo?impressoraId={impressora.Id:D}&estacaoId={estacao:D}";
        var daEstacao = new (HttpMethod Metodo, string Rota, object? Corpo)[]
        {
            (HttpMethod.Get, "/cozinha/impressao", null),
            (HttpMethod.Get, fluxo, null),
            (HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho:D}/retirar", new { estacaoId = estacao }),
            (HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho:D}/confirmar", new { estacaoId = estacao, tentativa = 1 }),
            (HttpMethod.Post, $"/cozinha/pedidos/{pedido:D}/imprimir", null),
        };
        var daGestao = new (HttpMethod Metodo, string Rota, object? Corpo)[]
        {
            (HttpMethod.Get, "/cozinha/impressoras", null),
            (HttpMethod.Post, "/cozinha/impressoras", Corpo()),
            (HttpMethod.Put, $"/cozinha/impressoras/{impressora.Id:D}", Corpo()),
        };

        // The waiter runs a station and does not register printers; who has no kitchen permission does neither.
        foreach (var (metodo, rota, corpo) in daEstacao.Concat(daGestao))
        {
            using var semPermissao = await SendAsync(client, metodo, rota, p.T.Supervisor, corpo);
            using var semSessao = await SendAsync(client, metodo, rota, null, corpo);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (semPermissao.StatusCode, semSessao.StatusCode));
        }

        foreach (var (metodo, rota, corpo) in daGestao)
        {
            using var garcom = await SendAsync(client, metodo, rota, p.T.Garcom, corpo);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
        }

        Assert.Equal(("Quente", false), (impressora.Nome, impressora.Conectada));
        Assert.Contains("impressora:gerenciar", ModelosDePerfil.Todos.Single(m => m.Chave == "gerente").Permissoes);
        await RecusadoAsync(client, p.T.Dono, HttpMethod.Post, "/cozinha/impressoras", Corpo("QUENTE"), HttpStatusCode.Conflict, "em-uso");
        await RecusadoAsync(client, p.T.Dono, HttpMethod.Post, "/cozinha/impressoras", Corpo(" "), HttpStatusCode.BadRequest, "invalido");
        await RecusadoAsync(client, p.T.Dono, HttpMethod.Post, "/cozinha/impressoras", Corpo(largura: 70), HttpStatusCode.BadRequest, "invalido");
        await RecusadoAsync(client, p.T.Dono, HttpMethod.Post, "/cozinha/impressoras", Corpo(pracas: Guid.CreateVersion7()), HttpStatusCode.NotFound, "nao-encontrada");
        var lista = await BodyAsync<ImpressorasBody>(await SendAsync(client, HttpMethod.Get, "/cozinha/impressoras", p.T.Dono), HttpStatusCode.OK);
        Assert.Equal([p.Cozinha.Id], lista.Impressoras.Single().PracaIds);
        Assert.Equal(["Cozinha", "Bar"], lista.Pracas.Select(x => x.Nome));
        Assert.Equal(
            [("impressora:criar", "Cozinha")],
            await QueryAsync(OrgA, UnitA, "SELECT acao, depois->>'pracas' FROM auditoria_registros WHERE acao LIKE 'impressora:%' AND resultado = 'sucesso'", r => (r.GetString(0), r.GetString(1))));

        // Another organization: as if none of it existed.
        await RecusadoAsync(client, p.T.DonoB, HttpMethod.Put, $"/cozinha/impressoras/{impressora.Id:D}", Corpo(), HttpStatusCode.NotFound, "nao-encontrada");
        await RecusadoAsync(client, p.T.DonoB, HttpMethod.Post, "/cozinha/impressoras", Corpo(pracas: p.Cozinha.Id), HttpStatusCode.NotFound, "nao-encontrada");
        foreach (var (metodo, rota, corpo) in daEstacao.Skip(1))
        {
            await RecusadoAsync(client, p.T.DonoB, metodo, rota, corpo, HttpStatusCode.NotFound, "nao-encontrada");
        }

        Assert.Empty((await ImpressaoAsync(client, p.T.DonoB)).Impressoras);
        Assert.Empty(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM impressoras UNION ALL SELECT 1 FROM impressoras_pracas UNION ALL SELECT 1 FROM trabalhos_de_impressao", r => r.GetInt32(0)));

        // Another unit of the SAME organization, where the row security sees the rows: only the unit of the session keeps them apart.
        var outraUnidade = new FakeRequest(DonoA, new Flow4Tech.Kernel.OrganizationContext(OrgA, UnitA2));
        var impressao = api.Services.GetRequiredService<ImpressaoDePreparo>();
        Assert.Null(await impressao.EscutarAsync(outraUnidade, impressora.Id, estacao, presente: false));
        Assert.Equal(ResultadoDeImpressao.NaoEncontrado, (await impressao.RetirarAsync(outraUnidade, trabalho, estacao)).Resultado);
        Assert.Equal(ResultadoDeImpressao.NaoEncontrado, await impressao.ConfirmarAsync(outraUnidade, trabalho, estacao, 1));
        Assert.Equal(ResultadoDeImpressao.NaoEncontrado, await impressao.ImprimirAsync(outraUnidade, pedido));
        Assert.Equal("pendente", (await TrabalhosNoBancoAsync()).Single().Estado);
    }
}
