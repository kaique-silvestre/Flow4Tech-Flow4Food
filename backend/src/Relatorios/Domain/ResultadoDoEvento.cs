namespace Flow4Tech.Relatorios.Domain;

/// <summary>The instants [<paramref name="Desde"/>, <paramref name="Ate"/>) of an event: what was launched in them belongs to it.</summary>
public readonly record struct JanelaDoEvento(DateTimeOffset Desde, DateTimeOffset Ate)
{
    /// <summary>
    /// From the wall clock of the unit to instants. An end that is not after the start is on the next day. When the clock changes in between, the window keeps every hour that really happened: an hour that does
    /// not exist slides forward to the first one that does, and one that happens twice counts from the first time (start) to the last (end).
    /// </summary>
    public static JanelaDoEvento De(DateOnly dia, TimeOnly inicio, TimeOnly fim, TimeZoneInfo fuso)
    {
        ArgumentNullException.ThrowIfNull(fuso);
        var desde = Instante(dia.ToDateTime(inicio), fuso, primeira: true);
        var ate = Instante((fim > inicio ? dia : dia.AddDays(1)).ToDateTime(fim), fuso, primeira: false);
        return new JanelaDoEvento(desde, ate > desde ? ate : desde.AddMinutes(1));
    }

    private static DateTimeOffset Instante(DateTime local, TimeZoneInfo fuso, bool primeira)
    {
        while (fuso.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        // The larger offset is the earlier instant.
        var diferenca = !fuso.IsAmbiguousTime(local) ? fuso.GetUtcOffset(local) : primeira ? fuso.GetAmbiguousTimeOffsets(local).Max() : fuso.GetAmbiguousTimeOffsets(local).Min();
        return new DateTimeOffset(local, diferenca).ToUniversalTime();
    }
}

/// <summary>One product sold in the window, after discounts. The cost is the one frozen at launch.</summary>
public sealed record ProdutoDaJanela(Guid ProdutoId, string ProdutoNome, long Quantidade, long LiquidoCentavos, long CustoCentavos, bool CustoCompleto);

/// <summary>What the event cost: the real value when there is one, otherwise the planned one.</summary>
public sealed record CustosDoResultado(long PrevistoCentavos, long? RealCentavos, long ValorCentavos, int SemReal);

/// <summary>What was sold, with the cover charge apart. <paramref name="ProdutosSemCusto"/>: products of the consumption whose cost is missing or incomplete, so the result is better than it should be.</summary>
public sealed record VendasDoResultado(long ConsumoCentavos, long CouvertCentavos, long CouvertQuantidade, long CustoDoVendidoCentavos, int ProdutosSemCusto)
{
    public long TotalCentavos => ConsumoCentavos + CouvertCentavos;
}

/// <summary>Pure rules of "was it worth it" (ADR-041).</summary>
public static class RegrasDoResultadoDoEvento
{
    /// <summary>Splits what was sold into consumption and cover charge: each line is in exactly one of them.</summary>
    public static VendasDoResultado Vendas(IReadOnlyCollection<ProdutoDaJanela> produtos, Guid? couvertProdutoId)
    {
        ArgumentNullException.ThrowIfNull(produtos);
        var couvert = produtos.Where(p => p.ProdutoId == couvertProdutoId).ToList();
        var consumo = produtos.Where(p => p.ProdutoId != couvertProdutoId).ToList();
        return new VendasDoResultado(
            consumo.Sum(p => p.LiquidoCentavos),
            couvert.Sum(p => p.LiquidoCentavos),
            couvert.Sum(p => p.Quantidade),
            produtos.Sum(p => p.CustoCentavos),
            consumo.Count(p => !p.CustoCompleto));
    }

    public static CustosDoResultado Custos(IReadOnlyCollection<(long? Previsto, long? Real)> custos)
    {
        ArgumentNullException.ThrowIfNull(custos);
        return new CustosDoResultado(
            custos.Sum(c => c.Previsto ?? 0),
            custos.Any(c => c.Real is not null) ? custos.Sum(c => c.Real ?? 0) : null,
            custos.Sum(c => c.Real ?? c.Previsto ?? 0),
            custos.Count(c => c.Real is null));
    }

    /// <summary>What was left: positive when the event paid for itself.</summary>
    public static long Resultado(VendasDoResultado vendas, CustosDoResultado custos)
    {
        ArgumentNullException.ThrowIfNull(vendas);
        ArgumentNullException.ThrowIfNull(custos);
        return vendas.TotalCentavos - vendas.CustoDoVendidoCentavos - custos.ValorCentavos;
    }
}
