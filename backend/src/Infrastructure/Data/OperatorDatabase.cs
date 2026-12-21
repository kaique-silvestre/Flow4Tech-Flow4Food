using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The operator-role credential (<c>flow4tech_operador</c>, <see cref="OperatorRole"/>) inside the web host, for the ONE caller that needs it: the Control Tower acting on an organization (create it, edit it,
/// suspend it, create a unit). Everything else in the process keeps the application credential. <see cref="RunAsync{T}"/> makes <see cref="TenantDatabase"/> and <see cref="PlatformRegistryDatabase"/> open their
/// connections with this credential for the work inside it and nowhere else (an <see cref="AsyncLocal{T}"/> that follows the awaits of that work only); the RLS context is still set per unit of work as always.
/// The data source is created on first use and is absent when <c>OPERATOR_DATABASE_URL</c> is not configured, so a host without it still starts and the Control Tower refuses those acts.
/// </summary>
public sealed class OperatorDatabase(Func<string?> connectionString) : IDisposable
{
    private static readonly AsyncLocal<NpgsqlDataSource?> Ambient = new();

    private readonly Lazy<NpgsqlDataSource?> _source = new(
        () => connectionString() is { Length: > 0 } text ? NpgsqlDataSource.Create(DatabasePool.Cap(text, null)) : null,
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The data source of the work in progress inside <see cref="RunAsync{T}"/>, or null outside it.</summary>
    internal static NpgsqlDataSource? Current => Ambient.Value;

    /// <summary>True when a credential is configured.</summary>
    public bool Configured => _source.Value is not null;

    /// <summary>Runs <paramref name="work"/> with the operator credential as the one tenant data and the platform registry use.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var source = _source.Value ?? throw new InvalidOperationException("No operator database credential configured (OPERATOR_DATABASE_URL or ConnectionStrings__Operator).");
        var previous = Ambient.Value;
        Ambient.Value = source;
        try
        {
            return await work();
        }
        finally
        {
            Ambient.Value = previous;
        }
    }

    /// <summary>An open connection with the operator credential, outside any organization context (for the one function that visits every organization under its own context).</summary>
    public async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken = default) =>
        await (_source.Value ?? throw new InvalidOperationException("No operator database credential configured (OPERATOR_DATABASE_URL or ConnectionStrings__Operator).")).OpenConnectionAsync(cancellationToken);

    /// <summary>
    /// Every organization (or the one named) with its counts, from <c>plataforma_resumo_das_organizacoes</c> (migration 0360): the function visits each organization under its OWN context, so the RLS is
    /// never switched off. Operator credential only; no organization context is open on this connection.
    /// </summary>
    public async Task<IReadOnlyList<ResumoDeOrganizacaoLinha>> ResumosAsync(Guid? organizacaoId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT * FROM plataforma_resumo_das_organizacoes(@id)", connection);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = organizacaoId is { } id ? id : DBNull.Value });
        var linhas = new List<ResumoDeOrganizacaoLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new ResumoDeOrganizacaoLinha(
                reader.GetGuid(0),
                reader.GetString(1),
                await TextoAsync(reader, 2, cancellationToken),
                await TextoAsync(reader, 3, cancellationToken),
                await TextoAsync(reader, 4, cancellationToken),
                await InstanteAsync(reader, 5, cancellationToken),
                await TextoAsync(reader, 6, cancellationToken),
                await InstanteAsync(reader, 7, cancellationToken),
                await reader.IsDBNullAsync(8, cancellationToken) ? null : reader.GetInt32(8),
                reader.GetInt32(9),
                reader.GetInt32(10),
                await InstanteAsync(reader, 11, cancellationToken),
                await TextoAsync(reader, 12, cancellationToken),
                await TextoAsync(reader, 13, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(14, cancellationToken)));
        }

        return linhas;
    }

    private static async Task<string?> TextoAsync(NpgsqlDataReader reader, int coluna, CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(coluna, cancellationToken) ? null : reader.GetString(coluna);

    private static async Task<DateTimeOffset?> InstanteAsync(NpgsqlDataReader reader, int coluna, CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(coluna, cancellationToken) ? null : await reader.GetFieldValueAsync<DateTimeOffset>(coluna, cancellationToken);

    public void Dispose()
    {
        if (_source.IsValueCreated)
        {
            _source.Value?.Dispose();
        }
    }
}

/// <summary>One row of <c>plataforma_resumo_das_organizacoes</c>: an organization with the counts the platform screens show.</summary>
public sealed record ResumoDeOrganizacaoLinha(
    Guid Id,
    string Nome,
    string? Documento,
    string? ContatoEmail,
    string? ContatoTelefone,
    DateTimeOffset? SuspensaEm,
    string? SuspensaoMotivo,
    DateTimeOffset? EncerradaEm,
    int? LimiteUnidades,
    int Unidades,
    int Usuarios,
    DateTimeOffset? UltimoAcesso,
    string? DonoNome,
    string? DonoEmail,
    DateTimeOffset CriadaEm);
