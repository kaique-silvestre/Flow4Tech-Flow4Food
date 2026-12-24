using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>One unit of the person who owns a live iCal subscription.</summary>
public sealed record IcalSubscriber(Guid OrganizationId, Guid UserId, Guid SubscriptionId, Guid UnitId);

/// <summary>
/// Pre-session lookup of the public iCal feed (F4-0312): a connection WITHOUT an organization context that can only call the SECURITY DEFINER function of migration 0500 (token hash in, ids out;
/// nothing for a wrong, revoked, deactivated or suspended case) and always rolls back.
/// </summary>
public sealed class IcalSubscriptionsDatabase(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<IcalSubscriber>> LocateAsync(byte[] tokenHash, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var result = new List<IcalSubscriber>();
        await using (var command = new NpgsqlCommand("SELECT o_organizacao_id, o_usuario_id, o_assinatura_id, o_unidade_id FROM calendario_ical_localizar(@h)", connection, transaction))
        {
            command.Parameters.AddWithValue("h", tokenHash);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(new IcalSubscriber(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3)));
            }
        }

        await transaction.RollbackAsync(cancellationToken);
        return result;
    }
}
