using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Where the request came from (the address is already the real one: the host decides it, see the trusted proxy option).</summary>
public sealed record ClienteDoControl(string? Ip, string? Agente);

/// <summary>A session just issued. The refresh token is a secret (it travels only in the HttpOnly cookie): it prints as a placeholder.</summary>
public sealed record SessaoDoControlEmitida(Guid SessaoId, Guid AdministradorId, bool DeveTrocarSenha, string AccessToken, DateTimeOffset AccessExpiraEm, string RefreshToken, DateTimeOffset SessaoExpiraEm)
{
    public override string ToString() => "[sessao do control]";
}

/// <summary>The administrator behind a valid access token (read from the database on every request).</summary>
public sealed record AdministradorAutenticado(Guid SessaoId, Guid AdministradorId, bool DeveTrocarSenha);

public sealed record EuDoControl(Guid Id, string Nome, string Email, string Perfil, IReadOnlyList<string> Permissoes);

public enum StatusDaTrocaDeSenha
{
    Trocada,
    SenhaAtualInvalida,
    SenhaInvalida,
    SenhaVazada,
    VerificacaoIndisponivel,
    Recusada,
}

public sealed record ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha Status, SessaoDoControlEmitida? Sessao);

/// <summary>
/// Login, session and password of the platform administrators (realm <c>control</c>). Properties, all proved over HTTP:
/// <list type="bullet">
/// <item>One failure for everything (unknown e-mail, wrong password, deactivated administrator, expired temporary credential, locked e-mail): <c>null</c>, after the same hashing work and the same response-time floor.</item>
/// <item>Five wrong attempts for one TYPED e-mail lock it (the next attempts do no work); the lock holds unknown e-mails exactly like real ones.</item>
/// <item>Every login of an administrator is a record of the platform trail in the unit of work that creates the session, a technical-log line and an e-mail to the super admin (best effort); a failure of a KNOWN administrator is a record too.</item>
/// <item>The session is a row; the access token (realm <c>control</c>, its own key and audience) only names it. Password change and deactivation end the sessions on the next request. A used refresh token presented again kills the session.</item>
/// </list>
/// </summary>
public sealed class AcessoDoControl(
    IAdministradores administradores,
    ISessoesDoControl sessoes,
    IAuditoriaDaPlataforma auditoria,
    IUnidadeDaPlataforma unidade,
    IPasswordHasher hasher,
    ICompromisedPasswordCheck vazadas,
    IEmissorDeTokens tokens,
    IResponseTimeFloor floor,
    IClock clock,
    ITechnicalLog log,
    IEnviadorDeEmail email,
    OpcoesDoControl opcoes,
    TentativasDeLogin tentativas)
{
    private const string PrefixoDoRefresh = "p1.";

    /// <summary>Signs in. Null is the ONE refusal. A session that must still change its temporary password comes back with <c>DeveTrocarSenha</c>.</summary>
    public async Task<SessaoDoControlEmitida?> EntrarAsync(string? emailDigitado, string? senha, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        var inicio = Stopwatch.GetTimestamp();
        var emitida = await TentarEntrarAsync(emailDigitado, senha, cliente, cancellationToken);
        await floor.AguardarAsync(inicio, cancellationToken);
        return emitida;
    }

    private async Task<SessaoDoControlEmitida?> TentarEntrarAsync(string? emailDigitado, string? senha, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        var chave = EmailDeAdministrador.Chave(emailDigitado);
        var agora = clock.UtcNow;
        if (tentativas.Bloqueada(chave, agora))
        {
            log.Write(LogSeverity.Warning, "control.login-bloqueado", new Dictionary<string, object?> { ["ip"] = cliente.Ip });
            return null; // a locked attempt does no lookup and no hashing
        }

        Administrador? administrador = null;
        var correta = false;
        if (senha is { Length: <= SenhaDeAdministrador.LimiteDeEntrada })
        {
            var normalizada = SenhaDeAdministrador.Normalizar(senha);
            if (EmailDeAdministrador.TryNormalize(emailDigitado, out var normalizado))
            {
                administrador = await unidade.ExecutarAsync(ct => administradores.PorEmailAsync(normalizado, ct), cancellationToken);
            }

            if (administrador is null)
            {
                await hasher.VerifyDummyAsync(normalizada, cancellationToken);
            }
            else
            {
                correta = await hasher.VerifyAsync(normalizada, administrador.SenhaHash, cancellationToken);
            }
        }

        var vencida = administrador is { DeveTrocarSenha: true, TemporariaExpiraEm: { } limite } && limite <= agora;
        if (administrador is null || !correta || !administrador.Ativo || vencida)
        {
            tentativas.RegistrarFalha(chave, agora);
            log.Write(LogSeverity.Warning, "control.login-falhou", new Dictionary<string, object?> { ["ip"] = cliente.Ip, ["conhecido"] = administrador is not null });
            if (administrador is not null)
            {
                var motivo = !correta ? "senha-invalida" : !administrador.Ativo ? "administrador-desativado" : "credencial-temporaria-vencida";
                await auditoria.RegistrarIsoladoAsync(
                    new AuditEntry
                    {
                        Action = PlataformaAuditActions.LoginFalhar,
                        Result = AuditResult.Negado,
                        UserId = administrador.Id,
                        ObjectType = "administrador",
                        ObjectId = administrador.Id.ToString("D"),
                        After = new JsonObject { ["motivo"] = motivo },
                    },
                    cliente.Ip,
                    cancellationToken);
            }

            return null;
        }

        tentativas.RegistrarSucesso(chave);
        var emitida = await unidade.ExecutarAsync(
            async ct =>
            {
                var sessao = await IniciarAsync(administrador, cliente, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaAuditActions.Entrar,
                        UserId = administrador.Id,
                        SessionId = sessao.SessaoId,
                        ObjectType = "administrador",
                        ObjectId = administrador.Id.ToString("D"),
                        After = new JsonObject { ["perfil"] = administrador.Perfil, ["trocaObrigatoria"] = administrador.DeveTrocarSenha },
                    },
                    cliente.Ip,
                    ct);
                return sessao;
            },
            cancellationToken);
        await AvisarAsync(administrador, cliente, cancellationToken);
        return emitida;
    }

    /// <summary>The administrator of a valid access token whose session is alive, or null for ANY problem (the caller never learns which).</summary>
    public async Task<AdministradorAutenticado?> AutenticarAsync(string accessToken, CancellationToken cancellationToken)
    {
        var claims = tokens.ValidarAcesso(RealmDeToken.Control, accessToken);
        if (claims is null)
        {
            return null;
        }

        return await unidade.ExecutarAsync(
            async ct =>
            {
                var agora = clock.UtcNow;
                var sessao = await sessoes.ObterParaRequisicaoAsync(claims.SessaoId, ct);
                if (sessao is null || sessao.AdministradorId != claims.ContaId || sessao.VersaoDoAdministrador != claims.VersaoCredencial || !sessao.EstaViva(agora))
                {
                    return null;
                }

                if (agora - sessao.UltimaAtividadeEm >= opcoes.IntervaloDeAtividade)
                {
                    await sessoes.TocarAtividadeAsync(sessao.Id, agora, Menor(agora + opcoes.Inatividade, sessao.ExpiraEm), ct);
                }

                return new AdministradorAutenticado(sessao.Id, sessao.AdministradorId, sessao.DeveTrocarSenha);
            },
            cancellationToken);
    }

    /// <summary>Exchanges the refresh token for a new access token and a new refresh token. Null for unknown, expired, revoked or REUSED tokens (a reuse also kills the session and is audited).</summary>
    public async Task<SessaoDoControlEmitida?> RenovarAsync(string? refresh, CancellationToken cancellationToken)
    {
        if (refresh is null || refresh.Length > 128 || !refresh.StartsWith(PrefixoDoRefresh, StringComparison.Ordinal))
        {
            return null;
        }

        var hash = HashDe(refresh);
        return await unidade.ExecutarAsync(
            async ct =>
            {
                var agora = clock.UtcNow;
                var encontrado = await sessoes.ObterPorRefreshTravadoAsync(hash, ct);
                if (encontrado is null)
                {
                    return null;
                }

                var sessao = encontrado.Sessao;
                if (encontrado.Reutilizado)
                {
                    if (await sessoes.RevogarAsync(sessao.Id, "refresh-reutilizado", agora, ct))
                    {
                        await auditoria.RegistrarAsync(
                            new AuditEntry
                            {
                                Action = PlataformaAuditActions.RefreshReutilizado,
                                Result = AuditResult.Negado,
                                UserId = sessao.AdministradorId,
                                SessionId = sessao.Id,
                                ObjectType = "sessao",
                                ObjectId = sessao.Id.ToString("D"),
                            },
                            null,
                            ct);
                    }

                    return null;
                }

                if (!sessao.EstaViva(agora))
                {
                    return null;
                }

                var novo = NovoRefresh();
                var inatividade = Menor(agora + opcoes.Inatividade, sessao.ExpiraEm);
                await sessoes.GirarRefreshAsync(sessao.Id, HashDe(novo), agora, inatividade, ct);
                return Emitir(sessao.Id, sessao.AdministradorId, sessao.VersaoDoAdministrador, sessao.DeveTrocarSenha, novo, sessao.ExpiraEm, agora);
            },
            cancellationToken);
    }

    /// <summary>Ends the session of the access token or of the refresh token (whichever the caller has). Always quiet: nothing tells whether it existed.</summary>
    public async Task SairAsync(Guid sessaoId, CancellationToken cancellationToken) =>
        await unidade.ExecutarAsync(
            async ct =>
            {
                var sessao = await sessoes.ObterParaRequisicaoAsync(sessaoId, ct);
                if (sessao is not null && await sessoes.RevogarAsync(sessaoId, "saida", clock.UtcNow, ct))
                {
                    await auditoria.RegistrarAsync(
                        new AuditEntry { Action = PlataformaAuditActions.Sair, UserId = sessao.AdministradorId, SessionId = sessaoId, ObjectType = "sessao", ObjectId = sessaoId.ToString("D") },
                        null,
                        ct);
                }

                return true;
            },
            cancellationToken);

    public async Task SairPorRefreshAsync(string? refresh, CancellationToken cancellationToken)
    {
        if (refresh is null || refresh.Length > 128 || !refresh.StartsWith(PrefixoDoRefresh, StringComparison.Ordinal))
        {
            return;
        }

        var hash = HashDe(refresh);
        var sessaoId = await unidade.ExecutarAsync(async ct => (await sessoes.ObterPorRefreshTravadoAsync(hash, ct))?.Sessao.Id, cancellationToken);
        if (sessaoId is { } id)
        {
            await SairAsync(id, cancellationToken);
        }
    }

    /// <summary>The signed-in administrator changes their OWN password (never another person's). Ends every session of the old one and issues a new normal session.</summary>
    public async Task<ResultadoDaTrocaDeSenha> TrocarSenhaAsync(Guid administradorId, string? senhaAtual, string? novaSenha, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        var inicio = Stopwatch.GetTimestamp();
        var resultado = await TentarTrocarAsync(administradorId, senhaAtual, novaSenha, cliente, cancellationToken);
        await floor.AguardarAsync(inicio, cancellationToken);
        return resultado;
    }

    private async Task<ResultadoDaTrocaDeSenha> TentarTrocarAsync(Guid administradorId, string? senhaAtual, string? novaSenha, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        var administrador = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(administradorId, ct), cancellationToken);
        if (administrador is not { Ativo: true } || senhaAtual is not { Length: > 0 and <= SenhaDeAdministrador.LimiteDeEntrada })
        {
            return new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.Recusada, null);
        }

        // Guessing the current password through this route counts like a wrong login of the same e-mail (and is held by the same lock).
        var agora = clock.UtcNow;
        if (tentativas.Bloqueada(administrador.Email, agora) || !await hasher.VerifyAsync(SenhaDeAdministrador.Normalizar(senhaAtual), administrador.SenhaHash, cancellationToken))
        {
            tentativas.RegistrarFalha(administrador.Email, agora);
            return new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.SenhaAtualInvalida, null);
        }

        if (!SenhaDeAdministrador.Valida(novaSenha))
        {
            return new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.SenhaInvalida, null);
        }

        var nova = SenhaDeAdministrador.Normalizar(novaSenha!);
        try
        {
            if (await vazadas.IsCompromisedAsync(nova, cancellationToken))
            {
                return new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.SenhaVazada, null);
            }
        }
        catch (VerificacaoDeSenhaIndisponivelException)
        {
            return new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.VerificacaoIndisponivel, null);
        }

        var novoHash = await hasher.HashAsync(nova, cancellationToken);
        var emitida = await unidade.ExecutarAsync(
            async ct =>
            {
                if (!await administradores.TrocarSenhaAsync(administradorId, novoHash, ct))
                {
                    return null;
                }

                await auditoria.RegistrarAsync(
                    new AuditEntry { Action = PlataformaAuditActions.TrocarSenha, UserId = administradorId, ObjectType = "administrador", ObjectId = administradorId.ToString("D") },
                    cliente.Ip,
                    ct);
                var atualizado = (await administradores.PorIdAsync(administradorId, ct))!;
                return await IniciarAsync(atualizado, cliente, ct);
            },
            cancellationToken);
        tentativas.RegistrarSucesso(administrador.Email);
        return emitida is null ? new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.Recusada, null) : new ResultadoDaTrocaDeSenha(StatusDaTrocaDeSenha.Trocada, emitida);
    }

    /// <summary>The profile and the permissions of the signed-in administrator (what the menu filters by). Null when the administrator is no longer active.</summary>
    public async Task<EuDoControl?> EuAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var administrador = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(administradorId, ct), cancellationToken);
        return administrador is { Ativo: true }
            ? new EuDoControl(administrador.Id, administrador.Nome, administrador.Email, administrador.Perfil, PerfisDaPlataforma.PermissoesDe(administrador.Perfil))
            : null;
    }

    /// <summary>Creates the session row, INSIDE the caller's unit of work, and the tokens.</summary>
    private async Task<SessaoDoControlEmitida> IniciarAsync(Administrador administrador, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        var id = EntityId.New().Value;
        var refresh = NovoRefresh();
        var expiraEm = agora + opcoes.Absoluta;
        await sessoes.InserirAsync(
            new NovaSessaoDoControl(id, administrador.Id, administrador.VersaoCredencial, administrador.DeveTrocarSenha, agora, Menor(agora + opcoes.Inatividade, expiraEm), expiraEm, Limitar(cliente.Ip, 64), Limitar(cliente.Agente, 200)),
            HashDe(refresh),
            cancellationToken);
        return Emitir(id, administrador.Id, administrador.VersaoCredencial, administrador.DeveTrocarSenha, refresh, expiraEm, agora);
    }

    private SessaoDoControlEmitida Emitir(Guid sessaoId, Guid administradorId, int versao, bool deveTrocarSenha, string refresh, DateTimeOffset sessaoExpiraEm, DateTimeOffset agora) =>
        new(sessaoId, administradorId, deveTrocarSenha, tokens.EmitirAcesso(RealmDeToken.Control, new ClaimsDeAcesso(administradorId, Guid.Empty, sessaoId, versao)), agora + tokens.ValidadeDoAcesso, refresh, sessaoExpiraEm);

    /// <summary>Tells the super admin that an administrator signed in (best effort: the sign-in is already recorded in the trail, so a mail outage never blocks it).</summary>
    private async Task AvisarAsync(Administrador administrador, ClienteDoControl cliente, CancellationToken cancellationToken)
    {
        log.Write(LogSeverity.Information, "control.login", new Dictionary<string, object?> { ["administrador"] = administrador.Id, ["ip"] = cliente.Ip });
        try
        {
            var super = await unidade.ExecutarAsync(ct => administradores.ObterSuperAsync(ct), cancellationToken);
            if (super is { Ativo: true })
            {
                await email.EnviarAsync(
                    new MensagemDeEmail(
                        super.Email,
                        "Login de administrador na Control Tower",
                        $"{administrador.Nome} ({administrador.Perfil}) entrou na Control Tower em {clock.UtcNow.ToString("u", CultureInfo.InvariantCulture)} pelo endereco {cliente.Ip ?? "desconhecido"}. Se nao foi voce quem autorizou, revogue as sessoes."),
                    cancellationToken);
            }
        }
        catch (FalhaNoEnvioDeEmailException)
        {
            log.Write(LogSeverity.Warning, "control.aviso-de-login-falhou");
        }
    }

    private static string NovoRefresh() => PrefixoDoRefresh + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    // The technical log carries the whole address, like the session row and the platform trail already do (an unsalted hash of an IPv4 address is reversible by trying all 2^32, so it would hide nothing).
    private static byte[] HashDe(string refresh) => SHA256.HashData(Encoding.UTF8.GetBytes(refresh));

    private static DateTimeOffset Menor(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static string? Limitar(string? texto, int maximo) => texto is null ? null : texto.Length <= maximo ? texto : texto[..maximo];
}
