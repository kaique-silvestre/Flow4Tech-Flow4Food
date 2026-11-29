namespace Flow4Tech.Tests;

/// <summary>F4-0157: the arithmetic of the recorded measurements, against worked examples (nearest-rank percentile: the smallest sample with at least p% of the samples at or below it).</summary>
public sealed class MedicaoDeCargaRulesTests
{
    [Fact]
    public void Percentiles_are_nearest_rank_observed_samples_never_interpolated()
    {
        // 1..100 out of order: the p-th percentile is the sample p.
        var cem = Enumerable.Range(1, 100).Reverse().Select(i => (double)i).ToList();

        var resumo = ResumoDeLatencias.De(cem);

        Assert.Equal(new ResumoDeLatencias(100, 50, 95, 99, 100), resumo);
    }

    [Fact]
    public void A_handful_of_samples_reports_the_worst_one_as_p95_and_p99()
    {
        var resumo = ResumoDeLatencias.De([40, 10, 30, 20]);

        Assert.Equal(new ResumoDeLatencias(4, 20, 40, 40, 40), resumo);
    }

    [Fact]
    public void No_samples_is_reported_as_none_not_as_zero_latency() => Assert.Null(ResumoDeLatencias.De([]));
}
