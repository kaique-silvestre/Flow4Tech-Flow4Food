using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>Step 1 of the monthly archiving (F4-0318): closes again the month of every unit of the organization so the aggregates that will answer for it are current before the rows leave.</summary>
internal sealed class GarantidorDeAgregadosDoMes(IUnitOfWork unitOfWork, IAgregadosStore store, GestaoDeAgregadosMensais agregados) : IGarantidorDeAgregadosDoMes
{
    public async Task GarantirAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        var unidades = await unitOfWork.ExecuteAsync(organizacao, ct => store.UnidadesAsync(organizacao.OrganizationId, ct), cancellationToken);
        foreach (var (unidade, _) in unidades)
        {
            _ = await agregados.FecharMesAsync(new OrganizationContext(organizacao.OrganizationId, unidade), mes, true, cancellationToken);
        }
    }
}
