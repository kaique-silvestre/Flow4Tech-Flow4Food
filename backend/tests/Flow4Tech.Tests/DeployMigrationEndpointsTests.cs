using System.Net;
using Flow4Tech.Infrastructure.Migrator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>Deploy order end to end on a real database: migrate with the owner credential, then the API serves readiness with the restricted one.</summary>
[Collection(PapeisDoClusterDefinicao.Nome)]
public sealed class DeployMigrationEndpointsTests : IAsyncLifetime
{
    private readonly BancoDeTeste _postgres = BancoMigrado.Novo();

    public Task InitializeAsync() => _postgres.StartVazioAsync();

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task Api_readiness_works_with_the_app_credential_after_the_migrator_ran_with_the_owner_credential()
    {
        var owner = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var app = new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = "flow4tech_app", Password = "app-secret-for-test" };

        // A fresh environment has no app login: the shared server already gave it one (the template), so this test takes it away. It runs alone in the cluster-roles collection and the migrator below gives it back.
        await using (var admin = NpgsqlDataSource.Create(owner.ConnectionString))
        await using (var nologin = admin.CreateCommand("ALTER ROLE flow4tech_app NOLOGIN PASSWORD NULL"))
        {
            await nologin.ExecuteNonQueryAsync();
        }

        // Before the migrator the app credential does not work: the API reports not ready.
        await using (var beforeApi = new ApiFactory(app.ConnectionString))
        {
            using var before = beforeApi.CreateClient();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await before.GetAsync(new Uri("/health/ready", UriKind.Relative))).StatusCode);
        }

        using var output = new StringWriter();
        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = app.Password,
            ["OPERATOR_DB_PASSWORD"] = BancoMigrado.OperatorPassword,
            ["PLATFORM_DB_PASSWORD"] = BancoMigrado.PlatformPassword,
            ["ConnectionStrings__Default"] = app.ConnectionString,
            ["MIGRATIONS_DIR"] = MigrationsDirectory(),
        };
        var code = await BancoMigrado.MigrarAsync(env, output);
        Assert.True(code == 0, output.ToString());
        Assert.Contains("role flow4tech_app has LOGIN and the configured password", output.ToString(), StringComparison.Ordinal);

        await using var api = new ApiFactory(app.ConnectionString);
        using var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health/ready", UriKind.Relative))).StatusCode);
    }

    private static string MigrationsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "modules.dependencies.json")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("backend root not found"), "migrations");
    }

    private sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString }));
    }
}
