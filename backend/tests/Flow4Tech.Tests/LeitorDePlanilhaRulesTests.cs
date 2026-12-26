using System.IO.Compression;
using System.Text;
using Flow4Tech.Cardapio.Infrastructure;
using Flow4Tech.Kernel.Importacao;

namespace Flow4Tech.Tests;

/// <summary>F4-0348: workbooks as other programs write them (no cell references, shared, inline and typed cells, another sheet path) read as plain text, and the ones that are not a sheet are refused.</summary>
public sealed class LeitorDePlanilhaRulesTests
{
    private const string Folha = "xl/worksheets/sheet1.xml";

    private static LeituraDaPlanilha Ler(params (string Caminho, string Conteudo)[] partes)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, true))
        {
            foreach (var (caminho, conteudo) in partes)
            {
                using var destino = zip.CreateEntry(caminho).Open();
                destino.Write(Encoding.UTF8.GetBytes(conteudo));
            }
        }

        return new LeitorDePlanilha().Ler(FormatoDePlanilha.Xlsx, memoria.ToArray());
    }

    private static string Linhas(string linhas) => $"<worksheet><sheetData>{linhas}</sheetData></worksheet>";

    private static LeituraDaPlanilha LerFolha(string linhas) => Ler((Folha, Linhas(linhas)));

    [Fact]
    public void Every_kind_of_cell_becomes_its_text()
    {
        var leitura = Ler(
            ("xl/sharedStrings.xml", "<sst><si><t>Chope</t></si><si><r><t>Pão </t></r><r><t>na chapa</t></r><rPh><t>ruby</t></rPh></si></sst>"),
            (Folha, Linhas(
                "<row r=\"1\"><c t=\"s\"><v>0</v></c><c t=\"s\"><v>1</v></c><c t=\"s\"><v>9</v></c><c t=\"s\"><v>x</v></c></row>"
                + "<row r=\"2\"><c t=\"inlineStr\"><is><t>Suco</t></is></c><c t=\"inlineStr\"/><c t=\"b\"><v>1</v></c><c t=\"b\"><v>0</v></c></row>"
                + "<row r=\"3\"><c t=\"str\"><v>texto</v></c><c t=\"e\"><v>#N/A</v></c><c><v>12.0999999999999996</v></c><c><v>dez</v></c><c/></row>")));
        Assert.Equal(ErroDeLeitura.Nenhum, leitura.Erro);
        Assert.Equal(["Chope", "Pão na chapa", "", ""], leitura.Linhas[0].Celulas);
        Assert.Equal(["Suco", "", "TRUE", "FALSE"], leitura.Linhas[1].Celulas);
        Assert.Equal(["texto", "#N/A", "12.1", "dez", ""], leitura.Linhas[2].Celulas);
    }

    [Fact]
    public void Gaps_are_filled_blank_rows_are_skipped_and_rows_without_a_number_are_counted()
    {
        var leitura = LerFolha("<row><c r=\"B1\"><v>1</v></c><c r=\"7\"><v>2</v></c><c r=\"ZZ1\"><v>3</v></c></row><row r=\"5\"><c r=\"A5\"><v> </v></c></row><row r=\"x\"><c r=\"a3\"><v>4</v></c></row>");
        Assert.Equal(ErroDeLeitura.Nenhum, leitura.Erro);
        Assert.Equal([1, 3], leitura.Linhas.Select(l => l.Numero));
        Assert.Equal(["", "1", "2"], leitura.Linhas[0].Celulas);
        Assert.Equal(["4"], leitura.Linhas[1].Celulas);
    }

    [Theory]
    [InlineData("/xl/folhas/a.xml")]
    [InlineData("folhas/a.xml")]
    public void The_first_sheet_of_the_workbook_is_read_wherever_it_is(string destino)
    {
        var leitura = Ler(
            ("xl/workbook.xml", "<workbook xmlns:r=\"urn:r\"><sheets><sheet name=\"A\" r:id=\"rId7\"/><sheet name=\"B\" r:id=\"rId1\"/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", $"<Relationships><Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId7\" Target=\"{destino}\"/></Relationships>"),
            (Folha, Linhas("<row><c><v>2</v></c></row>")),
            ("xl/folhas/a.xml", Linhas("<row><c><v>1</v></c></row>")));
        Assert.Equal("1", Assert.Single(leitura.Linhas).Celulas[0]);
    }

    [Fact]
    public void What_is_not_a_plain_sheet_is_refused()
    {
        Assert.Equal(ErroDeLeitura.FormatoInvalido, Ler(("leia-me.txt", "nada")).Erro);
        Assert.Equal(ErroDeLeitura.FormatoInvalido, LerFolha("<row><c r=\"ABCD1\"><v>1</v></c></row>").Erro);
        Assert.Equal(ErroDeLeitura.ComMacro, Ler(("[Content_Types].xml", "<Types ContentType=\"application/vnd.ms-excel.sheet.macroEnabled.main+xml\"/>"), (Folha, Linhas(""))).Erro);
        Assert.Equal(ErroDeLeitura.FormatoInvalido, Ler([.. Enumerable.Range(0, 201).Select(i => ($"p{i}", "")), (Folha, Linhas(""))]).Erro);
        var formula = LerFolha("<row r=\"4\"><c><f>1+1</f><v>2</v></c></row>");
        Assert.Equal((ErroDeLeitura.ComFormula, 4), (formula.Erro, formula.Linha));
        Assert.Equal(ErroDeLeitura.LinhasDemais, LerFolha(string.Concat(Enumerable.Repeat("<row><c><v>1</v></c></row>", 6000))).Erro);
    }

    [Fact]
    public void A_CSV_with_quotes_line_breaks_and_the_old_Excel_encoding_is_read_and_an_open_quote_is_refused()
    {
        static LeituraDaPlanilha Csv(byte[] conteudo) => new LeitorDePlanilha().Ler(FormatoDePlanilha.Csv, conteudo);
        var leitura = Csv(Encoding.Latin1.GetBytes("nome,obs\r\n\"Pão \"\"da casa\"\"\",\"linha 1\nlinha 2\"\r\n\r\nSuco,a\"b"));
        Assert.Equal(ErroDeLeitura.Nenhum, leitura.Erro);
        Assert.Equal([1, 2, 5], leitura.Linhas.Select(l => l.Numero));
        Assert.Equal(["Pão \"da casa\"", "linha 1\nlinha 2"], leitura.Linhas[1].Celulas);
        Assert.Equal(["Suco", "a\"b"], leitura.Linhas[2].Celulas);
        Assert.Equal(ErroDeLeitura.FormatoInvalido, Csv(Encoding.UTF8.GetBytes("nome\r\n\"aberta")).Erro);
        Assert.Equal((ErroDeLeitura.ComFormula, 2), (Csv(Encoding.UTF8.GetBytes("nome\r\n =1+1")).Erro, Csv(Encoding.UTF8.GetBytes("nome\r\n =1+1")).Linha));
    }
}
