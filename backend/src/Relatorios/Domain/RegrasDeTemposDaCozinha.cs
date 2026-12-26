namespace Flow4Tech.Relatorios.Domain;

/// <summary>What one item took, in seconds: waiting for someone to start it, from being sent to being ready, and from being ready to being delivered. Null: that step was not marked.</summary>
public sealed record MedidaDePreparo(Guid PedidoId, long? EsperaSegundos, long? PreparoSegundos, long? EntregaSegundos, long AlvoSegundos);

/// <summary>Average and 90th percentile (nine in ten took this long or less) of the <c>Medidos</c> that have the time.</summary>
public sealed record EstatisticaDeTempo(int Medidos, long MediaSegundos, long P90Segundos);

/// <summary>
/// The times of a group of items. <c>SemPronto</c>: items nobody marked ready, out of the times. <c>NoAlvo</c> of <c>Avaliados</c> were ready within the target of when they were sent; both count orders, or items in a group by
/// product. <c>NoAlvoPontosBase</c> is that share in basis points (null with none to judge).
/// </summary>
public sealed record ResumoDeTempos(int Pedidos, int Itens, int SemPronto, EstatisticaDeTempo? Espera, EstatisticaDeTempo? Preparo, EstatisticaDeTempo? Entrega, int Avaliados, int NoAlvo, long? NoAlvoPontosBase);

/// <summary>Pure rules of the report of kitchen times (F4-0333).</summary>
public static class RegrasDeTemposDaCozinha
{
    /// <summary>The longest period the report covers.</summary>
    public const int MaximoDeDias = 92;

    public static bool PeriodoValido(DateOnly de, DateOnly ate) => de <= ate && ate.DayNumber - de.DayNumber < MaximoDeDias;

    /// <summary>The seconds between two marks; null when either is missing. Never negative: the clocks of two servers may differ by an instant.</summary>
    public static long? Segundos(DateTimeOffset? de, DateTimeOffset? ate) => de is { } inicio && ate is { } fim ? Math.Max(0, (long)(fim - inicio).TotalSeconds) : null;

    /// <summary>Average rounded to the second (halves up) and 90th percentile by nearest rank, so it is always a time that happened. Null without any.</summary>
    public static EstatisticaDeTempo? Estatistica(IEnumerable<long?> segundos)
    {
        ArgumentNullException.ThrowIfNull(segundos);
        var ordenados = segundos.OfType<long>().Order().ToList();
        if (ordenados.Count == 0)
        {
            return null;
        }

        var posicao = (int)(((9L * ordenados.Count) + 9) / 10);
        return new EstatisticaDeTempo(ordenados.Count, (long)Math.Round((decimal)ordenados.Sum() / ordenados.Count, MidpointRounding.AwayFromZero), ordenados[posicao - 1]);
    }

    /// <summary>Summarizes a group. With <paramref name="porPedido"/> an order is within the target when its last item was, and it is judged only once all its items are ready; otherwise each item is judged alone.</summary>
    public static ResumoDeTempos Resumir(IReadOnlyCollection<MedidaDePreparo> medidas, bool porPedido)
    {
        ArgumentNullException.ThrowIfNull(medidas);
        var pedidos = medidas.GroupBy(m => m.PedidoId).ToList();
        var julgados = porPedido
            ? pedidos.Where(p => p.All(m => m.PreparoSegundos is not null)).Select(p => p.All(NoAlvo)).ToList()
            : medidas.Where(m => m.PreparoSegundos is not null).Select(NoAlvo).ToList();
        var noAlvo = julgados.Count(dentro => dentro);
        return new ResumoDeTempos(
            pedidos.Count,
            medidas.Count,
            medidas.Count(m => m.PreparoSegundos is null),
            Estatistica(medidas.Select(m => m.EsperaSegundos)),
            Estatistica(medidas.Select(m => m.PreparoSegundos)),
            Estatistica(medidas.Select(m => m.EntregaSegundos)),
            julgados.Count,
            noAlvo,
            RegrasDeRelatorio.ParticipacaoEmPontosBase(noAlvo, julgados.Count));
    }

    private static bool NoAlvo(MedidaDePreparo medida) => medida.PreparoSegundos <= medida.AlvoSegundos;
}
