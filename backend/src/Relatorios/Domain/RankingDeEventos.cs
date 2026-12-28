namespace Flow4Tech.Relatorios.Domain;

/// <summary>One final event of the ranking. <paramref name="NaMesmaHora"/>: another event shared some moment with it, so both carry the same sales.</summary>
public sealed record EventoDoRanking(Guid ItemId, DateOnly Dia, string Titulo, string? Tipo, string? Atracao, bool NaMesmaHora, long VendasCentavos, long CustoDoVendidoCentavos, long CustosCentavos, long ResultadoCentavos, bool FaltaCusto);

/// <summary>The events of one kind or one act; a null <paramref name="Nome"/> gathers the ones that do not say it. The averages are per event.</summary>
public sealed record LinhaDoRanking(string? Nome, int Eventos, int NaMesmaHora, long VendasCentavos, long CustoDoVendidoCentavos, long CustosCentavos, long ResultadoCentavos, long VendasMediaCentavos, long ResultadoMedioCentavos);

public static class RegrasDoRanking
{
    /// <summary>A year and a day, so "the last year" always fits.</summary>
    public const int MaximoDeDias = 367;

    public const int DiasPadrao = 90;

    public static bool PeriodoValido(DateOnly de, DateOnly ate) => de <= ate && ate.DayNumber - de.DayNumber < MaximoDeDias;

    /// <summary>From what leaves the most per event to the least; the ones without a name last. "Pagode" and "pagode" are the same, written as in the latest event.</summary>
    public static IReadOnlyList<LinhaDoRanking> Agrupar(IReadOnlyCollection<EventoDoRanking> eventos, Func<EventoDoRanking, string?> nome)
    {
        ArgumentNullException.ThrowIfNull(eventos);
        ArgumentNullException.ThrowIfNull(nome);
        return
        [
            .. eventos.GroupBy(e => nome(e) ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var (quantos, vendas, resultado) = (g.Count(), g.Sum(e => e.VendasCentavos), g.Sum(e => e.ResultadoCentavos));
                    return new LinhaDoRanking(
                        nome(g.MaxBy(e => e.Dia)!),
                        quantos,
                        g.Count(e => e.NaMesmaHora),
                        vendas,
                        g.Sum(e => e.CustoDoVendidoCentavos),
                        g.Sum(e => e.CustosCentavos),
                        resultado,
                        RegrasDaComparacao.Media(vendas, quantos),
                        RegrasDaComparacao.Media(resultado, quantos));
                })
                .OrderBy(l => l.Nome is null).ThenByDescending(l => l.ResultadoMedioCentavos).ThenBy(l => l.Nome, StringComparer.Ordinal),
        ];
    }
}
