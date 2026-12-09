using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Discovery for the stock warning reconciliation (F4-0203): which organizations have warning rules. Same shape as <see cref="PendingOrganizationsDatabase"/>: a connection WITHOUT an
/// organization context that can only call one SECURITY DEFINER function of migration 0085 (ids out) and always rolls back.
/// </summary>
public sealed class AlertOrganizationsDatabase(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<Guid>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var result = new List<Guid>();
        await using (var command = new NpgsqlCommand("SELECT o_organizacao_id FROM estoque_organizacoes_com_alerta()", connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(reader.GetGuid(0));
            }
        }

        await transaction.RollbackAsync(cancellationToken);
        return result;
    }
}
