namespace Flow4Tech.Relatorios.Domain;

/// <summary>The ledger figures of one item between two counts (F4-0309), in the item's base unit and in cents.</summary>
public sealed record BaseDoCmvReal(
    decimal SaldoInicialQuantidade,
    long SaldoInicialCentavos,
    decimal EntradasQuantidade,
    long EntradasCentavos,
    decimal SaldoFinalQuantidade,
    long SaldoFinalCentavos,
    decimal TeoricoQuantidade,
    long TeoricoCentavos,
    decimal PerdasQuantidade,
    long PerdasCentavos);

/// <summary>What the item really consumed and what stays unexplained once the sales (theoretical) and the write-offs are taken out.</summary>
public sealed record ResultadoDoCmvReal(decimal RealQuantidade, long RealCentavos, decimal NaoExplicadaQuantidade, long NaoExplicadaCentavos);

public static class RegrasDeCmvReal
{
    /// <summary>Real = initial balance + entries - final counted balance. Unexplained = real - theoretical - losses (a registered loss never shows up as unexplained).</summary>
    public static ResultadoDoCmvReal Calcular(BaseDoCmvReal b)
    {
        ArgumentNullException.ThrowIfNull(b);
        var real = b.SaldoInicialQuantidade + b.EntradasQuantidade - b.SaldoFinalQuantidade;
        var realCentavos = b.SaldoInicialCentavos + b.EntradasCentavos - b.SaldoFinalCentavos;
        return new ResultadoDoCmvReal(real, realCentavos, real - b.TeoricoQuantidade - b.PerdasQuantidade, realCentavos - b.TeoricoCentavos - b.PerdasCentavos);
    }
}
