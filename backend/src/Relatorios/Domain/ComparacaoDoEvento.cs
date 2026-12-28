namespace Flow4Tech.Relatorios.Domain;

/// <summary>What was sold on an ordinary date, at the hours of the event.</summary>
public sealed record DataComparavel(DateOnly Dia, IReadOnlyList<ProdutoDaJanela> Produtos);

/// <summary>
/// The ordinary dates an event is compared with: the average sold in its hours and what was left of it after the cost of what was sold (null when some cost is not known). <paramref name="VendasAMaisCentavos"/>
/// and <paramref name="ResultadoAMaisCentavos"/> say how much more the event brought, only once it is final; the second also takes the costs of the event.
/// </summary>
public sealed record ComparacaoDoEvento(IReadOnlyList<DateOnly> Datas, long VendasMediaCentavos, long? SobraMediaCentavos, long? VendasAMaisCentavos = null, long? ResultadoAMaisCentavos = null)
{
    public ComparacaoDoEvento Com(VendasDoResultado vendas, long resultadoCentavos)
    {
        ArgumentNullException.ThrowIfNull(vendas);
        return this with
        {
            VendasAMaisCentavos = vendas.TotalCentavos - VendasMediaCentavos,
            ResultadoAMaisCentavos = vendas.ProdutosSemCusto == 0 ? resultadoCentavos - SobraMediaCentavos : null,
        };
    }
}

/// <summary>How much the event has to sell to pay for itself. Null when it costs nothing or the margin is not known; <paramref name="FaltaCusto"/> says it is because some product sold has no complete cost.</summary>
public sealed record PontoDeEquilibrio(long? VendasCentavos, bool FaltaCusto);

/// <summary>Pure rules of "how much more did the event bring" and "how much does it have to sell" (ADR-041).</summary>
public static class RegrasDaComparacao
{
    /// <summary>The average takes at most this many dates.</summary>
    public const int Maximo = 4;

    /// <summary>With fewer there is nothing to compare with.</summary>
    public const int Minimo = 2;

    /// <summary>How far back an ordinary date may be: an older one says little about the house of today.</summary>
    public const int SemanasParaTras = 12;

    /// <summary>The same weekday of the weeks before the event, the most recent first, already over at <paramref name="agora"/>: an event far ahead is compared with the latest weeks that happened.</summary>
    public static IReadOnlyList<DateOnly> Candidatas(DateOnly dia, TimeOnly inicio, TimeOnly fim, TimeZoneInfo fuso, DateTimeOffset agora)
    {
        // The calendar day of a unit is at most one ahead of UTC.
        var limite = DateOnly.FromDateTime(agora.UtcDateTime).DayNumber + 1;
        var semanas = Math.Max(1, (dia.DayNumber - limite + 6) / 7);
        return
        [
            .. Enumerable.Range(semanas, SemanasParaTras + 2)
                .Select(n => dia.DayNumber - (7 * n))
                .Where(n => n > 0)
                .Select(DateOnly.FromDayNumber)
                .Where(d => JanelaDoEvento.De(d, inicio, fim, fuso).Ate <= agora)
                .Take(SemanasParaTras),
        ];
    }

    /// <summary>Null with fewer than <see cref="Minimo"/> dates.</summary>
    public static ComparacaoDoEvento? Comparar(IReadOnlyCollection<DataComparavel> datas, Guid? couvertProdutoId)
    {
        ArgumentNullException.ThrowIfNull(datas);
        if (datas.Count < Minimo)
        {
            return null;
        }

        var vendas = RegrasDoResultadoDoEvento.Vendas([.. datas.SelectMany(d => d.Produtos)], couvertProdutoId);
        return new ComparacaoDoEvento(
            [.. datas.Select(d => d.Dia).OrderDescending()],
            Media(vendas.TotalCentavos, datas.Count),
            vendas.ProdutosSemCusto == 0 ? Media(vendas.TotalCentavos - vendas.CustoDoVendidoCentavos, datas.Count) : null);
    }

    /// <summary>Costs of the event over the contribution margin of <paramref name="vendas"/>, rounded up to the cent, so selling exactly that never falls short.</summary>
    public static PontoDeEquilibrio Empate(CustosDoResultado custos, VendasDoResultado vendas)
    {
        ArgumentNullException.ThrowIfNull(custos);
        ArgumentNullException.ThrowIfNull(vendas);
        var margem = vendas.TotalCentavos - vendas.CustoDoVendidoCentavos;
        return custos.ValorCentavos <= 0 || vendas.TotalCentavos <= 0 ? new PontoDeEquilibrio(null, false)
            : vendas.ProdutosSemCusto > 0 ? new PontoDeEquilibrio(null, true)
            : margem <= 0 ? new PontoDeEquilibrio(null, false)
            : new PontoDeEquilibrio((long)Math.Ceiling((decimal)custos.ValorCentavos * vendas.TotalCentavos / margem), false);
    }

    public static long Media(long total, int quantos) => (long)Math.Round((decimal)total / quantos, MidpointRounding.AwayFromZero);
}
