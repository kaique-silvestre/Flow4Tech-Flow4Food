using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Api;

/// <summary>The hot periods the archiving follows (F4-0351): the ones the Control Tower defines, plan over global.</summary>
internal sealed class PrazosQuentesDaPlataforma(PrazosQuentesDasOrganizacoes prazos) : IPrazosQuentes
{
    public async Task<PrazosQuentes> LerAsync(CancellationToken cancellationToken)
    {
        var (global, doPlano) = await prazos.LerAsync(cancellationToken);
        return new PrazosQuentes(global.QuenteMeses, doPlano);
    }
}
