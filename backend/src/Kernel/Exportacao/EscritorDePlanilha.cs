using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Flow4Tech.Kernel.Exportacao;

/// <summary>A list ready to leave the system: the headers and the rows. A cell is text, a number (<c>long</c>, <c>int</c>, <c>decimal</c>), a <c>DateOnly</c> or null; a number is never touched by the formula guard.</summary>
public sealed record TabelaExportavel(IReadOnlyList<string> Colunas, IReadOnlyList<IReadOnlyList<object?>> Linhas);

/// <summary>
/// The one writer of exported spreadsheets (F4-0314): CSV (UTF-8 with a byte order mark, <c>;</c>, decimal comma) and a minimal XLSX (one sheet, text and numbers, never a formula; a ZIP of XML made with the
/// standard library, no package). Both pass every text cell through <see cref="Neutralizar"/>, the single rule against spreadsheet formula injection.
/// </summary>
public static class EscritorDePlanilha
{
    private static readonly System.Buffers.SearchValues<char> PrecisaDeAspas = System.Buffers.SearchValues.Create(";\"\n\r");

    /// <summary>A text that a spreadsheet would run as a formula (it starts with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, a tab or a carriage return) gets a leading apostrophe, so it stays text.</summary>
    public static string Neutralizar(string? valor)
    {
        var texto = valor ?? "";
        return texto.Length > 0 && texto[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + texto : texto;
    }

    public static byte[] Csv(TabelaExportavel tabela)
    {
        ArgumentNullException.ThrowIfNull(tabela);
        var saida = new StringBuilder("\uFEFF");
        _ = saida.Append(string.Join(';', tabela.Colunas.Select(c => Aspas(Neutralizar(c))))).Append("\r\n");
        foreach (var linha in tabela.Linhas)
        {
            _ = saida.Append(string.Join(';', linha.Select(CelulaDoCsv))).Append("\r\n");
        }

        return new UTF8Encoding(false).GetBytes(saida.ToString());
    }

    public static byte[] Xlsx(TabelaExportavel tabela)
    {
        ArgumentNullException.ThrowIfNull(tabela);
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            Parte(zip, "[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Parte(zip, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Parte(zip, "xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Lista" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Parte(zip, "xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");
            var entrada = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Optimal);
            using var fluxo = entrada.Open();
            using var xml = XmlWriter.Create(fluxo, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CheckCharacters = false });
            const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            xml.WriteStartDocument(true);
            xml.WriteStartElement("worksheet", Ns);
            xml.WriteStartElement("sheetData");
            Linha(xml, tabela.Colunas.Select(c => (object?)c));
            foreach (var linha in tabela.Linhas)
            {
                Linha(xml, linha);
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndDocument();
        }

        return memoria.ToArray();
    }

    private static void Parte(ZipArchive zip, string nome, string conteudo)
    {
        using var fluxo = zip.CreateEntry(nome, CompressionLevel.Optimal).Open();
        fluxo.Write(new UTF8Encoding(false).GetBytes(conteudo));
    }

    private static void Linha(XmlWriter xml, IEnumerable<object?> celulas)
    {
        xml.WriteStartElement("row");
        foreach (var celula in celulas)
        {
            if (celula is null)
            {
                continue;
            }

            xml.WriteStartElement("c");
            if (EhNumero(celula))
            {
                xml.WriteElementString("v", Numero(celula));
            }
            else
            {
                xml.WriteAttributeString("t", "inlineStr");
                xml.WriteStartElement("is");
                xml.WriteStartElement("t");
                xml.WriteAttributeString("xml", "space", null, "preserve");
                xml.WriteString(Neutralizar(SemControles(Texto(celula))));
                xml.WriteEndElement();
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static string CelulaDoCsv(object? celula) => celula is null ? "" : EhNumero(celula) ? Numero(celula).Replace('.', ',') : Aspas(Neutralizar(Texto(celula)));

    private static bool EhNumero(object celula) => celula is long or int or decimal;

    private static string Numero(object celula) => Convert.ToString(celula, CultureInfo.InvariantCulture) ?? "";

    private static string Texto(object celula) => celula is DateOnly dia ? dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Convert.ToString(celula, CultureInfo.InvariantCulture) ?? "";

    private static string Aspas(string texto) => texto.AsSpan().IndexOfAny(PrecisaDeAspas) >= 0 ? "\"" + texto.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : texto;

    private static string SemControles(string texto) => string.Concat(texto.Where(c => c is '\t' or '\n' or '\r' || XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
}
