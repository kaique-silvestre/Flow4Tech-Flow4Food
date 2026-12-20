using System.Net;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0266: controlled interleaving of two units of work of one organization (ADR-003, "Lock order"). The test holds a business lock, waits until PostgreSQL itself reports that the request under test is
/// blocked, and only then takes the audit chain lock. A request that had audited before asking for the business lock closes a cycle there, and PostgreSQL answers 40P01 to one of the two.
/// </summary>
internal static class IntercalacaoDeTravas
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(20);

    /// <summary>Runs <paramref name="rival"/> while <paramref name="travar"/> is held, then audits in the holding unit and commits. Returns the answer of the rival; a deadlock on the holder's side throws.</summary>
    public static async Task<T> AuditarComRivalEsperandoAsync<T>(IServiceProvider services, string connection, OrganizationContext org, string travar, Func<Task<T>> rival)
    {
        Task<T>? emCurso = null;
        await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            org,
            async ct =>
            {
                Assert.True(await ExecutarAsync(TenantUnitOfWork.Require(org.OrganizationId), travar) > 0, "the lock statement found no row");
                using (ExecutionContext.SuppressFlow())
                {
                    emCurso = Task.Run(rival, ct); // its own flow: it must not join the unit of work held here
                }

                await EsperarBloqueadosAsync(connection, 1);
                await services.GetRequiredService<IAuditLog>().RecordAsync(org, Registro(), ct);
            });
        return await emCurso!;
    }

    /// <summary>Runs a SELECT ... FOR UPDATE and returns how many rows it locked.</summary>
    public static async Task<int> ExecutarAsync(TenantTransaction tx, string sql)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var linhas = 0;
        while (await reader.ReadAsync())
        {
            linhas++;
        }

        return linhas;
    }

    /// <summary>Waits until at least <paramref name="quantos"/> sessions of this database are blocked by another one; fails the test when that never happens (the interleaving was not reached).</summary>
    public static async Task EsperarBloqueadosAsync(string connection, int quantos)
    {
        await using var source = NpgsqlDataSource.Create(connection);
        var ate = DateTime.UtcNow + Limite;
        while (DateTime.UtcNow < ate)
        {
            await using var command = source.CreateCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND cardinality(pg_blocking_pids(pid)) > 0");
            if ((long)(await command.ExecuteScalarAsync())! >= quantos)
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail($"fewer than {quantos} sessions blocked: the interleaving was not reached");
    }

    public static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.StatusCode;
    }

    private static AuditEntry Registro() => new() { Action = PlatformAuditActions.SessaoTrocarUnidade, ObjectType = "teste", ObjectId = Guid.CreateVersion7().ToString("D") };
}
