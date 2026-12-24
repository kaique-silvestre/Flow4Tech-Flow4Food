namespace Flow4Tech.Financeiro.Domain;

/// <summary>
/// A receivable (F4-0301). <c>Repasse</c> is what an operator still owes of a card or voucher payment: gross, fee and net are frozen from the payment (the method changing its fee later touches nothing) and
/// <c>PrevistoEm</c> is the day the operator should pay. <c>BrutoCentavos</c> is what is still charged (a refund lowers it, <c>AbatidoCentavos</c> keeps what was taken off).
/// </summary>
public sealed record ContaReceber(
    Guid Id,
    Guid UnidadeId,
    string Origem,
    Guid? PagamentoId,
    string? Operadora,
    string? MetodoNome,
    long BrutoCentavos,
    long AbatidoCentavos,
    int TaxaBp,
    long TaxaFixaCentavos,
    long TaxaCentavos,
    long LiquidoCentavos,
    int PrazoDias,
    bool PrazoUtil,
    DateOnly PrevistoEm,
    string Situacao,
    DateTimeOffset CriadaEm);

/// <summary>The receivables of one operator due the same day: what the machine statement shows as one deposit.</summary>
public sealed record RepasseAgrupado(string Operadora, DateOnly PrevistoEm, int Quantidade, long BrutoCentavos, long TaxaCentavos, long LiquidoCentavos);

/// <summary>Pure rules of the settlement of operators (F4-0301).</summary>
public static class RegrasDeRepasse
{
    public const string Repasse = "repasse";

    public const string Aberta = "aberta";

    public const string Baixada = "baixada";

    public const string Cancelada = "cancelada";

    public const string OrigemLancamento = "repasse";

    public const string OrigemLancamentoDoAjuste = "repasse-ajuste";

    /// <summary>The fee of a gross amount: the percentage rounded once, half away from zero, plus the fixed fee, never above the gross (the net is never negative).</summary>
    public static long Taxa(long brutoCentavos, int taxaBp, long taxaFixaCentavos)
    {
        if (brutoCentavos <= 0)
        {
            return 0;
        }

        var percentual = (long)Math.Round((decimal)brutoCentavos * taxaBp / 10_000m, 0, MidpointRounding.AwayFromZero);
        return Math.Min(brutoCentavos, percentual + taxaFixaCentavos);
    }

    /// <summary>What the operator pays: gross minus <see cref="Taxa"/>, so net plus fee is always the gross.</summary>
    public static long Liquido(long brutoCentavos, int taxaBp, long taxaFixaCentavos) => Math.Max(brutoCentavos, 0) - Taxa(brutoCentavos, taxaBp, taxaFixaCentavos);

    /// <summary>The due date: <paramref name="dias"/> calendar days after the sale, or business days (Monday to Friday, no holidays in this version) when <paramref name="util"/>. A business term always lands on a weekday, even D+0 on a Saturday.</summary>
    public static DateOnly Vencimento(DateOnly venda, int dias, bool util)
    {
        if (!util)
        {
            return venda.AddDays(dias);
        }

        var data = venda;
        for (var restantes = dias; restantes > 0; restantes--)
        {
            data = data.AddDays(1);
            while (FimDeSemana(data))
            {
                data = data.AddDays(1);
            }
        }

        while (FimDeSemana(data))
        {
            data = data.AddDays(1);
        }

        return data;
    }

    /// <summary>The gross left after a refund of <paramref name="estornoCentavos"/> (positive), never below zero.</summary>
    public static long BrutoApos(long brutoCentavos, long estornoCentavos) => Math.Max(brutoCentavos - Math.Abs(estornoCentavos), 0);

    /// <summary>The settlement difference: received minus expected (negative: the operator paid less).</summary>
    public static long Diferenca(long recebidoCentavos, long previstoCentavos) => recebidoCentavos - previstoCentavos;

    private static bool FimDeSemana(DateOnly data) => data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
