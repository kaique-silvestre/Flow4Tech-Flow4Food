using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Pagamentos.Application;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0227: the read model of the reports and the sales of the day, through the real authenticated routes (real PostgreSQL, application credential with RLS, real sessions, the real outbox worker). The owner
/// holds every permission; "Mudo" gets only <c>relatorio:ver-vendas</c>; the waiter, the supervisor and the owner of another organization are the denied cases.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string VendasDoDia = "/relatorios/vendas-do-dia";
    private const string HistoricoDeComandas = "/relatorios/historico-de-comandas";
    private const string Reconstruir = "/relatorios/reconstruir";

    private sealed record RelTotais(long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos, int Pagamentos, int Estornos, int ComandasFechadas, int ComandasCanceladas, long? TicketMedioCentavos);

    private sealed record RelMetodo(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos);

    private sealed record RelOperador(Guid OperadorId, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos);

    private sealed record RelVendas(string Dia, Guid UnidadeId, bool Fechado, RelTotais Totais, List<RelMetodo> PorMetodo, List<RelOperador> PorOperador);

    private sealed record RelComanda(Guid ComandaId, int Numero, string Estado, string Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, List<string> Metodos);

    private sealed record RelHistorico(List<RelComanda> Comandas, int Total);

    private sealed record RelReconstrucao(int Eventos, int Ignorados);

    private sealed record RelErro(string Codigo);

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string token, string path) => SendAsync(client, HttpMethod.Get, path, token);

    private static async Task<RelVendas> SalesAsync(HttpClient client, string token, string query = "") =>
        await BodyAsync<RelVendas>(await GetAsync(client, token, VendasDoDia + query), HttpStatusCode.OK);

    private static async Task<RelHistorico> HistoryAsync(HttpClient client, string token, string query) =>
        await BodyAsync<RelHistorico>(await GetAsync(client, token, HistoricoDeComandas + query), HttpStatusCode.OK);

    private static async Task WaitUntilAsync(Func<Task<bool>> done)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await done())
        {
            await Task.Delay(100, limit.Token);
        }
    }

    /// <summary>Runs a statement as the application credential in the owner's organization and COMMITS it (<see cref="QueryAsync{T}"/> never does).</summary>
    private async Task RunAsync(string sql)
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        _ = await command.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private static string Snap(RelVendas vendas) => JsonSerializer.Serialize(vendas);

    private Task<long> ReadModelRowsAsync() => CountAsync("relatorio_vendas_dia");

    /// <summary>Writes a delivered event straight into the outbox (as if it had happened at <paramref name="quando"/>): the rebuild reads it, the live consumers never see it.</summary>
    private async Task WriteEventAsync(IDomainEventLike evento, DateTimeOffset quando, bool aindaNaoEntregue = false)
    {
        var payload = JsonSerializer.Serialize(evento.Body, evento.Body.GetType());
        var entregue = aindaNaoEntregue ? "NULL" : $"'{quando:O}'";
        await RunAsync($"INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em, processado_em) VALUES ('{Guid.NewGuid():D}', '{OrgA:D}', '{evento.Type}', $j${payload}$j$::jsonb, '{quando:O}', {entregue})");
    }

    private sealed record IDomainEventLike(string Type, object Body);

    private static IDomainEventLike Opened(Guid comanda, int numero, Guid garcom) => new(ComandaAberta.Type, new ComandaAberta(Guid.NewGuid(), comanda, UnitA, numero, "Mesa", null, garcom));

    private static IDomainEventLike Closed(Guid comanda, int numero, long total, Guid por) => new(ComandaFechada.Type, new ComandaFechada(Guid.NewGuid(), comanda, UnitA, numero, total, por));

    private static IDomainEventLike Cancelled(Guid comanda, int numero, Guid por) => new(ComandaCancelada.Type, new ComandaCancelada(Guid.NewGuid(), comanda, UnitA, numero, "desistiu", 1, por));

    private static IDomainEventLike Paid(Guid pagamento, Guid comanda, long aplicado, string metodo, Guid operador, long gorjeta = 0) =>
        new(PagamentoRegistrado.Type, new PagamentoRegistrado(Guid.NewGuid(), pagamento, comanda, UnitA, null, aplicado, aplicado, 0, operador, metodo, gorjeta));

    private static IDomainEventLike Refunded(Guid pagamento, Guid comanda, long valor, Guid operador) =>
        new(PagamentoEstornado.Type, new PagamentoEstornado(Guid.NewGuid(), Guid.NewGuid(), pagamento, comanda, UnitA, null, -valor, "item errado", operador));

    [Fact]
    public async Task A_paid_and_closed_comanda_and_a_later_refund_reach_the_report_through_the_events_and_a_rebuild_gives_the_same_figures()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "REL1");
        var pago = await PayOkAsync(client, t.Dono, comanda, 2200, versao);
        using (var fechada = await CloseAsync(client, t.Dono, comanda, pago.ComandaVersao))
        {
            Assert.Equal(HttpStatusCode.OK, fechada.StatusCode);
        }

        await WaitUntilAsync(async () => (await SalesAsync(client, t.Dono)).Totais.ComandasFechadas == 1);
        var antes = await SalesAsync(client, t.Dono);
        Assert.Equal(("dinheiro", 1, 2200L, 0L), (Assert.Single(antes.PorMetodo).Metodo, antes.Totais.Pagamentos, antes.Totais.AplicadoCentavos, antes.Totais.EstornadoCentavos));
        Assert.Equal((2200L, (long?)2200L, false, UnitA), (antes.Totais.LiquidoCentavos, antes.Totais.TicketMedioCentavos, antes.Fechado, antes.UnidadeId));
        var operador = Assert.Single(antes.PorOperador);
        Assert.Equal((DonoA, 1, 2200L), (operador.OperadorId, operador.Pagamentos, operador.AplicadoCentavos));

        // A refund shows on the day it happens, netting the day's sales; the original payment's row of the read model is untouched.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, pago.Id, 500), HttpStatusCode.Created);
        await WaitUntilAsync(async () => (await SalesAsync(client, t.Dono)).Totais.Estornos == 1);
        var depois = await SalesAsync(client, t.Dono);
        Assert.Equal((2200L, 500L, 1700L, (long?)1700L), (depois.Totais.AplicadoCentavos, depois.Totais.EstornadoCentavos, depois.Totais.LiquidoCentavos, depois.Totais.TicketMedioCentavos));

        var historico = await HistoryAsync(client, t.Dono, "");
        var linha = Assert.Single(historico.Comandas);
        Assert.Equal((comanda, "fechada", 2200L, "dinheiro", 1), (linha.ComandaId, linha.Estado, linha.TotalCentavos, string.Join(',', linha.Metodos), historico.Total));

        // The read model is derived: empty it, rebuild from the events, and the figures come back exactly (a second rebuild changes nothing).
        await RunAsync("DELETE FROM relatorio_vendas_dia");
        await RunAsync("DELETE FROM relatorio_pagamentos");
        await RunAsync("DELETE FROM relatorio_comandas");
        Assert.Equal(0, (await SalesAsync(client, t.Dono)).Totais.Pagamentos);
        var primeira = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        // Opened, paid, closed, refunded (F4-0227) plus the shift opening and the sold lines of the closing (F4-0229).
        Assert.Equal(6, primeira.Eventos);
        Assert.Equal(Snap(depois), Snap(await SalesAsync(client, t.Dono)));
        Assert.Equal(historico.Comandas[0].ComandaId, Assert.Single((await HistoryAsync(client, t.Dono, "")).Comandas).ComandaId);
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        Assert.Equal(Snap(depois), Snap(await SalesAsync(client, t.Dono)));

        // Audited in the same unit of work, ids only; and the live consumers never apply a replayed event again.
        Assert.Equal(2L, await CountAsync($"auditoria_registros WHERE acao = 'relatorio:reconstruir' AND objeto_id = '{OrgA:D}'"));
        await Task.Delay(TimeSpan.FromSeconds(5));
        Assert.Equal(Snap(depois), Snap(await SalesAsync(client, t.Dono)));
    }

    [Fact]
    public async Task A_known_day_assembles_exact_totals_a_later_refund_lands_on_its_own_day_and_the_closed_day_never_moves()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (c1, c2, c3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (p1, p2, p3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var dia1 = new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);
        var dia2 = dia1.AddDays(1);

        // Day 1: C1 (waiter Garcom) paid 3000 in pix with a tip and 1500 in cash, closed at 4500; C2 cancelled. Day 2: C3 (Garcom2) paid 2000 in cash by the supervisor, and the pix payment of day 1 is refunded by 1000.
        await WriteEventAsync(Opened(c1, 1, Garcom), dia1);
        await WriteEventAsync(Opened(c2, 2, Garcom), dia1.AddMinutes(1));
        await WriteEventAsync(Paid(p1, c1, 3000, "pix", DonoA, 200), dia1.AddMinutes(10));
        await WriteEventAsync(Paid(p2, c1, 1500, "dinheiro", DonoA), dia1.AddMinutes(11));
        await WriteEventAsync(Closed(c1, 1, 4500, DonoA), dia1.AddMinutes(12));
        await WriteEventAsync(Cancelled(c2, 2, DonoA), dia1.AddMinutes(13));
        await WriteEventAsync(Opened(c3, 3, Garcom2), dia2);
        await WriteEventAsync(Paid(p3, c3, 2000, "dinheiro", Supervisor), dia2.AddMinutes(5));
        await WriteEventAsync(Closed(c3, 3, 2000, Supervisor), dia2.AddMinutes(6));
        var reembolso = Refunded(p1, c1, 1000, DonoA);
        await WriteEventAsync(reembolso, dia2.AddMinutes(30));
        Assert.Equal(0L, await ReadModelRowsAsync());
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);

        var d1 = await SalesAsync(client, t.Dono, "?dia=2026-03-10");
        Assert.Equal((4500L, 0L, 4500L, 200L, 2, 0, 1, 1, (long?)4500L), (d1.Totais.AplicadoCentavos, d1.Totais.EstornadoCentavos, d1.Totais.LiquidoCentavos, d1.Totais.GorjetaCentavos, d1.Totais.Pagamentos, d1.Totais.Estornos, d1.Totais.ComandasFechadas, d1.Totais.ComandasCanceladas, d1.Totais.TicketMedioCentavos));
        Assert.Equal([("dinheiro", 1500L), ("pix", 3000L)], d1.PorMetodo.Select(m => (m.Metodo, m.AplicadoCentavos)));
        Assert.Equal((DonoA, 4500L), (Assert.Single(d1.PorOperador).OperadorId, d1.PorOperador[0].AplicadoCentavos));
        Assert.True(d1.Fechado);

        // The refund of day 1's payment is figure of day 2, which also holds its own sale: the day that was closed did not change.
        var d2 = await SalesAsync(client, t.Dono, "?dia=2026-03-11");
        Assert.Equal((2000L, 1000L, 1000L, 1, 1, 1, 0, (long?)1000L), (d2.Totais.AplicadoCentavos, d2.Totais.EstornadoCentavos, d2.Totais.LiquidoCentavos, d2.Totais.Pagamentos, d2.Totais.Estornos, d2.Totais.ComandasFechadas, d2.Totais.ComandasCanceladas, d2.Totais.TicketMedioCentavos));
        Assert.Equal([("dinheiro", 2000L, 0L), ("pix", 0L, 1000L)], d2.PorMetodo.Select(m => (m.Metodo, m.AplicadoCentavos, m.EstornadoCentavos)));
        Assert.Equal(Snap(d1), Snap(await SalesAsync(client, t.Dono, "?dia=2026-03-10")));

        // Filters: by method (the comandas that took it), by operator, and a day with nothing.
        var pix = await SalesAsync(client, t.Dono, "?dia=2026-03-10&metodo=pix");
        Assert.Equal((3000L, 1, (long?)3000L), (pix.Totais.AplicadoCentavos, pix.Totais.ComandasFechadas, pix.Totais.TicketMedioCentavos));
        var supervisor = await SalesAsync(client, t.Dono, $"?dia=2026-03-10&operadorId={Supervisor:D}");
        Assert.Equal((0L, 0, (long?)null), (supervisor.Totais.AplicadoCentavos, supervisor.Totais.ComandasFechadas, supervisor.Totais.TicketMedioCentavos));
        Assert.Equal((0L, true), ((await SalesAsync(client, t.Dono, "?dia=2026-03-12")).Totais.AplicadoCentavos, (await SalesAsync(client, t.Dono, "?dia=2020-01-01")).Fechado));

        // The history: newest day first, with the filters of period, state, method and operator, and a bounded page.
        var todas = await HistoryAsync(client, t.Dono, "?de=2026-03-10&ate=2026-03-11");
        Assert.Equal(c3, todas.Comandas[0].ComandaId);
        Assert.Equal(new[] { c1, c2, c3 }.Order(), todas.Comandas.Select(c => c.ComandaId).Order());
        Assert.Equal(("fechada", "cancelada", 3), (todas.Comandas.Single(c => c.ComandaId == c1).Estado, todas.Comandas.Single(c => c.ComandaId == c2).Estado, todas.Total));
        Assert.Equal([c2], (await HistoryAsync(client, t.Dono, "?de=2026-03-10&ate=2026-03-11&estado=cancelada")).Comandas.Select(c => c.ComandaId));
        var porPix = await HistoryAsync(client, t.Dono, "?de=2026-03-10&ate=2026-03-11&metodo=pix");
        Assert.Equal((c1, "dinheiro,pix"), (Assert.Single(porPix.Comandas).ComandaId, string.Join(',', porPix.Comandas[0].Metodos)));
        Assert.Equal(new[] { c1, c2 }.Order(), (await HistoryAsync(client, t.Dono, $"?de=2026-03-10&ate=2026-03-11&operadorId={Garcom:D}")).Comandas.Select(c => c.ComandaId).Order());
        Assert.Equal([c3], (await HistoryAsync(client, t.Dono, "?de=2026-03-11&ate=2026-03-11")).Comandas.Select(c => c.ComandaId));
        var pagina = await HistoryAsync(client, t.Dono, "?de=2026-03-10&ate=2026-03-11&limite=1&deslocamento=1");
        Assert.Equal((1, 3), (pagina.Comandas.Count, pagina.Total));
    }

    [Fact]
    public async Task Without_relatorio_ver_vendas_or_session_or_in_another_organization_nothing_is_shown_and_invalid_filters_are_400()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var c1 = Guid.NewGuid();
        await WriteEventAsync(Paid(Guid.NewGuid(), c1, 1000, "pix", DonoA), new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero));
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);
        var leitor = await GiveCustomerProfileAsync(api, Mudo, "Leitor de relatorios", "relatorio:ver-vendas");

        // Allowed: the read permission alone reads, but cannot rebuild.
        Assert.Equal(1000L, (await SalesAsync(client, leitor, "?dia=2026-03-10")).Totais.AplicadoCentavos);
        Assert.Empty((await HistoryAsync(client, leitor, "?de=2026-03-10&ate=2026-03-10")).Comandas);
        foreach (var token in (string[])[leitor, t.Garcom, t.Supervisor])
        {
            using var negado = await SendAsync(client, HttpMethod.Post, Reconstruir, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        // Denied (403, no reason) without the permission, and 401 without a session.
        foreach (var path in (string[])[VendasDoDia, HistoricoDeComandas])
        {
            using var garcom = await GetAsync(client, t.Garcom, path);
            using var anonimo = await GetAsync(client, null!, path);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (garcom.StatusCode, anonimo.StatusCode));
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
        }

        using (var semSessao = await SendAsync(client, HttpMethod.Post, Reconstruir, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        }

        // Another organization's owner sees none of it, and its rebuild does not touch ours.
        var outra = await SalesAsync(client, t.DonoB, "?dia=2026-03-10");
        Assert.Equal((0L, 0, 0), (outra.Totais.AplicadoCentavos, outra.Totais.Pagamentos, outra.PorMetodo.Count));
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.DonoB), HttpStatusCode.OK);
        Assert.Equal(1000L, (await SalesAsync(client, t.Dono, "?dia=2026-03-10")).Totais.AplicadoCentavos);
        Assert.Equal((1L, 0L), (await CountAsync("relatorio_vendas_dia"), (await QueryAsync(OrgB, UnitB, "SELECT COUNT(*) FROM relatorio_vendas_dia", r => r.GetInt64(0))).Single()));

        // The denials were not audited as a rebuild; the three allowed rebuilds were (owner twice, the other organization once in its own chain).
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:reconstruir'"));

        foreach (var query in (string[])["?metodo=Pix%20Cartao", "?metodo=" + new string('a', 41), "?dia=ontem"])
        {
            using var invalida = await GetAsync(client, t.Dono, VendasDoDia + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        foreach (var query in (string[])["?estado=outro", "?metodo=a%20b", "?de=2026-03-10&ate=2026-03-09", "?de=2025-01-01&ate=2026-03-10", "?deslocamento=-1"])
        {
            using var invalida = await GetAsync(client, t.Dono, HistoricoDeComandas + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        using var corpo = await GetAsync(client, t.Dono, HistoricoDeComandas + "?estado=outro");
        Assert.Equal("invalido", (await corpo.Content.ReadFromJsonAsync<RelErro>())!.Codigo);
    }

    [Fact]
    public async Task A_report_answers_while_every_table_of_the_salao_is_locked_because_it_reads_only_the_read_model()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await WriteEventAsync(Paid(Guid.NewGuid(), Guid.NewGuid(), 700, "pix", DonoA), new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero));
        _ = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);

        // The owner credential holds an exclusive lock on everything the salao writes to: a query that touched any of them would wait.
        await using var owner = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await using var connection = await owner.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var lock_ = new NpgsqlCommand("LOCK TABLE comandas, rodadas, itens_comanda, pagamentos, estornos_pagamento, turnos_caixa, produtos IN ACCESS EXCLUSIVE MODE", connection, transaction))
        {
            _ = await lock_.ExecuteNonQueryAsync();
        }

        using var vendas = await GetAsync(client, t.Dono, VendasDoDia + "?dia=2026-03-10").WaitAsync(TimeSpan.FromSeconds(10));
        using var historico = await GetAsync(client, t.Dono, HistoricoDeComandas + "?de=2026-03-10&ate=2026-03-10").WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (vendas.StatusCode, historico.StatusCode));
        Assert.Equal(700L, (await vendas.Content.ReadFromJsonAsync<RelVendas>())!.Totais.AplicadoCentavos);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task A_rebuild_skips_a_refund_whose_payment_event_does_not_exist_and_reports_it_instead_of_aborting()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (comanda, pagamento) = (Guid.NewGuid(), Guid.NewGuid());
        var dia = new DateTimeOffset(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);
        await WriteEventAsync(Paid(pagamento, comanda, 1000, "pix", DonoA), dia);
        await WriteEventAsync(Refunded(pagamento, comanda, 300, DonoA), dia.AddMinutes(5));
        await WriteEventAsync(Refunded(Guid.NewGuid(), comanda, 999, DonoA), dia.AddMinutes(6));

        var resultado = await BodyAsync<RelReconstrucao>(await SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono), HttpStatusCode.OK);

        Assert.Equal((2, 1), (resultado.Eventos, resultado.Ignorados));
        var vendas = await SalesAsync(client, t.Dono, "?dia=2026-03-10");
        Assert.Equal((1000L, 300L), (vendas.Totais.AplicadoCentavos, vendas.Totais.EstornadoCentavos));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'relatorio:reconstruir' AND depois->>'ignorados' = '1'"));
    }
}
