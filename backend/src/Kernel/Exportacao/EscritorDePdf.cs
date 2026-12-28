using System.Globalization;
using System.Text;

namespace Flow4Tech.Kernel.Exportacao;

/// <summary>
/// The one writer of PDF files (F4-0369): A4 pages with text and horizontal lines, made with the standard library, no package. The fonts are Helvetica and Helvetica-Bold, which every reader has, so nothing is
/// embedded; they cover Windows-1252 (Portuguese and the rest of Western Europe), and a character outside it loses its accent or becomes <c>?</c>. Measures are in points, from the top left corner.
/// </summary>
public sealed class EscritorDePdf
{
    public const double Largura = 595;

    public const double Altura = 842;

    /// <summary>The characters of the codes 0x80 to 0x9F, where Windows-1252 differs from Latin-1; <c>\0</c>: not used.</summary>
    private const string De80A9F = "\u20AC\0\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\0\u017D\0\0\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\0\u017E\u0178";

    /// <summary>The width of each character of Helvetica, from the code 32 on, in thousandths of the font size (Adobe's metrics).</summary>
    private static readonly short[] Normal =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, 1015, 667,
        667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556, 333, 556, 556, 500,
        556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584, 350, 556, 350, 222, 556, 333, 1000,
        556, 556, 333, 1000, 667, 333, 1000, 350, 611, 350, 350, 222, 222, 333, 333, 350, 556, 1000, 333, 1000, 500, 333, 944, 350, 500, 667, 278, 333, 556, 556, 556, 556, 260,
        556, 333, 737, 370, 556, 584, 333, 737, 333, 400, 584, 333, 333, 333, 556, 537, 278, 333, 333, 365, 556, 834, 834, 834, 611, 667, 667, 667, 667, 667, 667, 1000, 722, 667,
        667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611, 556, 556, 556, 556, 556, 556, 889, 500, 556, 556, 556,
        556, 278, 278, 278, 278, 556, 556, 556, 556, 556, 556, 556, 584, 611, 556, 556, 556, 556, 500, 556, 500,
    ];

    private static readonly short[] Negrito =
    [
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611, 975, 722,
        722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556, 333, 556, 611, 556,
        611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584, 350, 556, 350, 278, 556, 500, 1000,
        556, 556, 333, 1000, 667, 333, 1000, 350, 611, 350, 350, 278, 278, 500, 500, 350, 556, 1000, 333, 1000, 556, 333, 944, 350, 500, 667, 278, 333, 556, 556, 556, 556, 280,
        556, 333, 737, 370, 556, 584, 333, 737, 333, 400, 584, 333, 333, 333, 611, 556, 278, 333, 333, 365, 556, 834, 834, 834, 611, 722, 722, 722, 722, 722, 722, 1000, 722, 667,
        667, 667, 667, 278, 278, 278, 278, 722, 722, 778, 778, 778, 778, 778, 584, 778, 722, 722, 722, 722, 667, 667, 611, 556, 556, 556, 556, 556, 556, 889, 556, 556, 556, 556,
        556, 278, 278, 278, 278, 611, 611, 611, 611, 611, 611, 611, 584, 611, 611, 611, 611, 611, 556, 611, 556,
    ];

    private readonly List<StringBuilder> _paginas = [new()];

    private readonly string _titulo;

    /// <summary>Starts a document with one empty page.</summary>
    /// <param name="titulo">What the reader shows as the name of the document.</param>
    public EscritorDePdf(string titulo)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        _titulo = titulo;
    }

    public int Paginas => _paginas.Count;

    public void NovaPagina() => _paginas.Add(new StringBuilder());

    /// <summary>One line of text on the page being written, or on <paramref name="pagina"/> (1-based). <paramref name="y"/> is the baseline; <paramref name="aDireita"/>: <paramref name="x"/> is where the text ends.</summary>
    public void Texto(double x, double y, string texto, double tamanho, bool negrito = false, bool aDireita = false, int? pagina = null)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var inicio = aDireita ? x - Medir(texto, tamanho, negrito) : x;
        var saida = _paginas[(pagina ?? _paginas.Count) - 1];
        _ = saida.Append(CultureInfo.InvariantCulture, $"BT /F{(negrito ? 2 : 1)} {tamanho:0.##} Tf {inicio:0.##} {Altura - y:0.##} Td (");
        foreach (var c in Codificar(texto))
        {
            _ = c is '(' or ')' or '\\' ? saida.Append('\\').Append(c) : saida.Append(c);
        }

        _ = saida.Append(") Tj ET\n");
    }

    /// <summary>A thin horizontal line on the page being written.</summary>
    public void Linha(double x, double y, double ate) =>
        _paginas[^1].Append(CultureInfo.InvariantCulture, $"0.5 w {x:0.##} {Altura - y:0.##} m {ate:0.##} {Altura - y:0.##} l S\n");

    /// <summary>How wide the text comes out.</summary>
    public static double Medir(string texto, double tamanho, bool negrito = false)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var larguras = negrito ? Negrito : Normal;
        return Codificar(texto).Sum(c => larguras[c - 32]) * tamanho / 1000;
    }

    /// <summary>The text in lines that fit in <paramref name="largura"/>, broken between words (a word wider than that is cut) and where the text itself breaks.</summary>
    public static IReadOnlyList<string> Quebrar(string texto, double largura, double tamanho, bool negrito = false)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var linhas = new List<string>();
        foreach (var paragrafo in texto.ReplaceLineEndings("\n").Split('\n'))
        {
            var linha = "";
            foreach (var palavra in Codificar(paragrafo, legivel: true).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var junto = linha.Length == 0 ? palavra : $"{linha} {palavra}";
                if (Medir(junto, tamanho, negrito) <= largura)
                {
                    linha = junto;
                    continue;
                }

                if (linha.Length > 0)
                {
                    linhas.Add(linha);
                }

                linha = "";
                foreach (var c in palavra)
                {
                    if (linha.Length > 0 && Medir(linha + c, tamanho, negrito) > largura)
                    {
                        linhas.Add(linha);
                        linha = "";
                    }

                    linha += c;
                }
            }

            linhas.Add(linha);
        }

        return linhas;
    }

    public byte[] Gerar()
    {
        // 1 catalog, 2 page tree, 3 and 4 fonts, 5 information; then each page and its contents.
        var objetos = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Lang (pt-BR) >>",
            $"<< /Type /Pages /Count {_paginas.Count} /Kids [{string.Join(' ', Enumerable.Range(0, _paginas.Count).Select(p => $"{6 + (2 * p)} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            $"<< /Title <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(_titulo))}> >>",
        };
        foreach (var pagina in _paginas)
        {
            objetos.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Largura} {Altura}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {objetos.Count + 2} 0 R >>");
            objetos.Add($"<< /Length {pagina.Length} >>\nstream\n{pagina}endstream");
        }

        // One char is one byte (Latin-1), so the length of the text is the position in the file, which the table at the end needs. The second line tells programs that the file is binary.
        var saida = new StringBuilder("%PDF-1.4\n%\u00E2\u00E3\u00CF\u00D3\n");
        var posicoes = new List<int>(objetos.Count);
        for (var i = 0; i < objetos.Count; i++)
        {
            posicoes.Add(saida.Length);
            _ = saida.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objetos[i]}\nendobj\n");
        }

        var tabela = saida.Length;
        _ = saida.Append(CultureInfo.InvariantCulture, $"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
        foreach (var posicao in posicoes)
        {
            _ = saida.Append(CultureInfo.InvariantCulture, $"{posicao:D10} 00000 n \n");
        }

        _ = saida.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{tabela}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(saida.ToString());
    }

    /// <summary>The text with one char per byte of Windows-1252 or, when <paramref name="legivel"/>, the same characters still as Unicode. Neither has control characters.</summary>
    private static string Codificar(string texto, bool legivel = false)
    {
        var saida = new StringBuilder(texto.Length);
        // Runes first: half of a surrogate pair cannot be normalized.
        foreach (var runa in string.Concat(texto.EnumerateRunes()).Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            var c = runa.IsBmp ? (char)runa.Value : '\0';
            if (Codigo(c) is null)
            {
                // Without the accent, when that is all that is missing.
                var simples = runa.ToString().Normalize(NormalizationForm.FormD)[0];
                c = Rune.IsControl(runa) ? ' ' : Codigo(simples) is null ? '?' : simples;
            }

            _ = saida.Append(legivel ? c : Codigo(c));
        }

        return saida.ToString();
    }

    private static char? Codigo(char c) =>
        c is (>= ' ' and <= '~') or (>= '\u00A0' and <= '\u00FF') ? c
        : c != '\0' && De80A9F.IndexOf(c, StringComparison.Ordinal) is >= 0 and var i ? (char)(0x80 + i)
        : null;
}
