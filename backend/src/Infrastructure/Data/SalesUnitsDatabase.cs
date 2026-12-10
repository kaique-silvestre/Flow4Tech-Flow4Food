using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Discovery for the daily summary job (F4-0236): which units ever sold. Same shape as <see cref="AlertOrganizationsDatabase"/>: a connection WITHOUT an organization context that can only call one
/// SECURITY DEFINER function of migration 0260 (ids out, refuses to run inside a context) and always rolls back.
/// </summary>
public sealed class SalesUnitsDatabase(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<Kernel.OrganizationContext>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var result = new List<Kernel.OrganizationContext>();
        await using (var command = new NpgsqlCommand("SELECT o_organizacao_id, o_unidade_id FROM resumo_do_dia_unidades_com_vendas()", connection, transaction))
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
