using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Assistente.Application;

[PermissionCatalog]
public static class AssistentePermissions
{
    /// <summary>Register, test, replace and remove the AI key, choose the model and accept the notice.</summary>
    public const string ConfigurarChave = "ia:configurar-chave";
}

[AuditCatalog]
public static class AssistenteAuditActions
{
    public const string CadastrarChave = "ia:chave-cadastrar";

    public const string TrocarChave = "ia:chave-trocar";

    public const string TrocarModelo = "ia:modelo-trocar";

    public const string RemoverChave = "ia:chave-remover";

    public const string AceitarAviso = "ia:aviso-aceitar";

    public const string DesligarNaUnidade = "ia:unidade-desligar";

    public const string LigarNaUnidade = "ia:unidade-ligar";
}

public sealed record ModeloDeIa(string Id, string Nome);

/// <summary>Why a provider said no, in the few words a person can act on. The provider's own text never leaves the adapter.</summary>
public enum FalhaDoProvedor
{
    ChaveRecusada,

    SemCredito,

    /// <summary>The key works, but it may not do this.</summary>
    SemPermissao,

    /// <summary>Too many requests right now.</summary>
    MuitosPedidos,

    ModeloRecusado,

    Indisponivel,
}

/// <summary><see cref="Falha"/> null: it worked and <see cref="Modelos"/> is what the key may use.</summary>
public sealed record ModelosDoProvedor(IReadOnlyList<ModeloDeIa> Modelos, FalhaDoProvedor? Falha = null);

/// <summary>Port: one AI provider. The address is a constant of the adapter; nobody types it. A failure is an answer, never an exception, and never carries the key.</summary>
public interface IProvedorDeIa
{
    /// <summary>The stable key of the provider ("anthropic").</summary>
    string Id { get; }

    string Nome { get; }

    /// <summary>The models the key may use, as the provider lists them now. It is also the test of the key.</summary>
    Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken);

    /// <summary>Asks the model for the shortest answer, with nothing of the house in the question: the only way to learn that there is no credit. Null: it answered.</summary>
    Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken);
}

/// <summary>Port: keeps the keys encrypted. The scope (organization and unit) is part of what is sealed: a row copied to another one does not open.</summary>
public interface ICofreDeChaves
{
    /// <summary>False when the server has no valid master key: nothing can be registered.</summary>
    bool Disponivel { get; }

    byte[] Guardar(Guid organizationId, Guid? unitId, string chave);

    /// <summary>Null when it does not open: another scope, a changed master key or altered bytes.</summary>
    string? Abrir(Guid organizationId, Guid? unitId, ReadOnlyMemory<byte> cifrada);
}

/// <summary>Port: the stored configuration. Every call joins the caller's unit of work.</summary>
public interface IChavesDeIaStore
{
    /// <summary>Two people changing it at once take turns.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The organization's (<paramref name="unitId"/> null) or the unit's own.</summary>
    Task<ConfiguracaoDeIa?> LerAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken);

    Task GravarAsync(Guid organizationId, ConfiguracaoDeIa configuracao, Guid por, DateTimeOffset now, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken);
}
