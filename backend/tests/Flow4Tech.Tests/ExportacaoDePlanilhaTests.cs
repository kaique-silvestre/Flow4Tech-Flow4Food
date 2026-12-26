using System.Text;
using Flow4Tech.Cardapio.Infrastructure;
using Flow4Tech.Kernel.Exportacao;
using Flow4Tech.Kernel.Importacao;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0314: the spreadsheet writer (CSV and XLSX) and the single formula guard, read back by the existing reader.</summary>
public sealed class ExportacaoDePlanilhaTests
{
    private static readonly TabelaExportavel Exemplo = new(
        ["Nome", "Valor"],
        [["Aluguel; do \"mes\"", 1234.5m], ["=HYPERLINK(\"http://x\")", 7L], ["Sem valor", null]]);

    [Property(MaxTest = 1000)]
    public bool A_text_that_starts_like_a_formula_is_prefixed_and_any_other_stays_as_it_is(string? texto)
    {
        var saida = EscritorDePlanilha.Neutralizar(texto);
        var perigoso = !string.IsNullOrEmpty(texto) && texto[0] is '=' or '+' or '-' or '@' or '\t' or '\r';
        return perigoso ? saida == "'" + texto : saida == (texto ?? "");
    }

    [Property(MaxTest = 300)]
    public bool No_text_cell_of_a_file_starts_with_a_formula_character_in_CSV_or_XLSX(string? texto)
    {
        var tabela = new TabelaExportavel(["Coluna", "Outra"], [[texto, texto]]);
        var linhas = new LeitorDePlanilha().Ler(FormatoDePlanilha.Xlsx, EscritorDePlanilha.Xlsx(tabela));
        var csv = Encoding.UTF8.GetString(EscritorDePlanilha.Csv(tabela));
        return linhas.Erro == ErroDeLeitura.Nenhum
            && linhas.Linhas.SelectMany(l => l.Celulas).All(Inofensiva)
            && CelulasDoCsv(csv.TrimStart('\uFEFF')) is { Count: 4 } celulas
            && celulas.All(Inofensiva);
    }

    private static bool Inofensiva(string celula) => celula.Length == 0 || celula[0] is not ('=' or '+' or '-' or '@' or '\t' or '\r');

    /// <summary>The cells as a spreadsheet reads them: a semicolon or a line break inside quotes is text, not a new cell (F4-0345).</summary>
    private static List<string> CelulasDoCsv(string csv)
    {
        var celulas = new List<string>();
        var atual = new StringBuilder();
        var entreAspas = false;
        for (var i = 0; i < csv.Length; i++)
        {
            if (csv[i] == '"')
            {
                if (entreAspas && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    _ = atual.Append('"');
                    i++;
                }
                else
                {
                    entreAspas = !entreAspas;
                }
            }
            else if (!entreAspas && (csv[i] == ';' || (csv[i] == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')))
            {
                celulas.Add(atual.ToString());
                _ = atual.Clear();
                i += csv[i] == '\r' ? 1 : 0;
            }
            else
            {
                _ = atual.Append(csv[i]);
            }
        }

        return celulas;
    }

    [Fact]
    public void The_CSV_has_a_byte_order_mark_the_semicolon_and_a_decimal_comma_with_formulas_defused()
    {
        var bytes = EscritorDePlanilha.Csv(Exemplo);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var linhas = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            ["Nome;Valor", "\"Aluguel; do \"\"mes\"\"\";1234,5", "\"'=HYPERLINK(\"\"http://x\"\")\";7", "Sem valor;"],
            linhas);
    }

    [Fact]
    public void The_XLSX_opens_with_the_existing_reader_and_keeps_text_numbers_and_the_guard()
    {
        var leitura = new LeitorDePlanilha().Ler(FormatoDePlanilha.Xlsx, EscritorDePlanilha.Xlsx(Exemplo));
        Assert.Equal(ErroDeLeitura.Nenhum, leitura.Erro);
        Assert.Equal(["Nome", "Valor"], leitura.Linhas[0].Celulas);
        Assert.Equal(["Aluguel; do \"mes\"", "1234.5"], leitura.Linhas[1].Celulas);
        Assert.Equal(["'=HYPERLINK(\"http://x\")", "7"], leitura.Linhas[2].Celulas);
        Assert.Equal("Sem valor", leitura.Linhas[3].Celulas[0]);
    }
}
