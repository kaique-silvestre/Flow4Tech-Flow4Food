using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>Starts the real published host as a process, the way Railway does: PORT and DATABASE_URL injected, nothing else.</summary>
public sealed class PortBindingIntegrationTests : IAsyncLifetime
{
    private const string TokenKey = "chave-de-teste-nao-usar-em-producao-0123456789";

    private readonly BancoDeTeste _postgres = BancoMigrado.Novo();

    public Task InitializeAsync() => _postgres.StartAsync();

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task The_host_listens_on_the_injected_PORT()
    {
        var port = FreePort();
        using var process = StartHost(("PORT", port.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Flow4Tech__Tokens__AppKey", TokenKey));
        try
        {
            var response = await GetWhenUp(new Uri($"http://127.0.0.1:{port}/health/live"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task Readiness_works_from_a_railway_style_DATABASE_URL()
    {
        var b = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var databaseUrl = $"postgres://{Uri.EscapeDataString(b.Username!)}:{Uri.EscapeDataString(b.Password!)}@{b.Host}:{b.Port}/{b.Database}";
        var port = FreePort();
        using var process = StartHost(("PORT", port.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("DATABASE_URL", databaseUrl), ("Flow4Tech__Tokens__AppKey", TokenKey));
        try
        {
            var response = await GetWhenUp(new Uri($"http://127.0.0.1:{port}/health/ready"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public async Task The_production_host_does_not_start_without_the_token_signing_key_and_names_the_setting_not_a_value()
    {
        using var process = StartHost(("PORT", FreePort().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("Flow4Tech:Tokens:AppKey", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_DATABASE_URL_stops_the_host_without_echoing_the_secret()
    {
        using var process = StartHost(("PORT", FreePort().ToString(System.Globalization.CultureInfo.InvariantCulture)), ("DATABASE_URL", "postgres://user:TOPSECRET@:notaport/db"));
        var output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("The database URL is invalid", output, StringComparison.Ordinal);
        Assert.DoesNotContain("TOPSECRET", output, StringComparison.Ordinal);
    }

    /// <summary>The real process, because the host answers with a message and exit code 2 (F4-0267), which an in-process host cannot show.</summary>
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Outside_development_and_testing_the_host_does_not_boot_without_the_signing_key(string environment)
    {
        using var process = StartHost(("ASPNETCORE_ENVIRONMENT", environment), ("PORT", "18474"), ("Flow4Tech__Tokens__AppKey", string.Empty));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);

            Assert.Equal(2, process.ExitCode);
            Assert.Contains("Flow4Tech:Tokens:AppKey is required", await error, StringComparison.Ordinal);
            Assert.DoesNotContain("Now listening", await output, StringComparison.Ordinal);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    /// <summary>F4-0384: with the rest on, every background round (here each one every second) leaves the database alone until somebody uses the system; a health probe is not a use.</summary>
    [Fact]
    public async Task A_resting_host_does_not_touch_the_database_until_the_first_request()
    {
        var database = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { ApplicationName = "api-em-repouso" }.ConnectionString;
        var port = FreePort();
        string[] rounds =
        [
            "Outbox__IntervaloSegundos", "Relatorios__ResumoDoDiaSegundos", "Relatorios__AgregadosSegundos", "Relatorios__PacoteDoContadorSegundos", "Estoque__ReconciliacaoSegundos",
            "Financeiro__VencimentosSegundos", "Calendario__LembretesSegundos", "Assistente__LimpezaSegundos", "Cozinha__ImpressaoSegundos", "Plataforma__AssinaturaRotinaSegundos", "Plataforma__AvisoDeArquivamentoSegundos",
        ];
        using var process = StartHost(
        [
            ("PORT", port.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("ConnectionStrings__Default", database), ("Flow4Tech__Tokens__AppKey", TokenKey), ("Flow4Tech__Banco__RepousoMinutos", "5"),
            .. rounds.Select(round => ($"Flow4Tech__{round}", "1")),
        ]);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await GetWhenUp(new Uri($"http://127.0.0.1:{port}/health/live"))).StatusCode);
            await Task.Delay(TimeSpan.FromSeconds(4));
            Assert.Equal(0, await ConnectionsAsync());

            using var http = new HttpClient();
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(new Uri($"http://127.0.0.1:{port}/version"))).StatusCode);
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.NotEqual(0, await ConnectionsAsync());
        }
        finally
        {
            process.Kill(entireProcessTree: true);
        }
    }

    private async Task<long> ConnectionsAsync()
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE application_name = 'api-em-repouso'", connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static Process StartHost(params (string Name, string Value)[] environment)
    {
        var start = new ProcessStartInfo("dotnet", $"\"{Path.Combine(AppContext.BaseDirectory, "Flow4Tech.Api.dll")}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("DOTNET_URLS", StringComparison.OrdinalIgnoreCase) || k is "PORT" or "DATABASE_URL" || k.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        return Process.Start(start)!;
    }

    private static async Task<HttpResponseMessage> GetWhenUp(Uri uri)
    {
        using var http = new HttpClient();
        for (var attempt = 0; attempt < 80; attempt++)
        {
            try
            {
                return await http.GetAsync(uri);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(250);
            }
        }

        throw new TimeoutException("host did not start listening");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
