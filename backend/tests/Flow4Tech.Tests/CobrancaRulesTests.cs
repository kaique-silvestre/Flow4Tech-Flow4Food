using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0287: the pure rules of the manual billing: the payment renews the paid period and takes the organization out of the delay and of the suspension, the adjustment stays within the limit [L] of the profile, and the panel adds up what was seeded. No I/O.</summary>
public sealed class CobrancaRulesTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);

    private static AssinaturaDaOrganizacao Ativa(DateTimeOffset? pagoAte, DateTimeOffset? excecao = null) => new(EstadosDaAssinatura.Ativa, null, Agora.AddDays(-100), null, null, pagoAte, 5, excecao, null);

    private static AssinaturaDaOrganizacao Suspensa(DateTimeOffset? pagoAte) => new(EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura, Agora.AddDays(-2), "Fim da tolerância de atraso", null, pagoAte, 5, null, null);

    [Fact]
    public void A_payment_of_a_late_organization_renews_from_today_and_takes_it_out_of_the_delay()
    {
        var atrasada = Ativa(Agora.AddDays(-3), excecao: Agora.AddDays(2));
        Assert.True(atrasada.EmAtraso(Agora));

        var paga = MaquinaDaAssinatura.RegistrarPagamento(atrasada, Agora, travaDeEmergencia: false, reativar: true).Nova!;

        Assert.Equal(Agora.AddDays(MaquinaDaAssinatura.DiasDoPeriodoPago), paga.PeriodoPagoAte);
        Assert.False(paga.EmAtraso(Agora));
        Assert.Null(paga.ExcecaoAte);
        Assert.Equal(EstadosDaAssinatura.Ativa, paga.Estado);
    }

    [Fact]
    public void A_payment_before_the_due_date_adds_the_period_to_the_due_date()
    {
        var emDia = Ativa(Agora.AddDays(4));
        Assert.Equal(Agora.AddDays(4 + MaquinaDaAssinatura.DiasDoPeriodoPago), MaquinaDaAssinatura.RegistrarPagamento(emDia, Agora, false, true).Nova!.PeriodoPagoAte);
        // A house with no due date starts its period today.
        Assert.Equal(Agora.AddDays(MaquinaDaAssinatura.DiasDoPeriodoPago), MaquinaDaAssinatura.RegistrarPagamento(Ativa(null), Agora, false, true).Nova!.PeriodoPagoAte);
    }

    [Fact]
    public void A_payment_of_a_suspended_organization_reactivates_it_unless_asked_not_to_and_never_lifts_the_emergency_lock()
    {
        var suspensa = Suspensa(Agora.AddDays(-10));
        var reativada = MaquinaDaAssinatura.RegistrarPagamento(suspensa, Agora, false, reativar: true).Nova!;
        Assert.Equal((EstadosDaAssinatura.Ativa, (string?)null, NivelDeAcesso.Total), (reativada.Estado, reativada.Modo, reativada.Acesso(Agora)));
        Assert.Equal(Agora.AddDays(MaquinaDaAssinatura.DiasDoPeriodoPago), reativada.PeriodoPagoAte);

        var mantida = MaquinaDaAssinatura.RegistrarPagamento(suspensa, Agora, false, reativar: false).Nova!;
        Assert.Equal((EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura), (mantida.Estado, mantida.Modo));
        Assert.Equal(Agora.AddDays(MaquinaDaAssinatura.DiasDoPeriodoPago), mantida.PeriodoPagoAte);

        Assert.Equal(RecusasDaAssinatura.TravaDeEmergencia, MaquinaDaAssinatura.RegistrarPagamento(suspensa, Agora, travaDeEmergencia: true, reativar: true).Recusa);
    }

    [Theory]
    [InlineData(EstadosDaAssinatura.EmTeste)]
    [InlineData(EstadosDaAssinatura.Bloqueada)]
    [InlineData(EstadosDaAssinatura.Encerrada)]
    public void A_payment_is_refused_where_the_table_has_no_payment(string estado) =>
        Assert.Equal(RecusasDaAssinatura.TransicaoInvalida, MaquinaDaAssinatura.RegistrarPagamento(new AssinaturaDaOrganizacao(estado, null, Agora, null, null, null, 5, null, null), Agora, false, true).Recusa);

    [Theory]
    [InlineData(34900, 27920, 20, true)] // exactly 20%
    [InlineData(34900, 27919, 20, false)] // one cent over
    [InlineData(34900, 0, null, true)] // no limit (super admin)
    [InlineData(34900, 34900, null, false)] // no change
    [InlineData(34900, 34901, null, false)] // only a discount
    [InlineData(34900, -1, null, false)]
    public void An_adjustment_is_a_discount_within_the_limit_of_the_profile(long preco, long novo, int? limite, bool aceito) =>
        Assert.Equal(aceito, RegrasDeCobranca.Ajuste(preco, novo, limite) is null);

    [Fact]
    public void An_adjustment_above_the_limit_says_so_and_the_percent_is_rounded_up()
    {
        Assert.Equal(RecusasDaCobranca.AcimaDoLimite, RegrasDeCobranca.Ajuste(10000, 7900, 20));
        Assert.Equal(RecusasDaCobranca.ValorInvalido, RegrasDeCobranca.Ajuste(10000, 10000, 20));
        Assert.Equal(21, RegrasDeCobranca.Percentual(10000, 7900));
        Assert.Equal(1, RegrasDeCobranca.Percentual(10000, 9999));
    }

    [Fact]
    public void The_limit_of_the_adjustment_is_the_one_of_the_parameters_and_the_super_admin_has_none()
    {
        var limites = new LimitesDosPerfis { AjustePercentual = 15 };
        Assert.Equal(15, limites.PercentualDoAjuste(PerfisDaPlataforma.Financeiro));
        Assert.Null(limites.PercentualDoAjuste(PerfisDaPlataforma.Super));
    }

    [Fact]
    public void The_panel_adds_the_seeded_organizations_mrr_delays_with_tolerance_left_and_next_due_dates()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var d = Guid.NewGuid();
        var e = Guid.NewGuid();
        var f = Guid.NewGuid();
        var linhas = new[]
        {
            // late 3 days, tolerance 5: 2 days left; adjusted charge
            new CobrancaDaOrganizacao(a, "Atrasada", Ativa(Agora.AddDays(-3)), 34900, 30000),
            // due in 10 days
            new CobrancaDaOrganizacao(b, "Em dia", Ativa(Agora.AddDays(10)), 19900, null),
            // due in 40 days: in the MRR, not in the next due dates
            new CobrancaDaOrganizacao(c, "Longe", Ativa(Agora.AddDays(40)), 19900, null),
            // suspended: out of the MRR, in the suspended money
            new CobrancaDaOrganizacao(d, "Suspensa", Suspensa(Agora.AddDays(-20)), 34900, null),
            // no price (the pilot) and no due date
            new CobrancaDaOrganizacao(e, "Piloto", Ativa(null), null, null),
            // trial: nothing of it counts
            new CobrancaDaOrganizacao(f, "Teste", new AssinaturaDaOrganizacao(EstadosDaAssinatura.EmTeste, null, Agora, null, Agora.AddDays(5), null, 5, null, null), 19900, null),
        };

        var p = RegrasDeCobranca.Painel(linhas, Agora);

        Assert.Equal(34900 + 19900 + 19900, p.MrrEmCentavos);
        Assert.Equal(4, p.AssinaturasAtivas);
        Assert.Equal((1, 30000L), (p.Atrasadas.Count, p.EmAtrasoEmCentavos));
        var atrasada = Assert.Single(p.Atrasadas);
        Assert.Equal((a, 3, 2, 30000L, 34900L), (atrasada.OrganizacaoId, atrasada.DiasDeAtraso, atrasada.ToleranciaRestanteDias, atrasada.ValorEmCentavos, atrasada.PrecoEmCentavos));
        var proxima = Assert.Single(p.Proximos);
        Assert.Equal((b, 10, 19900L), (proxima.OrganizacaoId, proxima.DiasParaVencer, proxima.ValorEmCentavos));
        Assert.Equal(19900, p.AReceberEmCentavos);
        Assert.Equal((1, 34900L), (p.Suspensas, p.SuspensasEmCentavos));
    }
}
