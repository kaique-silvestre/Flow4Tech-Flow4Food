using System.Collections.Concurrent;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Isolation.Tests;

/// <summary>
/// The one way a test gets PostgreSQL (linked into every test project that uses one). F4-0293: ONE container per test process, started on first use and shared by every class (xUnit runs classes in parallel);
/// each class gets its own database on it, cloned from a template that was migrated once (<c>CREATE DATABASE ... TEMPLATE</c>), so classes still never see each other's data. Roles are cluster-wide:
/// the migration creates them once, in the template; privileges and RLS are per database and travel with the clone. The container runs with durability off (<c>fsync</c>, <c>synchronous_commit</c>,
/// <c>full_page_writes</c>): it is thrown away at the end of the run. The port is published on 127.0.0.1 ONLY. Published on all interfaces, as Testcontainers does by default, Docker Desktop on macOS can pick
/// a port that another process already listens on at 127.0.0.1; the more specific listener answers the tests in place of the database ("unknown response H for SSLRequest" when it speaks HTTP) and whichever
/// test drew that port fails (F4-0123). Assumes a local Docker daemon.
/// </summary>
internal static class PostgresDeTeste
{
    private static readonly Lazy<Task<ServidorDeTeste>> Servidor = new(ServidorDeTeste.IniciarAsync);

    public static PostgreSqlBuilder Builder() => new PostgreSqlBuilder("postgres:17-alpine")
        // The whole run shares one server and test classes run in parallel; each test environment opens several pools. The default max_connections (100) is exhausted (53300).
        .WithCommand("-c", "max_connections=600", "-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off")
        .WithCreateParameterModifier(parameters =>
        {
            var published = parameters.HostConfig?.PortBindings ?? throw new InvalidOperationException("the PostgreSQL container publishes no port");
            foreach (var binding in published.Values.SelectMany(bindings => bindings))
            {
                binding.HostIP = "127.0.0.1";
            }
        });

    private static readonly SemaphoreSlim PapeisTrava = new(1, 1);

    /// <summary>
    /// Roles are rows shared by the whole cluster: two sessions altering the same role row at once fail with "tuple concurrently updated". Every statement a test fixture runs that creates or alters a role
    /// (the migrator included) goes through this, one at a time per process. A test that CHANGES a role other classes depend on (login, membership) must also run alone, in the non-parallel collection.
    /// </summary>
    public static async Task<T> PapeisAsync<T>(Func<Task<T>> acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        await PapeisTrava.WaitAsync();
        try
        {
            return await acao();
        }
        finally
        {
            PapeisTrava.Release();
        }
    }

    /// <summary>The server of this process (started once, thread-safe).</summary>
    public static Task<ServidorDeTeste> ServidorAsync() => Servidor.Value;

    /// <summary>A database for one class. With <paramref name="preparar"/> (called once per <paramref name="chave"/> on the template, with its superuser connection string) it is a clone of that template.</summary>
    public static BancoDeTeste NovoBanco(Func<string, Task>? preparar = null, string chave = "") => new(preparar, chave);
}

/// <summary>The shared PostgreSQL container of the process plus the database bookkeeping on it.</summary>
internal sealed class ServidorDeTeste
{
    private readonly PostgreSqlContainer _container;
    private static readonly SemaphoreSlim Clonagem = new(1, 1);
    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _modelos = new();

    private ServidorDeTeste(PostgreSqlContainer container) => _container = container;

    /// <summary>Superuser on the maintenance database.</summary>
    public string ConnectionString => _container.GetConnectionString();

    public static async Task<ServidorDeTeste> IniciarAsync()
    {
        var container = PostgresDeTeste.Builder().Build();
        await container.StartAsync();
        // Ryuk reaps the container if the process dies hard; on a normal end it is disposed here.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                container.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
            {
                // Nothing to do at exit: Ryuk removes what is left.
            }
        };
        return new ServidorDeTeste(container);
    }

    public string ConnectionStringDe(string database) => new NpgsqlConnectionStringBuilder(ConnectionString) { Database = database }.ConnectionString;

    public async Task<string> CriarVazioAsync()
    {
        var nome = "t_" + Guid.NewGuid().ToString("N");
        await ExecutarAsync($"CREATE DATABASE {nome}");
        return nome;
    }

    /// <summary>The migrated template for <paramref name="chave"/>, built once by <paramref name="preparar"/>; every caller waits for the same build.</summary>
    public Task<string> ModeloAsync(string chave, Func<string, Task> preparar) =>
        _modelos.GetOrAdd(chave, key => new Lazy<Task<string>>(() => CriarModeloAsync(key, preparar))).Value;

    public async Task<string> ClonarAsync(string modelo)
    {
        var nome = "t_" + Guid.NewGuid().ToString("N");
        // CREATE DATABASE refuses a template another session is using, and two clones of the same template at once can refuse each other: one at a time (milliseconds each).
        await Clonagem.WaitAsync();
        try
        {
            await ExecutarAsync($"CREATE DATABASE {nome} TEMPLATE {modelo}");
        }
        finally
        {
            Clonagem.Release();
        }

        return nome;
    }

    public async Task RemoverAsync(string nome)
    {
        try
        {
            await ExecutarAsync($"DROP DATABASE IF EXISTS {nome} WITH (FORCE)");
        }
        catch (NpgsqlException)
        {
            // The space is reclaimed with the container; a failed drop must not fail the test that already finished.
        }
    }

    private async Task<string> CriarModeloAsync(string chave, Func<string, Task> preparar)
    {
        var nome = "modelo_" + chave;
        await ExecutarAsync($"CREATE DATABASE {nome}");
        await preparar(ConnectionStringDe(nome));
        // The preparation left idle pooled sessions on the template, and a template with sessions cannot be cloned.
        await ExecutarAsync($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{nome}' AND pid <> pg_backend_pid()");
        return nome;
    }

    private async Task ExecutarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

/// <summary>
/// One class's database on the shared server: <see cref="StartAsync"/> makes it (a clone of the migrated template, or an empty database when no template is configured), <see cref="GetConnectionString"/> is the
/// superuser connection to it, <see cref="DisposeAsync"/> drops it. Same shape the per-class container had, so fixtures read the same.
/// </summary>
internal sealed class BancoDeTeste(Func<string, Task>? preparar, string chave) : IAsyncDisposable
{
    private ServidorDeTeste? _servidor;
    private string? _nome;

    /// <summary>The template when configured, otherwise an empty database.</summary>
    public async Task StartAsync()
    {
        _servidor = await PostgresDeTeste.ServidorAsync();
        _nome = preparar is null
            ? await _servidor.CriarVazioAsync()
            : await _servidor.ClonarAsync(await _servidor.ModeloAsync(chave, preparar));
    }

    /// <summary>An EMPTY database (nothing migrated), for what tests the migration itself. It still waits for the template, so the cluster roles exist and one build creates them.</summary>
    public async Task StartVazioAsync()
    {
        _servidor = await PostgresDeTeste.ServidorAsync();
        if (preparar is not null)
        {
            _ = await _servidor.ModeloAsync(chave, preparar);
        }

        _nome = await _servidor.CriarVazioAsync();
    }

    public string GetConnectionString() => (_servidor ?? throw new InvalidOperationException("StartAsync was not called")).ConnectionStringDe(_nome!);

    /// <summary>Takes the database away under the test (the container used to be stopped): connections to it fail from now on.</summary>
    public async Task StopAsync()
    {
        if (_servidor is not null && _nome is not null)
        {
            await _servidor.RemoverAsync(_nome);
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
