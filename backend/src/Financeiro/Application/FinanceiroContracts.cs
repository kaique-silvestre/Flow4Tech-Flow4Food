using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Financeiro.Application;

[PermissionCatalog]
public static class FinanceiroPermissions
{
    /// <summary>See the bills, their payments and files.</summary>
    public const string VerContas = "conta-pagar:ver";

    public const string CriarConta = "conta-pagar:criar";

    /// <summary>Change a bill and attach files. It never pays: paying is its own permission.</summary>
    public const string EditarConta = "conta-pagar:editar";

    /// <summary>Pay a bill (LIMITED by amount and daily cap: asked of the engine in the handler with the amount of the server).</summary>
    public const string PagarConta = "conta-pagar:pagar";

    public const string EstornarPagamento = "conta-pagar:estornar";

    public const string CancelarConta = "conta-pagar:cancelar";

    public const string GerenciarCategorias = "financeiro:categoria-gerenciar";

    /// <summary>See the management income statement (DRE) of a period and unit. The cost lines of it ask for <c>relatorio:ver-custos</c> besides (F4-0230).</summary>
    public const string VerDre = "financeiro:ver-dre";

    /// <summary>Ask for and download the monthly accountant package (F4-0316): sales, receipts, bills, statements, DRE, CMV and the purchase notes of the month. Sensitive on purpose: given to nobody but the owner until the owner hands it out.</summary>
    public const string Exportar = "financeiro:exportar";

    /// <summary>See the cash flow: realized by the ledger, projected by the open bills and receivables, with the opening and closing balance (F4-0303).</summary>
    public const string VerFluxoDeCaixa = "financeiro:ver";

    /// <summary>Import the open bills of the old system from a spreadsheet (preview, apply and undo): books debts the house owes, so it is its own permission.</summary>
    public const string ImportarContas = "conta-pagar:importar";

    /// <summary>See the financial accounts, their balance and statement.</summary>
    public const string VerContasFinanceiras = "conta-financeira:ver";

    /// <summary>Create, rename and deactivate a financial account.</summary>
    public const string GerenciarContasFinanceiras = "conta-financeira:gerenciar";

    /// <summary>Move money between accounts (LIMITED by amount and daily cap: asked of the engine in the handler with the amount of the server).</summary>
    public const string TransferirEntreContas = "conta-financeira:transferir";

    /// <summary>Post a free entry or exit (bank fee, yield, adjustment) with category and reason.</summary>
    public const string LancarNaConta = "conta-financeira:lancar";

    /// <summary>See the receivables of the operators (and, later, of the fiado) and their settlements.</summary>
    public const string VerContasAReceber = "conta-receber:ver";

    /// <summary>Settle receivables: say what the operator paid, when and into which account (the difference to the expected becomes an adjustment entry).</summary>
    public const string BaixarContaAReceber = "conta-receber:baixar";

    /// <summary>Enter a receivable by hand (event, corporate voucher, space rental) and cancel it with a reason.</summary>
    public const string CriarContaAReceber = "conta-receber:criar";

    /// <summary>See the budget of each expense category against what was spent (F4-0370).</summary>
    public const string VerOrcamento = "orcamento:ver";

    /// <summary>Set, take away and copy the budget of a month.</summary>
    public const string GerenciarOrcamento = "orcamento:gerenciar";
}

[AuditCatalog]
public static class FinanceiroAuditActions
{
    public const string CriarConta = "conta-pagar:criar";

    public const string AlterarConta = "conta-pagar:alterar";

    public const string PagarConta = "conta-pagar:pagar";

    public const string EstornarPagamento = "conta-pagar:estornar";

    public const string CancelarConta = "conta-pagar:cancelar";

    public const string AnexarArquivo = "conta-pagar:anexar";

    /// <summary>A received purchase became a bill (by the outbox, no person involved).</summary>
    public const string GerarContaDeCompra = "conta-pagar:gerar-de-compra";

    /// <summary>The purchase was reversed and the bill, with nothing paid, was cancelled.</summary>
    public const string CancelarContaDeCompra = "conta-pagar:cancelar-de-compra";

    /// <summary>The purchase was reversed but the bill already has a payment: it stays, flagged for a person to settle.</summary>
    public const string PendenciarContaDeCompra = "conta-pagar:pendenciar-de-compra";

    /// <summary>A card or voucher payment became a receivable of the operator (by the outbox, no person involved).</summary>
    public const string GerarContaDeRepasse = "conta-receber:gerar-de-repasse";

    /// <summary>A refund took the receivable of the operator down (or cancelled it) while it was not settled.</summary>
    public const string AbaterContaDeRepasse = "conta-receber:abater-de-estorno";

    public const string BaixarContaAReceber = "conta-receber:baixar";

    public const string CriarContaAReceber = "conta-receber:criar";

    public const string ReceberContaAReceber = "conta-receber:receber";

    public const string CancelarContaAReceber = "conta-receber:cancelar";

    public const string CriarCategoria = "financeiro:categoria-criar";

    public const string RenomearCategoria = "financeiro:categoria-renomear";

    public const string MoverCategoria = "financeiro:categoria-mover";

    public const string DesativarCategoria = "financeiro:categoria-desativar";

    public const string ReativarCategoria = "financeiro:categoria-reativar";

    public const string ApagarCategoria = "financeiro:categoria-apagar";

    public const string RatearConta = "conta-pagar:ratear";

    public const string ImportarContas = "conta-pagar:importar";

    public const string DesfazerImportacaoDeContas = "conta-pagar:desfazer-importacao";

    public const string CriarContaFinanceira = "conta-financeira:criar";

    public const string AlterarContaFinanceira = "conta-financeira:alterar";

    public const string LancarNaConta = "conta-financeira:lancar";

    public const string TransferirEntreContas = "conta-financeira:transferir";

    /// <summary>The shift close or a store credit settlement posted into the cash account of the unit (by the system, from the outbox).</summary>
    public const string LancarAutomatico = "conta-financeira:lancar-automatico";

    /// <summary>The same event found no account to post into: kept as a pending entry with the reason.</summary>
    public const string PendenciarLancamento = "conta-financeira:pendenciar-lancamento";

    public const string DefinirOrcamento = "orcamento:definir";

    public const string CopiarOrcamento = "orcamento:copiar";
}

/// <summary>Port: asks the one authorization engine whether the caller may pay this amount (limit per payment and cumulative daily cap). Runs inside the unit of work in progress, where the cap is reserved.</summary>
public interface IDecisaoDePagamento
{
    Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken);
}

/// <summary>Port: the bills of the current organization. Every method runs inside a unit of work; RLS scopes the organization.</summary>
public interface IContaPagarStore
{
    Task<IReadOnlyList<ContaAPagar>> ListarAsync(Guid organizationId, Guid unitId, FiltroDeContas filtro, DateOnly hoje, CancellationToken cancellationToken);

    /// <summary>Every open bill of the unit due up to <paramref name="ate"/> (late ones included), not capped: the projection of the cash flow cannot lose a bill.</summary>
    Task<IReadOnlyList<ContaAPagar>> AbertasAteAsync(Guid organizationId, Guid unitId, DateOnly ate, CancellationToken cancellationToken);

    Task<TotaisDeContas> TotaisAsync(Guid organizationId, Guid unitId, FiltroDeContas filtro, DateOnly hoje, CancellationToken cancellationToken);

    Task<ContaAPagar?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The bills with these ids, of any unit of the organization, in no order; an unknown id is simply absent.</summary>
    Task<IReadOnlyList<ContaAPagar>> PorIdsAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Takes a transaction-scoped lock on the purchase: the receipt and the reversal of one purchase take turns, and a repeated receipt waits for the first.</summary>
    Task TravarCompraAsync(Guid organizationId, Guid compraId, CancellationToken cancellationToken);

    /// <summary>True when the reversal of the purchase was already seen (the receipt, if it comes later, generates nothing).</summary>
    Task<bool> CompraEstornadaAsync(Guid organizationId, Guid compraId, CancellationToken cancellationToken);

    /// <summary>Remembers the reversal; harmless to repeat.</summary>
    Task MarcarCompraEstornadaAsync(Guid organizationId, Guid compraId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>True when the event already generated its bills (the idempotency key of a purchase event).</summary>
    Task<bool> ExisteDoEventoAsync(Guid organizationId, Guid eventoId, CancellationToken cancellationToken);

    /// <summary>The ids of the bills a purchase generated, in a stable order.</summary>
    Task<IReadOnlyList<Guid>> IdsDaCompraAsync(Guid organizationId, Guid compraId, CancellationToken cancellationToken);

    /// <summary>Flags a bill whose purchase was reversed after a payment; bumps the version.</summary>
    Task PendenciarAsync(Guid organizationId, Guid contaId, string motivo, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Takes the row lock (SELECT ... FOR UPDATE) held to the end of the unit of work; false when there is no such bill. Read it AFTER this, in a second statement.</summary>
    Task<bool> TravarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, IReadOnlyList<ContaAPagar> contas, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Description, category, due date and amount of an open bill, conditional on the stored version. False when it moved.</summary>
    Task<bool> AlterarAsync(Guid organizationId, ContaAPagar nova, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<PagamentoDaConta>> PagamentosAsync(Guid organizationId, Guid contaId, CancellationToken cancellationToken);

    Task InserirPagamentoAsync(Guid organizationId, PagamentoDaConta pagamento, CancellationToken cancellationToken);

    Task InserirEstornoAsync(Guid organizationId, Guid pagamentoId, EstornoDoPagamento estorno, CancellationToken cancellationToken);

    /// <summary>The paid amount and the status after a payment or a reversal; bumps the version.</summary>
    Task AtualizarSaldoAsync(Guid organizationId, Guid contaId, long pagoCentavos, string situacao, DateTimeOffset now, CancellationToken cancellationToken);

    Task CancelarAsync(Guid organizationId, Guid contaId, CancelamentoDaConta cancelamento, CancellationToken cancellationToken);

    Task<IReadOnlyList<AnexoDaConta>> AnexosAsync(Guid organizationId, Guid contaId, CancellationToken cancellationToken);

    Task InserirAnexoAsync(Guid organizationId, AnexoDaConta anexo, byte[] conteudo, Guid usuarioId, CancellationToken cancellationToken);

    Task<byte[]?> LerAnexoAsync(Guid organizationId, Guid contaId, Guid anexoId, CancellationToken cancellationToken);
}

/// <summary>What was paid, net of reversals, on one category in a period (the expense side of the DRE).</summary>
public sealed record DespesaPaga(Guid CategoriaId, string Categoria, long TotalCentavos, int Pagamentos);

/// <summary>Read contract for the DRE (F4-0230): the expenses PAID in a unit and period, by category. Cash basis: a payment counts on the day it was paid (<c>pago_em</c>); a reversed payment does not count at all. Runs inside a unit of work.</summary>
public interface IDespesasPagasStore
{
    Task<IReadOnlyList<DespesaPaga>> PorCategoriaAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>
    /// The expense lines of the DRE by chart-of-accounts category (F4-0304), already split among the units by the bill's split (the remainder, in cents, to the first shares); only the shares of <paramref name="unitIds"/> come back.
    /// Cash basis (<paramref name="competencia"/> false): one line per payment on the day paid, reversed payments out. Accrual: one line per bill that is not cancelled, on its accrual date (the bill's own, else the due date).
    /// </summary>
    Task<IReadOnlyList<DespesaAlocada>> LinhasAsync(Guid organizationId, IReadOnlyList<Guid> unitIds, DateOnly de, DateOnly ate, bool competencia, CancellationToken cancellationToken);

    /// <summary>The fees the card operators keep (F4-0301), one line per receivable of the units created in the period, by the day of the sale.</summary>
    Task<IReadOnlyList<TaxaDeOperadora>> TaxasAsync(Guid organizationId, IReadOnlyList<Guid> unitIds, DateOnly de, DateOnly ate, CancellationToken cancellationToken);
}

/// <summary>One expense line of the DRE after the split among units. <c>Grupo</c> is the fixed DRE group of the category.</summary>
public sealed record DespesaAlocada(Guid UnidadeId, Guid ContaId, Guid CategoriaId, string Categoria, string Grupo, string Descricao, DateOnly Data, long ValorCentavos);

/// <summary>The fee an operator kept on one receivable.</summary>
public sealed record TaxaDeOperadora(Guid UnidadeId, Guid ContaReceberId, string Operadora, string Metodo, DateOnly Dia, long TaxaCentavos);

/// <summary>Port: which bills an import created and their natural key (supplier + document + due date, normalized). Runs inside a unit of work.</summary>
public interface IContasImportadasStore
{
    /// <summary>The newest bill that is not cancelled with this key, or null.</summary>
    Task<Guid?> AcharAsync(Guid organizationId, string chave, CancellationToken cancellationToken);

    Task RegistrarAsync(Guid organizationId, Guid contaId, string chave, CancellationToken cancellationToken);
}

/// <summary>Port: the chart of accounts of the organization (F4-0297). The name of the port is older than the chart: it holds receitas and despesas.</summary>
public interface ICategoriaDeDespesaStore
{
    /// <summary>The expense categories by name (what a bill can use).</summary>
    Task<IReadOnlyList<CategoriaDeDespesa>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The whole chart, both types, by type, group and name.</summary>
    Task<IReadOnlyList<CategoriaDeDespesa>> ListarPlanoAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Takes a transaction-scoped lock on the category row; false when there is none.</summary>
    Task<bool> TravarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Name, group and active flag of the category; throws <see cref="NomeRepetidoException"/> when another one has the name.</summary>
    Task AtualizarAsync(Guid organizationId, CategoriaDeDespesa categoria, CancellationToken cancellationToken);

    /// <summary>True when a bill or a budget uses the category.</summary>
    Task<bool> EmUsoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task ApagarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task<CategoriaDeDespesa?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Creates the initial set when the organization has no category yet; harmless to repeat.</summary>
    Task GarantirPadroesAsync(Guid organizationId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ignores case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, CategoriaDeDespesa categoria, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Port: the split of the bills among units. Runs inside a unit of work.</summary>
public interface IRateioDeContaStore
{
    /// <summary>The shares in order: unit and basis points.</summary>
    Task<IReadOnlyList<PartilhaDoRateio>> ListarAsync(Guid organizationId, Guid contaId, CancellationToken cancellationToken);

    /// <summary>How many of these units exist in the organization.</summary>
    Task<int> UnidadesExistentesAsync(Guid organizationId, IReadOnlyList<Guid> unidades, CancellationToken cancellationToken);

    /// <summary>Replaces the whole split of the bill.</summary>
    Task SubstituirAsync(Guid organizationId, Guid contaId, IReadOnlyList<PartilhaDoRateio> partilhas, CancellationToken cancellationToken);
}

/// <summary>One unit's share of a bill, in basis points.</summary>
public sealed record PartilhaDoRateio(Guid UnidadeId, int PercentualBp);

/// <summary>The same share with its amount in cents.</summary>
public sealed record ValorDoRateio(Guid UnidadeId, int PercentualBp, long ValorCentavos);

public enum ResultadoDoRateio
{
    Ok,

    Invalido,

    NaoEncontrado,

    Encerrada,
}

public sealed record RespostaDoRateio(ResultadoDoRateio Resultado, IReadOnlyList<ValorDoRateio>? Partilhas = null);

/// <summary>The store's refusal of a name another write took after the lookup. It aborts the unit of work.</summary>
public sealed class NomeRepetidoException : Exception
{
    public NomeRepetidoException()
    {
    }

    public NomeRepetidoException(string message)
        : base(message)
    {
    }

    public NomeRepetidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Signal that aborts the unit of work (and so the reservation of the daily cap) when the engine refuses a payment.</summary>
public sealed class PagamentoNegadoException : Exception
{
    public PagamentoNegadoException()
    {
    }

    public PagamentoNegadoException(string message)
        : base(message)
    {
    }

    public PagamentoNegadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary><c>Situacao</c>: aberta, atrasada (open and past due), paga, cancelada or null for all. <c>De</c> and <c>Ate</c> bound the due date, both inclusive.</summary>
public sealed record FiltroDeContas(string? Situacao = null, DateOnly? De = null, DateOnly? Ate = null, Guid? CategoriaId = null, int Limite = FiltroDeContas.LimitePadrao, bool SemCanceladas = false)
{
    public const int LimitePadrao = 200;

    public const int LimiteMaximo = 500;

    public static readonly IReadOnlyList<string> Situacoes = ["aberta", "atrasada", "paga", "cancelada"];
}

/// <summary>Over every bill the filter matches (not only the page). Cancelled bills count in <c>Quantidade</c> only.</summary>
public sealed record TotaisDeContas(int Quantidade, long ValorCentavos, long PagoCentavos, long SaldoCentavos, long AtrasadoCentavos);

public sealed record ContaDaLista(ContaAPagar Conta, string Situacao);

public sealed record ListaDeContas(IReadOnlyList<ContaDaLista> Contas, TotaisDeContas Totais);

public sealed record DetalheDaConta(ContaDaLista Conta, IReadOnlyList<PagamentoDaConta> Pagamentos, IReadOnlyList<AnexoDaConta> Anexos);

/// <summary><c>Parcelas</c> splits the total (2 to 60); <c>RepetirMensalmente</c> repeats the SAME amount monthly (2 to 24); at most one of them.</summary>
public sealed record NovaContaAPagar(string? Descricao, Guid CategoriaId, long ValorCentavos, DateOnly VenceEm, int? Parcelas = null, int? RepetirMensalmente = null);

public sealed record DadosDaConta(string? Descricao, Guid CategoriaId, long ValorCentavos, DateOnly VenceEm);

public enum ResultadoDaConta
{
    Ok,

    /// <summary>Unknown id, or one of another organization or unit (RLS and the unit make both the same).</summary>
    NaoEncontrado,

    Invalido,

    VersaoDesatualizada,

    /// <summary>The engine refused (no permission, above the limit or the daily cap).</summary>
    Negado,

    /// <summary>The payment is more than what is still owed (also: already paid).</summary>
    AcimaDoSaldo,

    /// <summary>Paid or cancelled: it can no longer be changed.</summary>
    Encerrada,

    /// <summary>The bill has a payment that was not reversed.</summary>
    TemPagamento,

    JaEstornado,

    AnexosDemais,

    /// <summary>The financial account of a payment is unknown, inactive or not visible in the unit.</summary>
    ContaFinanceiraInvalida,
}

public sealed record RespostaDaConta(ResultadoDaConta Resultado, DetalheDaConta? Detalhe = null);

public sealed record RespostaDasContas(ResultadoDaConta Resultado, IReadOnlyList<ContaDaLista>? Contas = null);

public sealed record RespostaDoAnexo(ResultadoDaConta Resultado, AnexoDaConta? Anexo = null);

public enum ResultadoDaCategoria
{
    Ok,

    Invalido,

    NomeEmUso,

    NaoEncontrada,

    /// <summary>A bill or a budget uses it: it can be deactivated, never deleted.</summary>
    EmUso,
}

/// <summary>Changes of a category; null leaves the field as it is.</summary>
public sealed record MudancaDeCategoria(string? Nome, string? Grupo, bool? Ativo);

public sealed record RespostaDaCategoria(ResultadoDaCategoria Resultado, CategoriaDeDespesa? Categoria = null);
