using System.Text;
using Flow4Tech.Calendario.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0312: the pure rules of the iCal feed (RFC 5545 text, expanded recurrence, nothing sensitive). No I/O.</summary>
public sealed class IcalDoCalendarioRulesTests
{
    private static readonly string[] Frequencias = [RegrasDoCalendario.Diaria, RegrasDoCalendario.Semanal, RegrasDoCalendario.Mensal, RegrasDoCalendario.Anual];

    private static readonly DateTimeOffset Agora = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static ItemDoCalendario Item(string titulo, DateOnly data, Recorrencia? regra, string? descricao = "Cliente Maria R$ 90,00") =>
        new(Guid.CreateVersion7(), RegrasDoCalendario.Evento, titulo, descricao, data, true, null, null, null, null, regra, false, [Guid.NewGuid()], 1);

    [Fact]
    public void Text_is_escaped_timed_and_all_day_events_use_the_right_form_and_description_never_leaves()
    {
        var dia = new DateOnly(2030, 1, 7);
        var timed = Item("A;B,C\\D\nE", dia, null) with { DiaInteiro = false, HoraInicio = new TimeOnly(20, 0), HoraFim = new TimeOnly(22, 30) };
        var todo = Item("Feriado", dia, null);
        var texto = IcalDoCalendario.Gerar(RegrasDoCalendario.Materializar(timed, [], dia, dia, dia, TimeOnly.MinValue).Concat(RegrasDoCalendario.Materializar(todo, [], dia, dia, dia, TimeOnly.MinValue)), Agora);

        Assert.Contains("SUMMARY:A\\;B\\,C\\\\D\\nE\r\n", texto, StringComparison.Ordinal);
        Assert.Contains("DTSTART:20300107T200000\r\nDTEND:20300107T223000\r\n", texto, StringComparison.Ordinal);
        Assert.Contains("DTSTART;VALUE=DATE:20300107\r\nDTEND;VALUE=DATE:20300108\r\n", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Maria", texto, StringComparison.Ordinal);
        // The UID carries a random id, which may hold a "90" of its own (F4-0345): every other line is checked.
        var semId = string.Join("\r\n", texto.Split("\r\n").Where(l => !l.StartsWith("UID:", StringComparison.Ordinal)));
        Assert.DoesNotContain("90", semId.Replace("20300107", "", StringComparison.Ordinal).Replace("20300108", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.EndsWith("END:VCALENDAR\r\n", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void An_event_that_ends_after_midnight_ends_on_the_next_day_in_the_feed()
    {
        var dia = new DateOnly(2030, 1, 31);
        var show = Item("Show", dia, null) with { DiaInteiro = false, HoraInicio = new TimeOnly(20, 0), HoraFim = new TimeOnly(2, 0) };
        var texto = IcalDoCalendario.Gerar(RegrasDoCalendario.Materializar(show, [], dia, dia, dia, TimeOnly.MinValue), Agora);
        Assert.Contains("DTSTART:20300131T200000\r\nDTEND:20300201T020000\r\n", texto, StringComparison.Ordinal);
    }

    [Property]
    public Property A_series_becomes_one_event_per_occurrence_and_every_line_is_folded_within_75_octets(byte freq, byte intervalo, byte total, byte tamanhoTitulo)
    {
        var regra = new Recorrencia(Frequencias[freq % 4], (intervalo % 5) + 1, null, (total % 20) + 1);
        var inicio = new DateOnly(2030, 1, 7);
        var de = inicio.AddDays(-30);
        var ate = inicio.AddDays(180);
        var titulo = string.Concat(Enumerable.Repeat("Reunião ção ", (tamanhoTitulo % 30) + 1));
        var item = Item(titulo, inicio, regra);
        var ocorrencias = RegrasDoCalendario.Materializar(item, [], de, ate, inicio, TimeOnly.MinValue);
        var texto = IcalDoCalendario.Gerar(ocorrencias, Agora);

        var esperadas = RegrasDoCalendario.Expandir(inicio, regra, de, ate).Count;
        var linhas = texto.Split("\r\n", StringSplitOptions.None);
        var desdobrado = texto.Replace("\r\n ", "", StringComparison.Ordinal);
        return (texto.Split("BEGIN:VEVENT").Length - 1 == esperadas
            && esperadas == ocorrencias.Count
            && linhas.All(l => Encoding.UTF8.GetByteCount(l) <= 75)
            && !texto.Replace("\r\n", "", StringComparison.Ordinal).Contains('\n', StringComparison.Ordinal)
            && desdobrado.Contains("SUMMARY:" + titulo, StringComparison.Ordinal)
            && !desdobrado.Contains("Maria", StringComparison.Ordinal)).ToProperty();
    }
}
