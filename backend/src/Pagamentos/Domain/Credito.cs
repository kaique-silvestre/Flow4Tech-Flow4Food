namespace Flow4Tech.Pagamentos.Domain;

/// <summary>Pure rules of a payment line that spends a customer's balance (store credit or voucher). No I/O, no clock.</summary>
public static class RegrasDeCredito
{
    /// <summary>Stable key of the factory method that sells on credit (fiado).</summary>
    public const string Fiado = "conta-credito";

    /// <summary>Stable key of the factory method that spends a voucher.</summary>
    public const string Voucher = "vale";

    /// <summary>Upper limit of a credit limit, a settlement and a voucher: the same typo guard as a payment.</summary>
    public const long ValorMaximoCentavos = RegrasDePagamento.ValorMaximoCentavos;

    /// <summary>An amount of a settlement or of a voucher: at least one cent, up to the typo guard.</summary>
    public static bool ValorValido(long valorCentavos) => valorCentavos is >= 1 and <= ValorMaximoCentavos;

    /// <summary>
    /// Whether a payment line carries what its method needs and nothing else: a credit sale names the customer, a voucher line names the voucher, every other method names neither. Neither of the two
    /// takes a tip (a tip is money outside the balance, and no money comes in with them).
    /// </summary>
    public static bool LinhaValida(string? chave, Guid? clienteId, Guid? voucherId, long gorjetaCentavos) => chave switch
    {
        Fiado => clienteId is not null && voucherId is null && gorjetaCentavos == 0,
        Voucher => voucherId is not null && clienteId is null && gorjetaCentavos == 0,
        _ => clienteId is null && voucherId is null,
    };
}

/// <summary>
/// The store credit of one customer: the limit the organization set (zero until it sets one) and what the customer owes. The debt is never negative; a sale never takes it past the limit. A limit
/// lowered below the debt keeps the debt and sells nothing more.
/// </summary>
public sealed record ContaDeFiado(Guid ClienteId, long LimiteCentavos, long DividaCentavos, int? PrazoDias = null)
{
    public static ContaDeFiado SemLimite(Guid clienteId) => new(clienteId, 0, 0);

    /// <summary>What is still to be sold on credit: limit minus debt, never negative.</summary>
    public long DisponivelCentavos => Math.Max(0, LimiteCentavos - DividaCentavos);

    /// <summary>The account with a new limit (zero or more, up to the typo guard); null when it is not acceptable.</summary>
    public ContaDeFiado? ComLimite(long limiteCentavos) => limiteCentavos is >= 0 and <= RegrasDeCredito.ValorMaximoCentavos ? this with { LimiteCentavos = limiteCentavos } : null;

    /// <summary>The account with the term exception of this customer (0 to a year of days; null goes back to the organization default); null when it is not acceptable.</summary>
    public ContaDeFiado? ComPrazo(int? prazoDias) => prazoDias is null or (>= 0 and <= RegrasDeVencimentoDoFiado.PrazoMaximoDias) ? this with { PrazoDias = prazoDias } : null;

    /// <summary>The account after a sale on credit; null when the amount is below one cent or passes what is available.</summary>
    public ContaDeFiado? Vender(long valorCentavos) => valorCentavos >= 1 && valorCentavos <= DisponivelCentavos ? this with { DividaCentavos = DividaCentavos + valorCentavos } : null;

    /// <summary>The account after the debt goes down (a settlement or a refund of a sale); null when the amount is below one cent or passes the debt.</summary>
    public ContaDeFiado? Abater(long valorCentavos) => valorCentavos >= 1 && valorCentavos <= DividaCentavos ? this with { DividaCentavos = DividaCentavos - valorCentavos } : null;
}

/// <summary>
/// A voucher issued to a customer. It is spent in whole or in part until the balance is zero, and never past it. <see cref="Validade"/> is optional: the last operating day it may be used (null: it
/// does not expire).
/// </summary>
public sealed record Voucher(Guid Id, Guid UnidadeId, Guid ClienteId, long EmitidoCentavos, long SaldoCentavos, DateOnly? Validade, string Motivo, Guid EmitidoPor, DateTimeOffset EmitidoEm)
{
    public bool Vencido(DateOnly hoje) => Validade < hoje;

    /// <summary>The voucher after spending part of it; null when it expired, the amount is below one cent or passes the balance.</summary>
    public Voucher? Usar(long valorCentavos, DateOnly hoje) => !Vencido(hoje) && valorCentavos >= 1 && valorCentavos <= SaldoCentavos ? this with { SaldoCentavos = SaldoCentavos - valorCentavos } : null;

    /// <summary>The voucher after a refund gave cents back to it (expired or not); null when the amount is below one cent or would pass what was issued.</summary>
    public Voucher? Devolver(long valorCentavos) => valorCentavos >= 1 && valorCentavos <= EmitidoCentavos - SaldoCentavos ? this with { SaldoCentavos = SaldoCentavos + valorCentavos } : null;
}

/// <summary>One change of a voucher balance, written once: the issue (positive), a use (negative) or a refund that gave cents back (positive). A use and a refund point to their payment.</summary>
public sealed record LancamentoDeVoucher(
    Guid Id,
    Guid UnidadeId,
    Guid VoucherId,
    string Tipo,
    long ValorCentavos,
    long SaldoAposCentavos,
    Guid? ComandaId,
    Guid? PagamentoId,
    Guid? EstornoId,
    Guid OperadorId,
    DateTimeOffset RegistradoEm)
{
    public const string Emissao = "emissao";

    public const string Uso = "uso";

    public const string Estorno = "estorno";
}

/// <summary>
/// One change of a customer's debt, written once. <see cref="ValorCentavos"/> is the signed change: a sale is positive, a settlement and a refund are negative. A settlement carries the method and the
/// shift that received the money; a sale and a refund point to their payment.
/// </summary>
public sealed record LancamentoDeFiado(
    Guid Id,
    Guid UnidadeId,
    Guid ClienteId,
    string Tipo,
    long ValorCentavos,
    long DividaAposCentavos,
    Guid? ComandaId,
    Guid? PagamentoId,
    Guid? EstornoId,
    Guid? TurnoId,
    Guid? MetodoId,
    string? MetodoNome,
    Guid OperadorId,
    DateTimeOffset RegistradoEm,
    DateOnly? VencimentoEm = null)
{
    public const string Venda = "venda";

    public const string Recebimento = "recebimento";

    public const string Estorno = "estorno";
}

/// <summary>A credit sale still (or no longer) owed, as the receivables screen sees it: bought on <c>CompraEm</c>, due on <c>VencimentoEm</c>.</summary>
public sealed record VendaDeFiado(Guid Id, Guid ClienteId, Guid UnidadeId, DateOnly CompraEm, DateOnly VencimentoEm, long ValorCentavos, long EmAbertoCentavos);

/// <summary>Pure rules of the due date of store credit (F4-0302).</summary>
public static class RegrasDeVencimentoDoFiado
{
    public const int PrazoMaximoDias = 365;

    /// <summary>The civil day of a purchase: the platform default time zone applies to everyone (ADR-013; unit zones are not persisted yet).</summary>
    public static DateOnly DiaDaCompra(DateTimeOffset instante) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    /// <summary>The due date: the purchase day plus the term (the customer's own, else the organization's).</summary>
    public static DateOnly Vencimento(DateOnly compraEm, int prazoDias) => compraEm.AddDays(prazoDias);

    /// <summary>
    /// What each sale still owes. The debt is one balance per customer, so what was paid (settlements and refunds: sales minus the debt now) covers the OLDEST sales first. The result keeps the order of the input;
    /// the open amounts add up to exactly the debt (never above a sale's value).
    /// </summary>
    public static IReadOnlyList<long> EmAberto(IReadOnlyList<long> vendasDaMaisAntiga, long dividaAtualCentavos)
    {
        ArgumentNullException.ThrowIfNull(vendasDaMaisAntiga);
        var restantePago = Math.Max(0, vendasDaMaisAntiga.Sum() - Math.Max(0, dividaAtualCentavos));
        var aberto = new long[vendasDaMaisAntiga.Count];
        for (var i = 0; i < aberto.Length; i++)
        {
            var coberto = Math.Min(restantePago, vendasDaMaisAntiga[i]);
            aberto[i] = vendasDaMaisAntiga[i] - coberto;
            restantePago -= coberto;
        }

        return aberto;
    }
}
