using Flow4Tech.Relatorios.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0333: pure statistics of the kitchen times. No I/O.</summary>
public sealed class TemposDaCozinhaRulesTests
{
    private const long Alvo = 900;

    private static MedidaDePreparo Medida(Guid pedido, long? preparo, long? espera = null, long? entrega = null) => new(pedido, espera, preparo, entrega, Alvo);

    [Fact]
    public void A_known_service_gives_the_average_the_90th_percentile_and_the_share_of_orders_on_target()
    {
        var (a, b, c) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        MedidaDePreparo[] medidas = [Medida(a, 600, 60, 30), Medida(a, 900, 120, 90), Medida(b, 901, null, null), Medida(c, 300), Medida(c, null)];

        var porPedido = RegrasDeTemposDaCozinha.Resumir(medidas, porPedido: true);

        // The order "a" is on target to the second; "b" is one second late; "c" still has an item nobody marked ready, so it is not judged.
        Assert.Equal((3, 5, 1, 2, 1, 5000L), (porPedido.Pedidos, porPedido.Itens, porPedido.SemPronto, porPedido.Avaliados, porPedido.NoAlvo, porPedido.NoAlvoPontosBase));
        Assert.Equal((new EstatisticaDeTempo(4, 675, 901), new EstatisticaDeTempo(2, 90, 120), new EstatisticaDeTempo(2, 60, 90)), (porPedido.Preparo, porPedido.Espera, porPedido.Entrega));
        var porItem = RegrasDeTemposDaCozinha.Resumir(medidas, porPedido: false);
        Assert.Equal((4, 3, 7500L), (porItem.Avaliados, porItem.NoAlvo, porItem.NoAlvoPontosBase));
    }

    [Fact]
    public void Without_anything_marked_there_is_no_number_to_show()
    {
        var r = RegrasDeTemposDaCozinha.Resumir([Medida(Guid.CreateVersion7(), null)], porPedido: true);
        Assert.Equal((1, null, null, null, 0, null), (r.SemPronto, r.Espera, r.Preparo, r.Entrega, r.Avaliados, r.NoAlvoPontosBase));
        Assert.Null(RegrasDeTemposDaCozinha.Segundos(null, DateTimeOffset.UnixEpoch));
        Assert.Equal(0, RegrasDeTemposDaCozinha.Segundos(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(-2)));
    }

    [Theory]
    [InlineData("2026-01-01", "2026-04-02", true)]
    [InlineData("2026-01-01", "2026-04-03", false)]
    [InlineData("2026-01-02", "2026-01-01", false)]
    public void The_period_goes_up_to_92_days(string de, string ate, bool vale) =>
        Assert.Equal(vale, RegrasDeTemposDaCozinha.PeriodoValido(DateOnly.Parse(de, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(ate, System.Globalization.CultureInfo.InvariantCulture)));

    [Property]
    public Property The_statistics_match_a_slow_reference(NonEmptyArray<int> brutos)
    {
        ArgumentNullException.ThrowIfNull(brutos);
        var valores = brutos.Get.Select(v => (long)Math.Abs(v % 100_000)).ToArray();
        var r = RegrasDeTemposDaCozinha.Estatistica(valores.Select(v => (long?)v).Append(null))!;

        // Reference: the smallest value that at least 90% of the values do not exceed, found by counting.
        var p90 = valores.Where(v => valores.Count(x => x <= v) * 10 >= valores.Length * 9).Min();
        var media = (decimal)valores.Sum() / valores.Length;
        return (r.Medidos == valores.Length && r.P90Segundos == p90 && Math.Abs(r.MediaSegundos - media) <= 0.5m).ToProperty();
    }

    [Property]
    public Property The_share_on_target_stays_between_0_and_100_and_matches_a_count_by_hand(NonEmptyArray<Tuple<int, int>> brutos)
    {
        ArgumentNullException.ThrowIfNull(brutos);
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.CreateVersion7()).ToArray();
        var medidas = brutos.Get.Select(t => Medida(ids[Math.Abs(t.Item1 % 4)], t.Item2 % 5 == 0 ? null : Math.Abs(t.Item2 % 2000))).ToList();
        var porPedido = RegrasDeTemposDaCozinha.Resumir(medidas, porPedido: true);
        var porItem = RegrasDeTemposDaCozinha.Resumir(medidas, porPedido: false);

        var prontos = ids.Where(id => medidas.Any(m => m.PedidoId == id) && !medidas.Any(m => m.PedidoId == id && m.PreparoSegundos is null)).ToList();
        var noAlvo = prontos.Count(id => medidas.Where(m => m.PedidoId == id).Max(m => m.PreparoSegundos) <= Alvo);
        return ((porPedido.Avaliados, porPedido.NoAlvo) == (prontos.Count, noAlvo)
            && porItem.NoAlvo == medidas.Count(m => m.PreparoSegundos <= Alvo)
            && porItem.Avaliados + porItem.SemPronto == medidas.Count
            && porPedido.NoAlvoPontosBase is null or (>= 0 and <= 10_000)
            && porItem.NoAlvoPontosBase is null or (>= 0 and <= 10_000)).ToProperty();
    }
}
