using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// The units that have conversations with the AI assistant (migration 1000): ids only, read outside any organization context through a SECURITY DEFINER function. Whoever visits one opens its own context
/// (<see cref="TenantDatabase"/>).
/// </summary>
public sealed class AssistantUnitsDatabase(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<Kernel.OrganizationContext>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var command = dataSource.CreateCommand("SELECT o_organizacao_id, o_unidade_id FROM assistente_unidades_com_conversas()");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var result = new List<Kernel.OrganizationContext>();
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new Kernel.OrganizationContext(reader.GetGuid(0), reader.GetGuid(1)));
        }

        return result;
    }
}
