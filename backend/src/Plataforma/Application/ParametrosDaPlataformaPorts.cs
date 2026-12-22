using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>One saved version of the global parameters: the WHOLE document, who saved it, why, and (for a restore) the version it copies.</summary>
public sealed record VersaoDeParametros(int Versao, ParametrosDaPlataforma Parametros, string Motivo, Guid AdministradorId, string AdministradorNome, DateTimeOffset CriadaEm, int? RestauraVersao);

/// <summary>The parameters in force and their version number. Version 0 is "never saved": the defaults and the allow list the host started with.</summary>
public sealed record ParametrosVigentes(int Versao, ParametrosDaPlataforma Parametros);

/// <summary>
/// Reads the global parameters. This is the public door the other tickets use (subscription policy, limits, texts of the informative screens): they never touch the storage. Every call
/// reads the current version, so a change is seen on the next request.
/// </summary>
public interface ILeitorDeParametros
{
    Task<ParametrosVigentes> LerAsync(CancellationToken cancellationToken = default);
}

/// <summary>Versions storage, append-only. Every member runs INSIDE a platform unit of work.</summary>
public interface IVersoesDeParametros
{
    Task<VersaoDeParametros?> UltimaAsync(CancellationToken cancellationToken);

    Task<VersaoDeParametros?> PorNumeroAsync(int versao, CancellationToken cancellationToken);

    /// <summary>The newest versions first, at most <paramref name="limite"/>.</summary>
    Task<IReadOnlyList<VersaoDeParametros>> HistoricoAsync(int limite, CancellationToken cancellationToken);

    /// <summary>Serializes the writers until the unit of work ends (two saves never both pass the version check).</summary>
    Task TravarAsync(CancellationToken cancellationToken);

    Task InserirAsync(VersaoDeParametros versao, CancellationToken cancellationToken);
}

/// <summary>Audit actions of the global parameters. Stable names (<c>audit.catalog.txt</c> is append-only).</summary>
[AuditCatalog]
public static class ConfiguracaoDaPlataformaAuditActions
{
    public const string Salvar = "configuracao-plataforma:salvar";
    public const string Restaurar = "configuracao-plataforma:restaurar";
}

/// <summary>The one JSON shape of the document, for the storage and the audit.</summary>
public static class ParametrosJson
{
    public static JsonSerializerOptions Opcoes { get; } = new(JsonSerializerDefaults.Web);

    public static string Serializar(ParametrosDaPlataforma parametros) => JsonSerializer.Serialize(parametros, Opcoes);

    public static ParametrosDaPlataforma Ler(string json) => JsonSerializer.Deserialize<ParametrosDaPlataforma>(json, Opcoes) ?? throw new InvalidOperationException("The stored parameters are empty.");

    public static JsonObject ParaNo(ParametrosDaPlataforma parametros) => JsonSerializer.SerializeToNode(parametros, Opcoes)!.AsObject();
}
