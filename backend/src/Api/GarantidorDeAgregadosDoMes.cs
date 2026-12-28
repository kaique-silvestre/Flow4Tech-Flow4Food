using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>Step 1 of the monthly archiving (F4-0318): closes again the month of every unit of the organization so the aggregates that will answer for it are current before the rows leave, and freezes what was sold in each event of the month (F4-0363).</summary>
internal sealed class GarantidorDeAgregadosDoMes(IUnitOfWork unitOfWork, IAgregadosStore store, GestaoDeAgregadosMensais agregados, GestaoDoResultadoDoEvento eventos) : IGarantidorDeAgregadosDoMes
{
    public async Task GarantirAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        var unidades = await unitOfWork.ExecuteAsync(organizacao, ct => store.UnidadesAsync(organizacao.OrganizationId, ct), cancellationToken);
        foreach (var (unidade, _) in unidades)
        {
            var daUnidade = new OrganizationContext(organizacao.OrganizationId, unidade);
            _ = await agregados.FecharMesAsync(daUnidade, mes, true, cancellationToken);
            await eventos.CongelarDoMesAsync(daUnidade, mes, cancellationToken);
        }
    }
}
