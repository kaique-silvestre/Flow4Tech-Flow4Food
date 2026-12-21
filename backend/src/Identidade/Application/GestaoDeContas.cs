using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Identidade.Application;

/// <summary>
/// Creating, deactivating and (re)naming the owner of accounts of the current organization (spec 5.2.1, 5.2.7). Every state change runs in ONE unit of work with
/// its audit record. NO method receives the password of another person: the operational account gets a generated temporary credential that is returned once; the
/// founding owner types their own password. Who may call these (the <c>usuario:*</c> permissions, ticket 05/06) is decided by the route BEFORE it gets here; the
/// protection rules below hold whoever asks. Not called by any route yet.
/// </summary>
public sealed class GestaoDeContas(
    IUnitOfWork unitOfWork,
    IContaStore contas,
    IConvitesStore convites,
    IRecuperacoesStore recuperacoes,
    ISessaoStore sessoes,
    IPasswordHasher hasher,
    ICompromisedPasswordCheck compromised,
    ITemporaryCredentialGenerator temporary,
    IAuditLog audit,
    IClock clock,
    ValidadeDaCredencialTemporaria validade,
    ILimiteDeUsuarios limiteDeUsuarios)
{
    private const int MaximoNome = 200;

    /// <summary>
    /// The founding owner of an organization, who chooses their OWN password (signup; the invite flow of ticket 09 is the same shape for the other accounts with e-mail).
    /// The caller is the onboarding flow of a new organization (a trusted flow such as the Control Tower), never a public route and never a user acting on someone else.
    /// Allowed ONLY in an organization with no accounts at all (active or not): the check and the insert happen under a lock on the organization row, so of two
    /// simultaneous calls exactly one wins and the other gets <see cref="StatusCriacao.OrganizacaoJaIniciada"/>.
    /// </summary>
    public async Task<ResultadoCriacaoDono> CriarDonoAsync(Guid organizationId, string email, string nome, string senha, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(senha);
        if (!EmailDeConta.TryNormalize(email, out var emailNormalizado) || !NomeValido(nome))
        {
            return new ResultadoCriacaoDono(StatusCriacao.IdentificadorInvalido, null, []);
        }

        if (senha.Length > PoliticaDeSenha.LimiteDeEntrada)
        {
            return new ResultadoCriacaoDono(StatusCriacao.SenhaInvalida, null, [ProblemaDeSenha.Longa]); // before NFKC and hashing
        }

        var problemas = PoliticaDeSenha.Avaliar(senha, emailNormalizado);
        if (problemas.Count > 0)
        {
            return new ResultadoCriacaoDono(StatusCriacao.SenhaInvalida, null, problemas);
        }

        var normalizada = PoliticaDeSenha.Normalizar(senha);
        try
        {
            if (await compromised.IsCompromisedAsync(normalizada, cancellationToken))
            {
                return new ResultadoCriacaoDono(StatusCriacao.SenhaVazada, null, []);
            }
        }
        catch (VerificacaoDeSenhaIndisponivelException)
        {
            return new ResultadoCriacaoDono(StatusCriacao.VerificacaoIndisponivel, null, []);
        }

        var hash = await hasher.HashAsync(normalizada, cancellationToken);
        var id = EntityId.New().Value;
        var context = OrganizationContext.WithoutUnit(organizationId);
        var created = await CriarAsync(
            context,
            actorId: null,
            new NovaConta(id, TipoConta.Email, nome.Trim(), emailNormalizado, null, true, clock.UtcNow),
            hash,
            deveTrocarSenha: false,
            temporariaExpiraEm: null,
            fundador: true,
            new AuditEntry
            {
                Action = IdentidadeAuditActions.ContaCriar,
                UserId = id, // the founder acts for themselves
                ObjectType = "conta",
                ObjectId = id.ToString("D"),
                After = new JsonObject { ["tipo"] = "email", ["email"] = emailNormalizado, ["dono"] = true },
            },
            cancellationToken);

        return created.Resultado switch
        {
            CriarResultado.Criada => new ResultadoCriacaoDono(StatusCriacao.Criada, id, []),
            CriarResultado.OrganizacaoJaIniciada => new ResultadoCriacaoDono(StatusCriacao.OrganizacaoJaIniciada, null, []),
            _ => new ResultadoCriacaoDono(StatusCriacao.Indisponivel, null, []),
        };
    }

    /// <summary>
    /// The founding owner made by the OPERATOR console (F4-0250): e-mail account with a generated temporary credential, returned ONCE, that expires and forces the password change at
    /// the first login (so the operator never knows the person's password). Same founder rule as <see cref="CriarDonoAsync"/>: only in an organization with no accounts at all, otherwise
    /// <see cref="StatusCriacao.OrganizacaoJaIniciada"/> (which is what makes repeating a creation harmless). The operator's name goes into the audit record, never a secret.
    /// </summary>
    public async Task<ResultadoCriacaoOperacional> CriarDonoComCredencialTemporariaAsync(Guid organizationId, string email, string nome, string operador, Func<Guid, CancellationToken, Task>? naMesmaUnidadeDeTrabalho = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        if (!EmailDeConta.TryNormalize(email, out var emailNormalizado) || !NomeValido(nome))
        {
            return new ResultadoCriacaoOperacional(StatusCriacao.IdentificadorInvalido, null, null);
        }

        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var id = EntityId.New().Value;
        var created = await CriarAsync(
            OrganizationContext.WithoutUnit(organizationId),
            actorId: null,
            new NovaConta(id, TipoConta.Email, nome.Trim(), emailNormalizado, null, true, clock.UtcNow),
            hash,
            deveTrocarSenha: true,
            temporariaExpiraEm: clock.UtcNow + validade.Valor,
            fundador: true,
            new AuditEntry
            {
                Action = IdentidadeAuditActions.ContaCriar,
                ObjectType = "conta",
                ObjectId = id.ToString("D"),
                After = new JsonObject { ["tipo"] = "email", ["email"] = emailNormalizado, ["dono"] = true, ["operador"] = operador },
            },
            cancellationToken,
            naMesmaUnidadeDeTrabalho);

        return created.Resultado switch
        {
            CriarResultado.Criada => new ResultadoCriacaoOperacional(StatusCriacao.Criada, id, new CredencialTemporaria(credencial)),
            CriarResultado.OrganizacaoJaIniciada => new ResultadoCriacaoOperacional(StatusCriacao.OrganizacaoJaIniciada, null, null),
            _ => new ResultadoCriacaoOperacional(StatusCriacao.Indisponivel, null, null),
        };
    }

    /// <summary>
    /// An operational account (waiter, cashier): user name + generated temporary credential, returned ONCE in the result and never stored or recoverable. The first
    /// login can only change the password (<see cref="Autenticacao"/>).
    /// </summary>
    public async Task<ResultadoCriacaoOperacional> CriarOperacionalAsync(IRequestContext request, string usuario, string nome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!NomeDeUsuario.TryNormalize(usuario, out var usuarioNormalizado) || !NomeValido(nome))
        {
            return new ResultadoCriacaoOperacional(StatusCriacao.IdentificadorInvalido, null, null);
        }

        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var id = EntityId.New().Value;
        var created = await CriarAsync(
            request.Organization,
            request.UserId,
            new NovaConta(id, TipoConta.Operacional, nome.Trim(), null, usuarioNormalizado, false, clock.UtcNow),
            hash,
            deveTrocarSenha: true,
            temporariaExpiraEm: clock.UtcNow + validade.Valor,
            fundador: false,
            new AuditEntry
            {
                Action = IdentidadeAuditActions.ContaCriar,
                UserId = request.UserId,
                SessionId = request.SessionId,
                UnitId = request.Organization.UnitId,
                ObjectType = "conta",
                ObjectId = id.ToString("D"),
                After = new JsonObject { ["tipo"] = "operacional", ["usuario"] = usuarioNormalizado, ["dono"] = false },
            },
            cancellationToken);

        if (created.Resultado == CriarResultado.Negada)
        {
            await audit.RecordDetachedAsync(
                request,
                Entry(IdentidadeAuditActions.ContaCriar, AuditResult.Negado, id, null, new JsonObject { ["motivo"] = "ator-nao-pode-agir" }),
                cancellationToken);
            return new ResultadoCriacaoOperacional(StatusCriacao.Negada, null, null);
        }

        return ResultadoOperacional(created, id, credencial, null);
    }

    /// <summary>
    /// Spec 5.2.5: whoever holds <c>usuario:redefinir-acesso</c> (decided by the route) generates a NEW temporary credential for an OPERATIONAL account whose person lost the access: returned ONCE, never stored or
    /// recoverable, expires, forces the change at the next login (<see cref="Autenticacao"/>), and ends every session of the old credential. Nobody types the password for the person. It is also the only way back
    /// for an account whose temporary credential expired. Accounts with e-mail recover by e-mail (<see cref="RecuperacaoDeAcesso"/>); nobody resets their own access this way.
    /// </summary>
    public async Task<ResultadoRedefinicao> RedefinirAcessoAsync(IRequestContext request, Guid contaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organizationId = request.Organization.OrganizationId;
        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var expiraEm = clock.UtcNow + validade.Valor;
        var status = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (contaId == request.UserId || (await contas.ObterComCredencialAsync(organizationId, request.UserId, ct)) is not { Ativa: true, DeveTrocarSenha: false })
                {
                    return StatusRedefinicao.Negada;
                }

                var alvo = await contas.ObterAsync(organizationId, contaId, ct);
                if (alvo is not { Ativa: true })
                {
                    return StatusRedefinicao.NaoEncontrada;
                }

                if (alvo.Tipo != TipoConta.Operacional)
                {
                    return StatusRedefinicao.ContaComEmail;
                }

                if (!await contas.RedefinirCredencialTemporariaAsync(organizationId, contaId, hash, expiraEm, ct))
                {
                    return StatusRedefinicao.NaoEncontrada;
                }

                await audit.RecordAsync(request, Entry(IdentidadeAuditActions.ContaRedefinirAcesso, AuditResult.Sucesso, contaId, null, new JsonObject { ["tipo"] = "operacional" }), ct);
                return StatusRedefinicao.Redefinida;
            },
            cancellationToken);

        if (status == StatusRedefinicao.Negada)
        {
            await audit.RecordDetachedAsync(request, Entry(IdentidadeAuditActions.ContaRedefinirAcesso, AuditResult.Negado, contaId, null, new JsonObject { ["motivo"] = "ator-nao-pode-agir" }), cancellationToken);
        }

        return status == StatusRedefinicao.Redefinida
            ? new ResultadoRedefinicao(status, new CredencialTemporaria(credencial), expiraEm)
            : new ResultadoRedefinicao(status, null, null);
    }

    /// <summary>Deactivates an account (marks it, ends its sessions through the credential version, keeps all history). The protection rules of spec 5.2.7 apply.</summary>
    public async Task<ResultadoProtecao> DesativarAsync(IRequestContext request, Guid contaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organizationId = request.Organization.OrganizationId;
        var refusal = await unitOfWork.ExecuteAsync<RecusaDeProtecao?>(
            request,
            async ct =>
            {
                // Lock the active owners first: two owners leaving at the same time serialize here and the second sees the first (always one owner).
                var owners = await contas.TravarDonosAtivosAsync(organizationId, ct);
                var actor = await contas.ObterAsync(organizationId, request.UserId, ct);
                if (await MustChangePasswordAsync(organizationId, request.UserId, ct))
                {
                    return RecusaDeProtecao.AtorDeveTrocarSenha;
                }

                var target = await contas.ObterAsync(organizationId, contaId, ct);
                var denied = ProtecaoDeConta.PodeDesativar(actor, target, owners);
                if (denied is not null)
                {
                    return denied;
                }

                if (!await contas.DesativarAsync(organizationId, contaId, clock.UtcNow, ct))
                {
                    return RecusaDeProtecao.ContaDesativada;
                }

                await audit.RecordAsync(request, Entry(IdentidadeAuditActions.ContaDesativar, AuditResult.Sucesso, contaId, new JsonObject { ["ativa"] = true }, new JsonObject { ["ativa"] = false }), ct);
                return null;
            },
            cancellationToken);

        return await FinishAsync(request, IdentidadeAuditActions.ContaDesativar, contaId, refusal, new JsonObject { ["motivo"] = refusal?.ToString() }, cancellationToken);
    }

    /// <summary>
    /// Names (or tries to un-name) an owner. Only an owner names another owner, nobody changes their own permissions and an owner is never demoted by anyone else; the
    /// credential version grows so the promoted account's sessions are re-evaluated (spec 5.3).
    /// </summary>
    public async Task<ResultadoProtecao> DefinirDonoAsync(IRequestContext request, Guid contaId, bool dono, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organizationId = request.Organization.OrganizationId;
        var refusal = await unitOfWork.ExecuteAsync<RecusaDeProtecao?>(
            request,
            async ct =>
            {
                var owners = await contas.TravarDonosAtivosAsync(organizationId, ct);
                var actor = await contas.ObterAsync(organizationId, request.UserId, ct);
                if (await MustChangePasswordAsync(organizationId, request.UserId, ct))
                {
                    return RecusaDeProtecao.AtorDeveTrocarSenha;
                }

                var target = await contas.ObterAsync(organizationId, contaId, ct);
                var denied = ProtecaoDeConta.PodeDefinirDono(actor, target, dono, owners);
                if (denied is not null)
                {
                    return denied;
                }

                if (!await contas.DefinirDonoAsync(organizationId, contaId, dono, ct))
                {
                    return RecusaDeProtecao.ContaDesativada; // deactivated by another unit after it was read: nothing was written
                }

                await audit.RecordAsync(request, Entry(IdentidadeAuditActions.ContaDefinirDono, AuditResult.Sucesso, contaId, new JsonObject { ["dono"] = !dono }, new JsonObject { ["dono"] = dono }), ct);
                return null;
            },
            cancellationToken);

        return await FinishAsync(request, IdentidadeAuditActions.ContaDefinirDono, contaId, refusal, new JsonObject { ["dono"] = dono, ["motivo"] = refusal?.ToString() }, cancellationToken);
    }

    /// <summary>
    /// Operator console (F4-0250): a NEW temporary credential for an account that must still change its temporary one and has never had a session (the person never got or lost the
    /// credential shown at creation). Returned ONCE, the previous one stops working, the audit record names the operator. Refused (<see cref="StatusRedefinicao.Negada"/>) for any other
    /// account, so it can never become a way to take over someone who is already using the system.
    /// </summary>
    public async Task<ResultadoRedefinicao> ReemitirCredencialInicialAsync(Guid organizationId, Guid contaId, string operador, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var expiraEm = clock.UtcNow + validade.Valor;
        var context = OrganizationContext.WithoutUnit(organizationId);
        var status = await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                if (await contas.ObterAsync(organizationId, contaId, ct) is null)
                {
                    return StatusRedefinicao.NaoEncontrada;
                }

                if (!await contas.ReemitirCredencialInicialAsync(organizationId, contaId, hash, expiraEm, ct))
                {
                    return StatusRedefinicao.Negada;
                }

                await audit.RecordAsync(context, Entry(IdentidadeAuditActions.ContaReemitirCredencial, AuditResult.Sucesso, contaId, null, new JsonObject { ["operador"] = operador }), ct);
                return StatusRedefinicao.Redefinida;
            },
            cancellationToken);

        return status == StatusRedefinicao.Redefinida
            ? new ResultadoRedefinicao(status, new CredencialTemporaria(credencial), expiraEm)
            : new ResultadoRedefinicao(status, null, null);
    }

    /// <summary>Whether the account exists in the organization (RLS: an account of another organization does not exist here). Used by the operator console before it acts on an account.</summary>
    public Task<bool> ExisteAsync(Guid organizationId, Guid contaId, CancellationToken cancellationToken = default) =>
        unitOfWork.ExecuteAsync(OrganizationContext.WithoutUnit(organizationId), async ct => await contas.ObterAsync(organizationId, contaId, ct) is not null, cancellationToken);

    /// <summary>
    /// Operator console (F4-0267): deactivates an account to contain an intruder, in ONE unit of work: marks it inactive (the credential version bump ends its sessions), revokes its live session rows, revokes the
    /// invitations it CREATED and that are still pending (acceptance does not look at the creator, so they would still create accounts), invalidates its pending recovery tokens, and writes the records. The people
    /// rules of <see cref="DesativarAsync"/> do not apply (the operator is not an actor of the organization) but the organization is never left without an active owner: the last one is refused
    /// (<see cref="StatusDaOperacao.Recusada"/>) and the refusal is audited as <c>negado</c>. Locks first, audit last (ADR-003). There is no way back (nothing reactivates an account) and NOTHING done by the account
    /// is undone: other accounts it created or changed, data it wrote.
    /// </summary>
    public async Task<ResultadoDaDesativacao> DesativarPeloOperadorAsync(Guid organizationId, Guid contaId, string operador, string motivo, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var context = OrganizationContext.WithoutUnit(organizationId);
        var resultado = await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                // Same lock order as DesativarAsync: the active owners first, so an owner leaving through the console and one leaving through the product serialize.
                var donos = await contas.TravarDonosAtivosAsync(organizationId, ct);
                var alvo = await contas.ObterAsync(organizationId, contaId, ct);
                if (alvo is null)
                {
                    return new ResultadoDaDesativacao(StatusDaOperacao.ContaNaoEncontrada, 0, 0);
                }

                if (!alvo.Ativa)
                {
                    return new ResultadoDaDesativacao(StatusDaOperacao.JaEstava, 0, 0);
                }

                if (alvo.Dono && donos <= 1)
                {
                    return new ResultadoDaDesativacao(StatusDaOperacao.Recusada, 0, 0);
                }

                var agora = clock.UtcNow;
                if (!await contas.DesativarAsync(organizationId, contaId, agora, ct))
                {
                    return new ResultadoDaDesativacao(StatusDaOperacao.JaEstava, 0, 0);
                }

                var encerradas = await sessoes.RevogarVivasDaContaAsync(organizationId, contaId, OperacaoDeSessoes.Motivo, agora, ct);
                var revogados = await convites.RevogarPendentesDoCriadorAsync(organizationId, contaId, agora, ct);
                await recuperacoes.InvalidarPendentesAsync(organizationId, contaId, agora, ct);
                await audit.RecordAsync(
                    context,
                    Entry(IdentidadeAuditActions.ContaDesativarPorOperador, AuditResult.Sucesso, contaId, new JsonObject { ["ativa"] = true }, new JsonObject { ["ativa"] = false, ["operador"] = operador, ["motivo"] = motivo, ["convitesRevogados"] = revogados }),
                    ct);
                await audit.RecordAsync(
                    context,
                    new AuditEntry { Action = IdentidadeAuditActions.SessaoRevogarPorOperador, ObjectType = "conta", ObjectId = contaId.ToString("D"), After = new JsonObject { ["operador"] = operador, ["revogadas"] = encerradas } },
                    ct);
                return new ResultadoDaDesativacao(StatusDaOperacao.Feito, encerradas, revogados);
            },
            cancellationToken);

        if (resultado.Status == StatusDaOperacao.Recusada)
        {
            // The refusal is a deliberate failure: audited on its own transaction AFTER the unit of work ended, as the product path does.
            await audit.RecordDetachedAsync(context, Entry(IdentidadeAuditActions.ContaDesativarPorOperador, AuditResult.Negado, contaId, null, new JsonObject { ["operador"] = operador, ["motivo"] = motivo, ["recusa"] = RecusaDeProtecao.UltimoDono.ToString() }), cancellationToken);
        }

        return resultado;
    }

    /// <summary>
    /// Control Tower (F4-0278): an OPERATIONAL account made by the platform in the name of the organization: same rules and same temporary credential as <see cref="CriarOperacionalAsync"/> (returned ONCE, expires, forces the
    /// change at the first login), but the actor is the administrator of the platform, not an account of the organization: his name and the reason go into the audit record, never a secret.
    /// <paramref name="naMesmaUnidadeDeTrabalho"/> is the caller's own step (the links to units) and commits or rolls back WITH the account.
    /// </summary>
    public async Task<ResultadoCriacaoOperacional> CriarOperacionalPelaPlataformaAsync(Guid organizationId, string usuario, string nome, string operador, string motivo, Func<Guid, CancellationToken, Task>? naMesmaUnidadeDeTrabalho = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (!NomeDeUsuario.TryNormalize(usuario, out var usuarioNormalizado) || !NomeValido(nome))
        {
            return new ResultadoCriacaoOperacional(StatusCriacao.IdentificadorInvalido, null, null);
        }

        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var id = EntityId.New().Value;
        var expiraEm = clock.UtcNow + validade.Valor;
        var created = await CriarAsync(
            OrganizationContext.WithoutUnit(organizationId),
            actorId: null,
            new NovaConta(id, TipoConta.Operacional, nome.Trim(), null, usuarioNormalizado, false, clock.UtcNow),
            hash,
            deveTrocarSenha: true,
            temporariaExpiraEm: expiraEm,
            fundador: false,
            new AuditEntry
            {
                Action = IdentidadeAuditActions.ContaCriar,
                ObjectType = "conta",
                ObjectId = id.ToString("D"),
                After = new JsonObject { ["tipo"] = "operacional", ["usuario"] = usuarioNormalizado, ["dono"] = false, ["operador"] = operador, ["motivo"] = motivo },
            },
            cancellationToken,
            naMesmaUnidadeDeTrabalho);
        return ResultadoOperacional(created, id, credencial, expiraEm);
    }

    /// <summary>
    /// Control Tower (F4-0278): the platform generates a NEW temporary credential for an ACTIVE operational account (same rule as <see cref="RedefinirAcessoAsync"/>: accounts with e-mail recover by e-mail).
    /// Returned ONCE, never stored, expires, forces the change at the next login; the credential version grows and the live sessions are revoked in the same unit of work. The record names the administrator.
    /// </summary>
    public async Task<ResultadoRedefinicao> RedefinirAcessoPelaPlataformaAsync(Guid organizationId, Guid contaId, string operador, string motivo, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var credencial = temporary.Generate();
        var hash = await hasher.HashAsync(PoliticaDeSenha.Normalizar(credencial), cancellationToken);
        var agora = clock.UtcNow;
        var expiraEm = agora + validade.Valor;
        var context = OrganizationContext.WithoutUnit(organizationId);
        var status = await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                var alvo = await contas.ObterAsync(organizationId, contaId, ct);
                if (alvo is not { Ativa: true })
                {
                    return StatusRedefinicao.NaoEncontrada;
                }

                if (alvo.Tipo != TipoConta.Operacional)
                {
                    return StatusRedefinicao.ContaComEmail;
                }

                if (!await contas.RedefinirCredencialTemporariaAsync(organizationId, contaId, hash, expiraEm, ct))
                {
                    return StatusRedefinicao.NaoEncontrada;
                }

                var encerradas = await sessoes.RevogarVivasDaContaAsync(organizationId, contaId, OperacaoDeSessoes.Motivo, agora, ct);
                await audit.RecordAsync(context, Entry(IdentidadeAuditActions.ContaRedefinirAcesso, AuditResult.Sucesso, contaId, null, new JsonObject { ["tipo"] = "operacional", ["operador"] = operador, ["motivo"] = motivo, ["sessoesEncerradas"] = encerradas }), ct);
                return StatusRedefinicao.Redefinida;
            },
            cancellationToken);
        return status == StatusRedefinicao.Redefinida
            ? new ResultadoRedefinicao(status, new CredencialTemporaria(credencial), expiraEm)
            : new ResultadoRedefinicao(status, null, null);
    }

    /// <summary>
    /// Control Tower (F4-0278): names or un-names an owner in the name of the platform. The protection of the product holds whoever asks: the last active owner is never demoted (<see cref="RecusaDeProtecao.UltimoDono"/>),
    /// an owner needs an e-mail account, a deactivated account is not touched. The owners are locked first (same order as <see cref="DesativarAsync"/>), so two changes serialize. A refusal is audited as <c>negado</c>.
    /// </summary>
    public async Task<ResultadoDoDono> DefinirDonoPelaPlataformaAsync(Guid organizationId, Guid contaId, bool dono, string operador, string motivo, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var context = OrganizationContext.WithoutUnit(organizationId);
        var refusal = await unitOfWork.ExecuteAsync<RecusaDeProtecao?>(
            context,
            async ct =>
            {
                var owners = await contas.TravarDonosAtivosAsync(organizationId, ct);
                var alvo = await contas.ObterAsync(organizationId, contaId, ct);
                if (alvo is null)
                {
                    return RecusaDeProtecao.ContaInexistente;
                }

                if (!alvo.Ativa)
                {
                    return RecusaDeProtecao.ContaDesativada;
                }

                if (alvo.Dono == dono)
                {
                    return RecusaDeProtecao.SemMudanca;
                }

                if (dono && alvo.Tipo != TipoConta.Email)
                {
                    return RecusaDeProtecao.DonoPrecisaDeEmail;
                }

                if (!dono && owners <= 1)
                {
                    return RecusaDeProtecao.UltimoDono;
                }

                if (!await contas.DefinirDonoAsync(organizationId, contaId, dono, ct))
                {
                    return RecusaDeProtecao.ContaDesativada;
                }

                await audit.RecordAsync(context, Entry(IdentidadeAuditActions.ContaDefinirDono, AuditResult.Sucesso, contaId, new JsonObject { ["dono"] = !dono }, new JsonObject { ["dono"] = dono, ["operador"] = operador, ["motivo"] = motivo }), ct);
                return null;
            },
            cancellationToken);

        if (refusal is not null)
        {
            await audit.RecordDetachedAsync(context, Entry(IdentidadeAuditActions.ContaDefinirDono, AuditResult.Negado, contaId, null, new JsonObject { ["dono"] = dono, ["operador"] = operador, ["motivo"] = motivo, ["recusa"] = refusal.ToString() }), cancellationToken);
        }

        return refusal switch
        {
            null => ResultadoDoDono.Feito,
            RecusaDeProtecao.SemMudanca => ResultadoDoDono.SemMudanca,
            RecusaDeProtecao.UltimoDono => ResultadoDoDono.UltimoDono,
            RecusaDeProtecao.ContaDesativada => ResultadoDoDono.ContaInativa,
            RecusaDeProtecao.DonoPrecisaDeEmail => ResultadoDoDono.DonoPrecisaDeEmail,
            _ => ResultadoDoDono.NaoEncontrada,
        };
    }

    /// <summary>Whether <paramref name="email"/> would be accepted as the e-mail of an account (the same normalization the creation uses).</summary>
    public static bool MesmoEmail(string? guardado, string? informado) =>
        EmailDeConta.TryNormalize(guardado, out var a) && EmailDeConta.TryNormalize(informado, out var b) && a == b;

    public static bool EmailEhValido(string? email) => EmailDeConta.TryNormalize(email, out _);

    private static bool NomeValido(string? nome) => !string.IsNullOrWhiteSpace(nome) && nome.Trim().Length <= MaximoNome;

    private static AuditEntry Entry(string action, AuditResult result, Guid contaId, JsonObject? before, JsonObject? after) => new()
    {
        Action = action,
        Result = result,
        ObjectType = "conta",
        ObjectId = contaId.ToString("D"),
        Before = before,
        After = after,
    };

    /// <summary>A refusal is audited as <c>negado</c> on its own transaction AFTER the unit of work ended (it persists though the operation did not happen).</summary>
    private async Task<ResultadoProtecao> FinishAsync(IRequestContext request, string action, Guid contaId, RecusaDeProtecao? refusal, JsonObject details, CancellationToken cancellationToken)
    {
        if (refusal is null)
        {
            return new ResultadoProtecao(true, null);
        }

        await audit.RecordDetachedAsync(request, Entry(action, AuditResult.Negado, contaId, null, details), cancellationToken);
        return new ResultadoProtecao(false, refusal);
    }

    /// <summary>While the credential is a temporary one nothing is allowed but changing the password (spec 5.2.1), whatever the session or the route let through.</summary>
    private async Task<bool> MustChangePasswordAsync(Guid organizationId, Guid actorId, CancellationToken cancellationToken) =>
        (await contas.ObterComCredencialAsync(organizationId, actorId, cancellationToken)) is { DeveTrocarSenha: true };

    private static ResultadoCriacaoOperacional ResultadoOperacional(Criacao created, Guid id, string credencial, DateTimeOffset? expiraEm) => created.Resultado switch
    {
        CriarResultado.Criada => new ResultadoCriacaoOperacional(StatusCriacao.Criada, id, new CredencialTemporaria(credencial), expiraEm),
        CriarResultado.LimiteDeUsuarios => new ResultadoCriacaoOperacional(StatusCriacao.LimiteDeUsuarios, null, null, null, created.Usados, created.Limite),
        _ => new ResultadoCriacaoOperacional(StatusCriacao.Indisponivel, null, null),
    };

    private async Task<Criacao> CriarAsync(OrganizationContext context, Guid? actorId, NovaConta conta, string hash, bool deveTrocarSenha, DateTimeOffset? temporariaExpiraEm, bool fundador, AuditEntry entry, CancellationToken cancellationToken, Func<Guid, CancellationToken, Task>? depoisDeInserir = null)
    {
        var organizationId = context.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                context,
                async ct =>
                {
                    if (fundador && await contas.TravarOrganizacaoEContarContasAsync(organizationId, ct) > 0)
                    {
                        return CriarResultado.OrganizacaoJaIniciada;
                    }

                    if (actorId is { } actor && (await contas.ObterComCredencialAsync(organizationId, actor, ct)) is not { Ativa: true, DeveTrocarSenha: false })
                    {
                        return CriarResultado.Negada;
                    }

                    // The plan's user limit (F4-0285): checked under the lock of the organization row, in the same unit of work as the insert, so two creations cannot both take the last place.
                    var (limite, ativos) = await limiteDeUsuarios.TravarAsync(organizationId, ct);
                    if (limite is { } teto && ativos >= teto)
                    {
                        return new Criacao(CriarResultado.LimiteDeUsuarios, ativos, limite);
                    }

                    if (!await contas.InserirAsync(organizationId, conta, hash, deveTrocarSenha, temporariaExpiraEm, ct))
                    {
                        return CriarResultado.Indisponivel;
                    }

                    if (conta.Email is not null && !await contas.RegistrarEmailAsync(organizationId, conta.Id, conta.Email, ct))
                    {
                        throw new ContaIndisponivelException(); // a return value would not roll back the rows already written
                    }

                    if (depoisDeInserir is not null)
                    {
                        await depoisDeInserir(conta.Id, ct); // the caller's own step (the link to the first unit) commits or rolls back WITH the account
                    }

                    await audit.RecordAsync(context, entry, ct);
                    return CriarResultado.Criada;
                },
                cancellationToken);
        }
        catch (ContaIndisponivelException)
        {
            return CriarResultado.Indisponivel;
        }
    }

    private enum CriarResultado
    {
        Criada,
        Indisponivel,
        Negada,
        OrganizacaoJaIniciada,
        LimiteDeUsuarios,
    }

    private readonly record struct Criacao(CriarResultado Resultado, int Usados = 0, int? Limite = null)
    {
        public static implicit operator Criacao(CriarResultado resultado) => new(resultado);
    }
}

/// <summary>Signal: the e-mail already belongs to another account, so the unit of work must roll back what it wrote (a return value would not).</summary>
public sealed class ContaIndisponivelException : Exception
{
    public ContaIndisponivelException()
        : base("Account identifier unavailable.")
    {
    }

    public ContaIndisponivelException(string message)
        : base(message)
    {
    }

    public ContaIndisponivelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
