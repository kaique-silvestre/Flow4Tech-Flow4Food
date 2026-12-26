using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Financeiro.Application;

/// <summary>Port: asks the one authorization engine whether the caller may transfer this amount (<c>conta-financeira:transferir</c>: limit per transfer and cumulative daily cap). Runs inside the unit of work in progress, where the cap is reserved.</summary>
public interface IDecisaoDeTransferencia
{
    Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken);
}

/// <summary>Port: financial accounts and their ledger. Every method runs inside a unit of work; RLS scopes the organization. The ledger has no update and no delete.</summary>
public interface IContaFinanceiraStore
{
    /// <summary>The accounts of the unit and of the whole organization, by name.</summary>
    Task<IReadOnlyList<ContaFinanceira>> ListarAsync(Guid organizationId, Guid unitId, bool incluirInativas, CancellationToken cancellationToken);

    Task<ContaFinanceira?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Locks the accounts (SELECT ... FOR UPDATE) in id order, whatever the order asked, held to the end of the unit of work, and reads them AFTER the lock. Ids with no account are absent.</summary>
    Task<IReadOnlyList<ContaFinanceira>> TravarAsync(Guid organizationId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Locks one account like <see cref="TravarAsync"/>; null when there is none.</summary>
    Task<ContaFinanceira?> TravarUmaAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Throws <see cref="NomeRepetidoException"/> when the name is taken.</summary>
    Task InserirAsync(Guid organizationId, ContaFinanceira conta, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Name and active flag; throws <see cref="NomeRepetidoException"/> when another account has the name.</summary>
    Task AtualizarAsync(Guid organizationId, Guid id, string nome, bool ativa, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Appends the posting and moves the materialized balance by its value. The account must be locked by the caller. The key is unique per organization: a repeat throws and aborts the unit of work.</summary>
    Task LancarAsync(Guid organizationId, LancamentoFinanceiro lancamento, CancellationToken cancellationToken);

    /// <summary>The postings with cash date in the period, by cash date, creation and id (the order of the running balance).</summary>
    Task<IReadOnlyList<LancamentoFinanceiro>> ExtratoAsync(Guid organizationId, Guid contaId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>Initial balance plus the postings with cash date BEFORE <paramref name="antes"/>.</summary>
    Task<long> SaldoAntesDeAsync(Guid organizationId, Guid contaId, DateOnly antes, CancellationToken cancellationToken);

    /// <summary>The posting a bill payment made (null for payments without an account).</summary>
    Task<LancamentoFinanceiro?> DoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken);

    /// <summary>True when a posting with the key exists (the idempotency check of the system postings, read under the account lock).</summary>
    Task<bool> ExisteChaveAsync(Guid organizationId, string chave, CancellationToken cancellationToken);

    /// <summary>Keeps the event that found no account; false when it was already kept. Append-only.</summary>
    Task<bool> PendenciarAsync(Guid organizationId, Guid unitId, string origem, Guid origemId, long valorCentavos, string motivo, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Makes the rest of the unit of work read-only with a 15 s statement limit (the cash flow only reads).</summary>
    Task LimitarLeituraAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The check sum x balance: ids of accounts whose materialized balance differs from initial balance plus the sum of their postings. Empty when all agree.</summary>
    Task<IReadOnlyList<Guid>> DivergentesAsync(Guid organizationId, CancellationToken cancellationToken);
}

public enum ResultadoDaContaFinanceira
{
    Ok,

    Invalido,

    /// <summary>Unknown id, another organization's, or an account of another unit (the same answer).</summary>
    NaoEncontrada,

    NomeEmUso,

    /// <summary>A deactivated account takes no new posting.</summary>
    Inativa,

    /// <summary>The engine refused (no permission, above the limit or the daily cap).</summary>
    Negado,
}

public sealed record NovaContaFinanceira(string? Nome, string? Tipo, bool DaOrganizacao, long SaldoInicialCentavos, DateOnly? SaldoInicialEm);

public sealed record RespostaDaContaFinanceira(ResultadoDaContaFinanceira Resultado, ContaFinanceira? Conta = null);

public sealed record RespostaDasContasFinanceiras(ResultadoDaContaFinanceira Resultado, IReadOnlyList<ContaFinanceira>? Contas = null);

/// <summary>The statement of a period: <c>SaldoAnteriorCentavos</c> is the balance before the first day, each line carries the balance after it.</summary>
public sealed record ExtratoDaConta(ContaFinanceira Conta, DateOnly De, DateOnly Ate, long SaldoAnteriorCentavos, IReadOnlyList<LinhaDoExtrato> Linhas);

public sealed record RespostaDoExtrato(ResultadoDaContaFinanceira Resultado, ExtratoDaConta? Extrato = null);

public sealed record RespostaDoLancamento(ResultadoDaContaFinanceira Resultado, ContaFinanceira? Conta = null, LancamentoFinanceiro? Lancamento = null);

public sealed record RespostaDaTransferencia(ResultadoDaContaFinanceira Resultado, Guid? GrupoId = null, ContaFinanceira? Origem = null, ContaFinanceira? Destino = null);
