namespace Flow4Tech.Estoque.Application;

/// <summary>
/// The ledger figures of one item between two approved counts (F4-0309). Balances are the ledger balance right after each count was approved (the final one: right now when there is no final count);
/// flows are the movements written strictly after the initial approval, up to the final one. Quantities and cents are signed as the ledger writes them for the balances and the entries, positive for the exits.
/// </summary>
/// <param name="InsumoId">The item.</param>
/// <param name="ComContagemInicial">The initial count has a line for the item.</param>
/// <param name="ComContagemFinal">The final count has a line for the item (always true when the end is today).</param>
/// <param name="SaldoInicialQuantidade">Balance after the initial count.</param>
/// <param name="SaldoInicialCentavos">Value of that balance.</param>
/// <param name="EntradasQuantidade">Net entries: manual entries, purchases, transfers in minus transfers out, opening balances (a reversal of one counts negative).</param>
/// <param name="EntradasCentavos">Value of those entries.</param>
/// <param name="SaldoFinalQuantidade">Balance after the final count (or now).</param>
/// <param name="SaldoFinalCentavos">Value of that balance.</param>
/// <param name="TeoricoQuantidade">Exits by sale, courtesy and gift (the recipes of what was sold), positive.</param>
/// <param name="TeoricoCentavos">Value of those exits.</param>
/// <param name="PerdasQuantidade">Losses and internal consumption written off, positive.</param>
/// <param name="PerdasCentavos">Value of those write-offs.</param>
public sealed record LinhaDeCmvReal(
    Guid InsumoId,
    bool ComContagemInicial,
    bool ComContagemFinal,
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

/// <summary>The window and the per-item figures. <paramref name="Fim"/> is null when the end is today.</summary>
public sealed record LeituraDeCmvReal(DateTimeOffset Inicio, DateTimeOffset? Fim, IReadOnlyList<LinhaDeCmvReal> Linhas);

/// <summary>Port: reads the ledger and the approved counts of the current organization for the CMV report. Runs inside a unit of work (RLS filters).</summary>
public interface ILeituraDeCmvReal
{
    /// <summary>Null when a count does not exist, belongs to another unit, is not approved, or the final one was not approved after the initial one. <paramref name="contagemFinalId"/> null means "until today".</summary>
    Task<LeituraDeCmvReal?> LerAsync(Guid organizationId, Guid unitId, Guid contagemInicialId, Guid? contagemFinalId, CancellationToken cancellationToken);
}
