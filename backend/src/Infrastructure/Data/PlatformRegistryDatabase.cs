using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The platform registry of the operator console (migration 0270, table <c>operacao_organizacoes</c>): one row per organization and, for those created by the console, the
/// operator-chosen idempotency key. The table has no RLS and no privilege for the application role, so only the console credential (<see cref="OperatorRole"/>) and the platform role (migration 0361, in the web host through <see cref="CrossTenantDatabase.RunAsync{T}"/>) can use this class;
/// the web application gets a permission error. Ids and keys only.
/// </summary>
public sealed class PlatformRegistryDatabase(NpgsqlDataSource dataSource)
{
    /// <summary>
    /// Reserves <paramref name="key"/> for <paramref name="candidateId"/>. The first call wins and returns <c>(candidateId, true)</c>; any later call with the same key returns
    /// the reserved id and <c>false</c>, so repeating a creation never makes a second organization.
    /// </summary>
    public async Task<(Guid OrganizationId, bool Reserved)> ReserveAsync(string key, Guid candidateId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        await using var connection = await (CrossTenantDatabase.Current ?? dataSource).OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var insert = new NpgsqlCommand(
            "INSERT INTO operacao_organizacoes (organizacao_id, chave) VALUES (@id, @key) ON CONFLICT (chave) DO NOTHING RETURNING organizacao_id",
            connection,
            transaction);
        insert.Parameters.AddWithValue("id", candidateId);
        insert.Parameters.AddWithValue("key", key);
        var inserted = await insert.ExecuteScalarAsync(cancellationToken);
        if (inserted is Guid)
        {
            await transaction.CommitAsync(cancellationToken);
            return (candidateId, true);
        }

        await using var select = new NpgsqlCommand("SELECT organizacao_id FROM operacao_organizacoes WHERE chave = @key", connection, transaction);
        select.Parameters.AddWithValue("key", key);
        var existing = (Guid)(await select.ExecuteScalarAsync(cancellationToken))!;
        await transaction.RollbackAsync(cancellationToken);
        return (existing, false);
    }

    /// <summary>Every organization of the platform, by id.</summary>
    public async Task<IReadOnlyList<Guid>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await (CrossTenantDatabase.Current ?? dataSource).OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT organizacao_id FROM operacao_organizacoes ORDER BY organizacao_id", connection);
        var result = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(reader.GetGuid(0));
        }

        return result;
    }
}
