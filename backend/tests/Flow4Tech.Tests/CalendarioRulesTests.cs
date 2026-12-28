using Flow4Tech.Calendario.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0233: the pure rules of the calendar (input, recurrence, exceptions, late tasks). Examples and properties; no I/O.</summary>
public sealed class CalendarioRulesTests
{
    private static readonly DateOnly Inicio = new(2026, 1, 31);

    private static Recorrencia Regra(string frequencia, int intervalo = 1, DateOnly? termina = null, int? total = null) => new(frequencia, intervalo, termina, total);

    [Fact]
    public void A_monthly_series_counts_from_the_start_and_clamps_short_months_without_drifting() =>
        Assert.Equal(
            [new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30), new DateOnly(2026, 5, 31)],
            RegrasDoCalendario.Expandir(Inicio, Regra(RegrasDoCalendario.Mensal), Inicio, new DateOnly(2026, 5, 31)));

    [Fact]
    public void A_yearly_series_of_the_leap_day_clamps_to_the_28th() =>
        Assert.Equal(
            [new DateOnly(2028, 2, 29), new DateOnly(2029, 2, 28), new DateOnly(2030, 2, 28), new DateOnly(2032, 2, 29)],
            RegrasDoCalendario.Expandir(new DateOnly(2028, 2, 29), Regra(RegrasDoCalendario.Anual), new DateOnly(2028, 1, 1), new DateOnly(2032, 12, 31)).Where(d => d.Year != 2031).ToList());

    [Fact]
    public void A_weekly_series_with_an_interval_skips_weeks() =>
        Assert.Equal(
            [new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 4)],
            RegrasDoCalendario.Expandir(new DateOnly(2026, 12, 7), Regra(RegrasDoCalendario.Semanal, 2), new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 10)));

    [Fact]
    public void A_series_ends_after_its_count_or_on_its_end_date_and_a_window_cuts_the_front()
    {
        Assert.Equal(3, RegrasDoCalendario.Expandir(Inicio, Regra(RegrasDoCalendario.Diaria, total: 3), Inicio, new DateOnly(2027, 1, 1)).Count);
        Assert.Equal(5, RegrasDoCalendario.Expandir(Inicio, Regra(RegrasDoCalendario.Diaria, termina: Inicio.AddDays(4)), Inicio, new DateOnly(2027, 1, 1)).Count);
        Assert.Equal([Inicio.AddDays(2), Inicio.AddDays(3)], RegrasDoCalendario.Expandir(Inicio, Regra(RegrasDoCalendario.Diaria), Inicio.AddDays(2), Inicio.AddDays(3)));
        Assert.Equal([Inicio], RegrasDoCalendario.Expandir(Inicio, null, Inicio.AddDays(-1), Inicio.AddDays(1)));
        Assert.Empty(RegrasDoCalendario.Expandir(Inicio, null, Inicio.AddDays(1), Inicio.AddDays(2)));
    }

    [Theory]
    [InlineData("diaria", 1, 0, 0, true)]
    [InlineData("quinzenal", 1, 0, 0, false)]
    [InlineData("diaria", 0, 0, 0, false)]
    [InlineData("diaria", 31, 0, 0, false)]
    [InlineData("semanal", 2, 5, 0, true)]
    [InlineData("semanal", 2, 5, 3, false)]
    [InlineData("semanal", 2, 0, 1001, false)]
    [InlineData("semanal", 2, -1, 0, false)]
    public void A_recurrence_needs_a_known_frequency_a_bounded_interval_and_one_kind_of_end(string frequencia, int intervalo, int terminaEmDias, int total, bool valida) =>
        Assert.Equal(valida, RegrasDoCalendario.Recorrencia(new Recorrencia(frequencia, intervalo, terminaEmDias == 0 ? null : Inicio.AddDays(terminaEmDias), total == 0 ? null : total), Inicio));

    [Theory]
    [InlineData("evento", true, null, null, true)]
    [InlineData("evento", true, "09:00", null, false)]
    [InlineData("evento", false, null, null, false)]
    [InlineData("evento", false, "09:00", null, true)]
    [InlineData("evento", false, "09:00", "09:00", false)]
    [InlineData("evento", false, "09:00", "10:30", true)]
    [InlineData("evento", false, "20:00", "02:00", true)]
    [InlineData("tarefa", false, "09:00", "10:30", true)]
    [InlineData("tarefa", false, "20:00", "02:00", false)]
    public void Hours_are_all_day_or_a_start_with_an_end_after_it_and_only_an_event_ends_on_the_next_day(string tipo, bool diaInteiro, string? inicio, string? fim, bool valido) =>
        Assert.Equal(valido, RegrasDoCalendario.Horas(tipo, diaInteiro, inicio is null ? null : TimeOnly.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture), fim is null ? null : TimeOnly.Parse(fim, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("Evento", "evento")]
    [InlineData(" tarefa ", "tarefa")]
    [InlineData("reuniao", null)]
    public void The_type_is_matched_ignoring_case(string tipo, string? esperado) => Assert.Equal(esperado, RegrasDoCalendario.Tipo(tipo));

    [Theory]
    [InlineData("#aabbcc", true, "#AABBCC")]
    [InlineData("", true, null)]
    [InlineData("azul", false, null)]
    [InlineData("#abc", false, null)]
    public void A_color_is_blank_or_six_hex_digits(string entrada, bool valida, string? esperada)
    {
        Assert.Equal(valida, RegrasDoCalendario.Cor(entrada, out var cor));
        if (valida)
        {
            Assert.Equal(esperada, cor);
        }
    }

    [Fact]
    public void An_open_task_is_late_after_its_day_or_its_time_and_nothing_else_is()
    {
        var hoje = new DateOnly(2026, 12, 9);
        var agora = new TimeOnly(15, 0);
        Assert.True(RegrasDoCalendario.Atrasada("tarefa", false, hoje.AddDays(-1), true, null, hoje, agora));
        Assert.False(RegrasDoCalendario.Atrasada("tarefa", false, hoje, true, null, hoje, agora));
        Assert.True(RegrasDoCalendario.Atrasada("tarefa", false, hoje, false, new TimeOnly(14, 0), hoje, agora));
        Assert.False(RegrasDoCalendario.Atrasada("tarefa", false, hoje, false, new TimeOnly(16, 0), hoje, agora));
        Assert.False(RegrasDoCalendario.Atrasada("tarefa", true, hoje.AddDays(-1), true, null, hoje, agora));
        Assert.False(RegrasDoCalendario.Atrasada("evento", false, hoje.AddDays(-1), true, null, hoje, agora));
    }

    [Fact]
    public void Exceptions_skip_move_complete_and_show_an_occurrence_that_moved_into_the_window()
    {
        var segunda = new DateOnly(2026, 12, 7);
        var item = new ItemDoCalendario(Guid.NewGuid(), "tarefa", "Limpar", null, segunda, true, null, null, null, null, Regra(RegrasDoCalendario.Semanal), false, [], 1);
        var excecoes = new[]
        {
            new ExcecaoDoCalendario(segunda.AddDays(7), true, false, null, null, null, null, null, null, false),
            new ExcecaoDoCalendario(segunda.AddDays(14), false, true, "Limpar tudo", null, segunda.AddDays(30), true, null, null, false),
            new ExcecaoDoCalendario(segunda.AddDays(21), false, false, null, null, null, null, null, null, true),
        };

        var dezembro = RegrasDoCalendario.Materializar(item, excecoes, segunda, segunda.AddDays(24), new DateOnly(2027, 6, 1), TimeOnly.MinValue);
        Assert.Equal([segunda, segunda.AddDays(21)], dezembro.Select(o => o.Data));
        Assert.Equal([false, true], dezembro.Select(o => o.Concluida));
        Assert.All(dezembro, o => Assert.Equal(o.Data == segunda, o.Atrasada));

        // The moved occurrence belongs to the window where it LANDS, not where the series produced it.
        var janela = RegrasDoCalendario.Materializar(item, excecoes, segunda.AddDays(28), segunda.AddDays(34), new DateOnly(2026, 12, 1), TimeOnly.MinValue);
        var movida = Assert.Single(janela, o => o.Editada);
        Assert.Equal(("Limpar tudo", segunda.AddDays(30), segunda.AddDays(14)), (movida.Titulo, movida.Data, movida.DataOriginal));
        Assert.Empty(RegrasDoCalendario.Materializar(item, excecoes, segunda.AddDays(14), segunda.AddDays(16), new DateOnly(2026, 12, 1), TimeOnly.MinValue));
    }

    private static readonly string[] Frequencias = [.. RegrasDoCalendario.Frequencias];

    private static OcorrenciaDoCalendario Ocorrencia(DateOnly data, TimeOnly? inicio, TimeOnly? fim, int? lembrete, bool concluida = false) =>
        new(Guid.NewGuid(), RegrasDoCalendario.Evento, "X", null, data, inicio is null, inicio, fim, null, null, [], false, data, false, concluida, false, lembrete);

    [Fact]
    public void A_reminder_is_due_from_its_lead_until_the_occurrence_ends_and_never_for_a_finished_or_unrequested_one()
    {
        var dia = new DateOnly(2030, 1, 7);
        var noite = Ocorrencia(dia, new TimeOnly(20, 0), new TimeOnly(22, 0), 120);
        Assert.False(RegrasDoCalendario.LembreteDevido(noite, dia.ToDateTime(new TimeOnly(17, 59))));
        Assert.True(RegrasDoCalendario.LembreteDevido(noite, dia.ToDateTime(new TimeOnly(18, 0))));
        Assert.True(RegrasDoCalendario.LembreteDevido(noite, dia.ToDateTime(new TimeOnly(22, 0))));
        Assert.False(RegrasDoCalendario.LembreteDevido(noite, dia.ToDateTime(new TimeOnly(22, 1))));
        var viraODia = Ocorrencia(dia, new TimeOnly(20, 0), new TimeOnly(2, 0), 120);
        Assert.True(RegrasDoCalendario.LembreteDevido(viraODia, dia.AddDays(1).ToDateTime(new TimeOnly(2, 0))));
        Assert.False(RegrasDoCalendario.LembreteDevido(viraODia, dia.AddDays(1).ToDateTime(new TimeOnly(2, 1))));
        var diaTodo = Ocorrencia(dia, null, null, 1440);
        Assert.False(RegrasDoCalendario.LembreteDevido(diaTodo, dia.AddDays(-2).ToDateTime(new TimeOnly(23, 59))));
        Assert.True(RegrasDoCalendario.LembreteDevido(diaTodo, dia.AddDays(-1).ToDateTime(TimeOnly.MinValue)));
        Assert.True(RegrasDoCalendario.LembreteDevido(diaTodo, dia.ToDateTime(new TimeOnly(23, 30))));
        Assert.False(RegrasDoCalendario.LembreteDevido(Ocorrencia(dia, null, null, null), dia.ToDateTime(TimeOnly.MinValue)));
        Assert.False(RegrasDoCalendario.LembreteDevido(Ocorrencia(dia, null, null, 0, concluida: true), dia.ToDateTime(TimeOnly.MinValue)));
        Assert.True(RegrasDoCalendario.Lembrete(null) && RegrasDoCalendario.Lembrete(0) && RegrasDoCalendario.Lembrete(10_080));
        Assert.False(RegrasDoCalendario.Lembrete(-1) || RegrasDoCalendario.Lembrete(10_081));
    }

    /// <summary>Against the obvious definition: two events share an hour when some minute belongs to both.</summary>
    [Property]
    public bool Two_events_are_at_the_same_time_when_some_minute_belongs_to_both(ushort inicioA, ushort fimA, ushort inicioB, ushort fimB, byte dias)
    {
        var dia = new DateOnly(2030, 1, 7);
        var (a, b) = (Evento(dia, inicioA, fimA), Evento(dia.AddDays((dias % 3) - 1), inicioB, fimB));
        var minutos = Enumerable.Range(-1440, 5 * 1440).Select(m => dia.ToDateTime(TimeOnly.MinValue).AddMinutes(m));

        var esperado = minutos.Any(m => Contem(a, m) && Contem(b, m));

        return RegrasDoCalendario.NaMesmaHora(a, b) == esperado && RegrasDoCalendario.NaMesmaHora(b, a) == esperado;

        static bool Contem((DateOnly Data, TimeOnly Inicio, TimeOnly Fim) e, DateTime m) => m >= e.Data.ToDateTime(e.Inicio) && m < RegrasDoCalendario.Termino(e.Data, e.Inicio, e.Fim);
        static (DateOnly Data, TimeOnly Inicio, TimeOnly Fim) Evento(DateOnly dia, ushort inicio, ushort fim) =>
            (dia, TimeOnly.MinValue.AddMinutes(inicio % 1440), TimeOnly.MinValue.AddMinutes(fim % 1440));
    }

    [Property]
    public Property Expanding_is_deterministic_ordered_inside_the_window_and_splits_without_loss(byte freq, byte intervalo, ushort inicioDias, ushort tamanho, ushort corte, byte total)
    {
        var regra = new Recorrencia(Frequencias[freq % 4], (intervalo % 30) + 1, null, total % 3 == 0 ? (total % 50) + 1 : null);
        var inicio = new DateOnly(2024, 1, 1).AddDays(inicioDias % 1500);
        var de = inicio.AddDays(-(tamanho % 40));
        var ate = de.AddDays((tamanho % 700) + 1);
        var meio = de.AddDays(corte % ((ate.DayNumber - de.DayNumber) + 1));

        var todas = RegrasDoCalendario.Expandir(inicio, regra, de, ate);
        var esquerda = RegrasDoCalendario.Expandir(inicio, regra, de, meio);
        var direita = RegrasDoCalendario.Expandir(inicio, regra, meio.AddDays(1), ate);
        return (todas.SequenceEqual(RegrasDoCalendario.Expandir(inicio, regra, de, ate))
            && todas.Zip(todas.Skip(1)).All(p => p.First < p.Second)
            && todas.All(d => d >= de && d <= ate && d >= inicio)
            && esquerda.Concat(direita).SequenceEqual(todas)
            && todas.All(d => RegrasDoCalendario.EhOcorrencia(inicio, regra, d))).ToProperty();
    }
}
