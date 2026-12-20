using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>
/// The engine of the platform catalog (ADR-006): the SAME interface the organizations use, over the catalog of the administrators. The question is "may THIS administrator do X": the profile is
/// read from the administrator's own row on every decision (no cache, so a change of profile or a deactivation shows on the next request) and interpreted only through
/// <see cref="PerfisDaPlataforma"/>; the caller names no profile. There is no scope to narrow by yet (the per-organization scope of an administrator arrives with the organization screens), so the
/// <see cref="Scope"/> is ignored; a permission outside the catalog, an unknown, inactive or missing administrator all deny.
/// </summary>
public sealed class AutorizacaoDaPlataforma(IAdministradores administradores, IUnidadeDaPlataforma unidade) : IAuthorizationEngine
{
    public async Task<Decision> DecidirAsync(Subject who, string permission, Scope where, DecisionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(who);
        if (!PermissoesDaPlataforma.Todas.Contains(permission))
        {
            return Decision.Deny("unknown-permission");
        }

        var administrador = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(who.UserId, ct), cancellationToken);
        if (administrador is not { Ativo: true })
        {
            return Decision.Deny("no-administrator");
        }

        return PerfisDaPlataforma.Concede(administrador.Perfil, permission) ? Decision.Allow("allow") : Decision.Deny("no-rule");
    }
}
