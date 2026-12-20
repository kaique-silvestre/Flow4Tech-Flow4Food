using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Permissoes.Application;

/// <summary>
/// A custom profile of an organization with the rules it owns (not the ones it inherits from its template). <paramref name="Ativo"/> false: cannot be assigned; <paramref name="Bloqueado"/>:
/// the owner locked its rules against manual edits; <paramref name="ModeloChave"/>: the ready-made model (<see cref="ModelosDePerfil"/>) it was created from, if any.
/// </summary>
public sealed record PerfilPersonalizado(Guid Id, string Nome, string? Modelo, bool AcompanhaModelo, IReadOnlyList<RegraDeAcesso> Regras, bool Ativo = true, bool Bloqueado = false, string? ModeloChave = null);

/// <summary>One assignment of a custom profile to a person.</summary>
public sealed record AtribuicaoDePerfil(Guid UsuarioId, Guid PerfilId);

/// <summary>
/// Storage of custom profiles, assignments and individual overrides of the current organization. Every member runs INSIDE a unit of work (RLS does the filtering);
/// nothing here decides who may do what (that is <see cref="GestaoDePerfis"/>). Changes end the sessions of the affected accounts by database triggers (migration 0010).
/// </summary>
public interface IPerfilStore
{
    /// <summary>Every (person, custom profile) assignment of the organization (RLS).</summary>
    Task<IReadOnlyList<AtribuicaoDePerfil>> AtribuicoesAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>False when the organization already has a profile with that name; nothing is written then.</summary>
    Task<bool> CriarAsync(Guid organizationId, PerfilPersonalizado novo, DateTimeOffset em, CancellationToken cancellationToken);

    /// <summary>Every custom profile of the organization (RLS) with its own rules, by name.</summary>
    Task<IReadOnlyList<PerfilPersonalizado>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<PerfilPersonalizado?> ObterAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Sets the active flag and/or the lock of a profile (null leaves it as it is). Does not touch rules, so no session ends.</summary>
    Task DefinirEstadoAsync(Guid organizationId, Guid id, bool? ativo, bool? bloqueado, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the profile row until the end of the unit of work, then says whether an invitation still open at <paramref name="agora"/> names it. Giving the profile to a person or naming it in an
    /// invitation needs a share of that lock (foreign key), so nothing new can refer to it between this answer and the deletion.
    /// </summary>
    Task<bool> TravarETemConvitePendenteAsync(Guid organizationId, Guid id, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Deletes the profile and its rules. The caller already checked it has no holder (the database refuses it too: RESTRICT); a closed invitation that names it stays without it.</summary>
    Task ExcluirAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task SubstituirRegrasAsync(Guid organizationId, Guid id, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken);

    /// <summary>The custom profiles a person holds.</summary>
    Task<IReadOnlyList<Guid>> PerfisDoUsuarioAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);

    /// <summary>False when the person already holds it.</summary>
    Task<bool> AtribuirAsync(Guid organizationId, Guid userId, Guid id, CancellationToken cancellationToken);

    /// <summary>False when the person did not hold it.</summary>
    Task<bool> RemoverAtribuicaoAsync(Guid organizationId, Guid userId, Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RegraDeAcesso>> OverridesAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);

    Task SubstituirOverridesAsync(Guid organizationId, Guid userId, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken);

    /// <summary>True when EVERY unit exists in the organization (RLS: a unit of another organization does not exist here).</summary>
    Task<bool> UnidadesExistemAsync(Guid organizationId, IReadOnlyCollection<Guid> unidades, CancellationToken cancellationToken);

    /// <summary>The ids of the owner accounts of the organization (RLS). Used so a profile edit can never reach an owner with a deny.</summary>
    Task<IReadOnlyCollection<Guid>> DonosAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>True when the account exists in the organization (RLS) and is active.</summary>
    Task<bool> ContaAtivaExisteAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);
}
