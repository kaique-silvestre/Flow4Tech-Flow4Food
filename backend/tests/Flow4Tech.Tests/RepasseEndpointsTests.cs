using System.Net;
using System.Text.Json;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0301: card payments become receivables of the operator through the real routes and the real outbox (same fixture as the comandas): fee and term frozen at the payment, a refund takes the receivable down, the
/// settlement reconciles the difference into the account. Redelivered events change nothing. The owner holds every permission; "Mudo" only sees receivables; a waiter holds none; the owner of the other organization is the cross case.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record RpConta(Guid Id, string Origem, Guid? PagamentoId, string Operadora, string? Metodo, long BrutoCentavos, long AbatidoCentavos, int TaxaBp, long TaxaFixaCentavos, long TaxaCentavos, long LiquidoCentavos, int PrazoDias, bool PrazoUtil, DateOnly PrevistoEm, string Situacao);

    private sealed record RpGrupo(string Operadora, DateOnly PrevistoEm, int Quantidade, long BrutoCentavos, long TaxaCentavos, long LiquidoCentavos);

    private sealed record RpMetodo(Guid Id, string? Chave, string Nome, bool Dinheiro, bool Ativo, int Ordem, string? Operadora, int TaxaBp, long TaxaFixaCentavos, int PrazoDias, bool PrazoUtil, bool GeraRepasse);

    private sealed record RpConta2(Guid Id, string Nome, long SaldoCentavos);

    private sealed record RpBaixa(Guid LoteId, long PrevistoCentavos, long RecebidoCentavos, long DiferencaCentavos, RpConta2 Conta);

    private sealed record RpLancamento(long ValorCentavos, string Origem, Guid? OrigemId);

    private sealed record RpLinhaExtrato(RpLancamento Lancamento, long SaldoAposCentavos);

    private sealed record RpExtrato(List<RpLinhaExtrato> Linhas);

    private const string ContasAReceber = "/financeiro/contas-a-receber";

    private static async Task<List<RpConta>> RpListAsync(HttpClient client, string token, string query = "") =>
        await BodyAsync<List<RpConta>>(await SendAsync(client, HttpMethod.Get, ContasAReceber + query, token), HttpStatusCode.OK);

    private static async Task<RpMetodo> RpConfigureAsync(HttpClient client, string token, Guid metodo, string? operadora, int taxaBp, long fixa, int prazo, bool util) =>
        await BodyAsync<RpMetodo>(await SendAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{metodo:D}/repasse", token, new { operadora, taxaBp, taxaFixaCentavos = fixa, prazoDias = prazo, prazoUtil = util }), HttpStatusCode.OK);

    /// <summary>Sells one beer (R$ 10,00 + 10% fee = R$ 11,00) and pays all of it with the method; returns the payment id.</summary>
    private static async Task<Guid> RpSellAsync(HttpClient client, Tokens t, ProdutoBody produto, Guid metodo)
    {
        var comanda = await OpenAsync(client, t.Garcom);
        var versao = (await LaunchOkAsync(client, t.Garcom, comanda.Id, comanda.Versao, produto.Id, 1)).ComandaVersao;
        var conta = await BillAsync(client, t.Dono, comanda.Id);
        var pago = await ReceiveOkAsync(client, t.Dono, comanda.Id, versao, Linha(metodo, conta.TotalCentavos));
        return pago.Pagamentos.Single().Id;
    }

    private static Task RpWaitAsync(Func<List<RpConta>, bool> pronto, HttpClient client, string token) =>
        WaitUntilAsync(async () => pronto(await RpListAsync(client, token)));

    /// <summary>Hands the stored event to the consumers of Financeiro again, as the outbox does after a crash (<paramref name="outroId"/>: as a second event of the same payment).</summary>
    private async Task RpRedeliverAsync(Api api, string tipo, Guid pagamento, bool outroId = false)
    {
        var (id, payload, quando) = (await QueryAsync(OrgA, UnitA, $"SELECT id, payload::text, ocorrido_em FROM outbox_eventos WHERE tipo = '{tipo}' AND payload->>'PagamentoId' = '{pagamento:D}' ORDER BY ocorrido_em DESC LIMIT 1", r => (r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2)))).Single();
        var mensagem = new OutboxMessage(outroId ? Guid.NewGuid() : id, new OrganizationContext(OrgA, UnitA), tipo, payload, quando, 0);
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        var consumidores = api.Services.GetServices<IOutboxConsumer>().Where(c => c.EventType == tipo && c.Name.StartsWith("financeiro.", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(consumidores);
        foreach (var consumidor in consumidores)
        {
            await consumidor.HandleAsync(mensagem, tx, CancellationToken.None);
        }

        await tx.CommitAsync();
    }

    [Fact]
    public async Task A_card_payment_becomes_a_receivable_with_the_fee_and_term_of_that_moment_and_a_redelivery_adds_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var chopp = await CreateProductAsync(client, t.Dono, "RP-A", "Chopp", 1000);
        var metodos = await BodyAsync<List<RpMetodo>>(await SendAsync(client, HttpMethod.Get, "/pagamentos/metodos", t.Dono), HttpStatusCode.OK);
        var credito = metodos.Single(m => m.Chave == "credito");
        var dinheiro = metodos.Single(m => m.Chave == "dinheiro");

        // The owner's decision 7 defaults: credit D+30, debit D+1, Pix D+0; no operator and no fee until the owner types them.
        Assert.Equal((30, 1, 0, 0, true, false), (credito.PrazoDias, metodos.Single(m => m.Chave == "debito").PrazoDias, metodos.Single(m => m.Chave == "pix").PrazoDias, credito.TaxaBp, credito.GeraRepasse, metodos.Single(m => m.Chave == "pix").GeraRepasse));
        var configurado = await RpConfigureAsync(client, t.Dono, credito.Id, " Stone ", 250, 30, 2, true);
        Assert.Equal(("Stone", 250, 30L, 2, true), (configurado.Operadora, configurado.TaxaBp, configurado.TaxaFixaCentavos, configurado.PrazoDias, configurado.PrazoUtil));
        await ExpectAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{credito.Id:D}/repasse", t.Dono, new { operadora = "Stone", taxaBp = 10_001, taxaFixaCentavos = 0, prazoDias = 0, prazoUtil = false }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{dinheiro.Id:D}/repasse", t.Dono, new { operadora = "Stone", taxaBp = 0, taxaFixaCentavos = 0, prazoDias = 0, prazoUtil = false }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{credito.Id:D}/repasse", t.Garcom, new { operadora = "Stone", taxaBp = 0, taxaFixaCentavos = 0, prazoDias = 0, prazoUtil = false }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{credito.Id:D}/repasse", t.DonoB, new { operadora = "Stone", taxaBp = 0, taxaFixaCentavos = 0, prazoDias = 0, prazoUtil = false }, HttpStatusCode.NotFound, "nao-encontrado");

        // 11,00 at 2,50% + 0,30: fee 0,275 rounded once to 0,28 + 0,30 = 0,58; net 10,42. Cash makes no receivable.
        var pagamento1 = await RpSellAsync(client, t, chopp, credito.Id);
        _ = await RpSellAsync(client, t, chopp, dinheiro.Id);
        await RpWaitAsync(l => l.Count == 1, client, t.Dono);
        var hoje = RegrasDeContaAPagar.Hoje(DateTimeOffset.UtcNow);
        var primeira = Assert.Single(await RpListAsync(client, t.Dono));
        Assert.Equal((pagamento1, "repasse", "Stone", 1_100L, 58L, 1_042L, 0L, "aberta", RegrasDeRepasse.Vencimento(hoje, 2, true)), (primeira.PagamentoId, primeira.Origem, primeira.Operadora, primeira.BrutoCentavos, primeira.TaxaCentavos, primeira.LiquidoCentavos, primeira.AbatidoCentavos, primeira.Situacao, primeira.PrevistoEm));

        // The method changes its fee: the receivable already born keeps its own; the next sale takes the new one (5,00%: 0,55 + 0,30 = 0,85).
        _ = await RpConfigureAsync(client, t.Dono, credito.Id, "Stone", 500, 30, 2, true);
        var pagamento2 = await RpSellAsync(client, t, chopp, credito.Id);
        await RpWaitAsync(l => l.Count == 2, client, t.Dono);
        var todas = await RpListAsync(client, t.Dono);
        Assert.Equal((250, 58L, 1_042L), (todas.Single(c => c.PagamentoId == pagamento1).TaxaBp, todas.Single(c => c.PagamentoId == pagamento1).TaxaCentavos, todas.Single(c => c.PagamentoId == pagamento1).LiquidoCentavos));
        Assert.Equal((500, 85L, 1_015L), (todas.Single(c => c.PagamentoId == pagamento2).TaxaBp, todas.Single(c => c.PagamentoId == pagamento2).TaxaCentavos, todas.Single(c => c.PagamentoId == pagamento2).LiquidoCentavos));

        // The same event delivered again, and as a second event of the same payment: still two receivables, two audit records.
        await RpRedeliverAsync(api, "pagamento.registrado", pagamento1);
        await RpRedeliverAsync(api, "pagamento.registrado", pagamento1, outroId: true);
        Assert.Equal(2, (await RpListAsync(client, t.Dono)).Count);
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'conta-receber:gerar-de-repasse'"));
        Assert.Equal(2L, await CountAsync("contas_receber WHERE origem = 'repasse'"));

        // Grouped by operator and expected date: what the machine statement shows as one deposit.
        var grupos = await BodyAsync<List<RpGrupo>>(await SendAsync(client, HttpMethod.Get, $"{ContasAReceber}/repasses", t.Dono), HttpStatusCode.OK);
        var grupo = Assert.Single(grupos);
        Assert.Equal(("Stone", 2, 2_200L, 143L, 2_057L), (grupo.Operadora, grupo.Quantidade, grupo.BrutoCentavos, grupo.TaxaCentavos, grupo.LiquidoCentavos));
        Assert.Equal(["metodo-pagamento:repasse", "metodo-pagamento:repasse"], await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao = 'metodo-pagamento:repasse' ORDER BY sequencia", r => r.GetString(0)));
    }

    [Fact]
    public async Task A_refund_takes_the_open_receivable_down_in_proportion_and_cancels_it_when_all_is_refunded_and_a_redelivery_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var chopp = await CreateProductAsync(client, t.Dono, "RP-E", "Chopp", 1000);
        var credito = (await BodyAsync<List<RpMetodo>>(await SendAsync(client, HttpMethod.Get, "/pagamentos/metodos", t.Dono), HttpStatusCode.OK)).Single(m => m.Chave == "credito");
        _ = await RpConfigureAsync(client, t.Dono, credito.Id, "Stone", 250, 30, 0, false);
        var pagamento = await RpSellAsync(client, t, chopp, credito.Id);
        await RpWaitAsync(l => l.Count == 1, client, t.Dono);

        // Refund of 5,00 of 11,00: gross 6,00, fee 0,15 + 0,30 = 0,45, net 5,55.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, pagamento, 500), HttpStatusCode.Created);
        await RpWaitAsync(l => l.Single().BrutoCentavos == 600, client, t.Dono);
        await RpRedeliverAsync(api, "pagamento.estornado", pagamento);
        var parcial = Assert.Single(await RpListAsync(client, t.Dono));
        Assert.Equal((600L, 500L, 45L, 555L, "aberta"), (parcial.BrutoCentavos, parcial.AbatidoCentavos, parcial.TaxaCentavos, parcial.LiquidoCentavos, parcial.Situacao));
        Assert.Equal(1L, await CountAsync("contas_receber_abatimentos"));

        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, pagamento, null, "restante"), HttpStatusCode.Created);
        await RpWaitAsync(l => l.Single().Situacao == "cancelada", client, t.Dono);
        await RpRedeliverAsync(api, "pagamento.estornado", pagamento, outroId: true);
        var zerada = Assert.Single(await RpListAsync(client, t.Dono));
        Assert.Equal((0L, 1_100L, 0L, "cancelada"), (zerada.BrutoCentavos, zerada.AbatidoCentavos, zerada.LiquidoCentavos, zerada.Situacao));
        Assert.Equal(2L, await CountAsync("contas_receber_abatimentos"));
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'conta-receber:abater-de-estorno'"));
        Assert.Empty(await RpListAsync(client, t.Dono, "?situacao=aberta"));
    }

    [Fact]
    public async Task A_settlement_reconciles_the_difference_into_an_adjustment_and_raises_the_balance_by_what_came_in_with_permission_and_isolation()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var chopp = await CreateProductAsync(client, t.Dono, "RP-B", "Chopp", 1000);
        var credito = (await BodyAsync<List<RpMetodo>>(await SendAsync(client, HttpMethod.Get, "/pagamentos/metodos", t.Dono), HttpStatusCode.OK)).Single(m => m.Chave == "credito");
        _ = await RpConfigureAsync(client, t.Dono, credito.Id, "Stone", 250, 30, 0, false);
        var vende1 = await RpSellAsync(client, t, chopp, credito.Id);
        var vende2 = await RpSellAsync(client, t, chopp, credito.Id);
        await RpWaitAsync(l => l.Count == 2, client, t.Dono);
        var contas = await RpListAsync(client, t.Dono);
        var (a, b) = (contas.Single(c => c.PagamentoId == vende1), contas.Single(c => c.PagamentoId == vende2));

        var banco = await BodyAsync<RpConta2>(await SendAsync(client, HttpMethod.Post, "/financeiro/contas-financeiras", t.Dono, new { nome = "Banco Stone", tipo = "banco", saldoInicialCentavos = 5_000L, daOrganizacao = true }), HttpStatusCode.Created);
        _ = await SendAsync(client, HttpMethod.Get, "/financeiro/categorias?tipo=despesa", t.Dono);
        var taxas = (await QueryAsync(OrgA, UnitA, "SELECT id FROM plano_contas WHERE nome = 'Taxas de cartão e vale'", r => r.GetGuid(0))).Single();
        var leitor = await GiveCaixaProfileAsync(api, Mudo, "Leitor de receber", Allow("conta-receber:ver"));

        // Permission: reading yes, settling no; nobody else sees; the other organization finds neither the receivables nor the account.
        Assert.Equal(2, (await RpListAsync(client, leitor)).Count);
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", leitor, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = a.LiquidoCentavos, contaFinanceiraId = banco.Id }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, ContasAReceber, t.Garcom, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, ContasAReceber, null, null, HttpStatusCode.Unauthorized);
        Assert.Empty(await RpListAsync(client, t.DonoB));
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.DonoB, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = 1, contaFinanceiraId = banco.Id, categoriaDoAjusteId = taxas }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(0L, (await QueryAsync(OrgB, UnitB, "SELECT count(*) FROM contas_receber", r => r.GetInt64(0))).Single());

        // Validation: empty list, repeated id, negative amount, a difference with no category, an unknown account.
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = Array.Empty<Guid>(), valorRecebidoCentavos = 1, contaFinanceiraId = banco.Id }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id, a.Id }, valorRecebidoCentavos = 1, contaFinanceiraId = banco.Id }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = -1, contaFinanceiraId = banco.Id }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = a.LiquidoCentavos - 10, contaFinanceiraId = banco.Id }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = a.LiquidoCentavos, contaFinanceiraId = Guid.NewGuid() }, HttpStatusCode.NotFound, "nao-encontrado");

        // One deposit for both: expected 2 x 10,42 = 20,84, the operator paid 20,70: the 0,14 less is an adjustment in the fee category and the balance rises by exactly what came in.
        var previsto = a.LiquidoCentavos + b.LiquidoCentavos;
        var baixa = await BodyAsync<RpBaixa>(await SendAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id, b.Id }, valorRecebidoCentavos = previsto - 14, contaFinanceiraId = banco.Id, categoriaDoAjusteId = taxas }), HttpStatusCode.Created);
        Assert.Equal((previsto, previsto - 14, -14L, 5_000 + previsto - 14), (baixa.PrevistoCentavos, baixa.RecebidoCentavos, baixa.DiferencaCentavos, baixa.Conta.SaldoCentavos));
        var extrato = await BodyAsync<RpExtrato>(await SendAsync(client, HttpMethod.Get, $"/financeiro/contas-financeiras/{banco.Id:D}/extrato", t.Dono), HttpStatusCode.OK);
        Assert.Equal([("repasse", previsto), ("repasse-ajuste", -14L)], extrato.Linhas.Select(l => (l.Lancamento.Origem, l.Lancamento.ValorCentavos)).OrderBy(x => x.Item1, StringComparer.Ordinal));
        Assert.All(extrato.Linhas, l => Assert.Equal(baixa.LoteId, l.Lancamento.OrigemId));
        Assert.Equal(5_000 + previsto - 14, extrato.Linhas.Last().SaldoAposCentavos);
        Assert.All(await RpListAsync(client, t.Dono), c => Assert.Equal("baixada", c.Situacao));
        Assert.Equal(2L, await CountAsync("contas_receber_baixas"));
        Assert.Equal(["conta-receber:baixar"], await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao = 'conta-receber:baixar'", r => r.GetString(0)));
        Assert.Empty(await QueryAsync(OrgA, UnitA, "SELECT c.id FROM contas_financeiras c WHERE c.saldo_centavos <> c.saldo_inicial_centavos + COALESCE((SELECT sum(l.valor_centavos) FROM lancamentos_financeiros l WHERE l.conta_id = c.id), 0)", r => r.GetGuid(0)));

        // A settled receivable is not settled twice; a late refund event leaves it alone.
        await ExpectAsync(client, HttpMethod.Post, $"{ContasAReceber}/baixas", t.Dono, new { contasAReceberIds = new[] { a.Id }, valorRecebidoCentavos = a.LiquidoCentavos, contaFinanceiraId = banco.Id }, HttpStatusCode.Conflict, "nao-aberta");
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, vende1, 500), HttpStatusCode.Created);
        await WaitUntilAsync(async () => await CountAsync("outbox_eventos WHERE tipo = 'pagamento.estornado' AND processado_em IS NOT NULL") == 1);
        Assert.Equal(1_100L, (await RpListAsync(client, t.Dono)).Single(c => c.Id == a.Id).BrutoCentavos);
    }
}
