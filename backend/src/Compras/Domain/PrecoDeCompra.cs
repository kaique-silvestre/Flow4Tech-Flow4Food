namespace Flow4Tech.Compras.Domain;

/// <summary>What one purchase paid for one item: all its lines of that item together, in the base unit, so a box and a bale compare.</summary>
public sealed record PrecoDaCompra(Guid CompraId, long Numero, Guid FornecedorId, Guid InsumoId, DateTimeOffset Quando, decimal QuantidadeNaBase, long ValorCentavos)
{
    /// <summary>Cents per base unit (g, ml or un), not rounded.</summary>
    public decimal PorBase => ValorCentavos / QuantidadeNaBase;
}

/// <summary>
/// The last price of one item at one supplier against the earlier ones. <paramref name="Media"/> and <paramref name="Variacao"/> (percent, may be negative) are null without an earlier purchase inside the window;
/// <paramref name="Menor"/> and <paramref name="Compras"/> look at every purchase given.
/// </summary>
public sealed record ComparacaoDePreco(PrecoDaCompra Ultima, decimal? Media, decimal? Variacao, decimal Menor, int Compras);

public static class RegrasDePreco
{
    /// <summary>How far back from the last purchase the earlier ones count.</summary>
    public static readonly TimeSpan Janela = TimeSpan.FromDays(180);

    /// <summary>
    /// Compares the last of <paramref name="compras"/> (one supplier and one item, any order) with the simple average of the earlier ones of the window. Goods given for free have no price and do not count;
    /// null when nothing with a price is left.
    /// </summary>
    public static ComparacaoDePreco? Comparar(IEnumerable<PrecoDaCompra> compras)
    {
        ArgumentNullException.ThrowIfNull(compras);
        var comPreco = compras.Where(TemPreco).OrderBy(c => c.Quando).ThenBy(c => c.Numero).ToList();
        if (comPreco.Count == 0)
        {
            return null;
        }

        var ultima = comPreco[^1];
        var anteriores = comPreco.Take(comPreco.Count - 1).Where(c => c.Quando >= ultima.Quando - Janela).ToList();
        decimal? media = anteriores.Count == 0 ? null : anteriores.Average(c => c.PorBase);
        // Rounded so that the last digit of a repeating decimal never decides an exact limit.
        var variacao = media is { } m ? Math.Round((ultima.PorBase - m) / m * 100m, 6) : (decimal?)null;
        return new ComparacaoDePreco(ultima, media, variacao, comPreco.Min(c => c.PorBase), comPreco.Count);
    }

    /// <summary>The comparison as it stood when <paramref name="compraId"/> came in: later purchases are left out. Null: the purchase is not there (reversed) or has no price.</summary>
    public static ComparacaoDePreco? CompararNaCompra(IReadOnlyCollection<PrecoDaCompra> compras, Guid compraId)
    {
        ArgumentNullException.ThrowIfNull(compras);
        return compras.FirstOrDefault(c => c.CompraId == compraId) is { } desta && TemPreco(desta)
            ? Comparar(compras.Where(c => c.CompraId == compraId || (c.Quando, c.Numero).CompareTo((desta.Quando, desta.Numero)) < 0))
            : null;
    }

    /// <summary>Beyond the limit, not at it.</summary>
    public static bool Subiu(ComparacaoDePreco? comparacao, int limitePercentual) => comparacao?.Variacao > limitePercentual;

    private static bool TemPreco(PrecoDaCompra compra) => compra.ValorCentavos > 0 && compra.QuantidadeNaBase > 0;
}
