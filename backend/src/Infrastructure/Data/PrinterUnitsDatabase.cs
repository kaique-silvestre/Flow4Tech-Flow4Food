using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Discovery for the round that looks for kitchen papers nobody confirmed (F4-0331): which units have a printer. Same shape as <see cref="SalesUnitsDatabase"/>: a connection WITHOUT an organization context
/// that can only call one SECURITY DEFINER function of migration 0780 (ids out, refuses to run inside a context) and always rolls back.
/// </summary>
public sealed class PrinterUnitsDatabase(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<Kernel.OrganizationContext>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var result = new List<Kernel.OrganizationContext>();
        await using (var command = new NpgsqlCommand("SELECT o_organizacao_id, o_unidade_id FROM impressao_unidades_com_impressora()", connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(new Kernel.OrganizationContext(reader.GetGuid(0), reader.GetGuid(1)));
            }
        }

        await transaction.RollbackAsync(cancellationToken);
        return result;
    }
}
