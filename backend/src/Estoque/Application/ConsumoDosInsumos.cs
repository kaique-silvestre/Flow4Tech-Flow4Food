using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Estoque.Application;

/// <summary>What left the stock of one item in the window (positive) and when it first moved in the unit; null: never.</summary>
public sealed record SaidasDoInsumo(Guid InsumoId, decimal Quantidade, DateTimeOffset? PrimeiroMovimento);

/// <summary>Port: the consumption written in the ledger of the current organization. Runs inside a unit of work (RLS filters).</summary>
public interface ILeituraDeConsumo
{
    /// <summary>Sales, courtesies, gifts and internal consumption since <paramref name="desde"/>, without the reversed ones. A loss, a transfer or a count is not consumption.</summary>
    Task<IReadOnlyList<SaidasDoInsumo>> SaidasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumoIds, DateTimeOffset desde, CancellationToken cancellationToken);
}

/// <summary>The public reading of the recent consumption for other modules. Joins the caller's unit of work; checks no permission.</summary>
public sealed class ConsumoDosInsumos(IUnitOfWork unitOfWork, ILeituraDeConsumo leitura, IClock clock)
{
    /// <summary>The average of each item per day in the session's unit, in its base unit (<see cref="ConsumoMedio"/>); zero without recent consumption.</summary>
    public Task<IReadOnlyDictionary<Guid, decimal>> PorDiaAsync(IRequestContext request, IReadOnlyCollection<Guid> insumoIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var agora = clock.UtcNow;
        return unitOfWork.ExecuteAsync<IReadOnlyDictionary<Guid, decimal>>(
            request,
            async ct => (await leitura.SaidasAsync(request.Organization.OrganizationId, request.Organization.UnitId, insumoIds, agora.AddDays(-ConsumoMedio.JanelaEmDias), ct))
                .ToDictionary(s => s.InsumoId, s => ConsumoMedio.PorDia(s.Quantidade, s.PrimeiroMovimento, agora)),
            cancellationToken);
    }
}
