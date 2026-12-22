using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The door to the PLATFORM tables of the Control Tower (migration 0350: <c>plataforma_*</c>, no <c>organizacao_id</c>, no RLS). It connects with the platform role
/// (<c>flow4tech_plataforma</c>, <c>PLATFORM_DATABASE_URL</c>), never with the application credential, which has no privilege on those tables. It sets no organization context and
/// reaches no tenant table (the platform role does not inherit the application role). The data source is created on first use, so a host without the credential still starts.
/// </summary>
public sealed class PlatformDatabase(Func<string?> connectionString) : IDisposable
{
    private readonly Lazy<NpgsqlDataSource> _source = new(
        () => NpgsqlDataSource.Create(DatabasePool.Cap(
            connectionString() ?? throw new InvalidOperationException("No platform database credential configured (PLATFORM_DATABASE_URL or ConnectionStrings__Platform)."),
            null)),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>True when the platform credential is configured on this host.</summary>
    public bool Configured => connectionString() is not null;

    /// <summary>The credential's data source, for the cross-organization door (<see cref="CrossTenantDatabase"/>).</summary>
    internal NpgsqlDataSource Source => _source.Value;

    public async Task<PlatformTransaction> BeginAsync(CancellationToken cancellationToken = default)
    {
        var connection = await _source.Value.OpenConnectionAsync(cancellationToken);
        try
        {
            return new PlatformTransaction(connection, await connection.BeginTransactionAsync(cancellationToken));
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public void Dispose()
    {
        if (_source.IsValueCreated)
        {
            _source.Value.Dispose();
        }
    }
}

/// <summary>A transaction on the platform role. Disposing without commit rolls back.</summary>
public sealed class PlatformTransaction : IAsyncDisposable
{
    internal PlatformTransaction(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        Connection = connection;
        Transaction = transaction;
    }

    internal NpgsqlConnection Connection { get; }

    internal NpgsqlTransaction Transaction { get; }

    public Task CommitAsync(CancellationToken cancellationToken = default) => Transaction.CommitAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Transaction.DisposeAsync();
        await Connection.DisposeAsync();
    }
}

/// <summary>Base class of the EF Core contexts over the platform tables: constructible only from a <see cref="PlatformTransaction"/>, which joins its connection and transaction.</summary>
public abstract class PlatformDbContext : DbContext
{
    private readonly PlatformTransaction _transaction;

    protected PlatformDbContext(PlatformTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        _transaction = transaction;
        Database.UseTransaction(transaction.Transaction);
    }

    protected sealed override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.UseNpgsql(_transaction.Connection);
    }
}

/// <summary>
/// The unit of work of the platform: ONE transaction published as the ambient one for the code inside <c>work</c> (like <see cref="TenantUnitOfWork"/>), so the administrator's change and
/// its audit record commit or roll back together. A nested call joins; a failure inside rolls everything back. No parallel work inside one unit (one connection).
/// </summary>
public sealed class PlatformUnitOfWork(PlatformDatabase database)
{
    private static readonly AsyncLocal<Active?> Ambient = new();

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (Ambient.Value is { Closed: false } open)
        {
            try
            {
                return await work(cancellationToken);
            }
            catch
            {
                open.Faulted = true;
                throw;
            }
        }

        await using var transaction = await database.BeginAsync(cancellationToken);
        var scope = new Active(transaction);
        Ambient.Value = scope;
        try
        {
            var result = await work(cancellationToken);
            if (scope.Faulted)
            {
                throw new InvalidOperationException("A nested unit of work failed and its exception was swallowed; the whole unit of work is rolled back.");
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            scope.Closed = true;
            Ambient.Value = null;
        }
    }

    /// <summary>True while a unit of work is open in the current flow.</summary>
    public static bool InProgress => Ambient.Value is { Closed: false };

    /// <summary>The transaction of the unit of work in progress. Throws outside one: platform writes never get a transaction of their own.</summary>
    public static PlatformTransaction Require() =>
        Ambient.Value is { Closed: false } open
            ? open.Transaction
            : throw new InvalidOperationException("No platform unit of work in progress: wrap the operation in PlatformUnitOfWork.ExecuteAsync.");

    private sealed class Active(PlatformTransaction transaction)
    {
        public PlatformTransaction Transaction { get; } = transaction;

        public bool Faulted { get; set; }

        public bool Closed { get; set; }
    }
}

public static class PlatformDataServices
{
    /// <summary>Registers the platform door. <paramref name="connectionString"/> is read lazily, the first time the platform tables are touched.</summary>
    public static IServiceCollection AddPlatformData(this IServiceCollection services, Func<IServiceProvider, string?> connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(connectionString);
        services.AddSingleton(provider => new PlatformDatabase(() => connectionString(provider)));
        services.AddSingleton<PlatformUnitOfWork>();
        return services;
    }
}
