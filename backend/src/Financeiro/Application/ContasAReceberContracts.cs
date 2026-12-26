using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Financeiro.Application;

/// <summary>Port: the receivables and their settlements (F4-0301). Every method runs inside a unit of work; RLS scopes the organization. Settlements and refunds are append-only.</summary>
public interface IContaReceberStore
{
    /// <summary>Inserts the receivable of a payment; false (nothing written) when that payment already has one (a redelivered event).</summary>
    Task<bool> InserirAsync(Guid organizationId, ContaReceber conta, CancellationToken cancellationToken);

    /// <summary>The unit's receivables, by expected date then creation. Every filter is optional.</summary>
    Task<IReadOnlyList<ContaReceber>> ListarAsync(Guid organizationId, Guid unitId, string? situacao, string? operadora, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken);

    /// <summary>The settled and cancelled receivables of the unit, latest due date first, at most <paramref name="limite"/>. Every filter is optional.</summary>
    Task<IReadOnlyList<ContaReceber>> ListarEncerradasAsync(Guid organizationId, Guid unitId, string? situacao, string? origem, DateOnly? de, DateOnly? ate, int limite, CancellationToken cancellationToken);

    /// <summary>One settled payout per operator and day in the range, standing for all of that day (the calendar marks the day, not each payment).</summary>
    Task<IReadOnlyList<ContaReceber>> RepassesBaixadosPorDiaAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>Count and value of the settled and of the cancelled receivables, by stored situation, summed by the database (a large house has hundreds of thousands of them).</summary>
    Task<IReadOnlyList<TotalPorSituacao>> TotaisEncerradasAsync(Guid organizationId, Guid unitId, string? situacao, string? origem, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken);

    /// <summary>The open receivables of the unit grouped by operator and expected date.</summary>
    Task<IReadOnlyList<RepasseAgrupado>> AgruparAsync(Guid organizationId, Guid unitId, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken);

    /// <summary>Locks the receivables (SELECT ... FOR UPDATE) in id order and reads them AFTER the lock; ids with none are absent.</summary>
    Task<IReadOnlyList<ContaReceber>> TravarAsync(Guid organizationId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Locks the receivable of a payment; null when there is none.</summary>
    Task<ContaReceber?> TravarDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken);

    /// <summary>Records the refund (once per refund id) and lowers the receivable; false (nothing changed) when this refund was already applied.</summary>
    Task<bool> AbaterAsync(Guid organizationId, Guid estornoId, ContaReceber depois, long valorCentavos, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Appends one (partial) receipt of a hand-entered receivable and writes its new received amount and situation (the caller holds the row locked).</summary>
    Task ReceberAsync(Guid organizationId, ContaReceber depois, Guid recebimentoId, long valorCentavos, DateOnly recebidoEm, Guid contaFinanceiraId, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Cancels the receivable (the caller holds the row locked) keeping the reason.</summary>
    Task CancelarAsync(Guid organizationId, Guid id, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Marks the receivable settled and appends its settlement row.</summary>
    Task BaixarAsync(Guid organizationId, ContaReceber conta, Guid loteId, DateOnly recebidoEm, Guid contaFinanceiraId, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken);
}

public enum ResultadoDaContaAReceber
{
    Ok,

    Invalido,

    /// <summary>Unknown receivable or account, another organization's or another unit's (the same answer).</summary>
    NaoEncontrada,

    /// <summary>A receivable of the list is already settled or cancelled.</summary>
    NaoAberta,

    /// <summary>The destination account is deactivated.</summary>
    ContaInativa,

    /// <summary>The receipt is above what is still owed.</summary>
    ExcedeSaldo,

    /// <summary>Part of it already came in: it cannot be cancelled.</summary>
    ComRecebimento,
}

/// <summary>The outcome of a settlement: what was expected, what came, and the difference posted as an adjustment.</summary>
public sealed record RespostaDaBaixa(ResultadoDaContaAReceber Resultado, Guid? LoteId = null, long PrevistoCentavos = 0, long RecebidoCentavos = 0, long DiferencaCentavos = 0, ContaFinanceira? Conta = null);

public sealed record RespostaDasContasAReceber(IReadOnlyList<ContaReceber> Contas);

/// <summary>The outcome of creating, receiving or cancelling a hand-entered receivable: the receivable after it and, on a receipt, the account after it.</summary>
public sealed record RespostaDaAvulsa(ResultadoDaContaAReceber Resultado, ContaReceber? Conta = null, ContaFinanceira? ContaFinanceira = null);

/// <summary>The unified list of receivables of the unit with the totals of the same set.</summary>
public sealed record ListaDeContasAReceber(IReadOnlyList<ItemAReceber> Itens, IReadOnlyList<TotalPorSituacao> Totais, bool ItensCortados);
