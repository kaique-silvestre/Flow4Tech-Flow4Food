using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Permissoes.Application;

public enum ResultadoGestao
{
    Ok,

    /// <summary>The caller lacks the permission to manage (403, no reason to the client).</summary>
    Negado,

    NaoEncontrado,

    /// <summary>A factory profile is not editable, only duplicable (spec 5.4.3).</summary>
    PerfilDeFabrica,

    /// <summary>Nobody changes their own rights, directly or through a profile they hold (spec 5.4.5).</summary>
    AutoPromocao,

    /// <summary>The caller tried to hand on a right they do not hold, or hold less generously (spec 5.4.5).</summary>
    EscalacaoNegada,

    /// <summary>A rule names an unknown permission, a limit on a deny, or the like.</summary>
    Invalido,

    NomeEmUso,

    /// <summary>The profile still has holders (or profiles that follow it): it cannot be deleted or deactivated (F4-0232, story 65).</summary>
    PerfilEmUso,

    /// <summary>The owner locked the profile against manual rule edits (F4-0232, story 69).</summary>
    PerfilBloqueado,
}

public sealed record ResultadoCriacao(ResultadoGestao Resultado, Guid? Id = null);

/// <summary>One model profile after <see cref="GestaoDePerfis.CriarModelosAsync"/>: created now, or already there (same name) and left untouched.</summary>
public sealed record ModeloCriado(string Chave, string Nome, bool Criado, Guid? PerfilId);

public sealed record ResultadoModelos(ResultadoGestao Resultado, IReadOnlyList<ModeloCriado> Modelos);

/// <summary>A profile as a column of the profile x permission matrix. A factory profile (<c>Id</c> null) is shown but never editable; a custom one carries only the rules it owns.</summary>
public sealed record PerfilDaMatriz(string Chave, string Nome, Guid? Id, bool Editavel, string? Modelo, bool AcompanhaModelo, IReadOnlyList<RegraDeAcesso> Regras, bool Ativo = true, bool Bloqueado = false);

/// <summary>The matrix: every catalog permission (the rows, sorted) and every profile of the organization (the columns).</summary>
public sealed record ResultadoMatriz(ResultadoGestao Resultado, IReadOnlyList<string> Permissoes, IReadOnlyList<PerfilDaMatriz> Perfis);

/// <summary>Permissions of the ready-made model of a profile that the profile does not carry (neither allowed nor denied). Only the owner's explicit choice hands them over.</summary>
public sealed record PendenciaDePerfil(Guid PerfilId, string Nome, string ModeloChave, IReadOnlyList<string> Permissoes);

public sealed record ResultadoPendencias(ResultadoGestao Resultado, IReadOnlyList<PendenciaDePerfil> Pendencias);

public sealed record ResultadoListaDePerfis(ResultadoGestao Resultado, IReadOnlyList<PerfilPersonalizado> Perfis);

public sealed record ResultadoPerfisDaPessoa(ResultadoGestao Resultado, IReadOnlyList<PerfilPersonalizado> Perfis, IReadOnlyList<RegraDeAcesso> Overrides);

/// <summary>
/// Management of profiles, rules, assignments and individual overrides (spec 5.4.3 to 5.4.5, 5.4.9). Every operation is ONE unit of work: ask the engine whether the caller may
/// manage at all (<c>perfil:gerir</c> / <c>permissao:atribuir</c>), apply the anti-escalation rules, write, audit. Anything refused leaves nothing behind. Refusals that look like an
/// attack (own rights, escalation) are also recorded as <c>negado</c> on their own transaction. The engine is the only judge of what the caller holds; no profile name is read here.
/// </summary>
public sealed class GestaoDePerfis(
    IUnitOfWork unitOfWork,
    IAuthorizationEngine engine,
    IPolicySource policies,
    IPerfisDoUsuario perfisDoUsuario,
    IPerfilStore store,
    IAuditLog audit,
    IClock clock)
{
    private const int MaxRules = 500;

    private sealed record Saida(ResultadoGestao Resultado, string? Motivo = null, Guid? Id = null);

    /// <summary>
    /// Creates the model profiles (<see cref="ModelosDePerfil"/>) that do not exist yet, each as an ordinary custom profile through <see cref="CriarAsync"/> (so the same guards apply:
    /// the caller must hold every permission handed to a model). Repeating the call is harmless: a name already in use is reported as not created. The first refusal stops the run.
    /// </summary>
    public async Task<ResultadoModelos> CriarModelosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var set = await policies.ObterAsync(request.Organization.OrganizationId, cancellationToken);
        var done = new List<ModeloCriado>();
        foreach (var modelo in ModelosDePerfil.Todos)
        {
            var regras = ModelosDePerfil.Regras(modelo).Where(r => set.KnownPermissions.Contains(r.Permission)).ToList();
            var created = await CriarInternoAsync(request, modelo.Nome, modelo: null, acompanha: false, regras, cancellationToken, modelo.Chave);
            switch (created.Resultado)
            {
                case ResultadoGestao.Ok:
                    done.Add(new ModeloCriado(modelo.Chave, modelo.Nome, true, created.Id));
                    break;
                case ResultadoGestao.NomeEmUso:
                    done.Add(new ModeloCriado(modelo.Chave, modelo.Nome, false, null));
                    break;
                default:
                    return new ResultadoModelos(created.Resultado, done);
            }
        }

        return new ResultadoModelos(ResultadoGestao.Ok, done);
    }

    /// <summary>The custom profiles of the organization with their rules. Needs <c>perfil:ver</c>; a read is not audited.</summary>
    public async Task<ResultadoListaDePerfis> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct => await MayAsync(request, PerfisPermissions.Ver, ct)
                ? new ResultadoListaDePerfis(ResultadoGestao.Ok, await store.ListarAsync(request.Organization.OrganizationId, ct))
                : new ResultadoListaDePerfis(ResultadoGestao.Negado, []),
            cancellationToken);
    }

    /// <summary>
    /// The profile x permission matrix of the organization (spec 5.4, G9): the catalog rows and one column per profile, factory profiles read-only. Needs <c>perfil:ver</c>; a read is
    /// not audited. The factory profiles are the keys the policy knows that are neither a custom profile id nor a person's private override; no profile name is read here.
    /// </summary>
    public async Task<ResultadoMatriz> MatrizAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Ver, ct))
                {
                    return new ResultadoMatriz(ResultadoGestao.Negado, [], []);
                }

                var organizationId = request.Organization.OrganizationId;
                var set = await policies.ObterAsync(organizationId, ct);
                var columns = set.Rules
                    .Select(r => r.Profile)
                    .Where(key => !Guid.TryParse(key, out _) && !key.StartsWith(ChavesDePerfil.PrefixoDoUsuario, StringComparison.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .Select(key => new PerfilDaMatriz(key, key, null, false, null, false, RulesToProposals(PolicyEvaluator.RulesOfProfile(set, key))))
                    .ToList();
                columns.AddRange((await store.ListarAsync(organizationId, ct)).Select(p => new PerfilDaMatriz(ChavesDePerfil.Personalizado(p.Id), p.Nome, p.Id, !p.Bloqueado, p.Modelo, p.AcompanhaModelo, p.Regras, p.Ativo, p.Bloqueado)));
                return new ResultadoMatriz(ResultadoGestao.Ok, [.. set.KnownPermissions.Order(StringComparer.Ordinal)], columns);
            },
            cancellationToken);
    }

    /// <summary>The custom profiles a person holds and their individual overrides. Needs <c>perfil:ver</c>; an account of another organization does not exist here (RLS).</summary>
    public async Task<ResultadoPerfisDaPessoa> PerfisDaPessoaAsync(IRequestContext request, Guid userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Ver, ct))
                {
                    return new ResultadoPerfisDaPessoa(ResultadoGestao.Negado, [], []);
                }

                var organizationId = request.Organization.OrganizationId;
                if (!await store.ContaAtivaExisteAsync(organizationId, userId, ct))
                {
                    return new ResultadoPerfisDaPessoa(ResultadoGestao.NaoEncontrado, [], []);
                }

                var held = (await store.PerfisDoUsuarioAsync(organizationId, userId, ct)).ToHashSet();
                var profiles = (await store.ListarAsync(organizationId, ct)).Where(p => held.Contains(p.Id)).ToList();
                return new ResultadoPerfisDaPessoa(ResultadoGestao.Ok, profiles, await store.OverridesAsync(organizationId, userId, ct));
            },
            cancellationToken);
    }

    /// <summary>A brand-new custom profile with its own rules.</summary>
    public Task<ResultadoCriacao> CriarAsync(IRequestContext request, string nome, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken = default) =>
        CriarInternoAsync(request, nome, modelo: null, acompanha: false, regras, cancellationToken);

    /// <summary>
    /// Duplicates a factory or custom profile (<paramref name="origem"/> is its key). "Copy" (<paramref name="acompanhar"/> false) copies the rules once; "follow" keeps the
    /// template as source: its rules stay in force for the new profile and move when the template moves (spec 5.4.3).
    /// </summary>
    public async Task<ResultadoCriacao> DuplicarAsync(IRequestContext request, string origem, string nome, bool acompanhar, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(origem);
        var (found, rules) = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var set = await policies.ObterAsync(request.Organization.OrganizationId, ct);
                var fromTemplate = await RulesOfKeyAsync(request, set, origem, ct);
                return (fromTemplate is not null, fromTemplate ?? []);
            },
            cancellationToken);
        if (!found)
        {
            return new ResultadoCriacao(ResultadoGestao.NaoEncontrado);
        }

        // Following keeps no rules of its own; copying makes them the profile's own.
        return await CriarInternoAsync(request, nome, origem, acompanhar, acompanhar ? [] : rules, cancellationToken);
    }

    /// <summary>Replaces the OWN rules of a custom profile. A factory profile is refused; so is a profile the caller holds (own rights) and a locked one.</summary>
    public Task<ResultadoGestao> SubstituirRegrasAsync(IRequestContext request, string perfil, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(regras);
        return EditarRegrasAsync(request, perfil, (_, _) => regras, PerfisAuditActions.PerfilEditarRegras, cancellationToken);
    }

    /// <summary>
    /// The owner's explicit choice (F4-0232, story 68): hands the chosen permissions of the profile's ready-made model that the profile lacks. Nothing is ever handed over by itself; the
    /// same guards as a rule edit apply (own rights, never above what the caller holds, locked profile) and the change is audited as <c>perfil:distribuir-permissoes</c>.
    /// </summary>
    public Task<ResultadoGestao> DistribuirPermissoesAsync(IRequestContext request, Guid perfil, IReadOnlyCollection<string> permissoes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        return EditarRegrasAsync(
            request,
            perfil.ToString("D"),
            (current, set) =>
            {
                var modelo = ModelosDePerfil.Todos.FirstOrDefault(m => m.Chave == current.ModeloChave);
                var pending = modelo is null ? [] : Pendentes(set, current, modelo);
                var chosen = permissoes.Distinct(StringComparer.Ordinal).ToList();
                return chosen.Count == 0 || modelo is null || !chosen.All(pending.Contains)
                    ? null
                    : [.. current.Regras, .. ModelosDePerfil.Regras(modelo).Where(r => chosen.Contains(r.Permission))];
            },
            PerfisAuditActions.PerfilDistribuirPermissoes,
            cancellationToken);
    }

    /// <summary>Per active profile created from a ready-made model, the model permissions it lacks. Needs <c>perfil:ver</c>; a read is not audited.</summary>
    public async Task<ResultadoPendencias> PendenciasAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Ver, ct))
                {
                    return new ResultadoPendencias(ResultadoGestao.Negado, []);
                }

                var organizationId = request.Organization.OrganizationId;
                var set = await policies.ObterAsync(organizationId, ct);
                var result = new List<PendenciaDePerfil>();
                foreach (var p in await store.ListarAsync(organizationId, ct))
                {
                    var modelo = p.Ativo ? ModelosDePerfil.Todos.FirstOrDefault(m => m.Chave == p.ModeloChave) : null;
                    var pending = modelo is null ? [] : Pendentes(set, p, modelo);
                    if (pending.Count > 0)
                    {
                        result.Add(new PendenciaDePerfil(p.Id, p.Nome, modelo!.Chave, pending));
                    }
                }

                return new ResultadoPendencias(ResultadoGestao.Ok, result);
            },
            cancellationToken);
    }

    /// <summary>Deletes a custom profile nobody holds and no profile follows (story 65). Audited as <c>perfil:excluir</c>.</summary>
    public Task<ResultadoGestao> ExcluirAsync(IRequestContext request, Guid perfil, CancellationToken cancellationToken = default) =>
        MudarEstadoAsync(request, perfil, PerfisAuditActions.PerfilExcluir, async (organizationId, current, ct) =>
        {
            // The lock comes first: the holders are read after it, so a profile given to somebody meanwhile is seen.
            if (await store.TravarETemConvitePendenteAsync(organizationId, current.Id, clock.UtcNow, ct) || await EmUsoAsync(organizationId, current.Id, ct))
            {
                return ResultadoGestao.PerfilEmUso;
            }

            await store.ExcluirAsync(organizationId, current.Id, ct);
            return ResultadoGestao.Ok;
        }, cancellationToken);

    /// <summary>Activates or deactivates a custom profile; deactivating one that still has holders or followers is refused (story 65).</summary>
    public Task<ResultadoGestao> DefinirAtivoAsync(IRequestContext request, Guid perfil, bool ativo, CancellationToken cancellationToken = default) =>
        MudarEstadoAsync(request, perfil, ativo ? PerfisAuditActions.PerfilAtivar : PerfisAuditActions.PerfilDesativar, async (organizationId, current, ct) =>
        {
            if (current.Ativo == ativo)
            {
                return ResultadoGestao.Ok;
            }

            if (!ativo && await EmUsoAsync(organizationId, current.Id, ct))
            {
                return ResultadoGestao.PerfilEmUso;
            }

            await store.DefinirEstadoAsync(organizationId, current.Id, ativo, null, ct);
            return ResultadoGestao.Ok;
        }, cancellationToken);

    /// <summary>Locks or unlocks the manual editing of a profile's rules (story 69). Audited as <c>perfil:bloquear</c> / <c>perfil:desbloquear</c>.</summary>
    public Task<ResultadoGestao> DefinirBloqueioAsync(IRequestContext request, Guid perfil, bool bloqueado, CancellationToken cancellationToken = default) =>
        MudarEstadoAsync(request, perfil, bloqueado ? PerfisAuditActions.PerfilBloquear : PerfisAuditActions.PerfilDesbloquear, async (organizationId, current, ct) =>
        {
            if (current.Bloqueado != bloqueado)
            {
                await store.DefinirEstadoAsync(organizationId, current.Id, null, bloqueado, ct);
            }

            return ResultadoGestao.Ok;
        }, cancellationToken);

    private async Task<ResultadoGestao> MudarEstadoAsync(
        IRequestContext request,
        Guid perfil,
        string action,
        Func<Guid, PerfilPersonalizado, CancellationToken, Task<ResultadoGestao>> apply,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Gerir, ct))
                {
                    return ResultadoGestao.Negado;
                }

                var organizationId = request.Organization.OrganizationId;
                var current = await store.ObterAsync(organizationId, perfil, ct);
                if (current is null)
                {
                    return ResultadoGestao.NaoEncontrado;
                }

                var result = await apply(organizationId, current, ct);
                if (result == ResultadoGestao.Ok)
                {
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = action,
                            ObjectType = "perfil",
                            ObjectId = ChavesDePerfil.Personalizado(perfil),
                            Before = new JsonObject { ["nome"] = current.Nome, ["ativo"] = current.Ativo, ["bloqueado"] = current.Bloqueado },
                        },
                        ct);
                }

                return result;
            },
            cancellationToken);
    }

    // Holders, or profiles that follow it as their template: either way somebody would lose access.
    private async Task<bool> EmUsoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        if ((await store.AtribuicoesAsync(organizationId, cancellationToken)).Any(a => id == a.PerfilId))
        {
            return true;
        }

        return (await store.ListarAsync(organizationId, cancellationToken)).Any(p => p.AcompanhaModelo && Guid.TryParse(p.Modelo, out var template) && template == id);
    }

    private static List<string> Pendentes(PolicySet set, PerfilPersonalizado perfil, ModeloDePerfil modelo) =>
        [.. modelo.Permissoes.Where(p => set.KnownPermissions.Contains(p) && perfil.Regras.All(r => r.Permission != p))];

    private async Task<ResultadoGestao> EditarRegrasAsync(
        IRequestContext request,
        string perfil,
        Func<PerfilPersonalizado, PolicySet, IReadOnlyList<RegraDeAcesso>?> proposta,
        string action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(perfil);
        var outcome = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Gerir, ct))
                {
                    return new Saida(ResultadoGestao.Negado);
                }

                var set = await policies.ObterAsync(request.Organization.OrganizationId, ct);
                if (!Guid.TryParse(perfil, out var id))
                {
                    return new Saida(IsFactoryKey(set, perfil) ? ResultadoGestao.PerfilDeFabrica : ResultadoGestao.NaoEncontrado);
                }

                var current = await store.ObterAsync(request.Organization.OrganizationId, id, ct);
                if (current is null)
                {
                    return new Saida(ResultadoGestao.NaoEncontrado);
                }

                if (current.Bloqueado)
                {
                    return new Saida(ResultadoGestao.PerfilBloqueado);
                }

                var regras = proposta(current, set);
                if (regras is null || !Valid(set, regras) || !await UnitsExistAsync(request.Organization.OrganizationId, regras, ct))
                {
                    return new Saida(ResultadoGestao.Invalido);
                }

                var mine = await perfisDoUsuario.ListarAsync(request.Organization, request.UserId, ct);

                // The profile AND the profiles that follow it as their template: editing either changes what the caller holds if the caller holds one of them.
                var organizationId = request.Organization.OrganizationId;
                var affected = (await store.ListarAsync(organizationId, ct))
                    .Where(p => p.AcompanhaModelo && Guid.TryParse(p.Modelo, out var template) && template == id)
                    .Select(p => ChavesDePerfil.Personalizado(p.Id))
                    .Append(ChavesDePerfil.Personalizado(id))
                    .ToHashSet(StringComparer.Ordinal);
                if (mine.Any(affected.Contains))
                {
                    return new Saida(ResultadoGestao.AutoPromocao, "perfil-proprio");
                }

                if (!CanGrantAll(set, new Subject(request.UserId, mine), regras))
                {
                    return new Saida(ResultadoGestao.EscalacaoNegada, "regra-acima-do-que-possui");
                }

                // The owner is untouchable: a deny written here must never reach an owner, or somebody could lock the owner out (there must always be a working owner).
                if (HasDeny(regras))
                {
                    var owners = await store.DonosAsync(organizationId, ct);
                    if ((await store.AtribuicoesAsync(organizationId, ct)).Any(a => owners.Contains(a.UsuarioId) && affected.Contains(ChavesDePerfil.Personalizado(a.PerfilId))))
                    {
                        return new Saida(ResultadoGestao.EscalacaoNegada, "dono-intocavel");
                    }
                }

                await store.SubstituirRegrasAsync(request.Organization.OrganizationId, id, regras, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = action,
                        ObjectType = "perfil",
                        ObjectId = ChavesDePerfil.Personalizado(id),
                        Before = Wrap(current.Regras),
                        After = Wrap(regras),
                    },
                    ct);
                return new Saida(ResultadoGestao.Ok);
            },
            cancellationToken);
        await RecordRefusalAsync(request, outcome, "perfil", perfil, cancellationToken);
        return outcome.Resultado;
    }

    /// <summary>Gives a custom profile to a person. The caller must hold every right the profile carries (including the template's), and cannot change themselves.</summary>
    public Task<ResultadoGestao> AtribuirAsync(IRequestContext request, Guid userId, Guid perfil, CancellationToken cancellationToken = default) =>
        AssignAsync(request, userId, perfil, give: true, cancellationToken);

    /// <summary>
    /// The profile an invitation named, given to the person who just accepted it. Runs INSIDE the caller's unit of work (the accept), with the INVITER'S rights as they are NOW: the inviter must still be an
    /// active account allowed <c>permissao:atribuir</c> and must hold every right the profile carries (<see cref="GrantGuard"/>). A profile that is gone or inactive, or an inviter who may no longer hand it
    /// out, is not an error: nothing is assigned and the refusal is returned (and audited as <c>negado</c> when it is an escalation). Repeating it assigns nothing twice and audits nothing twice.
    /// </summary>
    public async Task<ResultadoGestao> AtribuirDoConviteAsync(OrganizationContext organization, Guid convidadoPor, Guid contaId, Guid perfil, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var organizationId = organization.OrganizationId;
        var inviter = new ContextoDoConvidante(convidadoPor, organization);
        var profile = await store.ObterAsync(organizationId, perfil, cancellationToken);
        if (profile is not { Ativo: true })
        {
            return ResultadoGestao.NaoEncontrado;
        }

        var allowed = await store.ContaAtivaExisteAsync(organizationId, convidadoPor, cancellationToken) && await MayAsync(inviter, PerfisPermissions.Atribuir, cancellationToken);
        var set = await policies.ObterAsync(organizationId, cancellationToken);
        var effective = new List<RegraDeAcesso>(profile.Regras);
        if (profile.AcompanhaModelo && profile.Modelo is not null)
        {
            effective.AddRange(await RulesOfKeyAsync(inviter, set, profile.Modelo, cancellationToken) ?? []);
        }

        var mine = await perfisDoUsuario.ListarAsync(organization, convidadoPor, cancellationToken);
        if (!allowed || !CanGrantAll(set, new Subject(convidadoPor, mine), effective))
        {
            await audit.RecordAsync(
                organization,
                new AuditEntry
                {
                    Action = PerfisAuditActions.PermissaoNegarEscalada,
                    Result = AuditResult.Negado,
                    UserId = convidadoPor,
                    ObjectType = "usuario",
                    ObjectId = contaId.ToString("D"),
                    After = new JsonObject { ["motivo"] = allowed ? "perfil-acima-do-que-possui" : "convidante-sem-direito" },
                },
                cancellationToken);
            return ResultadoGestao.EscalacaoNegada;
        }

        if (await store.AtribuirAsync(organizationId, contaId, perfil, cancellationToken))
        {
            await audit.RecordAsync(
                organization,
                new AuditEntry
                {
                    Action = PerfisAuditActions.PerfilAtribuir,
                    UserId = convidadoPor,
                    ObjectType = "usuario",
                    ObjectId = contaId.ToString("D"),
                    After = new JsonObject { ["perfilId"] = ChavesDePerfil.Personalizado(perfil), ["perfil"] = profile.Nome },
                },
                cancellationToken);
        }

        return ResultadoGestao.Ok;
    }

    /// <summary>
    /// Whether the inviter may still act on <paramref name="unidade"/>: an ACTIVE account the engine allows <paramref name="permissao"/> (the invitation permission, named by the caller) scoped to that unit.
    /// Runs INSIDE the caller's unit of work. Never reads a profile name: the engine decides.
    /// </summary>
    public async Task<bool> ConvidantePodeNaUnidadeAsync(OrganizationContext organization, Guid convidadoPor, string permissao, Guid unidade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentException.ThrowIfNullOrEmpty(permissao);
        if (!await store.ContaAtivaExisteAsync(organization.OrganizationId, convidadoPor, cancellationToken))
        {
            return false;
        }

        var mine = await perfisDoUsuario.ListarAsync(organization, convidadoPor, cancellationToken);
        var decision = await engine.DecidirAsync(new Subject(convidadoPor, mine), permissao, new Scope(organization.OrganizationId, unidade), new DecisionContext(), cancellationToken);
        return decision.IsAllowed;
    }

    private sealed record ContextoDoConvidante(Guid UserId, OrganizationContext Organization) : IRequestContext
    {
        public Guid SessionId => Guid.Empty;
    }

    /// <summary>Takes a custom profile from a person. Nobody removes a profile from themselves either.</summary>
    public Task<ResultadoGestao> RemoverAtribuicaoAsync(IRequestContext request, Guid userId, Guid perfil, CancellationToken cancellationToken = default) =>
        AssignAsync(request, userId, perfil, give: false, cancellationToken);

    /// <summary>Replaces the individual overrides of a person (rules that exist only for them).</summary>
    public async Task<ResultadoGestao> DefinirOverridesAsync(IRequestContext request, Guid userId, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(regras);
        var outcome = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Atribuir, ct))
                {
                    return new Saida(ResultadoGestao.Negado);
                }

                if (userId == request.UserId)
                {
                    return new Saida(ResultadoGestao.AutoPromocao, "usuario-proprio");
                }

                var organizationId = request.Organization.OrganizationId;
                if (!await store.ContaAtivaExisteAsync(organizationId, userId, ct))
                {
                    return new Saida(ResultadoGestao.NaoEncontrado);
                }

                var set = await policies.ObterAsync(organizationId, ct);
                if (!Valid(set, regras) || !await UnitsExistAsync(organizationId, regras, ct))
                {
                    return new Saida(ResultadoGestao.Invalido);
                }

                var mine = await perfisDoUsuario.ListarAsync(request.Organization, request.UserId, ct);
                if (!CanGrantAll(set, new Subject(request.UserId, mine), regras))
                {
                    return new Saida(ResultadoGestao.EscalacaoNegada, "regra-acima-do-que-possui");
                }

                if (HasDeny(regras) && (await store.DonosAsync(organizationId, ct)).Contains(userId))
                {
                    return new Saida(ResultadoGestao.EscalacaoNegada, "dono-intocavel");
                }

                var before = await store.OverridesAsync(organizationId, userId, ct);
                await store.SubstituirOverridesAsync(organizationId, userId, regras, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = PerfisAuditActions.PermissaoDefinirOverrides,
                        ObjectType = "usuario",
                        ObjectId = userId.ToString("D"),
                        Before = Wrap(before),
                        After = Wrap(regras),
                    },
                    ct);
                return new Saida(ResultadoGestao.Ok);
            },
            cancellationToken);
        await RecordRefusalAsync(request, outcome, "usuario", userId.ToString("D"), cancellationToken);
        return outcome.Resultado;
    }

    private async Task<ResultadoCriacao> CriarInternoAsync(IRequestContext request, string nome, string? modelo, bool acompanha, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken, string? modeloChave = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(regras);
        var outcome = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Gerir, ct))
                {
                    return new Saida(ResultadoGestao.Negado);
                }

                var name = nome?.Trim() ?? string.Empty;
                var set = await policies.ObterAsync(request.Organization.OrganizationId, ct);
                if (name.Length is 0 or > 80 || !Valid(set, regras) || !await UnitsExistAsync(request.Organization.OrganizationId, regras, ct))
                {
                    return new Saida(ResultadoGestao.Invalido);
                }

                var mine = await perfisDoUsuario.ListarAsync(request.Organization, request.UserId, ct);
                var effective = new List<RegraDeAcesso>(regras);
                if (acompanha && modelo is not null)
                {
                    effective.AddRange(await RulesOfKeyAsync(request, set, modelo, ct) ?? []);
                }

                // Creating hands nothing to anyone, but a profile nobody could safely assign is a trap: the same rule applies from the start.
                if (!CanGrantAll(set, new Subject(request.UserId, mine), effective))
                {
                    return new Saida(ResultadoGestao.EscalacaoNegada, "regra-acima-do-que-possui");
                }

                var id = EntityId.New().Value;
                var created = await store.CriarAsync(request.Organization.OrganizationId, new PerfilPersonalizado(id, name, modelo, acompanha, regras, ModeloChave: modeloChave), clock.UtcNow, ct);
                if (!created)
                {
                    return new Saida(ResultadoGestao.NomeEmUso);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = PerfisAuditActions.PerfilCriar,
                        ObjectType = "perfil",
                        ObjectId = ChavesDePerfil.Personalizado(id),
                        After = new JsonObject { ["nome"] = name, ["modelo"] = modelo, ["acompanhaModelo"] = acompanha, ["modeloChave"] = modeloChave, ["regras"] = Describe(regras) },
                    },
                    ct);
                return new Saida(ResultadoGestao.Ok, Id: id);
            },
            cancellationToken);
        await RecordRefusalAsync(request, outcome, "perfil", nome ?? string.Empty, cancellationToken);
        return new ResultadoCriacao(outcome.Resultado, outcome.Id);
    }

    private async Task<ResultadoGestao> AssignAsync(IRequestContext request, Guid userId, Guid perfil, bool give, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var outcome = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await MayAsync(request, PerfisPermissions.Atribuir, ct))
                {
                    return new Saida(ResultadoGestao.Negado);
                }

                if (userId == request.UserId)
                {
                    return new Saida(ResultadoGestao.AutoPromocao, "usuario-proprio");
                }

                var organizationId = request.Organization.OrganizationId;
                var profile = await store.ObterAsync(organizationId, perfil, ct);
                if (profile is null || !await store.ContaAtivaExisteAsync(organizationId, userId, ct))
                {
                    return new Saida(ResultadoGestao.NaoEncontrado);
                }

                var set = await policies.ObterAsync(organizationId, ct);
                var mine = await perfisDoUsuario.ListarAsync(request.Organization, request.UserId, ct);
                if (give)
                {
                    if (!profile.Ativo)
                    {
                        return new Saida(ResultadoGestao.Invalido);
                    }

                    var effective = new List<RegraDeAcesso>(profile.Regras);
                    if (profile.AcompanhaModelo && profile.Modelo is not null)
                    {
                        effective.AddRange(await RulesOfKeyAsync(request, set, profile.Modelo, ct) ?? []);
                    }

                    if (!CanGrantAll(set, new Subject(request.UserId, mine), effective))
                    {
                        return new Saida(ResultadoGestao.EscalacaoNegada, "perfil-acima-do-que-possui");
                    }

                    if (HasDeny(effective) && (await store.DonosAsync(organizationId, ct)).Contains(userId))
                    {
                        return new Saida(ResultadoGestao.EscalacaoNegada, "dono-intocavel");
                    }
                }

                var changed = give
                    ? await store.AtribuirAsync(organizationId, userId, perfil, ct)
                    : await store.RemoverAtribuicaoAsync(organizationId, userId, perfil, ct);
                if (changed)
                {
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = give ? PerfisAuditActions.PerfilAtribuir : PerfisAuditActions.PerfilRemoverAtribuicao,
                            ObjectType = "usuario",
                            ObjectId = userId.ToString("D"),
                            After = new JsonObject { ["perfilId"] = ChavesDePerfil.Personalizado(perfil), ["perfil"] = profile.Nome },
                        },
                        ct);
                }

                return new Saida(ResultadoGestao.Ok);
            },
            cancellationToken);
        await RecordRefusalAsync(request, outcome, "usuario", userId.ToString("D"), cancellationToken);
        return outcome.Resultado;
    }

    // The caller's own right to manage, asked to THE engine like any other decision (route-level: no operation values).
    private async Task<bool> MayAsync(IRequestContext request, string permission, CancellationToken cancellationToken)
    {
        var mine = await perfisDoUsuario.ListarAsync(request.Organization, request.UserId, cancellationToken);
        var unit = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, mine), permission, new Scope(request.Organization.OrganizationId, unit), new DecisionContext(), cancellationToken);
        return decision.IsAllowed;
    }

    private async Task<IReadOnlyList<RegraDeAcesso>?> RulesOfKeyAsync(IRequestContext request, PolicySet set, string key, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(key, out var id))
        {
            return (await store.ObterAsync(request.Organization.OrganizationId, id, cancellationToken))?.Regras;
        }

        var rules = PolicyEvaluator.RulesOfProfile(set, key);
        return rules.Count == 0
            ? null
            : RulesToProposals(rules);
    }

    /// <summary>A rule scoped to a unit must name a unit of THIS organization (RLS hides the others): without the check the foreign key would surface as a 500.</summary>
    private async Task<bool> UnitsExistAsync(Guid organizationId, IReadOnlyList<RegraDeAcesso> regras, CancellationToken cancellationToken)
    {
        var units = regras.Where(r => r.UnitId is not null).Select(r => r.UnitId!.Value).Distinct().ToList();
        return units.Count == 0 || await store.UnidadesExistemAsync(organizationId, units, cancellationToken);
    }

    private static bool HasDeny(IEnumerable<RegraDeAcesso> regras) => regras.Any(r => r.Effect == RuleEffect.Deny);

    private static List<RegraDeAcesso> RulesToProposals(IEnumerable<Rule> rules) =>
        [.. rules.Select(r => new RegraDeAcesso(r.Effect, r.Permission, r.UnitId, r.MaxPercent, r.MaxValueCents, r.DailyCapCents))];

    private static bool IsFactoryKey(PolicySet set, string key) => PolicyEvaluator.RulesOfProfile(set, key).Count > 0;

    private static bool Valid(PolicySet set, IReadOnlyList<RegraDeAcesso> regras) =>
        regras.Count <= MaxRules
        && regras.All(r =>
            set.KnownPermissions.Contains(r.Permission ?? string.Empty)
            && (r.Effect == RuleEffect.Allow || (r.MaxPercent is null && r.MaxValueCents is null && r.DailyCapCents is null))
            && (r.MaxPercent is null or (>= 0 and <= 100))
            && (r.MaxValueCents is null or >= 0)
            && (r.DailyCapCents is null or >= 0));

    private static bool CanGrantAll(PolicySet set, Subject actor, IEnumerable<RegraDeAcesso> regras) => regras.All(r => GrantGuard.CanGrant(set, actor, r));

    private static JsonObject Wrap(IEnumerable<RegraDeAcesso> regras) => new() { ["regras"] = Describe(regras) };

    private static JsonArray Describe(IEnumerable<RegraDeAcesso> regras)
    {
        var array = new JsonArray();
        foreach (var r in regras)
        {
            array.Add(new JsonObject
            {
                ["efeito"] = r.Effect == RuleEffect.Allow ? "allow" : "deny",
                ["permissao"] = r.Permission,
                ["unidadeId"] = r.UnitId?.ToString("D"),
                ["maxPercentual"] = r.MaxPercent,
                ["maxValorCentavos"] = r.MaxValueCents,
                ["tetoDiarioCentavos"] = r.DailyCapCents,
            });
        }

        return array;
    }

    // Own rights and escalation are security facts: recorded on their own transaction, AFTER the unit of work ended, so they persist although nothing was changed.
    private Task RecordRefusalAsync(IRequestContext request, Saida outcome, string objectType, string objectId, CancellationToken cancellationToken)
    {
        if (outcome.Resultado is not (ResultadoGestao.AutoPromocao or ResultadoGestao.EscalacaoNegada))
        {
            return Task.CompletedTask;
        }

        return audit.RecordDetachedAsync(
            request,
            new AuditEntry
            {
                Action = PerfisAuditActions.PermissaoNegarEscalada,
                Result = AuditResult.Negado,
                UserId = request.UserId,
                SessionId = request.SessionId,
                ObjectType = objectType,
                ObjectId = objectId.Length > 200 ? objectId[..200] : objectId,
                After = new JsonObject { ["motivo"] = outcome.Motivo },
            },
            cancellationToken);
    }
}
