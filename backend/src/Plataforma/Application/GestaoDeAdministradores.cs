using System.Diagnostics;
using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

public enum StatusDaGestao
{
    Ok,
    Criado,

    /// <summary>The session did not retype the password within the window (or never did).</summary>
    ReautenticacaoNecessaria,

    /// <summary>The target is the super admin: nobody removes or demotes it.</summary>
    SuperProtegido,

    DadosInvalidos,
    PerfilNaoOferecido,
    EmailEmUso,
    NaoEncontrado,

    /// <summary>The administrator is already off (deactivating twice) or is no longer active.</summary>
    JaDesativado,

    SenhaInvalida,
}

public sealed record ResultadoDaGestao(StatusDaGestao Status, Guid? Id = null, CredencialTemporaria? Credencial = null, DateTimeOffset? CredencialExpiraEm = null);

/// <summary>The matrix of the profiles screen: the profiles in factory order and, per permission, the A and L marks and which profiles grant it.</summary>
public sealed record PermissaoDaMatriz(string Nome, bool Auditada, bool ComLimite, IReadOnlyList<string> Perfis);

public sealed record MatrizDePerfis(IReadOnlyList<string> Perfis, IReadOnlyList<PermissaoDaMatriz> Permissoes);

/// <summary>
/// Delegated administrators (stories 7 to 10). Rules, all decided here and proved over HTTP:
/// <list type="bullet">
/// <item>Every change needs the password retyped RECENTLY in THIS session (<see cref="OpcoesDoControl.Reautenticacao"/>); the mark lives on the session row, the check on the server. Wrong passwords count like a wrong login.</item>
/// <item>Creating gives a factory profile (never the super admin), a one-time temporary credential (only its hash is stored, forced change at the first sign-in) and an audit record in the same unit of work.</item>
/// <item>Deactivating ends every session of the person in the same unit of work; the super admin is refused (and the refusal is audited).</item>
/// </list>
/// The organization scope of an administrator (story 11) is F4-0277; the impersonation policy per person is F4-0288.
/// </summary>
public sealed class GestaoDeAdministradores(
    IAdministradores administradores,
    ISessoesDoControl sessoes,
    IAuditoriaDaPlataforma auditoria,
    IUnidadeDaPlataforma unidade,
    IPasswordHasher hasher,
    ITemporaryCredentialGenerator geradora,
    ValidadeDaCredencialTemporaria validade,
    IResponseTimeFloor floor,
    IClock clock,
    OpcoesDoControl opcoes,
    TentativasDeLogin tentativas)
{
    public static MatrizDePerfis Matriz() =>
        new(
            PerfisDaPlataforma.Chaves,
            [.. PermissoesDaPlataforma.Todas.Select(p => new PermissaoDaMatriz(p, PermissoesDaPlataforma.Auditada(p), PermissoesDaPlataforma.ComLimite(p), [.. PerfisDaPlataforma.Chaves.Where(c => PerfisDaPlataforma.Concede(c, p))]))]);

    public Task<IReadOnlyList<ResumoDeAdministrador>> ListarAsync(CancellationToken cancellationToken) => unidade.ExecutarAsync(ct => administradores.ListarAsync(ct), cancellationToken);

    public Task<FichaDeAdministrador?> ObterAsync(Guid id, CancellationToken cancellationToken) => unidade.ExecutarAsync(ct => administradores.ObterFichaAsync(id, clock.UtcNow, ct), cancellationToken);

    /// <summary>Retypes the password: a right one opens the window for this session; a wrong one is audited (own transaction) and counted like a failed login.</summary>
    public async Task<ResultadoDaGestao> ReautenticarAsync(Guid administradorId, Guid sessaoId, string? senha, string? ip, CancellationToken cancellationToken)
    {
        var inicio = Stopwatch.GetTimestamp();
        var resultado = await TentarReautenticarAsync(administradorId, sessaoId, senha, ip, cancellationToken);
        await floor.AguardarAsync(inicio, cancellationToken);
        return resultado;
    }

    private async Task<ResultadoDaGestao> TentarReautenticarAsync(Guid administradorId, Guid sessaoId, string? senha, string? ip, CancellationToken cancellationToken)
    {
        var administrador = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(administradorId, ct), cancellationToken);
        if (administrador is not { Ativo: true } || senha is not { Length: > 0 and <= SenhaDeAdministrador.LimiteDeEntrada })
        {
            return new ResultadoDaGestao(StatusDaGestao.SenhaInvalida);
        }

        var agora = clock.UtcNow;
        if (tentativas.Bloqueada(administrador.Email, agora) || !await hasher.VerifyAsync(SenhaDeAdministrador.Normalizar(senha), administrador.SenhaHash, cancellationToken))
        {
            tentativas.RegistrarFalha(administrador.Email, agora);
            await auditoria.RegistrarIsoladoAsync(
                new AuditEntry { Action = PlataformaAuditActions.ReautenticarFalhar, Result = AuditResult.Negado, UserId = administradorId, SessionId = sessaoId, ObjectType = "administrador", ObjectId = administradorId.ToString("D") },
                ip,
                cancellationToken);
            return new ResultadoDaGestao(StatusDaGestao.SenhaInvalida);
        }

        tentativas.RegistrarSucesso(administrador.Email);
        await unidade.ExecutarAsync(
            async ct =>
            {
                await sessoes.MarcarReautenticacaoAsync(sessaoId, agora, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry { Action = PlataformaAuditActions.Reautenticar, UserId = administradorId, SessionId = sessaoId, ObjectType = "administrador", ObjectId = administradorId.ToString("D") },
                    ip,
                    ct);
                return true;
            },
            cancellationToken);
        return new ResultadoDaGestao(StatusDaGestao.Ok);
    }

    public async Task<ResultadoDaGestao> CriarAsync(Guid ator, Guid sessaoId, string? nome, string? emailDigitado, string? perfil, string? ip, CancellationToken cancellationToken)
    {
        if (!PerfilDeDelegado.NomeValido(nome, out var nomeLimpo) || !EmailDeAdministrador.TryNormalize(emailDigitado, out var email))
        {
            return new ResultadoDaGestao(StatusDaGestao.DadosInvalidos);
        }

        if (!PerfilDeDelegado.Oferecido(perfil))
        {
            return new ResultadoDaGestao(StatusDaGestao.PerfilNaoOferecido);
        }

        if (!await ReautenticadaAsync(sessaoId, cancellationToken))
        {
            return new ResultadoDaGestao(StatusDaGestao.ReautenticacaoNecessaria);
        }

        var credencial = new CredencialTemporaria(geradora.Generate());
        var hash = await hasher.HashAsync(SenhaDeAdministrador.Normalizar(credencial.Valor), cancellationToken);
        var agora = clock.UtcNow;
        var expiraEm = agora + validade.Valor;
        var novo = new NovoAdministrador(EntityId.New().Value, nomeLimpo, email, perfil!, SuperAdmin: false, hash, expiraEm, agora, ator);
        return await unidade.ExecutarAsync(
            async ct =>
            {
                if (!await administradores.InserirAsync(novo, ct))
                {
                    return new ResultadoDaGestao(StatusDaGestao.EmailEmUso);
                }

                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaAuditActions.Criar,
                        UserId = ator,
                        SessionId = sessaoId,
                        ObjectType = "administrador",
                        ObjectId = novo.Id.ToString("D"),
                        After = new JsonObject { ["email"] = email, ["perfil"] = perfil },
                    },
                    ip,
                    ct);
                return new ResultadoDaGestao(StatusDaGestao.Criado, novo.Id, credencial, expiraEm);
            },
            cancellationToken);
    }

    public async Task<ResultadoDaGestao> DesativarAsync(Guid ator, Guid sessaoId, Guid id, string? ip, CancellationToken cancellationToken)
    {
        if (!await ReautenticadaAsync(sessaoId, cancellationToken))
        {
            return new ResultadoDaGestao(StatusDaGestao.ReautenticacaoNecessaria);
        }

        var agora = clock.UtcNow;
        var resultado = await unidade.ExecutarAsync(
            async ct =>
            {
                var alvo = await administradores.PorIdAsync(id, ct);
                if (alvo is null)
                {
                    return new ResultadoDaGestao(StatusDaGestao.NaoEncontrado);
                }

                if (alvo.SuperAdmin)
                {
                    return new ResultadoDaGestao(StatusDaGestao.SuperProtegido);
                }

                if (!await administradores.DesativarAsync(id, ator, agora, ct))
                {
                    return new ResultadoDaGestao(StatusDaGestao.JaDesativado);
                }

                var encerradas = await sessoes.RevogarDoAdministradorAsync(id, "administrador-desativado", agora, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaAuditActions.Desativar,
                        UserId = ator,
                        SessionId = sessaoId,
                        ObjectType = "administrador",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["ativo"] = true },
                        After = new JsonObject { ["ativo"] = false, ["sessoesEncerradas"] = encerradas },
                    },
                    ip,
                    ct);
                return new ResultadoDaGestao(StatusDaGestao.Ok, id);
            },
            cancellationToken);
        return await RegistrarProtecaoAsync(resultado, PlataformaAuditActions.Desativar, ator, sessaoId, id, ip, cancellationToken);
    }

    public async Task<ResultadoDaGestao> MudarPerfilAsync(Guid ator, Guid sessaoId, Guid id, string? perfil, string? ip, CancellationToken cancellationToken)
    {
        if (!PerfilDeDelegado.Oferecido(perfil))
        {
            return new ResultadoDaGestao(StatusDaGestao.PerfilNaoOferecido);
        }

        if (!await ReautenticadaAsync(sessaoId, cancellationToken))
        {
            return new ResultadoDaGestao(StatusDaGestao.ReautenticacaoNecessaria);
        }

        var resultado = await unidade.ExecutarAsync(
            async ct =>
            {
                var alvo = await administradores.PorIdAsync(id, ct);
                if (alvo is null)
                {
                    return new ResultadoDaGestao(StatusDaGestao.NaoEncontrado);
                }

                if (alvo.SuperAdmin)
                {
                    return new ResultadoDaGestao(StatusDaGestao.SuperProtegido);
                }

                if (!await administradores.MudarPerfilAsync(id, perfil!, ct))
                {
                    return new ResultadoDaGestao(StatusDaGestao.JaDesativado);
                }

                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaAuditActions.MudarPerfil,
                        UserId = ator,
                        SessionId = sessaoId,
                        ObjectType = "administrador",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["perfil"] = alvo.Perfil },
                        After = new JsonObject { ["perfil"] = perfil },
                    },
                    ip,
                    ct);
                return new ResultadoDaGestao(StatusDaGestao.Ok, id);
            },
            cancellationToken);
        return await RegistrarProtecaoAsync(resultado, PlataformaAuditActions.MudarPerfil, ator, sessaoId, id, ip, cancellationToken);
    }

    /// <summary>An attempt against the super admin leaves a denied record of its own (the unit of work that refused it wrote nothing).</summary>
    private async Task<ResultadoDaGestao> RegistrarProtecaoAsync(ResultadoDaGestao resultado, string acao, Guid ator, Guid sessaoId, Guid id, string? ip, CancellationToken cancellationToken)
    {
        if (resultado.Status == StatusDaGestao.SuperProtegido)
        {
            await auditoria.RegistrarIsoladoAsync(
                new AuditEntry { Action = acao, Result = AuditResult.Negado, UserId = ator, SessionId = sessaoId, ObjectType = "administrador", ObjectId = id.ToString("D"), After = new JsonObject { ["motivo"] = "super-protegido" } },
                ip,
                cancellationToken);
        }

        return resultado;
    }

    private async Task<bool> ReautenticadaAsync(Guid sessaoId, CancellationToken cancellationToken)
    {
        var quando = await unidade.ExecutarAsync(ct => sessoes.ObterReautenticacaoAsync(sessaoId, ct), cancellationToken);
        return quando is { } em && em <= clock.UtcNow && clock.UtcNow - em < opcoes.Reautenticacao;
    }
}
