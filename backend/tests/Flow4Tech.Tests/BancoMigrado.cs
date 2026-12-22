using Flow4Tech.Infrastructure.Migrator;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// The migrated template of this test process (F4-0293): the real migrator runs ONCE, with the owner credential, giving the application login and the console login their test passwords; each class then
/// clones it. Roles are cluster-wide, so every run of the migrator in this process must use these same three passwords (a run without OPERATOR_DB_PASSWORD would take the console login away from the
/// classes that use it).
/// </summary>
internal static class BancoMigrado
{
    public const string AppPassword = "app-secret-for-test";
    public const string OperatorPassword = "operador-secret-for-test-0123456789";
    public const string PlatformPassword = "plataforma-secret-for-test-0123456789";

    public static BancoDeTeste Novo() => PostgresDeTeste.NovoBanco(AplicarAsync, "migrado");

    private static async Task AplicarAsync(string ownerConnection)
    {
        var owner = new NpgsqlConnectionStringBuilder(ownerConnection);
        var app = new NpgsqlConnectionStringBuilder(ownerConnection) { Username = "flow4tech_app", Password = AppPassword };
        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = AppPassword,
            ["OPERATOR_DB_PASSWORD"] = OperatorPassword,
            ["PLATFORM_DB_PASSWORD"] = PlatformPassword,
            ["ConnectionStrings__Default"] = app.ConnectionString,
            ["MIGRATIONS_DIR"] = SessoesEndpointsTests.MigrationsDirectory(),
        };
        using var output = new StringWriter();
        var code = await MigrarAsync(env, output);
        if (code != 0 || !output.ToString().Contains("flow4tech_plataforma has LOGIN", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("the template migration failed: " + output);
        }
    }

    /// <summary>The migrator, one run at a time in this process: it rewrites cluster-wide roles, and two runs at once fail with "tuple concurrently updated". Tests that run it again use this.</summary>
    public static Task<int> MigrarAsync(Dictionary<string, string?> env, TextWriter output) =>
        PostgresDeTeste.PapeisAsync(() => MigratorHost.RunAsync(name => env.GetValueOrDefault(name), output, CancellationToken.None));
}

/// <summary>Tests that CHANGE a cluster-wide role (login, membership) the other classes use run alone, after every parallel collection has finished (xUnit runs non-parallel collections last, one at a time).</summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class PapeisDoClusterDefinicao
{
    public const string Nome = "papeis-do-cluster";
}
