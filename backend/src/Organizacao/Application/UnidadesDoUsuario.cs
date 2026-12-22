using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Organizacao.Domain;

namespace Flow4Tech.Organizacao.Application;

/// <summary>Port: the user-unit links of the current organization. Runs inside a unit of work (the organization context comes from it, RLS does the filtering).</summary>
public interface IUnidadeVinculos
{
    Task<bool> TemVinculoAsync(Guid organizationId, Guid userId, Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Unidade>> ListarDoUsuarioAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Links the user to the unit. False when the unit does not exist in the organization (removed meanwhile) or the link already exists; never throws for those.</summary>
    Task<bool> VincularAsync(Guid organizationId, Guid userId, Guid unitId, CancellationToken cancellationToken);
}

[AuditCatalog]
public static class UnidadesAuditActions
{
    /// <summary>A person was linked to a unit by an accepted invitation (the inviter is the actor).</summary>
    public const string UsuarioVincularUnidade = "usuario:vincular-unidade";
}

/// <summary>
/// Units as the signed-in user sees them. Every operation runs in the unit of work of the context resolved from the session; none of them
/// builds that context, and a user only ever sees or switches to units they are linked to.
/// </summary>
public sealed class UnidadesDoUsuario(IUnitOfWork unitOfWork, IUnidadeVinculos vinculos, IAuditLog audit)
{
    /// <summary>Does <paramref name="userId"/> have a link to the unit in <paramref name="session"/>? Used by the host to resolve the request context (403 when not).</summary>
    public Task<bool> TemVinculoAsync(Guid userId, OrganizationContext session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return unitOfWork.ExecuteAsync(session, ct => vinculos.TemVinculoAsync(session.OrganizationId, userId, session.UnitId, ct), cancellationToken);
    }

    /// <summary>
    /// Links a person to the unit an invitation named. Runs INSIDE the caller's unit of work (the accept of the invitation), so it commits or rolls back with it. <paramref name="convidantePode"/> is the host's verdict on the inviter's authority over the unit (false: nothing is linked and the refusal is audited as <c>negado</c>). A unit removed since the
    /// invitation, or a link that already exists, is not an error: nothing is written and false comes back. The actor is the inviter (no session).
    /// </summary>
    public async Task<bool> VincularDoConviteAsync(OrganizationContext organization, Guid convidadoPor, Guid contaId, Guid unidade, bool convidantePode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (!convidantePode)
        {
            await audit.RecordAsync(
                organization,
                new AuditEntry
                {
                    Action = UnidadesAuditActions.UsuarioVincularUnidade,
                    Result = AuditResult.Negado,
                    UserId = convidadoPor,
                    ObjectType = "usuario",
                    ObjectId = contaId.ToString("D"),
                    After = new JsonObject { ["unidadeId"] = unidade.ToString("D"), ["motivo"] = "convidante-sem-direito-na-unidade" },
                },
                cancellationToken);
            return false;
        }

        if (!await vinculos.VincularAsync(organization.OrganizationId, contaId, unidade, cancellationToken))
        {
            return false;
        }

        await audit.RecordAsync(
            organization,
            new AuditEntry
            {
                Action = UnidadesAuditActions.UsuarioVincularUnidade,
                UserId = convidadoPor,
                ObjectType = "usuario",
                ObjectId = contaId.ToString("D"),
                After = new JsonObject { ["unidadeId"] = unidade.ToString("D") },
            },
            cancellationToken);
        return true;
    }

    /// <summary>The units the signed-in user is linked to, by name.</summary>
    public Task<IReadOnlyList<Unidade>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => vinculos.ListarDoUsuarioAsync(request.Organization.OrganizationId, request.UserId, ct), cancellationToken);
    }

    /// <summary>True when the user may make <paramref name="destino"/> the active unit: only a unit they have a link to. Another organization's unit never matches (RLS).</summary>
    public Task<bool> PodeAtivarAsync(IRequestContext request, Guid destino, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => vinculos.TemVinculoAsync(request.Organization.OrganizationId, request.UserId, destino, ct), cancellationToken);
    }

    /// <summary>
    /// Explicit switch of the active unit (spec 5.1.4). In ONE unit of work: the user must be linked to <paramref name="destino"/>, <paramref name="aplicarNaSessao"/> runs
    /// and the switch is audited (<see cref="PlatformAuditActions.SessaoTrocarUnidade"/>, before/after unit); if any of it throws, the audit
    /// record goes away with the rest. A refusal (no link) returns false after recording a <c>negado</c> audit record on its own transaction.
    /// </summary>
    public async Task<bool> TrocarAsync(IRequestContext request, Guid destino, Func<CancellationToken, Task> aplicarNaSessao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(aplicarNaSessao);
        var origem = request.Organization.UnitId;
        AuditEntry Entry(AuditResult result) => new()
        {
            Action = PlatformAuditActions.SessaoTrocarUnidade,
            Result = result,
            ObjectType = "unidade",
            ObjectId = destino.ToString("D"),
            Before = origem == Guid.Empty ? null : new JsonObject { ["unidadeId"] = origem.ToString("D") }, // none yet when the session had no active unit
            After = new JsonObject { ["unidadeId"] = destino.ToString("D") },
        };

        var permitido = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await vinculos.TemVinculoAsync(request.Organization.OrganizationId, request.UserId, destino, ct))
                {
                    return false;
                }

                // The session row before the audit record (ADR-003, lock order), as when a session is ended.
                await aplicarNaSessao(ct);
                await audit.RecordAsync(request, Entry(AuditResult.Sucesso), ct);
                return true;
            },
            cancellationToken);

        if (!permitido)
        {
            await audit.RecordDetachedAsync(request, Entry(AuditResult.Negado), cancellationToken);
        }

        return permitido;
    }
}
