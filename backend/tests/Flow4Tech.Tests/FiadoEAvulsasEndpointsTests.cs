using System.Net;
using Flow4Tech.Financeiro.Domain;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0302: store credit is born with a due date (the customer's own term, else the organization's 30 days) and appears as a receivable with its delay; receivables can be entered by hand, received in part
/// and cancelled with a reason; one list with totals in cents. Real routes against PostgreSQL (same fixture as the store credit).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string TodasAReceber = "/financeiro/contas-a-receber/todas";

    private sealed record FvContaFiado(Guid ClienteId, int? PrazoDias);

    private sealed record FvItem(string Origem, Guid Id, string Descricao, DateOnly VenceEm, long ValorCentavos, long RecebidoCentavos, long SaldoCentavos, string Situacao, int DiasDeAtraso, Guid? ClienteId, string? ClienteNome);

    private sealed record FvTotal(string Situacao, int Quantidade, long ValorCentavos, long SaldoCentavos);

    private sealed record FvLista(List<FvItem> Itens, List<FvTotal> Totais, bool ItensCortados);

    private sealed record FvAvulsa(Guid Id, string Descricao, Guid CategoriaDeReceitaId, DateOnly VenceEm, long ValorCentavos, long RecebidoCentavos, long SaldoCentavos, string Situacao, string? CanceladaMotivo);

    private sealed record FvMarca(string Titulo, string Situacao);

    private sealed record FvRecebimento(FvAvulsa Conta, RpConta2 ContaFinanceira);

    private static async Task<FvLista> FvListaAsync(HttpClient client, string token, string query = "") =>
        await BodyAsync<FvLista>(await SendAsync(client, HttpMethod.Get, TodasAReceber + query, token), HttpStatusCode.OK);

    private async Task FvOwnerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_ownerConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        _ = await command.ExecuteNonQueryAsync();
    }

    private static async Task<Guid> FvReceitaAsync(HttpClient client, string token, string nome = "Eventos") =>
        (await BodyAsync<CategoriaDeDespesaBody>(await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", token, new { nome, tipo = "receita", grupo = "receitas" }), HttpStatusCode.Created)).Id;

    private sealed record CategoriaDeDespesaBody(Guid Id);

    [Fact]
    public async Task A_new_credit_sale_is_born_with_the_due_date_the_old_one_gets_it_from_the_purchase_day_and_payments_cover_the_oldest_first()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await OpenShiftAsync(client, t.Dono, 1000);
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 100_000, "Dona Fiada");
        var civil = RegrasDeContaAPagar.Hoje(DateTimeOffset.UtcNow);

        // Default term: 30 days from the operating day (which is the civil day or the one before it).
        var (c1, v1, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FV1");
        _ = await ReceiveOkAsync(client, t.Dono, c1, v1, CreditLine(m, cliente, 1000));
        var primeira = Assert.Single((await FvListaAsync(client, t.Dono)).Itens);
        Assert.Equal(("fiado", "Dona Fiada", 1000L, 1000L), (primeira.Origem, primeira.ClienteNome, primeira.ValorCentavos, primeira.SaldoCentavos));
        Assert.InRange(primeira.VenceEm, civil.AddDays(29), civil.AddDays(30));

        // The customer's own term: 10 days. Only the sale made afterwards takes it.
        var conta = await BodyAsync<FvContaFiado>(await SendAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/prazo", t.Dono, new { prazoDias = 10 }), HttpStatusCode.OK);
        Assert.Equal(10, conta.PrazoDias);
        var (c2, v2, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FV2");
        _ = await ReceiveOkAsync(client, t.Dono, c2, v2, CreditLine(m, cliente, 1000));
        var itens = (await FvListaAsync(client, t.Dono)).Itens;
        var segunda = itens.Single(i => i.Id != primeira.Id);
        Assert.Equal(primeira.VenceEm.AddDays(-20), segunda.VenceEm);
        Assert.Equal(primeira.VenceEm, itens.Single(i => i.Id == primeira.Id).VenceEm);
        Assert.Equal(2L, await CountAsync("lancamentos_fiado WHERE tipo = 'venda' AND vencimento_em IS NOT NULL"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'fiado:definir-prazo'"));

        // The term is validated, needs the permission and belongs to the organization.
        await ExpectAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/prazo", t.Dono, new { prazoDias = 366 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/prazo", t.Garcom, new { prazoDias = 5 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/prazo", t.DonoB, new { prazoDias = 5 }, HttpStatusCode.NotFound, "cliente-nao-encontrado");
        await ExpectAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/prazo", null, new { prazoDias = 5 }, HttpStatusCode.Unauthorized);
        Assert.Empty((await FvListaAsync(client, t.DonoB)).Itens);

        // An old sale (no stored due date) is dated from its purchase day plus the customer's term of today (10 days).
        await FvOwnerAsync("ALTER TABLE lancamentos_fiado NO FORCE ROW LEVEL SECURITY; UPDATE lancamentos_fiado SET vencimento_em = NULL WHERE tipo = 'venda'; ALTER TABLE lancamentos_fiado FORCE ROW LEVEL SECURITY");
        var antigos = (await FvListaAsync(client, t.Dono)).Itens;
        Assert.All(antigos, i => Assert.InRange(i.VenceEm, civil.AddDays(9), civil.AddDays(10)));

        // A settlement of 1.500 covers the oldest sale and half of the next: 500 still owed, and made overdue it shows its delay and the totals.
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "dinheiro"), 1500), HttpStatusCode.Created);
        await FvOwnerAsync($"ALTER TABLE lancamentos_fiado NO FORCE ROW LEVEL SECURITY; UPDATE lancamentos_fiado SET vencimento_em = '{civil.AddDays(-5):yyyy-MM-dd}' WHERE tipo = 'venda'; ALTER TABLE lancamentos_fiado FORCE ROW LEVEL SECURITY");
        var lista = await FvListaAsync(client, t.Dono);
        Assert.Equal([("recebida", 1000L, 0L), ("atrasada", 1000L, 500L)], lista.Itens.OrderBy(i => i.Situacao, StringComparer.Ordinal).Reverse().Select(i => (i.Situacao, i.ValorCentavos, i.SaldoCentavos)));
        Assert.Equal(5, lista.Itens.Single(i => i.Situacao == "atrasada").DiasDeAtraso);
        Assert.Equal([("prevista", 0, 0L, 0L), ("atrasada", 1, 1000L, 500L), ("recebida", 1, 1000L, 0L), ("cancelada", 0, 0L, 0L)], lista.Totais.Select(x => (x.Situacao, x.Quantidade, x.ValorCentavos, x.SaldoCentavos)));
        var soAtrasadas = await FvListaAsync(client, t.Dono, "?situacao=atrasada&origem=fiado");
        Assert.Equal(500L, Assert.Single(soAtrasadas.Itens).SaldoCentavos);
        await ExpectAsync(client, HttpMethod.Get, TodasAReceber + "?situacao=xis", t.Dono, null, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Get, TodasAReceber, t.Garcom, null, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_hand_entered_receivable_is_received_in_part_posts_into_the_account_and_is_cancelled_with_a_reason_with_permission_and_isolation()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var receita = await FvReceitaAsync(client, t.Dono);
        var despesa = (await QueryAsync(OrgA, UnitA, "SELECT id FROM plano_contas WHERE tipo = 'despesa' ORDER BY nome LIMIT 1", r => r.GetGuid(0))).Single();
        var banco = await BodyAsync<RpConta2>(await SendAsync(client, HttpMethod.Post, "/financeiro/contas-financeiras", t.Dono, new { nome = "Banco Evento", tipo = "banco", saldoInicialCentavos = 1_000L, daOrganizacao = true }), HttpStatusCode.Created);
        var leitor = await GiveCaixaProfileAsync(api, Mudo, "Leitor de avulsas", Allow("conta-receber:ver"));
        var civil = RegrasDeContaAPagar.Hoje(DateTimeOffset.UtcNow);
        var vence = civil.AddDays(3);
        var rota = "/financeiro/contas-a-receber/avulsas";

        // Creation: validated, permitted, and only with a revenue category of the organization.
        await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 0, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = receita }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 100, venceEm = vence, descricao = "ab", categoriaDeReceitaId = receita }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 100, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = despesa }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 100, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = Guid.NewGuid() }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, rota, leitor, new { valorCentavos = 100, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = receita }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, rota, t.DonoB, new { valorCentavos = 100, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = receita }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, rota, null, new { valorCentavos = 100, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = receita }, HttpStatusCode.Unauthorized);
        var evento = await BodyAsync<FvAvulsa>(await SendAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 10_000, venceEm = vence, descricao = "Evento da firma", categoriaDeReceitaId = receita }), HttpStatusCode.Created);
        Assert.Equal((10_000L, 0L, 10_000L, "aberta"), (evento.ValorCentavos, evento.RecebidoCentavos, evento.SaldoCentavos, evento.Situacao));
        var antiga = await BodyAsync<FvAvulsa>(await SendAsync(client, HttpMethod.Post, rota, t.Dono, new { valorCentavos = 2_500, venceEm = civil.AddDays(-2), descricao = "Aluguel do espaco", categoriaDeReceitaId = receita }), HttpStatusCode.Created);

        // The list: by situation, origin and due date, with the totals of the same set; the leitor sees it, the waiter and the other organization do not.
        var todas = await FvListaAsync(client, leitor);
        Assert.Equal([("atrasada", 2_500L), ("prevista", 10_000L)], todas.Itens.Select(i => (i.Situacao, i.ValorCentavos)));
        Assert.Equal(2, todas.Itens[0].DiasDeAtraso);
        Assert.Equal([("prevista", 1, 10_000L, 10_000L), ("atrasada", 1, 2_500L, 2_500L), ("recebida", 0, 0L, 0L), ("cancelada", 0, 0L, 0L)], todas.Totais.Select(x => (x.Situacao, x.Quantidade, x.ValorCentavos, x.SaldoCentavos)));
        Assert.Equal(["Evento da firma"], (await FvListaAsync(client, t.Dono, $"?origem=avulsa&de={civil:yyyy-MM-dd}")).Itens.Select(i => i.Descricao));
        Assert.Empty((await FvListaAsync(client, t.Dono, "?origem=repasse")).Itens);
        Assert.Empty((await FvListaAsync(client, t.DonoB)).Itens);

        // A partial receipt: 4.000 into the bank account; more than the balance is refused; the permission to settle is its own.
        var recebimento = $"{rota}/{evento.Id:D}/recebimentos";
        await ExpectAsync(client, HttpMethod.Post, recebimento, leitor, new { valorCentavos = 100, contaFinanceiraId = banco.Id }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, recebimento, t.DonoB, new { valorCentavos = 100, contaFinanceiraId = banco.Id }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 0, contaFinanceiraId = banco.Id }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 100, contaFinanceiraId = Guid.NewGuid() }, HttpStatusCode.NotFound, "nao-encontrado");
        var parcial = await BodyAsync<FvRecebimento>(await SendAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 4_000, contaFinanceiraId = banco.Id }), HttpStatusCode.Created);
        Assert.Equal((4_000L, 6_000L, "aberta", 5_000L), (parcial.Conta.RecebidoCentavos, parcial.Conta.SaldoCentavos, parcial.Conta.Situacao, parcial.ContaFinanceira.SaldoCentavos));
        await ExpectAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 6_001, contaFinanceiraId = banco.Id }, HttpStatusCode.Conflict, "excede-saldo");
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{evento.Id:D}/cancelamento", t.Dono, new { motivo = "Cliente desistiu" }, HttpStatusCode.Conflict, "com-recebimento");
        var emAberto = await FvListaAsync(client, t.Dono, "?situacao=prevista");
        Assert.Equal((4_000L, 6_000L), (emAberto.Itens.Single().RecebidoCentavos, emAberto.Itens.Single().SaldoCentavos));

        // The rest settles it: two entries in the revenue category, the balance is the opening plus what came in, and nothing more can be received.
        var resto = await BodyAsync<FvRecebimento>(await SendAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 6_000, contaFinanceiraId = banco.Id }), HttpStatusCode.Created);
        Assert.Equal(("baixada", 0L, 11_000L), (resto.Conta.Situacao, resto.Conta.SaldoCentavos, resto.ContaFinanceira.SaldoCentavos));
        await ExpectAsync(client, HttpMethod.Post, recebimento, t.Dono, new { valorCentavos = 1, contaFinanceiraId = banco.Id }, HttpStatusCode.Conflict, "nao-aberta");
        Assert.Equal([(4_000L, "conta-receber", receita), (6_000L, "conta-receber", receita)], await QueryAsync(OrgA, UnitA, "SELECT valor_centavos, origem, categoria_id FROM lancamentos_financeiros WHERE origem = 'conta-receber' ORDER BY valor_centavos", r => (r.GetInt64(0), r.GetString(1), r.GetGuid(2))));
        Assert.Empty(await QueryAsync(OrgA, UnitA, "SELECT c.id FROM contas_financeiras c WHERE c.saldo_centavos <> c.saldo_inicial_centavos + COALESCE((SELECT sum(l.valor_centavos) FROM lancamentos_financeiros l WHERE l.conta_id = c.id), 0)", r => r.GetGuid(0)));
        Assert.Equal(2L, await CountAsync("contas_receber_recebimentos"));

        // Cancelling needs a reason and the permission; an open one is cancelled, kept with its reason, and receives nothing after.
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/cancelamento", t.Dono, new { motivo = "x" }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/cancelamento", leitor, new { motivo = "Cliente desistiu" }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/cancelamento", t.DonoB, new { motivo = "Cliente desistiu" }, HttpStatusCode.NotFound, "nao-encontrado");
        var cancelada = await BodyAsync<FvAvulsa>(await SendAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/cancelamento", t.Dono, new { motivo = "Cliente desistiu" }), HttpStatusCode.OK);
        Assert.Equal(("cancelada", "Cliente desistiu", 0L), (cancelada.Situacao, cancelada.CanceladaMotivo, cancelada.SaldoCentavos));
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/recebimentos", t.Dono, new { valorCentavos = 1, contaFinanceiraId = banco.Id }, HttpStatusCode.Conflict, "nao-aberta");
        await ExpectAsync(client, HttpMethod.Post, $"{rota}/{antiga.Id:D}/cancelamento", t.Dono, new { motivo = "Cliente desistiu" }, HttpStatusCode.Conflict, "nao-aberta");
        var fim = await FvListaAsync(client, t.Dono);
        Assert.Equal([("recebida", 1, 10_000L, 0L), ("cancelada", 1, 2_500L, 0L)], fim.Totais.Where(x => x.Situacao is "cancelada" or "recebida").Select(x => (x.Situacao, x.Quantidade, x.ValorCentavos, x.SaldoCentavos)));

        // Audited: creation x2, receipts x2, cancellation x1; the old repasse list does not show hand-entered ones.
        Assert.Equal((2L, 2L, 1L), (await CountAsync("auditoria_registros WHERE acao = 'conta-receber:criar'"), await CountAsync("auditoria_registros WHERE acao = 'conta-receber:receber'"), await CountAsync("auditoria_registros WHERE acao = 'conta-receber:cancelar'")));
        Assert.Empty(await RpListAsync(client, t.Dono));
        Assert.Empty(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM contas_receber", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_house_with_thousands_of_receivables_gets_a_short_list_with_complete_totals()
    {
        // 600 settled payouts, 3 still to come, 2 overdue and 1 cancelled: the list stops at 500 with everything still to receive in it, and the totals count all of them.
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await FvOwnerAsync($"""
            ALTER TABLE contas_receber NO FORCE ROW LEVEL SECURITY;
            INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, pagamento_id, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em)
            SELECT gen_random_uuid(), '{OrgA}', '{UnitA}', 'repasse', gen_random_uuid(), 'Stone', 'Crédito', 1000, 100, 0, 10, 990, 30, false,
                   CURRENT_DATE + CASE WHEN n <= 600 THEN -40 - n % 30 WHEN n <= 603 THEN 10 WHEN n <= 605 THEN -3 ELSE -100 END,
                   CASE WHEN n <= 600 THEN 'baixada' WHEN n <= 605 THEN 'aberta' ELSE 'cancelada' END, now(), now()
              FROM generate_series(1, 606) n;
            ALTER TABLE contas_receber FORCE ROW LEVEL SECURITY
            """);

        var lista = await FvListaAsync(client, t.Dono);
        Assert.True(lista.ItensCortados);
        Assert.Equal(500, lista.Itens.Count);
        Assert.Equal((3, 2), (lista.Itens.Count(i => i.Situacao == "prevista"), lista.Itens.Count(i => i.Situacao == "atrasada")));
        Assert.Equal(lista.Itens.OrderBy(i => i.VenceEm).Select(i => i.VenceEm), lista.Itens.Select(i => i.VenceEm));
        Assert.Equal([("prevista", 3, 2_970L, 2_970L), ("atrasada", 2, 1_980L, 1_980L), ("recebida", 600, 594_000L, 0L), ("cancelada", 1, 990L, 0L)], lista.Totais.Select(x => (x.Situacao, x.Quantidade, x.ValorCentavos, x.SaldoCentavos)));

        // The calendar marks each operator once a day: 30 days of settled payouts, the overdue day and the day to come; the cancelled one stays out.
        using var calendario = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?de={DateTime.UtcNow.AddDays(-71):yyyy-MM-dd}&ate={DateTime.UtcNow.AddDays(-39):yyyy-MM-dd}&camadas=recebiveis", t.Dono);
        Assert.Equal(30, (await BodyAsync<List<FvMarca>>(calendario, HttpStatusCode.OK)).Count(m => m is { Titulo: "Repasse Stone", Situacao: "recebida" }));
        using var perto = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?de={DateTime.UtcNow.AddDays(-5):yyyy-MM-dd}&ate={DateTime.UtcNow.AddDays(12):yyyy-MM-dd}&camadas=recebiveis", t.Dono);
        Assert.Equal(["atrasada", "prevista"], (await BodyAsync<List<FvMarca>>(perto, HttpStatusCode.OK)).Select(m => m.Situacao).Order(StringComparer.Ordinal));

        // A filter narrows the list and its totals together.
        var canceladas = await FvListaAsync(client, t.Dono, "?situacao=cancelada");
        Assert.False(canceladas.ItensCortados);
        Assert.Equal("cancelada", Assert.Single(canceladas.Itens).Situacao);
        Assert.Equal(1, canceladas.Totais.Sum(x => x.Quantidade));
        Assert.Equal((0, 600), ((await FvListaAsync(client, t.Dono, "?origem=fiado")).Itens.Count, (await FvListaAsync(client, t.Dono, "?situacao=recebida")).Totais.Sum(x => x.Quantidade)));
    }
}
