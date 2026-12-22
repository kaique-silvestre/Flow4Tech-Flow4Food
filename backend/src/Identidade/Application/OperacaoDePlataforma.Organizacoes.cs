using Flow4Tech.Kernel;

namespace Flow4Tech.Identidade.Application;

public sealed partial class OperacaoDePlataforma
{
    /// <summary>
    /// Runs <paramref name="trabalho"/> in ONE unit of work of the organization (the context is built here, in the one layer allowed to build a context without a unit; the Control Tower, which acts on organizations from
    /// outside any session, never builds it). Commits when it returns and rolls back when it throws; the audit record of the change joins it.
    /// </summary>
    public Task<T> NaOrganizacaoAsync<T>(Guid organizacaoId, Func<OrganizationContext, CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trabalho);
        var contexto = OrganizationContext.WithoutUnit(organizacaoId);
        return unitOfWork.ExecuteAsync(contexto, ct => trabalho(contexto, ct), cancellationToken);
    }
}
