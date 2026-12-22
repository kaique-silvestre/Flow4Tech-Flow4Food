using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Identidade.Application;

/// <summary>Audit actions of the Identidade module (published names are never renamed, see backend/audit.catalog.txt).</summary>
[AuditCatalog]
public static class IdentidadeAuditActions
{
    public const string ContaCriar = "conta:criar";

    public const string ContaDesativar = "conta:desativar";

    /// <summary>The operator console deactivated an account (F4-0267). The record carries the operator and the reason, never a credential.</summary>
    public const string ContaDesativarPorOperador = "conta:desativar-por-operador";

    public const string ContaDefinirDono = "conta:definir-dono";

    public const string ContaTrocarSenha = "conta:trocar-senha";

    /// <summary>An administrator generated a new temporary credential for an operational account (spec 5.2.5).</summary>
    public const string ContaRedefinirAcesso = "conta:redefinir-acesso";

    /// <summary>Someone asked to recover access to an account with e-mail (known accounts only; the answer to the requester is identical either way).</summary>
    /// <summary>The operator console re-issued the temporary credential of an account that never signed in (F4-0250). The record carries the operator, never the credential.</summary>
    public const string ContaReemitirCredencial = "conta:reemitir-credencial";

    public const string ContaSolicitarRecuperacao = "conta:solicitar-recuperacao";

    /// <summary>Access was recovered by e-mail: new password, every session ended.</summary>
    public const string ContaRecuperarAcesso = "conta:recuperar-acesso";

    public const string ContaVincularGoogle = "conta:vincular-google";

    public const string ContaDesvincularGoogle = "conta:desvincular-google";

    public const string ConviteCriar = "convite:criar";

    public const string ConviteRevogar = "convite:revogar";

    public const string ConviteAceitar = "convite:aceitar";

    public const string AutenticacaoFalhar = "autenticacao:falhar";

    /// <summary>An account was locked by the login protection (too many failures or credential stuffing, spec 5.5).</summary>
    public const string AutenticacaoBloquear = "autenticacao:bloquear";

    /// <summary>A session started (login success, or the new session after a password change). The unit switch is <c>sessao:trocar-unidade</c> (Kernel).</summary>
    public const string SessaoIniciar = "sessao:iniciar";

    /// <summary>Logout: the person ended their own session with the refresh cookie.</summary>
    public const string SessaoEncerrar = "sessao:encerrar";

    /// <summary>A session was revoked from the sessions list, by its owner or (for someone else's) by an administrator.</summary>
    public const string SessaoRevogar = "sessao:revogar";

    /// <summary>A refresh token that had already been used was presented again: the whole session was revoked (spec 5.3.2).</summary>
    public const string SessaoRefreshReutilizado = "sessao:refresh-reutilizado";

    /// <summary>The operator console revoked live sessions (of one account or of a whole organization), F4-0250. The audit record carries the operator and the count, never a token.</summary>
    public const string SessaoRevogarPorOperador = "sessao:revogar-por-operador";

    /// <summary>A platform administrator was handed a one-time code to enter as a person of the organization (F4-0288). The actor is the administrator; the person is the context.</summary>
    public const string ImpersonacaoConceder = "impersonacao:conceder";

    /// <summary>The administrator exchanged the code for a session and is now inside as the person (F4-0288).</summary>
    public const string ImpersonacaoEntrar = "impersonacao:entrar";

    /// <summary>The impersonation ended: by the administrator, by the clock, by the global switch or by a revocation (F4-0288).</summary>
    public const string ImpersonacaoEncerrar = "impersonacao:encerrar";
}
