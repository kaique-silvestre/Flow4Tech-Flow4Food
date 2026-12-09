using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0226: the commission of each closed comanda, through the real authenticated routes and the real outbox worker against PostgreSQL (same fixture as the comandas). The owner holds every permission;
/// the waiters see only their own; "Mudo" holds a manager profile limited to R$ 1,00 of adjustment; the owner of another organization is the cross-organization case.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string Comissoes = "/equipe/comissoes";

    private sealed record CmLancamento(Guid Id, Guid UnidadeId, Guid ComandaId, int ComandaNumero, Guid GarcomId, string GarcomNome, string Tipo, long TotalCentavos, long BaseCentavos, decimal Percentual, bool IncluiTaxaDeServico, bool AbateDescontos, long ValorOriginalCentavos, long ValorCentavos, long RevertidoCentavos, string Situacao, string? Motivo, Guid? ContaPagarId, DateTimeOffset FechadaEm, DateTimeOffset? PagaEm, int Versao);

    private sealed record CmResumo(Guid GarcomId, string Nome, int Vendas, long VendidoCentavos, long TicketMedioCentavos, long AbertaCentavos, long PagaCentavos);

    private sealed record CmLista(List<CmLancamento> Lancamentos, List<CmResumo> Resumo);

    private sealed record CmPaga(Guid ContaPagarId, long ValorCentavos, int Lancamentos);

    private sealed record CmConta(long ValorCentavos, string Categoria, string Descricao, DateOnly VenceEm, string Situacao);

    private sealed record CmContaDetalhe(CmConta Conta);

    private sealed record CmVenda(Guid ComandaId, Guid PagamentoId, long Total);

    private static readonly DateOnly Vencimento = new(2027, 1, 15);

    private static async Task<CmLista> CmListAsync(HttpClient client, string token, string rota = Comissoes, string query = "") =>
        await BodyAsync<CmLista>(await SendAsync(client, HttpMethod.Get, rota + query, token), HttpStatusCode.OK);

    private static Task CmWaitAsync(HttpClient client, string token, Func<CmLista, bool> pronto) =>
        WaitUntilAsync(async () => pronto(await CmListAsync(client, token)));

    private static async Task CmRuleAsync(HttpClient client, string token, decimal percentual, bool incluirTaxa, bool abater) =>
        await ExpectAsync(client, HttpMethod.Put, Comissao, token, new { camada = "organizacao", percentual, incluirTaxaDeServico = incluirTaxa, abaterDescontos = abater }, HttpStatusCode.NoContent);

    /// <summary>Opens a comanda of the waiter, sells <paramref name="quantidade"/> of the product, optionally gives a courtesy item and a value discount, pays the whole bill and closes it.</summary>
    private static async Task<CmVenda> CmSellAsync(HttpClient client, Tokens t, string garcom, ProdutoBody produto, int quantidade, ProdutoBody? cortesia = null, long desconto = 0)
    {
        var comanda = await OpenAsync(client, garcom);
        var versao = (await LaunchOkAsync(client, garcom, comanda.Id, comanda.Versao, produto.Id, quantidade)).ComandaVersao;
        if (cortesia is not null)
        {
            var brinde = await LaunchOkAsync(client, garcom, comanda.Id, versao, cortesia.Id);
            versao = (await BodyAsync<ItemDadoBody>(await CourtesyAsync(client, t.Dono, comanda.Id, brinde.Itens.Single().Id, brinde.ComandaVersao), HttpStatusCode.OK)).Conta.Versao;
        }

        if (desconto > 0)
        {
            versao = (await BodyAsync<DescontoAplicadoBody>(await ValueAsync(client, t.Dono, comanda.Id, versao, desconto), HttpStatusCode.Created)).Conta.Versao;
        }

        var conta = await BillAsync(client, t.Dono, comanda.Id);
        var pago = await PayOkAsync(client, t.Dono, comanda.Id, conta.TotalCentavos, versao);
        using var fechada = await CloseAsync(client, t.Dono, comanda.Id, pago.ComandaVersao);
        Assert.Equal(HttpStatusCode.OK, fechada.StatusCode);
        return new CmVenda(comanda.Id, pago.Id, conta.TotalCentavos);
    }

    /// <summary>Hands the stored event to the consumers of Equipe again, as the outbox does after a crash (<paramref name="outroId"/>: as a second event of the same comanda).</summary>
    private async Task CmRedeliverAsync(Api api, string tipo, Guid comanda, bool outroId = false)
    {
        var (id, payload, quando) = (await QueryAsync(OrgA, UnitA, $"SELECT id, payload::text, ocorrido_em FROM outbox_eventos WHERE tipo = '{tipo}' AND payload->>'ComandaId' = '{comanda:D}' ORDER BY ocorrido_em DESC LIMIT 1", r => (r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2)))).Single();
        var mensagem = new OutboxMessage(outroId ? Guid.NewGuid() : id, new OrganizationContext(OrgA, UnitA), tipo, payload, quando, 0);
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        var consumidores = api.Services.GetServices<IOutboxConsumer>().Where(c => c.EventType == tipo && c.Name.StartsWith("equipe.", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(consumidores);
        foreach (var consumidor in consumidores)
        {
            await consumidor.HandleAsync(mensagem, tx, CancellationToken.None);
        }

        await tx.CommitAsync();
    }

    private static async Task<(ColaboradorBody Maria, ColaboradorBody Ana)> CmTeamAsync(HttpClient client, string token, decimal? excecaoDaAna = null)
    {
        var maria = await ColaboradorAsync(client, token, new { nome = "Maria Souza", funcao = "garcom", usuarioId = Garcom, unidadeIds = new[] { UnitA } });
        var ana = await ColaboradorAsync(client, token, new { nome = "Ana Lima", funcao = "garcom", usuarioId = Garcom2, unidadeIds = new[] { UnitA } });
        if (excecaoDaAna is { } percentual)
        {
            await ExpectAsync(client, HttpMethod.Put, $"{Colaboradores}/{ana.Id}/comissao", token, new { percentual }, HttpStatusCode.OK);
        }

        return (maria, ana);
    }

    [Fact]
    public async Task Closing_creates_the_commission_in_exact_cents_for_courtesy_discount_and_fee_with_the_rule_frozen_and_the_waiter_exception()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        _ = await CmTeamAsync(client, t.Dono, 20m);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-A", "Chopp", 1000);
        var brinde = await CreateProductAsync(client, t.Dono, "CM-B", "Brinde da casa", 500);

        // The default rule is 0%: nothing is owed, so no entry is born.
        var semRegra = await CmSellAsync(client, t, t.Garcom, chopp, 1);

        // 10% on the consumption less discounts, fee out: 2 x 10,00 + a courtesy (zero line) - 2,00 = 18,00; the fee on it is 1,80 and the bill 19,80.
        await CmRuleAsync(client, t.Dono, 10m, false, true);
        var primeira = await CmSellAsync(client, t, t.Garcom, chopp, 2, brinde, 200);
        Assert.Equal(1980L, primeira.Total);

        // The rule changes (5%, fee in, discounts not abated): the first entry keeps what was applied. 1 x 10,00 + fee 1,00 = 11,00 -> 0,55.
        await CmRuleAsync(client, t.Dono, 5m, true, false);
        var segunda = await CmSellAsync(client, t, t.Garcom, chopp, 1);
        var terceira = await CmSellAsync(client, t, t.Garcom2, chopp, 1);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 3);

        var lista = await CmListAsync(client, t.Dono);
        Assert.DoesNotContain(lista.Lancamentos, l => l.ComandaId == semRegra.ComandaId);
        var l1 = lista.Lancamentos.Single(l => l.ComandaId == primeira.ComandaId);
        Assert.Equal(("venda", 1980L, 1800L, 10m, false, true, 180L, 180L, 0L, "aberta", "Maria Souza", Garcom), (l1.Tipo, l1.TotalCentavos, l1.BaseCentavos, l1.Percentual, l1.IncluiTaxaDeServico, l1.AbateDescontos, l1.ValorOriginalCentavos, l1.ValorCentavos, l1.RevertidoCentavos, l1.Situacao, l1.GarcomNome, l1.GarcomId));
        var l2 = lista.Lancamentos.Single(l => l.ComandaId == segunda.ComandaId);
        Assert.Equal((1100L, 1100L, 5m, true, false, 55L), (l2.TotalCentavos, l2.BaseCentavos, l2.Percentual, l2.IncluiTaxaDeServico, l2.AbateDescontos, l2.ValorCentavos));
        var l3 = lista.Lancamentos.Single(l => l.ComandaId == terceira.ComandaId);
        Assert.Equal((20m, 1100L, 220L, "Ana Lima"), (l3.Percentual, l3.BaseCentavos, l3.ValorCentavos, l3.GarcomNome));

        // The statistics per waiter: sales that stand, total sold, average ticket, owed and paid.
        var maria = lista.Resumo.Single(r => r.GarcomId == Garcom);
        Assert.Equal((2, 3080L, 1540L, 235L, 0L), (maria.Vendas, maria.VendidoCentavos, maria.TicketMedioCentavos, maria.AbertaCentavos, maria.PagaCentavos));
        Assert.Equal(("Maria Souza", "Ana Lima"), (maria.Nome, lista.Resumo.Single(r => r.GarcomId == Garcom2).Nome));

        // The creation is audited in the same unit of work by the system (no user), with the rule that was applied.
        Assert.Equal(3L, await CountAsync("auditoria_registros WHERE acao = 'comissao:lancar' AND usuario_id IS NULL AND resultado = 'sucesso' AND depois->>'valorCentavos' IS NOT NULL"));

        // The event carries the bill, so the consumer never reads the comanda.
        Assert.Equal(("2000", "200", "180", Garcom.ToString("D")), (await QueryAsync(OrgA, UnitA, $"SELECT payload->>'ConsumoCentavos', payload->>'DescontoCentavos', payload->>'TaxaServicoCentavos', payload->>'GarcomId' FROM outbox_eventos WHERE tipo = 'comanda.fechada' AND payload->>'ComandaId' = '{primeira.ComandaId:D}'", r => (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)))).Single());
    }

    [Fact]
    public async Task A_redelivery_adds_nothing_a_refund_takes_off_in_proportion_and_one_after_payment_carries_a_negative_entry_into_the_next_bill()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        _ = await CmTeamAsync(client, t.Dono);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-R", "Chopp", 1000);
        await CmRuleAsync(client, t.Dono, 10m, false, true);

        // 2 x 10,00 + 10% fee = 22,00; commission 10% of 20,00 = 2,00.
        var venda = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 1);
        await CmRedeliverAsync(api, "comanda.fechada", venda.ComandaId);
        await CmRedeliverAsync(api, "comanda.fechada", venda.ComandaId, outroId: true);
        Assert.Equal(1L, await CountAsync($"comissoes_lancamentos WHERE comanda_id = '{venda.ComandaId:D}'"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'comissao:lancar'"));

        // Refund of 5,00 of the 22,00 takes 2,00 x 500 / 2200 = 0,45 off; the same event delivered again changes nothing.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, venda.PagamentoId, 500), HttpStatusCode.Created);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Single().ValorCentavos == 155);
        await CmRedeliverAsync(api, "pagamento.estornado", venda.ComandaId);
        var parcial = (await CmListAsync(client, t.Dono)).Lancamentos.Single();
        Assert.Equal((155L, 200L, 45L, "aberta"), (parcial.ValorCentavos, parcial.ValorOriginalCentavos, parcial.RevertidoCentavos, parcial.Situacao));

        // The rest is refunded: nothing is owed and the entry is "revertida"; its sum of reductions never passes the original.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, venda.PagamentoId, null, "restante"), HttpStatusCode.Created);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Single().Situacao == "revertida");
        var total = (await CmListAsync(client, t.Dono)).Lancamentos.Single();
        Assert.Equal((0L, 200L, "revertida"), (total.ValorCentavos, total.RevertidoCentavos, total.Situacao));
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }, HttpStatusCode.Conflict, "sem-saldo");

        // A sale of 11,00 (commission 1,00) is sent to the bills to pay; THEN 5,50 of it is refunded: the paid entry is never touched, a negative open entry (-0,50) is born instead.
        var paga = await CmSellAsync(client, t, t.Garcom, chopp, 1);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 2);
        var primeiraConta = await BodyAsync<CmPaga>(await SendAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }), HttpStatusCode.Created);
        Assert.Equal((100L, 1), (primeiraConta.ValorCentavos, primeiraConta.Lancamentos));
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, paga.PagamentoId, 550), HttpStatusCode.Created);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Any(x => x.Tipo == "estorno"));
        var depois = (await CmListAsync(client, t.Dono)).Lancamentos;
        var pagaLinha = depois.Single(l => l.ComandaId == paga.ComandaId && l.Tipo == "venda");
        Assert.Equal(("paga", 100L, 50L, (Guid?)primeiraConta.ContaPagarId), (pagaLinha.Situacao, pagaLinha.ValorCentavos, pagaLinha.RevertidoCentavos, pagaLinha.ContaPagarId));
        var negativa = depois.Single(l => l.Tipo == "estorno");
        Assert.Equal((-50L, "aberta", paga.ComandaId), (negativa.ValorCentavos, negativa.Situacao, negativa.ComandaId));
        Assert.Equal(3L, await CountAsync("auditoria_registros WHERE acao = 'comissao:reverter' AND usuario_id IS NULL"));

        // The next sale of 22,00 owes 2,00; the next bill carries both: 2,00 - 0,50 = 1,50.
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 4);
        var segundaConta = await BodyAsync<CmPaga>(await SendAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }), HttpStatusCode.Created);
        Assert.Equal((150L, 2), (segundaConta.ValorCentavos, segundaConta.Lancamentos));
        var resumo = (await CmListAsync(client, t.Dono)).Resumo.Single();
        Assert.Equal((0L, 250L), (resumo.AbertaCentavos, resumo.PagaCentavos));
    }

    [Fact]
    public async Task Paying_creates_one_bill_to_pay_with_the_net_amount_marks_the_entries_and_audits_and_the_denied_and_foreign_cases_change_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        _ = await CmTeamAsync(client, t.Dono);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-P", "Chopp", 1000);
        await CmRuleAsync(client, t.Dono, 10m, false, true);
        var vendas = new List<CmVenda>();
        for (var i = 0; i < 3; i++)
        {
            vendas.Add(await CmSellAsync(client, t, t.Garcom, chopp, 2));
        }

        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 3);
        var abertas = (await CmListAsync(client, t.Dono)).Lancamentos;

        // Denied: the waiter, no session, and an owner of another organization (the waiter is not there for them).
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Garcom, new { garcomId = Garcom, venceEm = Vencimento }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", null, new { garcomId = Garcom, venceEm = Vencimento }, HttpStatusCode.Unauthorized);
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.DonoB, new { garcomId = Garcom, venceEm = Vencimento }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Guid.NewGuid(), venceEm = Vencimento }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento, lancamentoIds = Array.Empty<Guid>() }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento, lancamentoIds = new[] { Guid.NewGuid() } }, HttpStatusCode.Conflict, "encerrado");
        foreach (var data in new[] { new DateOnly(2000, 1, 1), DateOnly.FromDateTime(DateTime.UtcNow).AddYears(6), DateOnly.MaxValue })
        {
            await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = data }, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Equal(0L, await CountAsync("comissoes_lancamentos WHERE situacao = 'paga'"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'comissao:pagar'"));

        // Only the chosen entry goes: one bill of 2,00 in the category Pessoal, due on the given day, with the name of the waiter.
        var escolhida = abertas.First();
        var uma = await BodyAsync<CmPaga>(await SendAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento, lancamentoIds = new[] { escolhida.Id } }), HttpStatusCode.Created);
        Assert.Equal((200L, 1), (uma.ValorCentavos, uma.Lancamentos));
        var conta = (await BodyAsync<CmContaDetalhe>(await SendAsync(client, HttpMethod.Get, $"/financeiro/contas-a-pagar/{uma.ContaPagarId:D}", t.Dono), HttpStatusCode.OK)).Conta;
        Assert.Equal((200L, "Pessoal", "Comissao Maria Souza", Vencimento, "aberta"), (conta.ValorCentavos, conta.Categoria, conta.Descricao, conta.VenceEm, conta.Situacao));

        // The rest goes together as a second bill; then nothing is open.
        var resto = await BodyAsync<CmPaga>(await SendAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }), HttpStatusCode.Created);
        Assert.Equal((400L, 2), (resto.ValorCentavos, resto.Lancamentos));
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }, HttpStatusCode.Conflict, "sem-saldo");
        var depois = await CmListAsync(client, t.Dono);
        Assert.All(depois.Lancamentos, l => Assert.Equal("paga", l.Situacao));
        Assert.Equal(uma.ContaPagarId, depois.Lancamentos.Single(l => l.Id == escolhida.Id).ContaPagarId);
        Assert.Equal((0L, 600L), (depois.Resumo.Single().AbertaCentavos, depois.Resumo.Single().PagaCentavos));
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'comissao:pagar' AND resultado = 'sucesso'"));
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'conta-pagar:criar' AND resultado = 'sucesso'"));
        Assert.Equal(0L, await CountAsync($"comissoes_lancamentos WHERE id = '{escolhida.Id:D}' AND situacao <> 'paga'"));
    }

    [Fact]
    public async Task Adjusting_and_deleting_need_a_reason_the_limited_permission_and_an_open_sale_entry_and_are_audited_with_before_and_after()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        _ = await CmTeamAsync(client, t.Dono);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-J", "Chopp", 1000);
        await CmRuleAsync(client, t.Dono, 10m, false, true);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var limitado = await perfis.CriarAsync(dono, "Gerente de comissao", [new RegraDeAcesso(RuleEffect.Allow, "comissao:ver"), new RegraDeAcesso(RuleEffect.Allow, "comissao:ajustar", MaxValueCents: 100)]);
        Assert.Equal(ResultadoGestao.Ok, limitado.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Mudo, limitado.Id!.Value));
        var gerente = await FreshTokenAsync(api, Mudo);
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 2);
        var (primeira, segunda) = ((await CmListAsync(client, t.Dono)).Lancamentos[0], (await CmListAsync(client, t.Dono)).Lancamentos[1]);
        var url = $"{Comissoes}/{primeira.Id:D}";

        // Above the limit (a change of 2,00 against R$ 1,00): refused, nothing changes, the denial is audited; the limited rule shows in the session's permissions.
        await AssertForbiddenEmptyAsync(await SendAsync(client, HttpMethod.Put, url, gerente, new { valorCentavos = 0, motivo = "casa pagou a gorjeta", versao = 1 }));
        Assert.Equal((200L, 1), ((await CmListAsync(client, t.Dono)).Lancamentos.Single(l => l.Id == primeira.Id).ValorCentavos, (await CmListAsync(client, t.Dono)).Lancamentos.Single(l => l.Id == primeira.Id).Versao));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'acesso:negar' AND resultado = 'negado' AND depois->>'permissao' = 'comissao:ajustar'"));
        using (var permissoes = JsonDocument.Parse(await (await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", gerente)).Content.ReadAsStringAsync()))
        {
            Assert.Contains("comissao:ajustar", permissoes.RootElement.GetProperty("permissoes").EnumerateArray().Select(p => p.GetString()));
        }

        // Bad input: no reason, a short one, a negative value, an absurd value.
        foreach (var corpo in new object[] { new { valorCentavos = 150, motivo = "", versao = 1 }, new { valorCentavos = 150, motivo = "ab", versao = 1 }, new { valorCentavos = -1, motivo = "motivo valido", versao = 1 }, new { valorCentavos = 100_000_001L, motivo = "motivo valido", versao = 1 } })
        {
            await ExpectAsync(client, HttpMethod.Put, url, gerente, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        // Within the limit (-0,50): applied with the reason, version bumped, the stale version refused.
        var ajustada = await BodyAsync<CmLancamento>(await SendAsync(client, HttpMethod.Put, url, gerente, new { valorCentavos = 150, motivo = "  gorjeta dividida  ", versao = 1 }), HttpStatusCode.OK);
        Assert.Equal((150L, 200L, "gorjeta dividida", 2, "aberta"), (ajustada.ValorCentavos, ajustada.ValorOriginalCentavos, ajustada.Motivo, ajustada.Versao, ajustada.Situacao));
        await ExpectAsync(client, HttpMethod.Put, url, gerente, new { valorCentavos = 140, motivo = "versao velha", versao = 1 }, HttpStatusCode.Conflict, "versao-desatualizada");
        var auditoria = Assert.Single(await QueryAsync(OrgA, UnitA, $"SELECT usuario_id, antes->>'valorCentavos', depois->>'valorCentavos', depois->>'motivo' FROM auditoria_registros WHERE acao = 'comissao:ajustar' AND objeto_id = '{primeira.Id:D}'", r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3))));
        Assert.Equal((Mudo, "200", "150", "gorjeta dividida"), auditoria);

        // Deleting: also needs the reason and the limit (the whole 1,50 is above R$ 1,00 for the manager; the owner has no limit).
        await ExpectAsync(client, HttpMethod.Post, $"{url}/excluir", t.Dono, new { motivo = "x", versao = 2 }, HttpStatusCode.BadRequest, "invalido");
        await AssertForbiddenEmptyAsync(await SendAsync(client, HttpMethod.Post, $"{url}/excluir", gerente, new { motivo = "lancamento duplicado", versao = 2 }));
        var excluida = await BodyAsync<CmLancamento>(await SendAsync(client, HttpMethod.Post, $"{url}/excluir", t.Dono, new { motivo = "lancamento duplicado", versao = 2 }), HttpStatusCode.OK);
        Assert.Equal(("excluida", 0L, 200L, "lancamento duplicado", 3), (excluida.Situacao, excluida.ValorCentavos, excluida.ValorOriginalCentavos, excluida.Motivo, excluida.Versao));
        await ExpectAsync(client, HttpMethod.Post, $"{url}/excluir", t.Dono, new { motivo = "de novo aqui", versao = 3 }, HttpStatusCode.Conflict, "encerrado");
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { valorCentavos = 10, motivo = "depois de excluir", versao = 3 }, HttpStatusCode.Conflict, "encerrado");
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'comissao:excluir' AND objeto_id = '{primeira.Id:D}' AND antes->>'valorCentavos' = '150' AND depois->>'situacao' = 'excluida'"));
        var resumo = (await CmListAsync(client, t.Dono)).Resumo.Single();
        Assert.Equal((200L, 2), (resumo.AbertaCentavos, resumo.Vendas));

        // Denied and foreign: the waiter, no session, the owner of another organization (RLS: the entry is not there) and an unknown id.
        await ExpectAsync(client, HttpMethod.Put, $"{Comissoes}/{segunda.Id:D}", t.Garcom, new { valorCentavos = 100, motivo = "garcom quer mais", versao = 1 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Put, $"{Comissoes}/{segunda.Id:D}", null, new { valorCentavos = 100, motivo = "sem sessao aqui", versao = 1 }, HttpStatusCode.Unauthorized);
        await ExpectAsync(client, HttpMethod.Put, $"{Comissoes}/{segunda.Id:D}", t.DonoB, new { valorCentavos = 100, motivo = "outra organizacao", versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, $"{Comissoes}/{Guid.NewGuid():D}/excluir", t.Dono, new { motivo = "id desconhecido", versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal((200L, 1), ((await CmListAsync(client, t.Dono)).Lancamentos.Single(l => l.Id == segunda.Id).ValorCentavos, (await CmListAsync(client, t.Dono)).Lancamentos.Single(l => l.Id == segunda.Id).Versao));
    }

    [Fact]
    public async Task A_waiter_sees_only_their_own_entries_and_figures_never_another_waiters_and_never_the_managers_route_and_another_organization_sees_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-V", "Chopp", 1000);
        await CmRuleAsync(client, t.Dono, 10m, false, true);
        var minha = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 1);
        var dela = await CmSellAsync(client, t, t.Garcom2, chopp, 3);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 3);

        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var proprias = await perfis.CriarAsync(dono, "Garcom com comissao", [new RegraDeAcesso(RuleEffect.Allow, "comissao:ver-proprias"), new RegraDeAcesso(RuleEffect.Allow, "comanda:ver")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom, proprias.Id!.Value));
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom2, proprias.Id!.Value));
        var (garcom, garcom2) = (await FreshTokenAsync(api, Garcom), await FreshTokenAsync(api, Garcom2));

        var minhas = await CmListAsync(client, garcom, $"{Comissoes}/proprias");
        Assert.Equal(2, minhas.Lancamentos.Count);
        Assert.All(minhas.Lancamentos, l => Assert.Equal(Garcom, l.GarcomId));
        Assert.DoesNotContain(minhas.Lancamentos, l => l.ComandaId == dela.ComandaId);
        var resumo = Assert.Single(minhas.Resumo);
        Assert.Equal((Garcom, 2, 3300L, 1650L, 300L, 0L), (resumo.GarcomId, resumo.Vendas, resumo.VendidoCentavos, resumo.TicketMedioCentavos, resumo.AbertaCentavos, resumo.PagaCentavos));
        Assert.False(string.IsNullOrWhiteSpace(resumo.Nome));

        // Asking for the other waiter changes nothing: the query has no way to name one; the other waiter sees theirs.
        Assert.Equal(dela.ComandaId, Assert.Single((await CmListAsync(client, garcom2, $"{Comissoes}/proprias", $"?garcomId={Garcom:D}")).Lancamentos).ComandaId);
        Assert.Empty((await CmListAsync(client, garcom, $"{Comissoes}/proprias", "?situacao=paga")).Lancamentos);
        Assert.Empty((await CmListAsync(client, garcom, $"{Comissoes}/proprias", "?de=2000-01-01&ate=2000-01-31")).Lancamentos);
        Assert.Equal(2, (await CmListAsync(client, garcom, $"{Comissoes}/proprias", $"?de={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&ate={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}")).Lancamentos.Count);
        await ExpectAsync(client, HttpMethod.Get, $"{Comissoes}/proprias?situacao=inventada", garcom, null, HttpStatusCode.BadRequest, "invalido");

        // The manager's list and statistics are not for the waiter; the owner sees all three; an organization of another owner sees none.
        await ExpectAsync(client, HttpMethod.Get, Comissoes, garcom, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, $"{Comissoes}?garcomId={Garcom2:D}", garcom, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, Comissoes, null, null, HttpStatusCode.Unauthorized);
        await ExpectAsync(client, HttpMethod.Get, $"{Comissoes}/proprias", null, null, HttpStatusCode.Unauthorized);
        var todas = await CmListAsync(client, t.Dono);
        Assert.Equal(3, todas.Lancamentos.Count);
        var daMaria = await CmListAsync(client, t.Dono, Comissoes, $"?garcomId={Garcom:D}&limite=1");
        Assert.Equal((1, Garcom, 2), (daMaria.Lancamentos.Count, daMaria.Lancamentos[0].GarcomId, Assert.Single(daMaria.Resumo).Vendas));
        Assert.Contains(minha.ComandaId, (await CmListAsync(client, t.Dono, Comissoes, $"?garcomId={Garcom:D}")).Lancamentos.Select(l => l.ComandaId));
        Assert.Equal(2, todas.Resumo.Count);
        var deOutraOrganizacao = await CmListAsync(client, t.DonoB);
        Assert.Empty(deOutraOrganizacao.Lancamentos);
        Assert.Empty(deOutraOrganizacao.Resumo);
        Assert.Empty((await CmListAsync(client, t.DonoB, $"{Comissoes}/proprias")).Lancamentos);
    }

    [Fact]
    public async Task Two_simultaneous_payments_of_the_same_entries_create_one_bill_and_one_refusal()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 10_000);
        var chopp = await CreateProductAsync(client, t.Dono, "CM-C", "Chopp", 1000);
        await CmRuleAsync(client, t.Dono, 10m, false, true);
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        _ = await CmSellAsync(client, t, t.Garcom, chopp, 2);
        await CmWaitAsync(client, t.Dono, l => l.Lancamentos.Count == 2);

        var corpo = new { garcomId = Garcom, venceEm = Vencimento };
        var respostas = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => SendAsync(client, HttpMethod.Post, $"{Comissoes}/pagar", t.Dono, corpo))));
        try
        {
            Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], respostas.Select(r => r.StatusCode).Order());
            Assert.Equal("sem-saldo", (await respostas.Single(r => r.StatusCode == HttpStatusCode.Conflict).Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }
        finally
        {
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }

        Assert.Equal(1L, await CountAsync("contas_pagar"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'comissao:pagar'"));
        Assert.Equal((400L, 0L), ((await CmListAsync(client, t.Dono)).Resumo.Single().PagaCentavos, (await CmListAsync(client, t.Dono)).Resumo.Single().AbertaCentavos));
    }
}
