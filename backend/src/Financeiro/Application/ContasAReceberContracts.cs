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

    /// <summary>The open receivables of the unit grouped by operator and expected date.</summary>
    Task<IReadOnlyList<RepasseAgrupado>> AgruparAsync(Guid organizationId, Guid unitId, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken);

    /// <summary>Locks the receivables (SELECT ... FOR UPDATE) in id order and reads them AFTER the lock; ids with none are absent.</summary>
    Task<IReadOnlyList<ContaReceber>> TravarAsync(Guid organizationId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Locks the receivable of a payment; null when there is none.</summary>
    Task<ContaReceber?> TravarDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken);

    /// <summary>Records the refund (once per refund id) and lowers the receivable; false (nothing changed) when this refund was already applied.</summary>
    Task<bool> AbaterAsync(Guid organizationId, Guid estornoId, ContaReceber depois, long valorCentavos, DateTimeOffset agora, CancellationToken cancellationToken);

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
}

/// <summary>The outcome of a settlement: what was expected, what came, and the difference posted as an adjustment.</summary>
public sealed record RespostaDaBaixa(ResultadoDaContaAReceber Resultado, Guid? LoteId = null, long PrevistoCentavos = 0, long RecebidoCentavos = 0, long DiferencaCentavos = 0, ContaFinanceira? Conta = null);

public sealed record RespostaDasContasAReceber(IReadOnlyList<ContaReceber> Contas);
