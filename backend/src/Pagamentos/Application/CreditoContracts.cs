using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Events;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

[PermissionCatalog]
public static class FiadoPermissions
{
    /// <summary>See the store credit of the customers: limits, debts and the history of each one.</summary>
    public const string Ver = "fiado:ver";

    /// <summary>Sell on credit (a receipt line of the method <c>conta-credito</c>). Asked of the engine by the use case with the cents of the sale, so a profile rule may limit it by value.</summary>
    public const string Vender = "fiado:vender";

    /// <summary>Set the credit limit of a customer (zero until someone sets it).</summary>
    public const string DefinirLimite = "fiado:definir-limite";

    /// <summary>Settle a debt: record the money a customer pays back, in whole or in part.</summary>
    public const string Receber = "fiado:receber";
}

[SettingsCatalog]
public static class FiadoSettings
{
    /// <summary>Days between a credit sale and its due date. A customer may have a term of their own (<c>PUT /clientes/{id}/fiado/prazo</c>), which wins over this one.</summary>
    public static readonly SettingDefinition PrazoDias = new(
        "fiado.prazo-dias",
        SettingType.Inteiro,
        "30",
        SettingLayers.Organizacao,
        "Prazo, em dias, para o fiado vencer.")
    {
        Minimum = 0,
        Maximum = RegrasDeVencimentoDoFiado.PrazoMaximoDias,
    };
}

[AuditCatalog]
public static class FiadoAuditActions
{
    public const string DefinirPrazo = "fiado:definir-prazo";

    public const string DefinirLimite = "fiado:definir-limite";

    public const string Receber = "fiado:receber";
}

[PermissionCatalog]
public static class VoucherPermissions
{
    /// <summary>See the vouchers of a customer and what is left of each.</summary>
    public const string Ver = "voucher:ver";

    /// <summary>Issue a voucher to a customer. Spending one needs only the permissions of receiving a payment.</summary>
    public const string Emitir = "voucher:emitir";
}

[AuditCatalog]
public static class VoucherAuditActions
{
    public const string Emitir = "voucher:emitir";
}

/// <summary>Port: the operating day of the session's unit (adapted in Api), the calendar the expiry of a voucher is read against.</summary>
public interface IDiaDeValidade
{
    Task<DateOnly> HojeAsync(OrganizationContext organization, CancellationToken cancellationToken);
}

/// <summary>Port: the customer balances of the current organization. Runs inside a unit of work (RLS filters; nothing here names the organization in a filter).</summary>
public interface ICreditoStore
{
    Task<ContaDeFiado?> AcharContaAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken);

    /// <summary>Creates the account with a zero limit and no debt when the customer has none yet.</summary>
    Task CriarContaSeFaltarAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken);

    /// <summary>Locks the account row until the unit of work ends and reads it as committed (two sales cannot both pass what is left of the limit); null when the customer has none.</summary>
    Task<ContaDeFiado?> TravarContaAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken);

    /// <summary>Writes limit and debt of an account the caller holds locked.</summary>
    Task SalvarContaAsync(Guid organizationId, ContaDeFiado conta, CancellationToken cancellationToken);

    /// <summary>Inserts the history row; false (nothing written) when a row with that id already exists (only a settlement's id comes from the client).</summary>
    Task<bool> InserirLancamentoAsync(Guid organizationId, LancamentoDeFiado lancamento, CancellationToken cancellationToken);

    Task<LancamentoDeFiado?> AcharLancamentoAsync(Guid organizationId, Guid lancamentoId, CancellationToken cancellationToken);

    /// <summary>The whole history of credit of the organization (sales, settlements, refunds), oldest first: what the receivables reading needs to say which sale is still open.</summary>
    Task<IReadOnlyList<LancamentoDeFiado>> ListarHistoricoAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The term exceptions: customer id to days, only for the customers that have one.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ListarPrazosAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The accounts with a limit or a debt, in no particular order.</summary>
    Task<IReadOnlyList<ContaDeFiado>> ListarContasEmUsoAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The changes of a customer's debt, newest first, at most <paramref name="limite"/>.</summary>
    Task<IReadOnlyList<LancamentoDeFiado>> ListarLancamentosAsync(Guid organizationId, Guid clienteId, int limite, CancellationToken cancellationToken);

    Task<Voucher?> AcharVoucherAsync(Guid organizationId, Guid voucherId, CancellationToken cancellationToken);

    /// <summary>Locks the voucher row until the unit of work ends and reads it as committed (two uses cannot both spend the same cents); null when there is none.</summary>
    Task<Voucher?> TravarVoucherAsync(Guid organizationId, Guid voucherId, CancellationToken cancellationToken);

    /// <summary>Inserts the voucher; false (nothing written) when a voucher with that id already exists.</summary>
    Task<bool> TentarInserirVoucherAsync(Guid organizationId, Voucher voucher, CancellationToken cancellationToken);

    /// <summary>Writes the balance of a voucher the caller holds locked (the only column the application may change).</summary>
    Task SalvarSaldoDoVoucherAsync(Guid organizationId, Voucher voucher, CancellationToken cancellationToken);

    /// <summary>The vouchers of a customer, oldest first.</summary>
    Task<IReadOnlyList<Voucher>> ListarVouchersAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken);

    Task InserirLancamentoDeVoucherAsync(Guid organizationId, LancamentoDeVoucher lancamento, CancellationToken cancellationToken);

    /// <summary>The credit sale a payment recorded; null when it recorded none.</summary>
    Task<LancamentoDeFiado?> AcharVendaDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken);

    /// <summary>The credit sales recorded for the comanda's payments (refunds are other rows), oldest first.</summary>
    Task<IReadOnlyList<LancamentoDeFiado>> ListarVendasDaComandaAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken);

    /// <summary>The voucher use a payment recorded; null when it recorded none.</summary>
    Task<LancamentoDeVoucher?> AcharUsoDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken);
}

/// <summary>
/// Port: asks the one authorization engine for <c>fiado:vender</c> with the cents the SERVER measured (adapted in Api). A daily cap, if any, is reserved inside the unit of work in progress, so a refusal
/// that throws rolls the reservation back with the rest.
/// </summary>
public interface IDecisaoDeFiado
{
    Task<bool> PodeVenderAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken);
}

public enum RecusaDeCredito
{
    /// <summary>The engine refused the sale on credit. Answered as 403 with an empty body.</summary>
    Negado,

    ClienteNaoEncontrado,

    /// <summary>The customer is anonymized or revoked the consent: nothing new is sold or issued to them.</summary>
    ClienteIndisponivel,

    /// <summary>The sale passes what is left of the limit (a customer without a limit has nothing left).</summary>
    LimiteExcedido,

    VoucherNaoEncontrado,

    /// <summary>The operating day is past the voucher's last day.</summary>
    VoucherVencido,

    /// <summary>The line passes what is left of the voucher.</summary>
    VoucherSemSaldo,
}

/// <summary>Raised inside the unit of work when a balance refuses a payment line: nothing of the receipt (the version bump, rows, shift, daily cap) is kept.</summary>
public sealed class CreditoRecusadoException : InvalidOperationException
{
    public CreditoRecusadoException()
        : this(RecusaDeCredito.Negado)
    {
    }

    public CreditoRecusadoException(string message)
        : base(message)
    {
    }

    public CreditoRecusadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public CreditoRecusadoException(RecusaDeCredito recusa)
        : base("Credito recusado.")
    {
        Recusa = recusa;
    }

    public RecusaDeCredito Recusa { get; }
}

/// <summary>
/// What a payment line moved in a customer's balance (positive cents). <c>VoucherId</c> null: store credit, and <c>SaldoAposCentavos</c> is the debt it left; otherwise the voucher, and what is left of it.
/// </summary>
public sealed record MovimentoDeCredito(Guid ClienteId, Guid? VoucherId, long ValorCentavos, long SaldoAposCentavos, int? PrazoDias = null);

/// <summary>A voucher as the API sees it; <c>Vencido</c> is decided with the operating day of the session's unit.</summary>
public sealed record VoucherLido(Guid Id, Guid ClienteId, Guid UnidadeId, long EmitidoCentavos, long SaldoCentavos, DateOnly? Validade, bool Vencido, string Motivo, Guid EmitidoPor, DateTimeOffset EmitidoEm)
{
    public static VoucherLido De(Voucher v, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(v);
        return new(v.Id, v.ClienteId, v.UnidadeId, v.EmitidoCentavos, v.SaldoCentavos, v.Validade, v.Vencido(hoje), v.Motivo, v.EmitidoPor, v.EmitidoEm);
    }
}

/// <summary>What the issuer asks: the id is generated by the client (a repeat is never a second voucher); the expiry is optional.</summary>
public sealed record PedidoDeVoucher(Guid VoucherId, long ValorCentavos, DateOnly? Validade, string? Motivo);

public enum ResultadoDoVoucher
{
    Ok,

    /// <summary>The same voucher was already issued: it is answered and nothing is written.</summary>
    Repetido,

    Invalido,

    /// <summary>The expiry asked for is before the unit's operating day.</summary>
    ValidadePassada,

    ClienteNaoEncontrado,

    ClienteIndisponivel,

    /// <summary>The id belongs to something else.</summary>
    IdEmUso,
}

public sealed record ResultadoDeVoucher(ResultadoDoVoucher Resultado, VoucherLido? Voucher = null, IReadOnlyList<VoucherLido>? Vouchers = null);

/// <summary>A change of a customer's debt as the API sees it. <c>ValorCentavos</c> is positive for a sale and negative for a settlement or a refund.</summary>
public sealed record LancamentoDeFiadoLido(Guid Id, Guid UnidadeId, string Tipo, long ValorCentavos, long DividaAposCentavos, Guid? ComandaId, Guid? PagamentoId, Guid? TurnoId, string? MetodoNome, Guid OperadorId, DateTimeOffset RegistradoEm)
{
    public static LancamentoDeFiadoLido De(LancamentoDeFiado l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new(l.Id, l.UnidadeId, l.Tipo, l.ValorCentavos, l.DividaAposCentavos, l.ComandaId, l.PagamentoId, l.TurnoId, l.MetodoNome, l.OperadorId, l.RegistradoEm);
    }
}

/// <summary>The store credit of a customer as the API sees it; <c>Lancamentos</c> newest first.</summary>
public sealed record ContaDeFiadoLida(Guid ClienteId, long LimiteCentavos, long DividaCentavos, long DisponivelCentavos, IReadOnlyList<LancamentoDeFiadoLido> Lancamentos, int? PrazoDias = null);

/// <summary>An account in the list of who buys on credit: the name is never masked (ADR-017), and nothing else of the customer is here.</summary>
public sealed record DevedorDeFiado(Guid ClienteId, string Nome, long LimiteCentavos, long DividaCentavos, long DisponivelCentavos);

/// <summary>One credit sale as the receivables see it, with the name of the customer (ADR-017: name only). <c>EmAbertoCentavos</c> zero means received.</summary>
public sealed record FiadoAReceber(Guid VendaId, Guid ClienteId, string ClienteNome, DateOnly CompraEm, DateOnly VencimentoEm, long ValorCentavos, long EmAbertoCentavos);

/// <summary>Public contract of Pagamentos for Financeiro (ADR-021, ADR-031): the credit sales of a unit with due date and what is still owed. Runs inside the caller's unit of work.</summary>
public interface IConsultaDeFiado
{
    Task<IReadOnlyList<FiadoAReceber>> ListarAsync(OrganizationContext organization, CancellationToken cancellationToken);
}

/// <summary>A store credit debt was settled (<c>fiado.quitado</c>). <c>Dinheiro</c> says the method is cash; the other methods are posted by the account the owner ties to them.</summary>
public sealed record FiadoQuitado(Guid EventId, Guid RecebimentoId, Guid ClienteId, Guid UnidadeId, Guid? TurnoId, Guid MetodoId, string MetodoNome, bool Dinheiro, long ValorCentavos) : IDomainEvent
{
    public const string Type = "fiado.quitado";

    public string EventType => Type;
}

/// <summary>A settlement asked for: the id is generated by the client (a repeat is never a second settlement); the method is how the money came in.</summary>
public sealed record PedidoDeQuitacao(Guid RecebimentoId, Guid MetodoId, long ValorCentavos);

public enum ResultadoDoFiado
{
    Ok,

    /// <summary>The same settlement was already recorded: it is answered and nothing is written.</summary>
    Repetido,

    Invalido,

    ClienteNaoEncontrado,

    /// <summary>The customer is anonymized or revoked the consent: the limit is not raised.</summary>
    ClienteIndisponivel,

    /// <summary>The settlement passes what the customer owes (there is no prepaid balance).</summary>
    ExcedeDivida,

    /// <summary>A debt is not paid with the credit or the voucher method.</summary>
    MetodoInvalido,

    MetodoInativo,

    /// <summary>The unit requires an open shift and the operator has none (or it closed meanwhile).</summary>
    CaixaFechado,

    /// <summary>The settlement id belongs to something else.</summary>
    IdEmUso,
}

/// <summary><c>Conta</c> is the account after the operation; <c>Lancamento</c> is the settlement, on a settlement.</summary>
public sealed record ResultadoDeFiado(ResultadoDoFiado Resultado, ContaDeFiadoLida? Conta = null, LancamentoDeFiadoLido? Lancamento = null);

/// <summary>Raised inside the unit of work when the settlement id turns out to be taken: everything of the settlement rolls back.</summary>
public sealed class IdDeRecebimentoEmUsoException : InvalidOperationException
{
    public IdDeRecebimentoEmUsoException()
        : base("Id de recebimento em uso.")
    {
    }

    public IdDeRecebimentoEmUsoException(string message)
        : base(message)
    {
    }

    public IdDeRecebimentoEmUsoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
