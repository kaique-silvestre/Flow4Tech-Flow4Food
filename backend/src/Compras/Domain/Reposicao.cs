namespace Flow4Tech.Compras.Domain;

/// <summary>How much to order of an item below its minimum (F4-0367). Quantities in the base unit of the item.</summary>
public static class RegrasDeReposicao
{
    public const int DiasDeConsumo = 5;

    /// <summary>Beyond this, "how long it lasts" says nothing useful.</summary>
    public const int MaximoDeDias = 999;

    /// <summary>What is missing to reach twice the minimum or five days of consumption, whichever is more, less what is still to arrive.</summary>
    public static decimal Necessario(decimal disponivel, decimal minimo, decimal consumoPorDia, decimal aReceber) =>
        Math.Max(0, Math.Max((2 * minimo) - disponivel, DiasDeConsumo * consumoPorDia) - aReceber);

    /// <summary>
    /// How many whole packages of <paramref name="porEmbalagem"/> to order; null when what is to arrive already covers it. With nothing to go by (minimum zero, no consumption) and nothing
    /// coming, it is one: the item is over.
    /// </summary>
    public static decimal? Embalagens(decimal disponivel, decimal minimo, decimal consumoPorDia, decimal aReceber, decimal porEmbalagem)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(porEmbalagem);
        var necessario = Necessario(disponivel, minimo, consumoPorDia, aReceber);
        if (necessario == 0)
        {
            return aReceber > 0 ? null : 1;
        }

        // The division rounds in its last place, so the ceiling may fall one short.
        var embalagens = Math.Ceiling(necessario / porEmbalagem);
        return embalagens * porEmbalagem < necessario ? embalagens + 1 : embalagens;
    }

    /// <summary>The price of a quantity nobody priced: the one paid for another quantity of the same item, in proportion, to the nearest cent.</summary>
    public static long ValorEstimado(long pagoCentavos, decimal pagoPor, decimal quantidade)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pagoPor);
        return (long)Math.Min(long.MaxValue, Math.Round(pagoCentavos * quantidade / pagoPor, MidpointRounding.AwayFromZero));
    }

    /// <summary>Whole days the available stock lasts (0: less than one); null without recent consumption.</summary>
    public static int? DuraDias(decimal disponivel, decimal consumoPorDia) =>
        consumoPorDia <= 0 ? null
        : disponivel >= consumoPorDia * MaximoDeDias ? MaximoDeDias
        : (int)Math.Floor(Math.Max(0, disponivel) / consumoPorDia);
}
