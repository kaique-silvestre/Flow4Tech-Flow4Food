namespace Flow4Tech.Kernel.Importacao;

/// <summary>One non-parsed row of the sheet: its number in the file (what the owner sees) and its cells, left to right.</summary>
public sealed record LinhaDaPlanilha(int Numero, IReadOnlyList<string> Celulas);

public enum FormatoDePlanilha
{
    Csv,

    Xlsx,
}

public enum ErroDeLeitura
{
    Nenhum,

    /// <summary>Not a readable file of the declared format (bad zip or XML, bad text, no sheet).</summary>
    FormatoInvalido,

    ArquivoGrande,

    LinhasDemais,

    /// <summary>A workbook that carries macros (a VBA project). Never opened.</summary>
    ComMacro,

    /// <summary>A cell with a formula. Formulas are never executed, so the sheet is refused (the line says where).</summary>
    ComFormula,
}

public sealed record LeituraDaPlanilha(ErroDeLeitura Erro, IReadOnlyList<LinhaDaPlanilha> Linhas, int Linha = 0);

/// <summary>Port: turns the bytes of a CSV or XLSX file into rows of text. Reads values only (no formula is evaluated, no macro is touched) and enforces the size and row limits.</summary>
public interface ILeitorDePlanilha
{
    LeituraDaPlanilha Ler(FormatoDePlanilha formato, byte[] conteudo);
}
