using System.Globalization;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Tests;

/// <summary>Runs only with CARGA=1: it is a measurement, not a gate (it reports p95 against the targets and never fails on a slow machine).</summary>
public sealed class CargaFactAttribute : FactAttribute
{
    public CargaFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CARGA") != "1")
        {
            Skip = "set CARGA=1 to measure (see CargaSimuladaIntegrationTests)";
        }
    }
}

/// <summary>
/// F4-0157: simulated load of the dining room against the real host as a process (Kestrel on loopback, application credential, RLS on) and a throwaway PostgreSQL container; two organizations work at the same time.
/// The small run is a gate (no error, every change heard by the live stream, nothing from another organization, shifts closed with no difference); the measured run is on demand:
/// <c>CARGA=1 CARGA_OUT=/tmp/carga.md dotnet test backend/tests/Flow4Tech.Tests/Flow4Tech.Tests.csproj -c Release --filter "FullyQualifiedName~CargaSimuladaIntegrationTests.Medicao"</c>.
/// Size: CARGA_GARCONS (20), CARGA_CAIXAS (4), CARGA_COMANDAS (1500), CARGA_GARCONS_B (5), CARGA_CAIXAS_B (2), CARGA_COMANDAS_B (200), CARGA_RODADAS (3), CARGA_PAUSA_MS (0, the pause between two actions of a person), CARGA_POOL (unset: the API keeps the driver's default connection pool).
/// </summary>
public sealed class CargaSimuladaIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task A_small_peak_closes_every_comanda_without_errors_is_heard_live_by_its_own_organization_only_and_balances_every_shift()
    {
        var perfil = new PerfilDeCarga(new CasaDeCarga(Garcons: 4, Caixas: 2, Comandas: 12), new CasaDeCarga(Garcons: 2, Caixas: 1, Comandas: 4), Rodadas: 2, Pausa: TimeSpan.Zero);

        var resultado = await new CargaSimulada(_postgres.GetConnectionString()).ExecutarAsync(perfil);

        Assert.Empty(resultado.Falhas);
        Assert.Equal(16, resultado.ComandasFechadas);
        // Per comanda: opening, two rounds, payment, closing.
        Assert.Equal(16 * 5, resultado.Escritas);
        Assert.Equal(0, resultado.EscritasNaoOuvidas);
        Assert.Equal(0, resultado.ComandasDeOutraOrganizacao);
        Assert.Equal(3, resultado.TurnosFechadosSemDiferenca);
        Assert.Equal(0, resultado.ErrosNoLogDaApi);
    }

    [CargaFact]
    public async Task Medicao_de_carga()
    {
        static int Inteiro(string nome, int padrao) =>
            Environment.GetEnvironmentVariable(nome) is { Length: > 0 } valor ? int.Parse(valor, CultureInfo.InvariantCulture) : padrao;

        var perfil = new PerfilDeCarga(
            new CasaDeCarga(Inteiro("CARGA_GARCONS", 20), Inteiro("CARGA_CAIXAS", 4), Inteiro("CARGA_COMANDAS", 1500)),
            new CasaDeCarga(Inteiro("CARGA_GARCONS_B", 5), Inteiro("CARGA_CAIXAS_B", 2), Inteiro("CARGA_COMANDAS_B", 200)),
            Inteiro("CARGA_RODADAS", 3),
            TimeSpan.FromMilliseconds(Inteiro("CARGA_PAUSA_MS", 0)),
            Inteiro("CARGA_POOL", 0) is > 0 and var pool ? pool : null);

        var resultado = await new CargaSimulada(_postgres.GetConnectionString()).ExecutarAsync(perfil);

        if (Environment.GetEnvironmentVariable("CARGA_OUT") is { Length: > 0 } saida)
        {
            await File.AppendAllTextAsync(saida, resultado.Relatorio + Environment.NewLine);
        }

        Console.WriteLine(resultado.Relatorio);
        // The measurement is only worth recording when the run was correct; latency itself is reported, never asserted.
        Assert.Empty(resultado.Falhas);
        Assert.Equal(0, resultado.ComandasDeOutraOrganizacao);
    }
}
