namespace Flow4Tech.Relatorios.Domain;

/// <summary>Pure rules of the daily summary (F4-0236): the sections a recipient may choose, the days the figures are compared with, and the average of the previous weeks.</summary>
public static class RegrasDoResumoDoDia
{
    public const string Vendas = "vendas";

    public const string FormasDePagamento = "formas-de-pagamento";

    public const string Cmv = "cmv";

    public const string Caixa = "caixa";

    public const string EstoqueCritico = "estoque-critico";

    /// <summary>How many weeks before the day make the average the day is compared with.</summary>
    public const int SemanasDaMedia = 4;

    /// <summary>How many critical stock items the summary names (the total always counts all).</summary>
    public const int ItensDeEstoque = 5;

    /// <summary>Every section, in the order the summary shows them.</summary>
    public static IReadOnlyList<string> Secoes { get; } = [Vendas, FormasDePagamento, Cmv, Caixa, EstoqueCritico];

    /// <summary>The section keys as sent, in catalog order and without repeats; null when any key is not a section (nothing is guessed). An empty choice is valid and shows nothing.</summary>
    public static IReadOnlyList<string>? Normalizar(IEnumerable<string>? pedidas)
    {
        if (pedidas is null)
        {
            return null;
        }

        var lista = pedidas.ToList();
        return lista.All(Secoes.Contains) ? [.. Secoes.Where(lista.Contains)] : null;
    }

    /// <summary>The same weekday one week before, then two, three and four weeks before (the four of the average).</summary>
    public static IReadOnlyList<DateOnly> SemanasAnteriores(DateOnly dia) => [.. Enumerable.Range(1, SemanasDaMedia).Select(i => dia.AddDays(-7 * i))];

    /// <summary>The average of the weeks, a week with nothing counting as zero, rounded to the nearest unit (halves away from zero).</summary>
    public static long Media(IEnumerable<long> semanas)
    {
        ArgumentNullException.ThrowIfNull(semanas);
        return (long)Math.Round((decimal)semanas.Sum() / SemanasDaMedia, MidpointRounding.AwayFromZero);
    }

    /// <summary>The summary is generated for a day that already ended: the day before the current operating day (and none after it).</summary>
    public static bool DiaFechado(DateOnly dia, DateOnly hoje) => dia < hoje;
}
