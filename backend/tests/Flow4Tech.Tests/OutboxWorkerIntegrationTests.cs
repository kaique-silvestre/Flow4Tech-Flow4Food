using Flow4Tech.Identidade.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Infrastructure.Migrator;
using Flow4Tech.Infrastructure.Outbox;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0216: the real host delivers the outbox on its own, with the restricted application credential: the backlog of two organizations is drained, each
/// consumer sees its own organization only (RLS), rows are marked and never deleted. The superuser only seeds and reads the outcome.
/// </summary>
public sealed class OutboxWorkerIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = PostgresDeTeste.Builder().Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task The_host_delivers_the_backlog_of_every_organization_and_keeps_the_rows()
    {
        var app = await MigrateAsync();
        await using var admin = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await SeedOrganizationAsync(admin, "a@bar-a.test");
        await SeedOrganizationAsync(admin, "b@bar-b.test");

        await using var api = new ApiFactory(app);
        _ = api.Services;
        var sent = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>();

        await WaitAsync(async () => await CountAsync(admin, "SELECT count(*) FROM outbox_organizacoes_pendentes") == 0);

        Assert.Equal(4L, await CountAsync(admin, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NOT NULL AND falhou_em IS NULL AND tentativas = 0"));
        Assert.Equal(4L, await CountAsync(admin, "SELECT count(*) FROM outbox_eventos"));
        // One e-mail consumer on the alert and one read-model projection on 'comanda.aberta', per organization.
        Assert.Equal(4L, await CountAsync(admin, "SELECT count(*) FROM outbox_consumos"));
        Assert.Equal(["a@bar-a.test", "b@bar-b.test"], sent.Enviadas.Select(m => m.Para).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_interval_of_zero_leaves_the_worker_off()
    {
        var app = await MigrateAsync();
        await using var admin = NpgsqlDataSource.Create(_postgres.GetConnectionString());
        await SeedOrganizationAsync(admin, "a@bar-a.test");

        await using var api = new ApiFactory(app, "0");
        _ = api.Services;
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Equal(2L, await CountAsync(admin, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL"));
    }

    private async Task<string> MigrateAsync()
    {
        var owner = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var app = new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = "flow4tech_app", Password = "app-secret-for-test" };
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "modules.dependencies.json")))
        {
            directory = directory.Parent;
        }

        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = app.Password,
            ["ConnectionStrings__Default"] = app.ConnectionString,
            ["MIGRATIONS_DIR"] = Path.Combine(directory.FullName, "migrations"),
        };
        using var output = new StringWriter();
        var code = await MigratorHost.RunAsync(name => env.GetValueOrDefault(name), output, CancellationToken.None);
        Assert.True(code == 0, output.ToString());
        return app.ConnectionString;
    }

    /// <summary>One organization with an account and two pending events: one with a consumer (password changed) and one without.</summary>
    private static async Task SeedOrganizationAsync(NpgsqlDataSource admin, string email)
    {
        var (organization, account, alert) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var payload = System.Text.Json.JsonSerializer.Serialize(new SenhaTrocada(alert, organization, account, DateTimeOffset.UnixEpoch));
        await using var connection = await admin.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // The trigger of the pending registry requires the organization context of the event it registers.
        await using var command = new NpgsqlCommand(
            $"""
            SELECT set_config('app.organizacao_id', '{organization}', true);
            INSERT INTO organizacoes (id, nome) VALUES ('{organization}', 'Bar');
            INSERT INTO contas (id, organizacao_id, tipo, nome, email, criada_em) VALUES ('{account}', '{organization}', 'email', 'Pessoa', '{email}', now());
            INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em) VALUES
              ('{alert}', '{organization}', '{SenhaTrocada.Type}', '{payload}', now()),
              ('{Guid.CreateVersion7()}', '{organization}', 'comanda.aberta', '{"{}"}', now());
            """,
            connection,
            transaction);
        await command.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private static async Task<long> CountAsync(NpgsqlDataSource admin, string sql)
    {
        await using var command = admin.CreateCommand(sql);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task WaitAsync(Func<Task<bool>> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await done())
        {
            await Task.Delay(200, timeout.Token);
        }
    }

    private sealed class ApiFactory(string connectionString, string seconds = "1") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["Flow4Tech:Outbox:IntervaloSegundos"] = seconds,
            }));
        }
    }
}
