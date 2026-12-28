namespace Flow4Tech.Relatorios.Domain;

/// <summary>What a product sold in the period, at the price and the cost of one portion now and at the simulated price.</summary>
public sealed record VendaSimulada(long PrecoAntesCentavos, long PrecoDepoisCentavos, long CustoCentavos, long Quantidade)
{
    public bool Mudou => PrecoAntesCentavos != PrecoDepoisCentavos;
}

/// <summary>The same sales as money. The profit is the revenue minus the cost, to the cent.</summary>
public sealed record ResultadoSimulado(long ReceitaCentavos, long CustoCentavos)
{
    public long LucroCentavos => ReceitaCentavos - CustoCentavos;

    public long? CmvPontosBase => RegrasDeRelatorio.CmvEmPontosBase(CustoCentavos, ReceitaCentavos);

    public static ResultadoSimulado Somar(IEnumerable<ResultadoSimulado> partes)
    {
        var lista = partes.ToList();
        return new ResultadoSimulado(lista.Sum(p => p.ReceitaCentavos), lista.Sum(p => p.CustoCentavos));
    }
}

/// <summary>
/// The pure rules of the price simulator (F4-0358). Before and after use the SAME sales and today's price and cost, so the difference is the price alone and not old promotions or old costs. The system does not guess how many
/// customers leave: the drop is what the person typed, and it falls only on the products whose price changes.
/// </summary>
public static class RegrasDoSimulador
{
    public const int DiasPadrao = 30;

    public const int MaximoDeDias = 92;

    public static bool DiasValidos(int dias) => dias is >= 1 and <= MaximoDeDias;

    public static bool QuedaValida(decimal percentual) => percentual is >= 0 and <= 100;

    public static ResultadoSimulado Antes(VendaSimulada venda)
    {
        ArgumentNullException.ThrowIfNull(venda);
        return Resultado(venda.PrecoAntesCentavos, venda.CustoCentavos, venda.Quantidade);
    }

    public static ResultadoSimulado Depois(VendaSimulada venda, decimal queda)
    {
        ArgumentNullException.ThrowIfNull(venda);
        return Resultado(venda.PrecoDepoisCentavos, venda.CustoCentavos, venda.Mudou ? venda.Quantidade * (100 - queda) / 100 : venda.Quantidade);
    }

    /// <summary>
    /// How much of the sales, in percent with one decimal, can be lost before the new prices leave less than the old ones; rounded down, so it never promises more than there is. Null when the new prices do not leave more
    /// even with every sale kept, or nothing sold. 100 when the old prices left nothing: anything sold now is better.
    /// </summary>
    public static decimal? QuedaMaxima(IEnumerable<VendaSimulada> vendas)
    {
        decimal antes = 0, depois = 0;
        foreach (var v in vendas.Where(v => v.Mudou))
        {
            antes += (decimal)(v.PrecoAntesCentavos - v.CustoCentavos) * v.Quantidade;
            depois += (decimal)(v.PrecoDepoisCentavos - v.CustoCentavos) * v.Quantidade;
        }

        if (depois <= antes || depois <= 0)
        {
            return null;
        }

        return antes <= 0 ? 100 : Math.Floor((depois - antes) * 1000 / depois) / 10;
    }

    private static ResultadoSimulado Resultado(long preco, long custo, decimal quantidade) => new(Centavos(preco * quantidade), Centavos(custo * quantidade));

    private static long Centavos(decimal valor) => (long)Math.Round(valor, MidpointRounding.AwayFromZero);
}
