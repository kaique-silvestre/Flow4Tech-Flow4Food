using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Identidade.Application;

/// <summary>
/// Revocation of sessions on behalf of the platform operator (F4-0250; the future Control Tower reuses it). No HTTP route calls it: the operator console does, with its own credential. Every
/// call is ONE unit of work of the organization (revoke plus audit record with the operator's name), so there is no revocation without its trace. The session row is the authority on every
/// request (ADR-010), so the next call of a revoked session, in any process, is refused.
/// </summary>
public sealed class OperacaoDeSessoes(IUnitOfWork unitOfWork, ISessaoStore sessoes, IAuditLog audit, IClock clock, Sessoes? sessoesDoApp = null)
{
    public const string Motivo = "revogada-pelo-operador";

    /// <summary>Revokes every live session of one account. Returns how many were live.</summary>
    public Task<int> RevogarDaContaAsync(Guid organizacaoId, Guid contaId, string operador, CancellationToken cancellationToken = default) =>
        ExecutarAsync(organizacaoId, operador, "conta", contaId, ct => sessoes.RevogarVivasDaContaAsync(organizacaoId, contaId, Motivo, clock.UtcNow, ct), cancellationToken);

    /// <summary>Revokes every live session of an organization. Returns how many were live.</summary>
    public Task<int> RevogarDaOrganizacaoAsync(Guid organizacaoId, string operador, CancellationToken cancellationToken = default) =>
        ExecutarAsync(organizacaoId, operador, "organizacao", organizacaoId, ct => sessoes.RevogarVivasDaOrganizacaoAsync(organizacaoId, Motivo, clock.UtcNow, ct), cancellationToken);

    private async Task<int> ExecutarAsync(Guid organizacaoId, string operador, string alvo, Guid alvoId, Func<CancellationToken, Task<int>> revogar, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        var context = OrganizationContext.WithoutUnit(organizacaoId);
        var total = await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                var revogadas = await revogar(ct);
                await audit.RecordAsync(
                    context,
                    new AuditEntry
                    {
                        Action = IdentidadeAuditActions.SessaoRevogarPorOperador,
                        ObjectType = alvo,
                        ObjectId = alvoId.ToString("D"),
                        After = new JsonObject { ["operador"] = operador, ["revogadas"] = revogadas },
                    },
                    ct);
                return revogadas;
            },
            cancellationToken);
        // An impersonation whose sessions were all revoked ends with them, on the organization's trail and on the platform's.
        if (sessoesDoApp is not null)
        {
            await sessoesDoApp.FecharImpersonacoesSemSessaoAsync(organizacaoId, cancellationToken);
        }

        return total;
    }
}
