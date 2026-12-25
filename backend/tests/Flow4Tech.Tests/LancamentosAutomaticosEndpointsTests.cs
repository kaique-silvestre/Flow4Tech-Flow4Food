using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Pagamentos.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0300: the shift close and the settlement of store credit post into the financial accounts, through the real routes and the real outbox (same fixture as the store credit). Once per event, even when the event is
/// delivered again; a unit with no cash account (or a method with no account) keeps the event pending with a reason.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record ContaFinanceiraCriada(Guid Id, long SaldoCentavos);

    private static Task<int> EntregarAsync(Api api) =>
        api.Services.GetRequiredService<OutboxDispatcher>().DispatchAsync(new OrganizationContext(OrgA, UnitA));

    private static async Task<Guid> ContaCaixaDaUnidadeAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/financeiro/contas-financeiras", token, new { nome = "Caixa do salão", tipo = "caixa", saldoInicialCentavos = 0, daOrganizacao = false });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContaFinanceiraCriada>())!.Id;
    }

    private async Task<List<(long Valor, string Origem)>> LancamentosAsync(Guid conta) =>
        await QueryAsync(OrgA, UnitA, $"SELECT valor_centavos, origem FROM lancamentos_financeiros WHERE conta_id = '{conta:D}' ORDER BY criado_em, id", r => (r.GetInt64(0), r.GetString(1)));

    private Task<List<int>> MarcarComoNaoEntreguesAsync(string tipo) =>
        QueryAsync(OrgA, UnitA, $"UPDATE outbox_eventos SET processado_em = NULL, falhou_em = NULL WHERE tipo = '{tipo}'", _ => 0);

    [Fact]
    public async Task A_closed_shift_posts_the_counted_cash_into_the_cash_account_once_even_when_delivered_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var conta = await ContaCaixaDaUnidadeAsync(client, t.Dono);
        _ = await OpenShiftAsync(client, t.Dono, 1000);
        using var fechamento = await SendAsync(client, HttpMethod.Post, "/caixa/turnos/atual/fechar", t.Dono, new { contadoCentavos = 1000 });
        Assert.Equal(HttpStatusCode.OK, fechamento.StatusCode);
        Assert.Empty(await LancamentosAsync(conta));

        await EntregarAsync(api);
        Assert.Equal([(1000L, "turno-caixa")], await LancamentosAsync(conta));
        Assert.Equal(1000L, (await QueryAsync(OrgA, UnitA, $"SELECT saldo_centavos FROM contas_financeiras WHERE id = '{conta:D}'", r => r.GetInt64(0))).Single());

        // The real outbox delivers the same event again (the inbox answers), then the consumer itself gets it again (its own key answers).
        _ = await MarcarComoNaoEntreguesAsync("caixa.fechado");
        await EntregarAsync(api);
        var payload = (await QueryAsync(OrgA, UnitA, "SELECT payload::text FROM outbox_eventos WHERE tipo = 'caixa.fechado'", r => r.GetString(0))).Single();
        await api.Services.GetRequiredService<LancamentosAutomaticos>().TurnoFechadoAsync(new OrganizationContext(OrgA, UnitA), System.Text.Json.JsonSerializer.Deserialize<Flow4Tech.Caixa.Application.CaixaFechado>(payload)!);
        Assert.Equal([(1000L, "turno-caixa")], await LancamentosAsync(conta));
        Assert.Equal(1000L, (await QueryAsync(OrgA, UnitA, $"SELECT saldo_centavos FROM contas_financeiras WHERE id = '{conta:D}'", r => r.GetInt64(0))).Single());
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'conta-financeira:lancar-automatico'"));
        Assert.Empty(await QueryAsync(OrgA, UnitA, "SELECT 1 FROM lancamentos_pendentes", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_unit_without_a_cash_account_keeps_the_event_pending_with_a_reason_and_the_consumer_does_not_fail()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await OpenShiftAsync(client, t.Dono, 500);
        using var fechamento = await SendAsync(client, HttpMethod.Post, "/caixa/turnos/atual/fechar", t.Dono, new { contadoCentavos = 500 });
        Assert.Equal(HttpStatusCode.OK, fechamento.StatusCode);

        await EntregarAsync(api);
        _ = await MarcarComoNaoEntreguesAsync("caixa.fechado");
        await EntregarAsync(api);

        var pendente = Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT origem, valor_centavos, motivo FROM lancamentos_pendentes", r => (r.GetString(0), r.GetInt64(1), r.GetString(2))));
        Assert.Equal(("turno-caixa", 500L, LancamentosAutomaticos.SemContaCaixa), pendente);
        Assert.Equal(0L, await CountAsync("outbox_eventos WHERE falhou_em IS NOT NULL"));
        Assert.Equal(0L, await CountAsync("lancamentos_financeiros"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'conta-financeira:pendenciar-lancamento'"));
    }

    [Fact]
    public async Task A_cash_settlement_of_store_credit_enters_the_cash_account_once_and_another_method_stays_pending()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var conta = await ContaCaixaDaUnidadeAsync(client, t.Dono);
        _ = await OpenShiftAsync(client, t.Dono, 1000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "QUIT3");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 1000);
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1000));
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "dinheiro"), 400), HttpStatusCode.Created);
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "pix"), 100), HttpStatusCode.Created);

        await EntregarAsync(api);
        _ = await MarcarComoNaoEntreguesAsync("fiado.quitado");
        await EntregarAsync(api);

        Assert.Equal([(400L, "fiado")], await LancamentosAsync(conta));
        var pendente = Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT origem, valor_centavos, motivo FROM lancamentos_pendentes", r => (r.GetString(0), r.GetInt64(1), r.GetString(2))));
        Assert.Equal(("fiado", 100L, LancamentosAutomaticos.MetodoSemConta), pendente);
        Assert.Equal(0L, await CountAsync("outbox_eventos WHERE falhou_em IS NOT NULL"));

        // Another organization sees none of it.
        Assert.Empty(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM lancamentos_pendentes", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync(OrgB, UnitB, "SELECT 1 FROM lancamentos_financeiros", r => r.GetInt32(0)));
    }
}
