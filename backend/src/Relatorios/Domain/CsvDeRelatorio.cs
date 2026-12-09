using System.Globalization;
using System.Text;

namespace Flow4Tech.Relatorios.Domain;

/// <summary>
/// The CSV of an exported report (F4-0228): semicolon separated with a decimal comma (what a Brazilian spreadsheet opens as columns), quoted when needed. A text cell that a spreadsheet
/// would run as a formula (it starts with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return) gets a leading apostrophe, so a product named <c>=HYPERLINK(...)</c> stays text.
/// </summary>
public static class CsvDeRelatorio
{
    public const char Separador = ';';

    private static readonly System.Buffers.SearchValues<char> PrecisaDeAspas = System.Buffers.SearchValues.Create(";\"\n\r");

    /// <summary>A text cell: defused against formulas, then quoted when it holds the separator, a quote or a line break.</summary>
    public static string Texto(string? valor)
    {
        var texto = valor ?? "";
        if (texto.Length > 0 && texto[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            texto = "'" + texto;
        }

        return texto.AsSpan().IndexOfAny(PrecisaDeAspas) >= 0 ? "\"" + texto.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : texto;
    }

    /// <summary>Integer cents as a decimal with a comma (<c>-12,05</c>); a number never needs the formula guard.</summary>
    public static string Dinheiro(long centavos) => Fracao(centavos);

    /// <summary>Basis points as a percentage with a comma (<c>2500</c> is <c>25,00</c>).</summary>
    public static string Percentual(long pontosBase) => Fracao(pontosBase);

    public static string Numero(long valor) => valor.ToString(CultureInfo.InvariantCulture);

    /// <summary>The document: a byte order mark (so the spreadsheet reads UTF-8), then one CRLF-ended line per row.</summary>
    public static string Documento(IEnumerable<IReadOnlyList<string>> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var texto = new StringBuilder("\uFEFF");
        foreach (var linha in linhas)
        {
            _ = texto.Append(string.Join(Separador, linha)).Append("\r\n");
        }

        return texto.ToString();
    }

    private static string Fracao(long centesimos)
    {
        var absoluto = Math.Abs((decimal)centesimos);
        return string.Create(CultureInfo.InvariantCulture, $"{(centesimos < 0 ? "-" : "")}{Math.Floor(absoluto / 100)},{absoluto % 100:00}");
    }
}
