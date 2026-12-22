using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0287: the manual billing through the real routes against real PostgreSQL. A payment renews the paid period and takes the organization out of the delay and of the suspension (the app answers again on the next
/// request), with both trails and once per reference; an adjustment above the limit of the profile is refused with nothing written; the panel and the revenue of the cockpit add up what was seeded for an
/// administrator whose scope is exactly the seeded organizations. Same fixture and class as the organizations tests.
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private sealed record CobrancaLinhaDto(Guid OrganizacaoId, string Nome, string? PlanoNome, long? PrecoEmCentavos, long? ValorEmCentavos, DateTimeOffset Vencimento, int DiasDeAtraso, int ToleranciaRestanteDias, int DiasParaVencer);

    private sealed record CobrancaPagamentoDto(Guid OrganizacaoId, long ValorEmCentavos, string Referencia, string Por);

    private sealed record CobrancaDto(
        long MrrEmCentavos,
        int AssinaturasAtivas,
        long AReceberEmCentavos,
        long EmAtrasoEmCentavos,
        int Suspensas,
        long SuspensasEmCentavos,
        string Moeda,
        List<CobrancaLinhaDto> Atrasadas,
        List<CobrancaLinhaDto> Proximos,
        List<CobrancaPagamentoDto> Recentes,
        string Provedor,
        int? LimiteDoAjustePercentual);

    private sealed record AjusteDto(long PrecoEmCentavos, long ValorEmCentavos, int Percentual);

    private sealed record ReceitaDto(long MrrEmCentavos, long EmAtrasoEmCentavos, string Moeda);

    private sealed record VisaoComReceitaDto(int Ativas, int EmAtraso, ReceitaDto? Receita);

    private static string Hoje() => DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<(HttpStatusCode Status, string? Codigo, int? Limite)> CobrancaAtoAsync(string token, string caminho, object corpo)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, caminho, token, corpo);
        if (resposta.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict && resposta.Content.Headers.ContentLength != 0)
        {
            var recusa = await resposta.Content.ReadFromJsonAsync<RecusaDto>(Web);
            return (resposta.StatusCode, recusa?.Codigo, recusa?.Limite);
        }

        return (resposta.StatusCode, null, null);
    }

    [Fact]
    public async Task R9_Estado_A_payment_takes_the_organization_out_of_the_delay_and_of_the_suspension_once_per_reference_with_both_trails()
    {
        var (superEmail, token) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoComDonoAsync(token);
        await AssinaturaNoBancoAsync(org, "periodo_pago_ate = now() - interval '3 days'");
        Assert.True((await AssinaturaAsync(token, org)).EmAtraso);

        // Late, inside the tolerance: the payment renews the period for 30 days from today and the delay is gone.
        var pagamento = $"/control/api/organizacoes/{org}/pagamentos";
        Assert.Equal(HttpStatusCode.OK, (await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 34900, pagoEm = Hoje(), referencia = "PIX-E2E-0001", observacao = "Conciliado" })).Status);
        var paga = await AssinaturaAsync(token, org);
        Assert.False(paga.EmAtraso);
        Assert.InRange(paga.PeriodoPagoAte!.Value, DateTimeOffset.UtcNow.AddDays(29.9), DateTimeOffset.UtcNow.AddDays(30.1));
        Assert.Contains(paga.Historico, e => e.Acao == "assinatura:registrar-pagamento");

        // The same reference again: refused, the period does not move.
        var repetido = await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 34900, pagoEm = Hoje(), referencia = "PIX-E2E-0001" });
        Assert.Equal((HttpStatusCode.Conflict, "referencia-ja-registrada"), (repetido.Status, repetido.Codigo));
        Assert.Equal(paga.PeriodoPagoAte, (await AssinaturaAsync(token, org)).PeriodoPagoAte);

        // Invalid input writes nothing.
        Assert.Equal("valor-invalido", (await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 0, pagoEm = Hoje(), referencia = "X" })).Codigo);
        Assert.Equal("data-invalida", (await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 100, pagoEm = DateTime.UtcNow.AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), referencia = "X" })).Codigo);
        Assert.Equal("referencia-invalida", (await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 100, pagoEm = Hoje(), referencia = "  " })).Codigo);

        // Past the tolerance the routine suspends it (reading only); the app refuses writes. A payment brings it back at once.
        await AssinaturaNoBancoAsync(org, "periodo_pago_ate = now() - interval '20 days'");
        Assert.True(await Rotina().ExecutarAsync(DateTimeOffset.UtcNow, CancellationToken.None) >= 1);
        Assert.Equal("suspensa", (await AssinaturaAsync(token, org)).Estado);
        Assert.Equal("assinatura-somente-leitura", (await DoAppAsync(HttpMethod.Post, "/unidades", dono, new { nome = "Praia" })).Recusa?.Codigo);
        Assert.Equal(HttpStatusCode.OK, (await CobrancaAtoAsync(token, pagamento, new { valorEmCentavos = 69800, pagoEm = Hoje(), referencia = "BOLETO-0002" })).Status);
        var reativada = await AssinaturaAsync(token, org);
        Assert.Equal(("ativa", "total", false), (reativada.Estado, reativada.Acesso, reativada.EmAtraso));
        Assert.Null((await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Recusa);

        // Two payments stored, never changed by the platform role (it only reads them).
        Assert.Equal(["2"], await ConsultarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_pagamentos WHERE organizacao_id = @o", ("o", org)));
        Assert.Equal(["False", "True"], await ConsultarAsync(db.OwnerConnection, "SELECT has_table_privilege('flow4tech_plataforma', 'plataforma_pagamentos', p) FROM unnest(ARRAY['INSERT', 'SELECT']) p"));
        Assert.Equal(["False"], await ConsultarAsync(db.OwnerConnection, "SELECT has_table_privilege('flow4tech_app', 'plataforma_pagamentos', 'SELECT')"));

        // Platform trail: attempt first, then the act with the money and the reference; organization trail: the change of the subscription naming the administrator.
        var trilha = await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND (acao = 'assinatura:registrar-pagamento' OR depois LIKE '%registrar-pagamento%') ORDER BY sequencia", ("o", org.ToString("D")));
        Assert.Equal(["organizacao:tentar", "assinatura:registrar-pagamento", "organizacao:tentar", "organizacao:tentar", "assinatura:registrar-pagamento"], trilha);
        Assert.Single(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'assinatura:registrar-pagamento' AND depois LIKE '%BOLETO-0002%' AND depois LIKE '%69800%'", ("o", org.ToString("D"))));
        var daOrg = await DaOrganizacaoAsync(org, "SELECT depois->>'operador' || ' ' || (depois->>'referencia') FROM auditoria_registros WHERE acao = 'operacao:alterar-assinatura' AND depois->>'acao' = 'assinatura:registrar-pagamento' ORDER BY sequencia");
        Assert.Equal([$"{superEmail} PIX-E2E-0001", $"{superEmail} BOLETO-0002"], daOrg);
    }

    [Fact]
    public async Task An_adjustment_above_the_limit_of_the_profile_is_refused_and_the_panel_and_the_cockpit_add_up_what_was_seeded()
    {
        var (_, token) = await SuperAsync();
        var plano = await CriarPlanoAsync(token, null, null, 10000);
        var orgs = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var (criada, _, _) = await CriarOrganizacaoAsync(token);
            Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, criada.OrganizacaoId, plano.Id)).StatusCode);
            orgs.Add(criada.OrganizacaoId);
        }

        // Seed: one late 3 days (tolerance 5), one due in 10 days, one due in 40 days, one suspended.
        await AssinaturaNoBancoAsync(orgs[0], "periodo_pago_ate = now() - interval '3 days'");
        await AssinaturaNoBancoAsync(orgs[1], "periodo_pago_ate = now() + interval '10 days'");
        await AssinaturaNoBancoAsync(orgs[2], "periodo_pago_ate = now() + interval '40 days'");
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, orgs[3], "/suspender", new { modo = "leitura", motivo = "Cobranca em aberto" })).Status);
        var (_, financeiro) = await AdministradorAsync("financeiro", orgs);

        // The limit of the financial profile is 20% (parameters): 21% is refused with the limit, nothing written; 20% passes; a second one for the same charge is refused.
        var ajuste = $"/control/api/organizacoes/{orgs[1]}/ajuste-de-cobranca";
        Assert.Equal((HttpStatusCode.Conflict, "acima-do-limite", (int?)20), await CobrancaAtoAsync(financeiro, ajuste, new { valorEmCentavos = 7900, motivo = "Desconto pontual" }));
        Assert.Equal(["0"], await ConsultarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_ajustes_de_cobranca WHERE organizacao_id = @o", ("o", orgs[1])));
        using (var feito = await EnviarAsync(HttpMethod.Post, ajuste, financeiro, new { valorEmCentavos = 8000, motivo = "Desconto pontual" }))
        {
            Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
            Assert.Equal(new AjusteDto(10000, 8000, 20), await LerAsync<AjusteDto>(feito));
        }

        Assert.Equal("ja-ajustada", (await CobrancaAtoAsync(financeiro, ajuste, new { valorEmCentavos = 9000, motivo = "Outro desconto" })).Codigo);
        Assert.Equal("motivo-obrigatorio", (await CobrancaAtoAsync(financeiro, ajuste, new { valorEmCentavos = 9000 })).Codigo);
        Assert.Single(await ConsultarAsync(db.OwnerConnection, "SELECT 1 FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'cobranca:ajustar' AND depois LIKE '%Desconto pontual%'", ("o", orgs[1].ToString("D"))));
        // The super admin has no limit.
        Assert.Equal(HttpStatusCode.OK, (await CobrancaAtoAsync(token, $"/control/api/organizacoes/{orgs[0]}/ajuste-de-cobranca", new { valorEmCentavos = 1000, motivo = "Acordo do dono" })).Status);

        // The panel of the scoped administrator: exactly the seeded numbers.
        var painel = await LerAsync<CobrancaDto>(await EnviarAsync(HttpMethod.Get, "/control/api/cobranca", financeiro));
        Assert.Equal((30000L, 3, 8000L, 1000L, 1, 10000L, "BRL", "manual", (int?)20), (painel.MrrEmCentavos, painel.AssinaturasAtivas, painel.AReceberEmCentavos, painel.EmAtrasoEmCentavos, painel.Suspensas, painel.SuspensasEmCentavos, painel.Moeda, painel.Provedor, painel.LimiteDoAjustePercentual));
        var atrasada = Assert.Single(painel.Atrasadas);
        Assert.Equal((orgs[0], 3, 2, 1000L, 10000L, plano.Nome), (atrasada.OrganizacaoId, atrasada.DiasDeAtraso, atrasada.ToleranciaRestanteDias, atrasada.ValorEmCentavos, atrasada.PrecoEmCentavos, atrasada.PlanoNome));
        var proxima = Assert.Single(painel.Proximos);
        Assert.Equal((orgs[1], 10, 8000L), (proxima.OrganizacaoId, proxima.DiasParaVencer, proxima.ValorEmCentavos));

        // The cockpit shows the same revenue to whoever may see billing, and none to a profile without cobranca:ver.
        var visao = await LerAsync<VisaoComReceitaDto>(await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral", financeiro));
        Assert.Equal(new ReceitaDto(30000, 1000, "BRL"), visao.Receita);
        var (_, suporte) = await AdministradorAsync("suporte", orgs);
        Assert.Null((await LerAsync<VisaoComReceitaDto>(await EnviarAsync(HttpMethod.Get, "/control/api/visao-geral", suporte))).Receita);

        // Permissions: support sees no billing and records nothing; reading cannot adjust; out of the scope is the same 404.
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Get, "/control/api/cobranca", suporte)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CobrancaAtoAsync(suporte, $"/control/api/organizacoes/{orgs[2]}/pagamentos", new { valorEmCentavos = 100, pagoEm = Hoje(), referencia = "X1" })).Status);
        var (_, leitura) = await AdministradorAsync("leitura", orgs);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, "/control/api/cobranca", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CobrancaAtoAsync(leitura, $"/control/api/organizacoes/{orgs[2]}/ajuste-de-cobranca", new { valorEmCentavos = 9000, motivo = "Nao pode" })).Status);
        var (_, fora) = await AdministradorAsync("financeiro", [Guid.NewGuid()]);
        Assert.Equal(HttpStatusCode.NotFound, (await CobrancaAtoAsync(fora, $"/control/api/organizacoes/{orgs[2]}/pagamentos", new { valorEmCentavos = 100, pagoEm = Hoje(), referencia = "X2" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await CobrancaAtoAsync(fora, $"/control/api/organizacoes/{orgs[2]}/ajuste-de-cobranca", new { valorEmCentavos = 9000, motivo = "Fora" })).Status);
        Assert.Equal(0, (await LerAsync<CobrancaDto>(await EnviarAsync(HttpMethod.Get, "/control/api/cobranca", fora))).AssinaturasAtivas);
    }
}
