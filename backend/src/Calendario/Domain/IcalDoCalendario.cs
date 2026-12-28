using System.Globalization;
using System.Text;

namespace Flow4Tech.Calendario.Domain;

/// <summary>
/// The read-only iCalendar feed (RFC 5545, F4-0312) of already materialized occurrences. Only the title and the time leave: never the description, the responsible people, money or a client name.
/// Times are floating (the unit's wall clock). One VEVENT per occurrence, so a series arrives already expanded.
/// </summary>
public static class IcalDoCalendario
{
    public const int JanelaPassadoEmDias = 30;

    public const int JanelaFuturoEmDias = 180;

    private const int LimiteDeOctetos = 75;

    public static string Gerar(IEnumerable<OcorrenciaDoCalendario> ocorrencias, DateTimeOffset geradoEm)
    {
        ArgumentNullException.ThrowIfNull(ocorrencias);
        var saida = new StringBuilder();
        Linha(saida, "BEGIN:VCALENDAR");
        Linha(saida, "VERSION:2.0");
        Linha(saida, "PRODID:-//Flow4Tech//Calendario//PT-BR");
        Linha(saida, "CALSCALE:GREGORIAN");
        Linha(saida, "METHOD:PUBLISH");
        Linha(saida, "X-WR-CALNAME:Flow4Tech");
        var carimbo = geradoEm.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        foreach (var o in ocorrencias.OrderBy(o => o.Data).ThenBy(o => o.HoraInicio ?? TimeOnly.MinValue).ThenBy(o => o.ItemId).ThenBy(o => o.DataOriginal))
        {
            Linha(saida, "BEGIN:VEVENT");
            Linha(saida, $"UID:{o.ItemId:N}-{o.DataOriginal:yyyyMMdd}@flow4tech");
            Linha(saida, $"DTSTAMP:{carimbo}");
            if (o.DiaInteiro || o.HoraInicio is null)
            {
                Linha(saida, $"DTSTART;VALUE=DATE:{o.Data:yyyyMMdd}");
                Linha(saida, $"DTEND;VALUE=DATE:{o.Data.AddDays(1):yyyyMMdd}");
            }
            else
            {
                Linha(saida, $"DTSTART:{o.Data:yyyyMMdd}T{o.HoraInicio.Value:HHmmss}");
                if (o.HoraFim is { } fim)
                {
                    Linha(saida, $"DTEND:{RegrasDoCalendario.Termino(o.Data, o.HoraInicio.Value, fim):yyyyMMdd'T'HHmmss}");
                }
            }

            Linha(saida, "SUMMARY:" + Escapar((o.Tipo == RegrasDoCalendario.Tarefa ? "Tarefa: " : "") + o.Titulo));
            Linha(saida, "END:VEVENT");
        }

        Linha(saida, "END:VCALENDAR");
        return saida.ToString();
    }

    private static string Escapar(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\n", StringComparison.Ordinal);

    /// <summary>Writes one content line folded at 75 octets (continuation lines start with one space), never splitting a UTF-8 character.</summary>
    private static void Linha(StringBuilder saida, string linha)
    {
        var octetos = 0;
        foreach (var rune in linha.EnumerateRunes())
        {
            var tamanho = rune.Utf8SequenceLength;
            if (octetos + tamanho > LimiteDeOctetos)
            {
                _ = saida.Append("\r\n ");
                octetos = 1;
            }

            _ = saida.Append(rune.ToString());
            octetos += tamanho;
        }

        _ = saida.Append("\r\n");
    }
}
