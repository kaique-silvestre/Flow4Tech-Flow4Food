namespace Flow4Tech.Pagamentos.Application;

/// <summary>A confirmed payment of a comanda. <c>Metodo</c> is the stored method word (key of a built-in method).</summary>
public sealed record PagamentoDoPeriodo(Guid Id, Guid ComandaId, string Metodo, long RecebidoCentavos, long AplicadoCentavos, long TrocoCentavos, long GorjetaCentavos, Guid OperadorId, DateTimeOffset RegistradoEm);

/// <summary>A refund of (part of) a payment. <c>ValorCentavos</c> is negative; <c>Metodo</c> is the method of the payment it refunds. The free-text reason is not part of it.</summary>
public sealed record EstornoDoPeriodo(Guid Id, Guid PagamentoId, Guid ComandaId, string Metodo, long ValorCentavos, Guid OperadorId, DateTimeOffset RegistradoEm);

/// <summary>Money a customer paid back against a sale on credit. <c>ValorCentavos</c> is positive (the cents that came in). It names no customer: the history row is read without the customer's identity.</summary>
public sealed record RecebimentoDeFiadoDoPeriodo(Guid Id, string Metodo, long ValorCentavos, Guid OperadorId, DateTimeOffset RegistradoEm);

public sealed record MovimentosDoPeriodo(IReadOnlyList<PagamentoDoPeriodo> Pagamentos, IReadOnlyList<EstornoDoPeriodo> Estornos, IReadOnlyList<RecebimentoDeFiadoDoPeriodo> Recebimentos)
{
    public int Total => Pagamentos.Count + Estornos.Count + Recebimentos.Count;
}

/// <summary>
/// Port: every payment, refund and credit settlement of one unit registered in an instant window, read from the records themselves (never from the outbox or a read model). Runs inside a unit of work; RLS
/// filters the organization and the unit comes from the session. At most <c>limite</c> rows of each kind come back, so a caller that asks for one more than it accepts can refuse a period that is too big.
/// </summary>
public interface ILeituraDePagamentosDoPeriodo
{
    Task<MovimentosDoPeriodo> ListarAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, int limite, CancellationToken cancellationToken);
}
