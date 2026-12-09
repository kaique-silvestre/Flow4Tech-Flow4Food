using System.Globalization;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0231: the pure rules of the dashboard: the widget catalog and the choice per profile, the scoreboard windows and the age of a shift.</summary>
public sealed class DashboardRulesTests
{
    [Fact]
    public void Normalizing_keeps_the_catalog_order_drops_repeats_and_refuses_an_unknown_widget()
    {
        Assert.Equal([RegrasDeDashboard.Placar, RegrasDeDashboard.Garcons], RegrasDeDashboard.Normalizar([RegrasDeDashboard.Garcons, RegrasDeDashboard.Placar, RegrasDeDashboard.Garcons]));
        Assert.Empty(RegrasDeDashboard.Normalizar([])!);
        Assert.Null(RegrasDeDashboard.Normalizar([RegrasDeDashboard.Placar, "inexistente"]));
        Assert.Null(RegrasDeDashboard.Normalizar(null));
    }

    [Fact]
    public void A_profile_with_no_choice_means_default_so_it_wins_over_a_narrowed_one_and_the_union_covers_chosen_profiles()
    {
        Assert.Equal(RegrasDeDashboard.Widgets, RegrasDeDashboard.Configurados(0, []));
        IReadOnlyList<string> a = [RegrasDeDashboard.Garcons];
        IReadOnlyList<string> b = [RegrasDeDashboard.Placar, RegrasDeDashboard.Garcons];
        Assert.Equal([RegrasDeDashboard.Placar, RegrasDeDashboard.Garcons], RegrasDeDashboard.Configurados(2, [a, b]));
        Assert.Equal(RegrasDeDashboard.Widgets, RegrasDeDashboard.Configurados(2, [b]));
        Assert.Empty(RegrasDeDashboard.Configurados(1, [[]]));
    }

    [Theory]
    [InlineData(2026, 3, 15, "2026-03-14", "2026-03-01", "2026-02-01", "2026-02-28")]
    [InlineData(2026, 1, 1, "2025-12-31", "2026-01-01", "2025-12-01", "2025-12-31")]
    [InlineData(2024, 3, 31, "2024-03-30", "2024-03-01", "2024-02-01", "2024-02-29")]
    public void The_scoreboard_windows_follow_the_calendar_month(int ano, int mes, int dia, string ontem, string mesDe, string anteriorDe, string anteriorAte)
    {
        var j = RegrasDeDashboard.Janelas(new DateOnly(ano, mes, dia));
        Assert.Equal((new DateOnly(ano, mes, dia), Dia(ontem), Dia(mesDe), Dia(anteriorDe), Dia(anteriorAte)), (j.Hoje, j.Ontem, j.MesDe, j.MesAnteriorDe, j.MesAnteriorAte));
    }

    private static DateOnly Dia(string texto) => DateOnly.Parse(texto, CultureInfo.InvariantCulture);

    [Fact]
    public void A_shift_is_old_from_exactly_twelve_hours_and_minutes_never_go_negative()
    {
        var agora = new DateTimeOffset(2026, 3, 15, 20, 0, 0, TimeSpan.Zero);
        Assert.True(RegrasDeDashboard.CaixaAntigo(agora.AddHours(-12), agora));
        Assert.False(RegrasDeDashboard.CaixaAntigo(agora.AddHours(-12).AddSeconds(1), agora));
        Assert.Equal(90, RegrasDeDashboard.Minutos(agora.AddMinutes(-90).AddSeconds(-30), agora));
        Assert.Equal(0, RegrasDeDashboard.Minutos(agora.AddMinutes(5), agora));
    }
}
