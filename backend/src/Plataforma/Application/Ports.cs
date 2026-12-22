using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Plataforma.Application;

/// <summary>An administrator of the platform as the login needs it. Carries the password hash: it never prints.</summary>
public sealed class Administrador(
    Guid id,
    string nome,
    string email,
    string perfil,
    bool superAdmin,
    bool ativo,
    string senhaHash,
    bool deveTrocarSenha,
    DateTimeOffset? temporariaExpiraEm,
    int versaoCredencial)
{
    public Guid Id { get; } = id;

    public string Nome { get; } = nome;

    public string Email { get; } = email;

    public string Perfil { get; } = perfil;

    public bool SuperAdmin { get; } = superAdmin;

    public bool Ativo { get; } = ativo;

    public string SenhaHash { get; } = senhaHash;

    public bool DeveTrocarSenha { get; } = deveTrocarSenha;

    public DateTimeOffset? TemporariaExpiraEm { get; } = temporariaExpiraEm;

    public int VersaoCredencial { get; } = versaoCredencial;

    public override string ToString() => "[administrador]";
}

public sealed record NovoAdministrador(Guid Id, string Nome, string Email, string Perfil, bool SuperAdmin, string SenhaHash, DateTimeOffset? TemporariaExpiraEm, DateTimeOffset CriadoEm, Guid? CriadoPor = null);

/// <summary>One line of the administrators list. The last login is the latest session row (a sign-in or a password change).</summary>
public sealed record ResumoDeAdministrador(Guid Id, string Nome, string Email, string Perfil, bool SuperAdmin, bool Ativo, bool Pendente, DateTimeOffset? UltimoLoginEm, string? UltimoIp);

/// <summary>The file of one administrator. Never carries the hash or the credential.</summary>
public sealed record FichaDeAdministrador(
    ResumoDeAdministrador Resumo,
    DateTimeOffset CriadoEm,
    string? CriadoPor,
    int SessoesAtivas,
    DateTimeOffset? DesativadoEm,
    string? DesativadoPor);

/// <summary>Administrators storage. Every member runs INSIDE a platform unit of work (<see cref="IUnidadeDaPlataforma"/>).</summary>
public interface IAdministradores
{
    Task<Administrador?> PorEmailAsync(string emailNormalizado, CancellationToken cancellationToken);

    Task<Administrador?> PorIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The (single) super admin, if any.</summary>
    Task<Administrador?> ObterSuperAsync(CancellationToken cancellationToken);

    /// <summary>Inserts the administrator; false (nothing written) when the e-mail is taken or, for a super admin, a super admin already exists.</summary>
    Task<bool> InserirAsync(NovoAdministrador administrador, CancellationToken cancellationToken);

    /// <summary>Stores the new hash, clears the forced change and the temporary deadline and bumps the credential version (ends every session of the old password). False when the administrator is not active.</summary>
    Task<bool> TrocarSenhaAsync(Guid id, string novoHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<ResumoDeAdministrador>> ListarAsync(CancellationToken cancellationToken);

    Task<FichaDeAdministrador?> ObterFichaAsync(Guid id, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Deactivates a delegated administrator; false when it is already off, unknown or the super admin (never touched).</summary>
    Task<bool> DesativarAsync(Guid id, Guid por, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Changes the profile of an ACTIVE delegated administrator; false for unknown, off or the super admin.</summary>
    Task<bool> MudarPerfilAsync(Guid id, string perfil, CancellationToken cancellationToken);
}

public sealed record NovaSessaoDoControl(Guid Id, Guid AdministradorId, int VersaoCredencial, bool DeveTrocarSenha, DateTimeOffset CriadaEm, DateTimeOffset ExpiraInatividadeEm, DateTimeOffset ExpiraEm, string? Ip, string? Agente);

/// <summary>A session row joined with the facts about its administrator that decide whether it still lives.</summary>
public sealed record SessaoDoControlParaRequisicao(
    Guid Id,
    Guid AdministradorId,
    bool DeveTrocarSenha,
    int VersaoDaSessao,
    int VersaoDoAdministrador,
    bool AdministradorAtivo,
    DateTimeOffset UltimaAtividadeEm,
    DateTimeOffset ExpiraInatividadeEm,
    DateTimeOffset ExpiraEm,
    DateTimeOffset? RevogadaEm)
{
    public bool EstaViva(DateTimeOffset agora) =>
        RevogadaEm is null && agora < ExpiraInatividadeEm && agora < ExpiraEm && AdministradorAtivo && VersaoDaSessao == VersaoDoAdministrador;
}

/// <summary>The session found by a refresh token, locked until the unit of work ends. <see cref="Reutilizado"/>: the token is the PREVIOUS one of the session (already used).</summary>
public sealed record RefreshDoControl(SessaoDoControlParaRequisicao Sessao, bool Reutilizado);

public interface ISessoesDoControl
{
    Task InserirAsync(NovaSessaoDoControl sessao, byte[] refreshHash, CancellationToken cancellationToken);

    Task<SessaoDoControlParaRequisicao?> ObterParaRequisicaoAsync(Guid sessaoId, CancellationToken cancellationToken);

    /// <summary>Finds the session whose current OR previous refresh is <paramref name="hash"/> and locks its row (two requests with one token serialize here).</summary>
    Task<RefreshDoControl?> ObterPorRefreshTravadoAsync(byte[] hash, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="novoHash"/> the current refresh (the old current becomes the previous) and slides the inactivity limit.</summary>
    Task GirarRefreshAsync(Guid sessaoId, byte[] novoHash, DateTimeOffset agora, DateTimeOffset expiraInatividadeEm, CancellationToken cancellationToken);

    Task TocarAtividadeAsync(Guid sessaoId, DateTimeOffset agora, DateTimeOffset expiraInatividadeEm, CancellationToken cancellationToken);

    /// <summary>Revokes a LIVE session; false when it was already revoked.</summary>
    Task<bool> RevogarAsync(Guid sessaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Revokes every live session of the administrator; returns how many.</summary>
    Task<int> RevogarDoAdministradorAsync(Guid administradorId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Revokes every live session of every administrator but <paramref name="exceto"/> (the session of the one acting); returns how many.</summary>
    Task<int> RevogarTodasExcetoAsync(Guid exceto, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Stamps that the person retyped the password in THIS session now (the window that lets them change administrators).</summary>
    Task MarcarReautenticacaoAsync(Guid sessaoId, DateTimeOffset agora, CancellationToken cancellationToken);

    Task<DateTimeOffset?> ObterReautenticacaoAsync(Guid sessaoId, CancellationToken cancellationToken);
}

/// <summary>
/// The platform unit of work: ONE transaction for the change and its audit record (they commit or roll back together). Nothing here names a database type; the implementation lives in Infrastructure.
/// </summary>
public interface IUnidadeDaPlataforma
{
    Task<T> ExecutarAsync<T>(Func<CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken = default);
}

/// <summary>The audit trail of the platform (append-only, hash chained, apart from the organizations' trails).</summary>
public interface IAuditoriaDaPlataforma
{
    /// <summary>Appends a record INSIDE the unit of work of the act (same transaction): if the act fails the record is gone with it. Refuses secrets in before/after.</summary>
    Task RegistrarAsync(AuditEntry entrada, string? ip, CancellationToken cancellationToken);

    /// <summary>Appends a record in its OWN transaction, for a deliberate failure (login denied) that must persist although the operation did not. Throws inside a unit of work.</summary>
    Task RegistrarIsoladoAsync(AuditEntry entrada, string? ip, CancellationToken cancellationToken);

    /// <summary>Re-walks the whole chain and reports the first broken record.</summary>
    Task<Flow4Tech.Plataforma.Domain.ResultadoDaVerificacao> VerificarAsync(CancellationToken cancellationToken);
}

/// <summary>Audit actions of the platform trail. Stable names: never rename one once published (<c>audit.catalog.txt</c> is append-only).</summary>
[AuditCatalog]
public static class PlataformaAuditActions
{
    public const string Entrar = "administrador:entrar";
    public const string LoginFalhar = "administrador:login-falhar";
    public const string Sair = "administrador:sair";
    public const string TrocarSenha = "administrador:trocar-senha";
    public const string CriarSuper = "administrador:criar-super";
    public const string RefreshReutilizado = "administrador:refresh-reutilizado";
    public const string Criar = "administrador:criar";
    public const string Desativar = "administrador:desativar";
    public const string MudarPerfil = "administrador:mudar-perfil";
    public const string Reautenticar = "administrador:reautenticar";
    public const string ReautenticarFalhar = "administrador:reautenticar-falhar";
}
