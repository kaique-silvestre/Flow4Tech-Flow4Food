using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0317: the pure rules of retention: plan over global, the month whose archiving is announced (once, 15 days before) and the defaults of decision 3.</summary>
public sealed class RetencaoRulesTests
{
    [Fact]
    public void The_defaults_are_the_approved_ones_and_the_definitive_deletion_is_off()
    {
        var r = new ParametrosDaPlataforma().Retencao;
        Assert.Equal((24, 60, 60, 60, 60, 90, 30, 15), (r.QuenteMeses, r.FinanceiroMeses, r.VendasMeses, r.AuditoriaMeses, r.AnexosMeses, r.NotificacoesDias, r.LogTecnicoDias, r.AvisoDias));
        Assert.False(RegrasDeRetencao.ExclusaoDefinitivaLigada);
        Assert.Empty(RegrasDeParametros.Validar(new ParametrosDaPlataforma { Acesso = new ParametrosDeAcesso { Ips = [new IpPermitido { Endereco = "203.0.113.7" }] } }, System.Net.IPAddress.Parse("203.0.113.7")));
    }

    [Theory]
    [InlineData(null, 24, 24)]
    [InlineData(12, 24, 12)]
    [InlineData(36, 24, 36)]
    public void The_plan_wins_over_the_global_hot_period(int? plano, int global, int esperado) =>
        Assert.Equal(esperado, RegrasDeRetencao.QuenteEfetivo(new ParametrosDeRetencao { QuenteMeses = global }, plano));

    [Fact]
    public void A_month_leaves_the_hot_layer_on_the_first_day_after_its_hot_months()
    {
        Assert.Equal(new DateOnly(2027, 1, 1), RegrasDeRetencao.DiaDoArquivamento(new DateOnly(2024, 12, 15), 24));
        Assert.Equal(new DateOnly(2026, 2, 1), RegrasDeRetencao.DiaDoArquivamento(new DateOnly(2025, 1, 1), 12));
    }

    [Theory]
    [InlineData("2026-12-16", 24, "2024-12-01")] // 16 days before the 1st of January: window not open yet (16 > 15)
    [InlineData("2026-12-17", 24, "2024-12-01")] // 15 days before: open
    [InlineData("2026-12-31", 24, "2024-12-01")] // the eve: still open
    [InlineData("2026-12-20", 12, "2025-12-01")]
    public void The_notice_window_opens_fifteen_days_before_the_archiving_of_the_oldest_hot_month(string hoje, int quente, string mes)
    {
        var dia = DateOnly.Parse(hoje, System.Globalization.CultureInfo.InvariantCulture);
        var esperado = DateOnly.Parse(mes, System.Globalization.CultureInfo.InvariantCulture);
        var aberto = RegrasDeRetencao.MesComAvisoAberto(dia, quente, 15);
        if (hoje == "2026-12-16")
        {
            Assert.Null(aberto);
        }
        else
        {
            Assert.Equal(esperado, aberto);
            Assert.True(RegrasDeRetencao.DiaDoArquivamento(esperado, quente).DayNumber - dia.DayNumber is >= 1 and <= 15);
        }
    }

    [Theory]
    [InlineData("2027-01-01")] // the archiving day itself: the next one is a month away
    [InlineData("2026-12-10")]
    public void Outside_the_window_nothing_is_announced(string hoje) =>
        Assert.Null(RegrasDeRetencao.MesComAvisoAberto(DateOnly.Parse(hoje, System.Globalization.CultureInfo.InvariantCulture), 24, 15));

    [Fact]
    public void Every_day_of_the_window_names_the_same_month_so_the_notice_is_once_per_month_to_archive()
    {
        var meses = Enumerable.Range(0, 400).Select(d => new DateOnly(2026, 1, 1).AddDays(d))
            .Select(d => RegrasDeRetencao.MesComAvisoAberto(d, 24, 15)).Where(m => m is not null).Distinct().ToList();
        Assert.Equal(13, meses.Count); // 400 days touch the windows of 13 consecutive months
        Assert.Equal(meses.Count, meses.Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(121)]
    public void The_hot_period_of_a_plan_stays_inside_one_to_one_hundred_twenty_months(int meses) => Assert.False(RegrasDeRetencao.QuenteValido(meses));

    [Fact]
    public void A_retention_outside_its_range_is_refused_with_the_path_of_the_field()
    {
        var invalidos = new ParametrosDaPlataforma { Retencao = new ParametrosDeRetencao { QuenteMeses = 0, AvisoDias = 61, LogTecnicoDias = 1 }, Acesso = new ParametrosDeAcesso { Ips = [new IpPermitido { Endereco = "203.0.113.7" }] } };
        var campos = RegrasDeParametros.Validar(invalidos, System.Net.IPAddress.Parse("203.0.113.7")).Select(p => p.Campo).ToList();
        Assert.Equal(["retencao.quenteMeses", "retencao.logTecnicoDias", "retencao.avisoDias"], campos);
    }
}
