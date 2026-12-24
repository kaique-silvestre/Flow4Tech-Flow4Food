using Flow4Tech.Relatorios.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0309: pure rule of the theoretical x real CMV. No I/O.</summary>
public sealed class CmvRealRulesTests
{
    [Fact]
    public void A_known_scenario_gives_the_exact_difference_in_quantity_and_cents()
    {
        // 1000 g at 5 cents, buys 500 g for 2500, 300 g sold, 200 g lost, 700 g counted at the end (3500 cents).
        var r = RegrasDeCmvReal.Calcular(new BaseDoCmvReal(1000m, 5000, 500m, 2500, 700m, 3500, 300m, 1500, 200m, 1000));
        Assert.Equal((800m, 4000L, 300m, 1500L), (r.RealQuantidade, r.RealCentavos, r.NaoExplicadaQuantidade, r.NaoExplicadaCentavos));
    }

    [Property]
    public Property Real_is_fixed_by_the_balances_and_a_registered_loss_never_changes_the_unexplained_difference(int inicial, int entradas, int final, int teorico, int perdas, int valor)
    {
        var (i, e, f, t, p) = (Math.Abs(inicial % 100_000), Math.Abs(entradas % 100_000), Math.Abs(final % 100_000), Math.Abs(teorico % 100_000), Math.Abs(perdas % 100_000));
        var c = Math.Abs(valor % 1000) + 1;
        var sem = RegrasDeCmvReal.Calcular(new BaseDoCmvReal(i, i * c, e, e * c, f, f * c, t, t * c, 0, 0));
        var com = RegrasDeCmvReal.Calcular(new BaseDoCmvReal(i, i * c, e, e * c, f, f * c, t, t * c, p, p * c));
        return (sem.RealQuantidade == i + e - f && sem.RealCentavos == (i + e - f) * c && com.RealQuantidade == sem.RealQuantidade && com.NaoExplicadaQuantidade == sem.NaoExplicadaQuantidade - p && com.NaoExplicadaCentavos == sem.NaoExplicadaCentavos - (p * c)).ToProperty();
    }
}
