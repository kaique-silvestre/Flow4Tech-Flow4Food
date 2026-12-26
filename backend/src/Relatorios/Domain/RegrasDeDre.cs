namespace Flow4Tech.Relatorios.Domain;

/// <summary>Pure rules of the DRE by the chart of accounts (F4-0304).</summary>
public static class RegrasDeDre
{
    public const string Caixa = "caixa";

    public const string Competencia = "competencia";

    /// <summary>The expense group that holds what the stock sold: the DRE shows the frozen cost of the sale instead, so the purchases of it are not repeated as an expense.</summary>
    public const string GrupoDoCmv = "cmv";

    /// <summary>The expense group that is taken off the revenue, not counted among the expenses.</summary>
    public const string GrupoDeDeducoes = "deducoes";

    /// <summary>True for no regime (the default, cash) or one of the two known.</summary>
    public static bool RegimeValido(string? regime) => regime is null or Caixa or Competencia;

    /// <summary>The same dates a year before (29 February becomes 28).</summary>
    public static (DateOnly De, DateOnly Ate) PeriodoDoAnoAnterior(DateOnly de, DateOnly ate) => (de.AddYears(-1), ate.AddYears(-1));

    /// <summary>The comanda's table price: what it charged, plus what a discount took off and what a courtesy gave away.</summary>
    public static long ReceitaBruta(long totalCentavos, long descontosCentavos, long cortesiasCentavos) => totalCentavos + descontosCentavos + cortesiasCentavos;

    /// <summary>The share of an expense group in the DRE's expense block: neither the frozen cost nor the deductions.</summary>
    public static bool EhDespesaOperacional(string grupo) => grupo is not (GrupoDoCmv or GrupoDeDeducoes);
}
