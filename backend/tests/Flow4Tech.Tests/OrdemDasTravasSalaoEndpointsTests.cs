using System.Net;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0266: the lock order of ADR-003 in the rebuild of the reports, the cancellation of a paid comanda and the unit switch, through the real routes and consumers.</summary>
public sealed partial class ComandasEndpointsTests
{
    /// <summary>
    /// The rebuild is held in the middle (it already has the exclusive reports lock) while a closing is delivered. Before the fix the commission consumer had audited when the reports consumer started to wait:
    /// every audited write of the organization stopped, and the audit record at the end of the rebuild closed the cycle (40P01).
    /// </summary>
    [Fact]
    public async Task While_the_reports_are_rebuilt_a_delivered_closing_holds_no_audit_lock_so_the_floor_keeps_opening_comandas()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await CmRuleAsync(client, t.Dono, 10m, false, false);
        var comanda = await OpenAsync(client, t.Garcom);
        await WaitUntilAsync(async () => await CountAsync($"relatorio_comandas WHERE comanda_id = '{comanda.Id:D}'") == 1 && await CountAsync("outbox_eventos WHERE processado_em IS NULL") == 0);

        var org = new OrganizationContext(OrgA, UnitA);
        var unitOfWork = api.Services.GetRequiredService<IUnitOfWork>();
        var evento = new ComandaFechada(Guid.CreateVersion7(), comanda.Id, UnitA, comanda.Numero, 2000, DonoA, Garcom, 2000);
        Task<HttpStatusCode>? reconstrucao = null;
        Task<HttpStatusCode>? abertura = null;
        Task? entrega = null;
        var abriuDuranteAReconstrucao = false;
        await unitOfWork.ExecuteAsync(org, async ct =>
        {
            Assert.Equal(1, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), $"SELECT 1 FROM relatorio_comandas WHERE comanda_id = '{comanda.Id:D}' FOR UPDATE"));
            using (ExecutionContext.SuppressFlow())
            {
                reconstrucao = Task.Run(() => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, Reconstruir, t.Dono)), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 1);
            using (ExecutionContext.SuppressFlow())
            {
                entrega = Task.Run(
                    async () =>
                    {
                        await unitOfWork.ExecuteAsync(org, c => api.Services.GetRequiredService<IEventosDeComandas>().PublicarAsync(org, evento, c));
                        await api.Services.GetRequiredService<OutboxDispatcher>().DispatchAsync(org);
                    },
                    ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 2);
            using (ExecutionContext.SuppressFlow())
            {
                abertura = Task.Run(() => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, "/comandas", t.Garcom2, new { })), ct);
            }

            abriuDuranteAReconstrucao = await Task.WhenAny(abertura, Task.Delay(TimeSpan.FromSeconds(8), ct)) == abertura;
        });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Created, true), (await reconstrucao!, await abertura!, abriuDuranteAReconstrucao));
        await entrega!;
        await WaitUntilAsync(async () => await CountAsync($"outbox_eventos WHERE tipo = '{ComandaFechada.Type}' AND processado_em IS NOT NULL") == 1);
        Assert.Equal(0L, await CountAsync("outbox_eventos WHERE tentativas > 0"));
        Assert.Equal(1L, await CountAsync($"comissoes_lancamentos WHERE comanda_id = '{comanda.Id:D}' AND valor_centavos = 200"));
        Assert.Equal(1L, await CountAsync($"relatorio_comandas WHERE comanda_id = '{comanda.Id:D}' AND estado = 'fechada'"));
    }

    /// <summary>The consumers of one event share a transaction and run in registration order: the reports (shared lock first) must come before any consumer that audits or locks a business row.</summary>
    [Fact]
    public async Task The_reports_consumer_is_the_first_one_of_every_event_it_listens_to()
    {
        await using var api = new Api(_appConnection);
        var consumidores = api.Services.GetServices<IOutboxConsumer>().ToList();

        var deRelatorio = consumidores.Where(c => c.Name.StartsWith("relatorios.", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(deRelatorio);
        Assert.Contains(consumidores, c => c.EventType == ComandaFechada.Type && c.Name.StartsWith("equipe.", StringComparison.Ordinal));
        Assert.All(deRelatorio, c => Assert.Equal(c.Name, consumidores.First(o => o.EventType == c.EventType).Name));
    }

    /// <summary>Two comandas paid in the same two shifts, in opposite orders, cancelled together: each cancellation used to lock its first payment's shift and wait for the other's.</summary>
    [Fact]
    public async Task Cancelling_two_comandas_paid_in_the_same_two_shifts_in_opposite_orders_does_not_deadlock()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var caixa = await GiveCaixaProfileAsync(api, Supervisor, "Segundo caixa", Allow("caixa:ver"), Allow("caixa:abrir"), Allow("comanda:ver"), Allow("comanda:ver-comandas-de-outros"), Allow("comanda:receber-pagamento"), Allow("pagamento:registrar"));
        await OpenShiftAsync(client, t.Dono, 0);
        await OpenShiftAsync(client, caixa, 0);
        var (a, versaoA, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "TRV1");
        versaoA = (await PayOkAsync(client, t.Dono, a, 1000, versaoA)).ComandaVersao;
        versaoA = (await PayOkAsync(client, caixa, a, 1200, versaoA)).ComandaVersao;
        var (b, versaoB, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "TRV2");
        versaoB = (await PayOkAsync(client, caixa, b, 1000, versaoB)).ComandaVersao;
        versaoB = (await PayOkAsync(client, t.Dono, b, 1200, versaoB)).ComandaVersao;

        var cancelamentos = new List<Task<HttpStatusCode>>();
        await api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(new OrganizationContext(OrgA, UnitA), async ct =>
        {
            Assert.Equal(2, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), "SELECT 1 FROM turnos_caixa FOR UPDATE"));
            using (ExecutionContext.SuppressFlow())
            {
                cancelamentos.Add(Task.Run(() => IntercalacaoDeTravas.StatusAsync(CancelPaidAsync(client, t.Dono, a, versaoA, "desistiram")), ct));
                cancelamentos.Add(Task.Run(() => IntercalacaoDeTravas.StatusAsync(CancelPaidAsync(client, t.Dono, b, versaoB, "desistiram")), ct));
            }

            // Both wait on a shift; committing hands each of them its first one at the same moment.
            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 2);
        });

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK], await Task.WhenAll(cancelamentos));
        Assert.Equal(4L, await RefundRowsAsync());
        Assert.Equal([2200L, 2200L], await QueryAsync(OrgA, UnitA, "SELECT estornado_dinheiro_centavos FROM turnos_caixa", r => r.GetInt64(0)));
    }

    /// <summary>Ending a session (session row, then audit) against switching its unit, which used to audit first and then wait for the session row.</summary>
    [Fact]
    public async Task Switching_the_unit_does_not_deadlock_with_a_unit_of_work_that_locks_the_session_and_then_audits()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var status = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
            api.Services,
            _appConnection,
            new OrganizationContext(OrgA, UnitA),
            $"SELECT 1 FROM sessoes WHERE conta_id = '{DonoA:D}' FOR UPDATE",
            () => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, "/sessao/unidade-ativa", t.Dono, new { unidadeDestinoId = UnitA })));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'sessao:trocar-unidade' AND objeto_id = '{UnitA:D}'"));
    }

    /// <summary>F4-0268: the sheet changes two open entries in the opposite order of their ids while the payout of the waiter locks them by id: each used to hold the entry the other wanted.</summary>
    [Fact]
    public async Task Importing_new_values_of_two_commissions_does_not_deadlock_with_their_payout()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await CmTeamAsync(client, t.Dono);
        const string cab = "garcom;origem;valor;data\r\n";
        _ = await IcApplyAsync(client, t.Dono, ImpComissoes, cab + "Maria Souza;c1;10,00;\r\nMaria Souza;c2;10,00;\r\n");
        var porId = await QueryAsync(OrgA, UnitA, "SELECT origem_chave FROM comissoes_lancamentos ORDER BY id", r => r.GetString(0));

        var (pagamento, importacao) = await PagarEDepoisAsync(
            api,
            client,
            t.Dono,
            () => SendAsync(client, HttpMethod.Post, ImpComissoes, t.Dono, IcAplicar(Guid.NewGuid(), cab + $"Maria Souza;{porId[1]};11,00;\r\nMaria Souza;{porId[0]};11,00;\r\n")));

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Conflict), (pagamento, importacao));
        Assert.Equal(2L, await CountAsync("comissoes_lancamentos WHERE situacao = 'paga' AND valor_centavos = 1000"));
    }

    /// <summary>F4-0268: undoing an import that created one entry and changed an older one, against the payout of both.</summary>
    [Fact]
    public async Task Undoing_a_commission_import_does_not_deadlock_with_the_payout_of_its_entries()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await CmTeamAsync(client, t.Dono);
        const string cab = "garcom;origem;valor;data\r\n";
        _ = await IcApplyAsync(client, t.Dono, ImpComissoes, cab + "Maria Souza;c1;10,00;\r\n");
        var segunda = Guid.NewGuid();
        _ = await IcApplyAsync(client, t.Dono, ImpComissoes, cab + "Maria Souza;c1;11,00;\r\nMaria Souza;c2;10,00;\r\n", id: segunda);

        var (pagamento, desfazer) = await PagarEDepoisAsync(api, client, t.Dono, () => SendAsync(client, HttpMethod.Post, $"{ImpComissoes}/{segunda}/desfazer", t.Dono));

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Conflict), (pagamento, desfazer));
        Assert.Equal(2L, await CountAsync("comissoes_lancamentos WHERE situacao = 'paga'"));
    }

    /// <summary>Holds the entry with the lowest id until the payout waits for it and, behind the payout, <paramref name="rival"/> is blocked too; then lets both go.</summary>
    private async Task<(HttpStatusCode Pagamento, HttpStatusCode Rival)> PagarEDepoisAsync(Api api, HttpClient client, string token, Func<Task<HttpResponseMessage>> rival)
    {
        Task<HttpStatusCode>? pagamento = null;
        Task<HttpStatusCode>? outro = null;
        await api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(new OrganizationContext(OrgA, UnitA), async ct =>
        {
            Assert.Equal(1, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), "SELECT 1 FROM comissoes_lancamentos WHERE id = (SELECT id FROM comissoes_lancamentos ORDER BY id LIMIT 1) FOR UPDATE"));
            using (ExecutionContext.SuppressFlow())
            {
                pagamento = Task.Run(() => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, Comissoes + "/pagar", token, new { garcomId = Garcom, venceEm = Vencimento })), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 1);
            using (ExecutionContext.SuppressFlow())
            {
                outro = Task.Run(() => IntercalacaoDeTravas.StatusAsync(rival()), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 2);
        });
        return (await pagamento!, await outro!);
    }
}
