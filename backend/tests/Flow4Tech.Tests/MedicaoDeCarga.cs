namespace Flow4Tech.Tests;

/// <summary>Latencies of one operation in milliseconds.</summary>
public sealed record ResumoDeLatencias(int Amostras, double P50, double P95, double P99, double Max)
{
    /// <summary>Nearest-rank percentiles (always a sample that happened). Null without samples: nothing measured is not zero latency.</summary>
    public static ResumoDeLatencias? De(IReadOnlyCollection<double> ms)
    {
        ArgumentNullException.ThrowIfNull(ms);
        if (ms.Count == 0)
        {
            return null;
        }

        var ordenadas = ms.Order().ToList();
        double Percentil(int p) => ordenadas[(((p * ordenadas.Count) + 99) / 100) - 1];
        return new ResumoDeLatencias(ordenadas.Count, Percentil(50), Percentil(95), Percentil(99), ordenadas[^1]);
    }
}
