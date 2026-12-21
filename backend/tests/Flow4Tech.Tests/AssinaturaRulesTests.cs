using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0286: the pure state machine of the subscription. The property: for EVERY sequence of acts (valid or not, any order, any amounts) the organization only ever moves along the approved table, an ended one never
/// moves again, a blocked one only leaves by the super admin, the dates that belong to a state are only there in it, and the access follows the state. No I/O.
/// </summary>
public sealed class AssinaturaRulesTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly ParametrosDeAssinatura Padrao = new();

    private static AssinaturaDaOrganizacao Em(string estado, string? modo = null) => new(estado, modo, Inicio, "x", null, null, 5, null, null);

    /// <summary>One act chosen by the byte, with amounts that are sometimes absurd so the refusals are exercised as much as the acceptances.</summary>
    private static MudancaDaAssinatura Agir(AssinaturaDaOrganizacao a, byte tipo, int numero, bool super, DateTimeOffset agora) => (tipo % 15) switch
    {
        0 => MaquinaDaAssinatura.IniciarTeste(a, agora, agora.AddDays((numero % 400) - 20)),
        1 => MaquinaDaAssinatura.ProrrogarTeste(a, agora, (numero % 90) - 10),
        2 => MaquinaDaAssinatura.Converter(a, agora, Padrao),
        3 => MaquinaDaAssinatura.Cortesia(a, agora, (numero % 90) - 10),
        4 => MaquinaDaAssinatura.ExcecaoManual(a, agora, agora.AddDays((numero % 30) - 5)),
        5 => MaquinaDaAssinatura.Suspender(a, Math.Abs(numero % 3) == 0 ? ModosDaSuspensao.Nenhum : Math.Abs(numero % 3) == 1 ? ModosDaSuspensao.Leitura : "x", agora, "m"),
        6 => MaquinaDaAssinatura.Bloquear(a, agora, "m"),
        7 => MaquinaDaAssinatura.Reativar(a, false, super, agora, "m"),
        8 => MaquinaDaAssinatura.Reativar(a, true, super, agora, "m", ModosDaSuspensao.Leitura),
        9 => MaquinaDaAssinatura.Encerrar(a, agora, "m", Padrao),
        10 => MaquinaDaAssinatura.FimDoTeste(a, agora, Padrao),
        11 => MaquinaDaAssinatura.FimDaTolerancia(a, agora, Padrao),
        12 => MaquinaDaAssinatura.FimDaJanela(a, agora),
        13 => MaquinaDaAssinatura.RegistrarPagamento(a, agora, travaDeEmergencia: numero % 7 == 0, reativar: numero % 2 == 0),
        _ => MaquinaDaAssinatura.Aplicar(a, EstadosDaAssinatura.Todos[Math.Abs(numero % 5)], ModosDaSuspensao.Nenhum, agora, "m", Padrao),
    };

    [Property]
    public bool No_sequence_of_acts_leaves_the_table((byte Tipo, int Numero, bool Super, byte Horas)[] atos, byte Inicial)
    {
        ArgumentNullException.ThrowIfNull(atos);
        var a = Em(EstadosDaAssinatura.Todos[Inicial % 5], null);
        a = a.Estado == EstadosDaAssinatura.Suspensa ? Em(a.Estado, ModosDaSuspensao.Leitura) : a;
        var agora = Inicio;
        foreach (var (tipo, numero, super, horas) in atos)
        {
            agora = agora.AddHours(horas % 30);
            var m = Agir(a, tipo, numero, super, agora);
            if (m.Feita == (m.Recusa is not null) || (!m.Feita && m.Recusa!.Length == 0))
            {
                return false;
            }

            if (!m.Feita)
            {
                continue;
            }

            var n = m.Nova!;
            if (n.Estado != a.Estado && !MaquinaDaAssinatura.Pode(a.Estado, n.Estado))
            {
                return false;
            }

            // The ended organization never changes state, and a blocked one leaves only by the super admin (or to be ended).
            if (a.Estado == EstadosDaAssinatura.Encerrada && n.Estado != EstadosDaAssinatura.Encerrada)
            {
                return false;
            }

            if (a.Estado == EstadosDaAssinatura.Bloqueada && n.Estado is EstadosDaAssinatura.Ativa or EstadosDaAssinatura.Suspensa && !super)
            {
                return false;
            }

            // What belongs to one state is only there in it.
            if ((n.Estado == EstadosDaAssinatura.Suspensa) != (n.Modo is not null) || (n.Estado != EstadosDaAssinatura.Encerrada && n.LeituraAte is not null))
            {
                return false;
            }

            // The access follows the state: only the five states, and nothing blocked or ended ever reads as total.
            var acesso = n.Acesso(agora);
            if (n.Estado is EstadosDaAssinatura.Bloqueada && acesso != NivelDeAcesso.Nenhum)
            {
                return false;
            }

            if ((n.Estado is EstadosDaAssinatura.EmTeste or EstadosDaAssinatura.Ativa) != (acesso == NivelDeAcesso.Total))
            {
                return false;
            }

            a = n;
        }

        return true;
    }

    [Theory]
    [InlineData("em_teste", "ativa", true)]
    [InlineData("em_teste", "suspensa", true)]
    [InlineData("em_teste", "bloqueada", false)]
    [InlineData("em_teste", "encerrada", true)]
    [InlineData("ativa", "suspensa", true)]
    [InlineData("ativa", "bloqueada", true)]
    [InlineData("ativa", "encerrada", true)]
    [InlineData("suspensa", "ativa", true)]
    [InlineData("suspensa", "bloqueada", true)]
    [InlineData("suspensa", "encerrada", true)]
    [InlineData("bloqueada", "ativa", true)]
    [InlineData("bloqueada", "suspensa", true)]
    [InlineData("bloqueada", "encerrada", true)]
    [InlineData("bloqueada", "em_teste", false)]
    [InlineData("suspensa", "em_teste", false)]
    [InlineData("encerrada", "ativa", false)]
    [InlineData("encerrada", "suspensa", false)]
    [InlineData("encerrada", "bloqueada", false)]
    [InlineData("encerrada", "encerrada", false)]
    public void R9_Estado_The_table_is_the_approved_one_plus_the_start_of_a_trial_only_from_active(string de, string para, bool permitida) =>
        Assert.Equal(permitida, MaquinaDaAssinatura.Pode(de, para));

    [Fact]
    public void R9_Estado_Only_the_super_admin_releases_a_blocked_organization()
    {
        var bloqueada = Em(EstadosDaAssinatura.Bloqueada);
        Assert.Equal(RecusasDaAssinatura.SoOSuperLibera, MaquinaDaAssinatura.Reativar(bloqueada, false, false, Inicio, "m").Recusa);
        Assert.Equal(RecusasDaAssinatura.SoOSuperLibera, MaquinaDaAssinatura.Reativar(bloqueada, true, false, Inicio, "m", ModosDaSuspensao.Leitura).Recusa);
        Assert.Equal(EstadosDaAssinatura.Ativa, MaquinaDaAssinatura.Reativar(bloqueada, false, true, Inicio, "m").Nova!.Estado);
        Assert.Equal((EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura), MaquinaDaAssinatura.Reativar(bloqueada, true, true, Inicio, "m", ModosDaSuspensao.Leitura).Nova! is { } n ? (n.Estado, n.Modo) : default);
        Assert.True(MaquinaDaAssinatura.Reativar(Em(EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Nenhum), false, false, Inicio, "m").Feita);
    }

    [Fact]
    public void R9_Estado_The_access_of_each_state_and_the_reading_window_of_an_ended_organization()
    {
        Assert.Equal(NivelDeAcesso.Total, Em(EstadosDaAssinatura.EmTeste).Acesso(Inicio));
        Assert.Equal(NivelDeAcesso.Total, Em(EstadosDaAssinatura.Ativa).Acesso(Inicio));
        Assert.Equal(NivelDeAcesso.Leitura, Em(EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura).Acesso(Inicio));
        Assert.Equal(NivelDeAcesso.Nenhum, Em(EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Nenhum).Acesso(Inicio));
        Assert.Equal(NivelDeAcesso.Nenhum, Em(EstadosDaAssinatura.Bloqueada).Acesso(Inicio));
        var encerrada = MaquinaDaAssinatura.Encerrar(Em(EstadosDaAssinatura.Ativa), Inicio, "fim", Padrao).Nova!;
        Assert.Equal(Inicio.AddDays(90), encerrada.LeituraAte);
        Assert.Equal(NivelDeAcesso.Leitura, encerrada.Acesso(Inicio.AddDays(89)));
        Assert.Equal(NivelDeAcesso.Nenhum, encerrada.Acesso(Inicio.AddDays(90)));
    }

    [Fact]
    public void The_tolerance_ends_at_the_later_of_the_due_date_plus_the_days_and_the_exception()
    {
        var ativa = Em(EstadosDaAssinatura.Ativa) with { PeriodoPagoAte = Inicio, ToleranciaDias = 5 };
        Assert.Equal(Inicio.AddDays(5), ativa.FimDaTolerancia);
        Assert.False(ativa.EmAtraso(Inicio.AddSeconds(-1)));
        Assert.True(ativa.EmAtraso(Inicio));
        var comExcecao = ativa with { ExcecaoAte = Inicio.AddDays(9) };
        Assert.Equal(Inicio.AddDays(9), comExcecao.FimDaTolerancia);
        Assert.Null(Em(EstadosDaAssinatura.Ativa).FimDaTolerancia);
        Assert.False(Em(EstadosDaAssinatura.Ativa).EmAtraso(Inicio.AddYears(5)));
        Assert.False(MaquinaDaAssinatura.FimDaTolerancia(ativa, Inicio.AddDays(5).AddSeconds(-1), Padrao).Feita);
        Assert.Equal((EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura), MaquinaDaAssinatura.FimDaTolerancia(ativa, Inicio.AddDays(5), Padrao).Nova! is { } n ? (n.Estado, n.Modo) : default);
    }

    [Fact]
    public void The_end_of_the_trial_follows_the_policy_and_the_trial_can_only_start_for_an_organization_that_never_paid()
    {
        var teste = MaquinaDaAssinatura.IniciarTeste(Em(EstadosDaAssinatura.Ativa), Inicio, Inicio.AddDays(30)).Nova!;
        Assert.Equal((EstadosDaAssinatura.EmTeste, Inicio.AddDays(30)), (teste.Estado, teste.TesteFim));
        Assert.False(MaquinaDaAssinatura.FimDoTeste(teste, Inicio.AddDays(30).AddSeconds(-1), Padrao).Feita);
        var suspensa = MaquinaDaAssinatura.FimDoTeste(teste, Inicio.AddDays(30), Padrao).Nova!;
        Assert.Equal((EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Leitura), (suspensa.Estado, suspensa.Modo));
        var tolerancia = MaquinaDaAssinatura.FimDoTeste(teste, Inicio.AddDays(30), new ParametrosDeAssinatura { FimDoTeste = OpcoesFimDoTeste.AtivaComTolerancia, ToleranciaDias = 7 }).Nova!;
        Assert.Equal((EstadosDaAssinatura.Ativa, Inicio.AddDays(30), 7), (tolerancia.Estado, tolerancia.PeriodoPagoAte, tolerancia.ToleranciaDias));
        Assert.Equal(RecusasDaAssinatura.JaTemPeriodoPago, MaquinaDaAssinatura.IniciarTeste(Em(EstadosDaAssinatura.Ativa) with { PeriodoPagoAte = Inicio }, Inicio, Inicio.AddDays(30)).Recusa);
        Assert.Equal(RecusasDaAssinatura.DataInvalida, MaquinaDaAssinatura.IniciarTeste(Em(EstadosDaAssinatura.Ativa), Inicio, Inicio).Recusa);
        Assert.Equal(Inicio.AddDays(40), MaquinaDaAssinatura.ProrrogarTeste(teste, Inicio.AddDays(1), 10).Nova!.TesteFim);
    }

    [Fact]
    public void Releasing_by_hand_after_the_tolerance_gives_a_fresh_exception_so_the_routine_does_not_suspend_again_at_once()
    {
        var suspensa = Em(EstadosDaAssinatura.Suspensa, ModosDaSuspensao.Nenhum) with { PeriodoPagoAte = Inicio.AddDays(-30), ToleranciaDias = 5 };
        var agora = Inicio;
        var ativa = MaquinaDaAssinatura.Reativar(suspensa, false, false, agora, "pagou fora").Nova!;
        Assert.Equal(agora.AddDays(5), ativa.ExcecaoAte);
        Assert.False(MaquinaDaAssinatura.FimDaTolerancia(ativa, agora.AddDays(1), Padrao).Feita);
        Assert.True(MaquinaDaAssinatura.FimDaTolerancia(ativa, agora.AddDays(5), Padrao).Feita);
    }

    [Fact]
    public void The_limits_of_the_profiles_come_from_the_parameters_and_the_super_admin_has_none()
    {
        var l = new LimitesDosPerfis();
        Assert.Equal(30, l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaProrrogarTeste, PerfisDaPlataforma.Financeiro));
        Assert.Equal(15, l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaProrrogarTeste, PerfisDaPlataforma.Operacoes));
        Assert.Equal(60, l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaConcederCortesia, PerfisDaPlataforma.Financeiro));
        Assert.Equal(15, l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaExcecaoManual, PerfisDaPlataforma.Financeiro));
        Assert.Null(l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaProrrogarTeste, PerfisDaPlataforma.Super));
        Assert.Equal(0, l.DiasDoLimite(PermissoesDaPlataforma.AssinaturaProrrogarTeste, PerfisDaPlataforma.Leitura));
    }
}
