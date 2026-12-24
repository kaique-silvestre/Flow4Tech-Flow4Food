namespace Flow4Tech.Relatorios.Domain;

/// <summary>Payments of one method in a window. <c>Estornado</c> is positive (what the refunds took back).</summary>
public sealed record MetodoAgregado(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long GorjetaCentavos);

/// <summary>A product sold at its price (courtesies and gifts apart). <c>CustoCentavos</c> is the cost frozen at the sale; <c>CustoCompleto</c> false when any line had no recipe or a missing price.</summary>
public sealed record ProdutoAgregado(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, bool CustoCompleto);

public sealed record DespesaAgregada(Guid CategoriaId, string Categoria, long TotalCentavos, int Pagamentos);

/// <summary>What entered and left an item in the stock ledger (base unit); the values are the cost, always positive.</summary>
public sealed record EstoqueAgregado(Guid InsumoId, decimal EntradasQuantidade, long EntradasCentavos, decimal SaidasQuantidade, long SaidasCentavos);

/// <summary>
/// Everything a month (or any window of days) of one unit adds up to. A closed month stores exactly this, so a report over many months is the sum of these, and the sum of the days is the same figure:
/// that equality is the contract of the monthly aggregates.
/// </summary>
public sealed record Agregado(int Comandas, long BrutaCentavos, IReadOnlyList<MetodoAgregado> Metodos, IReadOnlyList<ProdutoAgregado> Produtos, IReadOnlyList<DespesaAgregada> Despesas, IReadOnlyList<EstoqueAgregado> Estoque)
{
    public static Agregado Vazio { get; } = new(0, 0, [], [], [], []);

    public long EstornosCentavos => Metodos.Sum(m => m.EstornadoCentavos);

    public long LiquidaCentavos => BrutaCentavos - EstornosCentavos;

    public static Agregado Somar(IEnumerable<Agregado> partes)
    {
        ArgumentNullException.ThrowIfNull(partes);
        var lista = partes.ToList();
        return new Agregado(
            lista.Sum(p => p.Comandas),
            lista.Sum(p => p.BrutaCentavos),
            [.. lista.SelectMany(p => p.Metodos).GroupBy(m => m.Metodo, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new MetodoAgregado(g.Key, g.Sum(m => m.Pagamentos), g.Sum(m => m.Estornos), g.Sum(m => m.AplicadoCentavos), g.Sum(m => m.EstornadoCentavos), g.Sum(m => m.GorjetaCentavos)))],
            [.. lista.SelectMany(p => p.Produtos).GroupBy(p => p.ProdutoId).OrderByDescending(g => g.Sum(p => p.ReceitaCentavos)).ThenBy(g => g.Key)
                .Select(g => new ProdutoAgregado(g.Key, g.First().ProdutoNome, g.Sum(p => p.Quantidade), g.Sum(p => p.ReceitaCentavos), g.Sum(p => p.CustoCentavos), g.All(p => p.CustoCompleto)))],
            [.. lista.SelectMany(p => p.Despesas).GroupBy(d => d.CategoriaId).OrderBy(g => g.First().Categoria, StringComparer.Ordinal).ThenBy(g => g.Key)
                .Select(g => new DespesaAgregada(g.Key, g.First().Categoria, g.Sum(d => d.TotalCentavos), g.Sum(d => d.Pagamentos)))],
            [.. lista.SelectMany(p => p.Estoque).GroupBy(e => e.InsumoId).OrderBy(g => g.Key)
                .Select(g => new EstoqueAgregado(g.Key, g.Sum(e => e.EntradasQuantidade), g.Sum(e => e.EntradasCentavos), g.Sum(e => e.SaidasQuantidade), g.Sum(e => e.SaidasCentavos)))]);
    }
}

/// <summary>How a period is read: the whole closed months from the monthly aggregates, the days around them from the daily read model.</summary>
public sealed record PlanoDoPeriodo(IReadOnlyList<DateOnly> Meses, IReadOnlyList<(DateOnly De, DateOnly Ate)> Pontas)
{
    public int DiasDasPontas => Pontas.Sum(p => p.Ate.DayNumber - p.De.DayNumber + 1);
}

public static class RegrasDeAgregados
{
    /// <summary>A period up to this many days is answered at once, from the days; a longer one is a request the job prepares.</summary>
    public const int LimiteSincronoEmDias = 62;

    /// <summary>The longest period of a long report (five years); past a year only the monthly aggregates can answer.</summary>
    public const int MaximoDeDiasLongo = 1830;

    public static DateOnly MesDe(DateOnly dia) => new(dia.Year, dia.Month, 1);

    public static DateOnly FimDoMes(DateOnly mes) => mes.AddMonths(1).AddDays(-1);

    public static int Dias(DateOnly de, DateOnly ate) => ate.DayNumber - de.DayNumber + 1;

    public static bool PeriodoLongoValido(DateOnly de, DateOnly ate) => de <= ate && Dias(de, ate) <= MaximoDeDiasLongo;

    public static bool ExigePedido(DateOnly de, DateOnly ate) => Dias(de, ate) > LimiteSincronoEmDias;

    /// <summary>
    /// Splits [de, ate]: a month fully inside it that is already closed comes from the monthly aggregates, every other day from the daily model (adjacent days are one range). A period that does not need a request
    /// is read from the days alone, so a short report never depends on the job having run.
    /// </summary>
    public static PlanoDoPeriodo Dividir(DateOnly de, DateOnly ate, Func<DateOnly, bool> mesFechado)
    {
        ArgumentNullException.ThrowIfNull(mesFechado);
        var meses = new List<DateOnly>();
        var pontas = new List<(DateOnly De, DateOnly Ate)>();
        var dia = de;
        DateOnly? inicio = null;
        while (dia <= ate)
        {
            var mes = MesDe(dia);
            if (ExigePedido(de, ate) && dia == mes && FimDoMes(mes) <= ate && mesFechado(mes))
            {
                if (inicio is { } aberto)
                {
                    pontas.Add((aberto, dia.AddDays(-1)));
                    inicio = null;
                }

                meses.Add(mes);
                dia = mes.AddMonths(1);
                continue;
            }

            inicio ??= dia;
            dia = dia.AddDays(1);
        }

        if (inicio is { } resto)
        {
            pontas.Add((resto, ate));
        }

        return new PlanoDoPeriodo(meses, pontas);
    }

    /// <summary>Every month that has ended before <paramref name="hoje"/>, from the month of <paramref name="primeiroDia"/>: the ones the closing job has to guarantee.</summary>
    public static IReadOnlyList<DateOnly> MesesEncerrados(DateOnly primeiroDia, DateOnly hoje)
    {
        var meses = new List<DateOnly>();
        for (var mes = MesDe(primeiroDia); FimDoMes(mes) < hoje; mes = mes.AddMonths(1))
        {
            meses.Add(mes);
        }

        return meses;
    }
}
