using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Audit;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary>The operator console's door to the audit chain verifier (F4-0267): maps its result to the counts and the first violation, never any audit content.</summary>
internal sealed class VerificadorDeAuditoria(AuditChainVerifier verificador) : IVerificadorDeAuditoria
{
    public async Task<ResumoDaVerificacao> VerificarAsync(OrganizationContext organizacao, CancellationToken cancellationToken)
    {
        var r = await verificador.VerifyAsync(organizacao, null, cancellationToken);
        var primeira = r.Violations.OrderBy(v => v.Sequence).ThenBy(v => v.Kind).FirstOrDefault();
        return new ResumoDaVerificacao(r.IsValid, r.Records, r.Violations.Count, primeira?.Sequence, primeira?.Kind.ToString(), r.Violations.Count >= AuditChainVerifier.MaxReported);
    }
}
