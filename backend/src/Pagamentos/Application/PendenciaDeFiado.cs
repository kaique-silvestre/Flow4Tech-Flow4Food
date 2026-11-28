using Flow4Tech.Clientes.Application;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>
/// Answers Clientes whether a customer owes store credit (<see cref="IPendenciaDoCliente"/>), holding the same account row a sale on credit, a settlement and a refund lock: whoever comes second reads
/// what the first committed. A customer without an account gets an empty one (limit and debt zero) so there is a row to hold. A voucher with balance is not something owed.
/// </summary>
public sealed class PendenciaDeFiado(ICreditoStore store) : IPendenciaDoCliente
{
    public async Task<bool> DeveTravandoAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        await store.CriarContaSeFaltarAsync(organizationId, clienteId, cancellationToken);
        var conta = await store.TravarContaAsync(organizationId, clienteId, cancellationToken) ?? throw new InvalidOperationException("A conta de fiado acabou de ser criada.");
        return conta.DividaCentavos > 0;
    }
}
