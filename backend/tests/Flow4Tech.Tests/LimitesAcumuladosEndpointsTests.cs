using System.Net;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0383: the per-operation limits of discount, refund and withdrawal are measured against what the object already took (the comanda, the payment, the shift) plus the operation asked, so repeating
/// the operation no longer goes around the limit.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    [Fact]
    public async Task Repeated_percent_discounts_are_measured_together_over_the_original_consumption_on_the_comanda_and_on_its_items()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gerente = (await GiveDiscountProfilesAsync(api)).Gerente; // 10 percent in each discount
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "ACUM1");
        var item = (await ItemsAsync(client, t.Garcom, comanda)).Itens.Single();

        // 5 percent of 2000 (100) and then 5 percent of the 1900 left (95): 195 of 2000, inside the 10 percent.
        var primeiro = await BodyAsync<DescontoAplicadoBody>(await PercentAsync(client, gerente, comanda, versao, 5m), HttpStatusCode.Created);
        var segundo = await BodyAsync<DescontoAplicadoBody>(await PercentAsync(client, gerente, comanda, primeiro.Conta.Versao, 5m), HttpStatusCode.Created);
        Assert.Equal(195L, segundo.Conta.DescontoCentavos);

        // A third 5 percent (90) would make 285 of 2000, the same 5 percent asked on the item (100 of its line) would make 295, and 7 cents more would make 202: all above 10 percent
        // (each percent discount may have gained half a cent by rounding, which is not counted against the person).
        await AssertForbiddenEmptyAsync(await PercentAsync(client, gerente, comanda, segundo.Conta.Versao, 5m));
        await AssertForbiddenEmptyAsync(await PercentAsync(client, gerente, comanda, segundo.Conta.Versao, 5m, item.Id));
        await AssertForbiddenEmptyAsync(await ValueAsync(client, gerente, comanda, segundo.Conta.Versao, 7));
        Assert.Equal((segundo.Conta.Versao, 2L), (await VersionOfAsync(comanda), await CountAsync("descontos_comanda")));

        // What is left of the 10 percent still goes (5 cents make exactly 200 of 2000), and the owner has no limit.
        var resto = await BodyAsync<DescontoAplicadoBody>(await ValueAsync(client, gerente, comanda, segundo.Conta.Versao, 5), HttpStatusCode.Created);
        var dono = await BodyAsync<DescontoAplicadoBody>(await PercentAsync(client, t.Dono, comanda, resto.Conta.Versao, 50m), HttpStatusCode.Created);
        Assert.Equal(1100L, dono.Conta.DescontoCentavos);
    }

    [Fact]
    public async Task Repeated_value_discounts_are_measured_by_the_cents_already_given_on_the_comanda()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(request, "Desconto por valor", [new RegraDeAcesso(RuleEffect.Allow, "comanda:ver"), new RegraDeAcesso(RuleEffect.Allow, "comanda:ver-comandas-de-outros"), new RegraDeAcesso(RuleEffect.Allow, "comanda:desconto", MaxValueCents: 300)]);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(request, Mudo, perfil.Id!.Value));
        var limitado = await FreshTokenAsync(api, Mudo);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "ACUM2");
        var item = (await ItemsAsync(client, t.Garcom, comanda)).Itens.Single();

        // R$ 3,00 in each discount: 2,00 goes, 1,01 more does not (on the comanda or on the item), 1,00 more does.
        var primeiro = await BodyAsync<DescontoAplicadoBody>(await ValueAsync(client, limitado, comanda, versao, 200), HttpStatusCode.Created);
        await AssertForbiddenEmptyAsync(await ValueAsync(client, limitado, comanda, primeiro.Conta.Versao, 101));
        await AssertForbiddenEmptyAsync(await ValueAsync(client, limitado, comanda, primeiro.Conta.Versao, 101, item.Id));
        var segundo = await BodyAsync<DescontoAplicadoBody>(await ValueAsync(client, limitado, comanda, primeiro.Conta.Versao, 100, item.Id), HttpStatusCode.Created);
        await AssertForbiddenEmptyAsync(await ValueAsync(client, limitado, comanda, segundo.Conta.Versao, 1));
        Assert.Equal(300L, (await QueryAsync(OrgA, UnitA, $"SELECT sum(aplicado_centavos) FROM descontos_comanda WHERE comanda_id = '{comanda:D}'", x => x.GetInt64(0))).Single());
    }

    [Fact]
    public async Task Partial_refunds_of_one_payment_are_measured_together_against_the_limit_of_the_profile()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gerente = await GiveRefundProfileAsync(api, Mudo, "Gerente de estorno", new RegraDeAcesso(RuleEffect.Allow, "pagamento:estornar", MaxValueCents: 1000));
        await OpenShiftAsync(client, t.Dono, 5000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "ACUM3");
        var pago = await PayOkAsync(client, t.Dono, comanda, 2200, versao);

        // R$ 10,00 in each refund: 6,00 goes, 4,01 more does not, 4,00 more does, and then not one cent.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, gerente, pago.Id, 600), HttpStatusCode.Created);
        await AssertRefundErrorAsync(await RefundAsync(client, gerente, pago.Id, 401), HttpStatusCode.Forbidden, "negado");
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, gerente, pago.Id, 400), HttpStatusCode.Created);
        await AssertRefundErrorAsync(await RefundAsync(client, gerente, pago.Id, 1), HttpStatusCode.Forbidden, "negado");
        await AssertRefundErrorAsync(await RefundAsync(client, gerente, pago.Id, null), HttpStatusCode.Forbidden, "negado");
        Assert.Equal((2L, -1000L), (await RefundRowsAsync(), await Single64Async("SELECT sum(valor_centavos) FROM estornos_pagamento")));

        // The owner hands the rest back.
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, pago.Id, null), HttpStatusCode.Created);
        Assert.Equal(-2200L, await Single64Async("SELECT sum(valor_centavos) FROM estornos_pagamento"));
    }

    [Fact]
    public async Task Withdrawals_of_one_shift_are_measured_together_against_the_limit_and_supplies_are_not()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        await SeedAsync(api);
        var (caixa, _) = await CashierAndManagerAsync(api); // R$ 100,00 in each supply and in each withdrawal
        await OpenedAsync(client, caixa, 50_000);

        // 60,00 goes, 40,01 more does not, 40,00 more does, and then not one cent.
        Assert.Equal(HttpStatusCode.Created, (await WithdrawAsync(client, caixa, 6_000)).StatusCode);
        using var acima = await WithdrawAsync(client, caixa, 4_001);
        Assert.Equal((HttpStatusCode.Forbidden, string.Empty), (acima.StatusCode, await acima.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Created, (await WithdrawAsync(client, caixa, 4_000)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await WithdrawAsync(client, caixa, 1)).StatusCode);
        Assert.Equal((2L, 10_000L), (await CountAsync("movimentos_caixa"), await Single64Async("SELECT sum(valor_centavos) FROM movimentos_caixa")));
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'acesso:negar' AND resultado = 'negado' AND depois->>'permissao' = 'caixa:sangria'"));

        // A supply puts money in: each one is measured alone.
        Assert.Equal(HttpStatusCode.Created, (await SupplyAsync(client, caixa, 10_000)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await SupplyAsync(client, caixa, 10_000)).StatusCode);
    }
}
