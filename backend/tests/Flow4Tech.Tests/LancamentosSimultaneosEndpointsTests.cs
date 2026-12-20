using System.Net;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Infrastructure.Audit;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0265: several waiters of the SAME organization opening comandas and sending rounds at the same moment must never get a 500. Before the fix the
/// event-registry row lock (taken by the outbox trigger at the INSERT) and the audit chain lock were taken in opposite orders by different requests
/// (PostgreSQL 40P01). Through the real authenticated routes, real PostgreSQL, application credential (RLS on).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const int SimultaneousRequests = 12;
    private const int Waves = 6;

    [Fact]
    public async Task Waiters_of_one_organization_opening_and_launching_at_the_same_time_never_get_a_server_error_and_the_audit_chain_stays_valid()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = await CreateProductAsync(client, t.Dono, "CHOPP", "Chopp", 1000);
        var tokens = new[] { t.Garcom, t.Garcom2, t.Dono };
        var statuses = new List<HttpStatusCode>();
        var opened = 0;

        for (var wave = 0; wave < Waves; wave++)
        {
            var open = await Simultaneously(i => SendAsync(client, HttpMethod.Post, "/comandas", tokens[i % tokens.Length], new { }));
            statuses.AddRange(open.Select(r => r.Status));
            var comandas = open.Where(r => r.Status == HttpStatusCode.Created).Select(r => r.Body).ToList();
            opened += comandas.Count;

            var versions = comandas.Select(b => System.Text.Json.JsonDocument.Parse(b).RootElement).Select(e => (Id: e.GetProperty("id").GetGuid(), Versao: e.GetProperty("versao").GetInt32())).ToList();
            var launched = await Simultaneously(i =>
            {
                var (id, versao) = versions[i % Math.Max(1, versions.Count)];
                return LaunchAsync(client, tokens[i % tokens.Length], id, versao, produto.Id);
            });
            statuses.AddRange(launched.Select(r => r.Status));
        }

        Assert.DoesNotContain(statuses, s => (int)s >= 500);
        Assert.True(opened >= Waves * SimultaneousRequests, $"only {opened} comandas opened of {Waves * SimultaneousRequests}");

        var verification = await api.Services.GetRequiredService<AuditChainVerifier>().VerifyAsync(new OrganizationContext(OrgA, UnitA));
        Assert.True(verification.IsValid, string.Join(", ", verification.Violations));
        Assert.True(verification.Records >= opened);
    }

    /// <summary>
    /// Controlled interleaving (not luck): a unit of work that writes an event BEFORE its audit record (what the stock alert does inside a round) is held
    /// between the two while POST /comandas (audit, then event) runs. Before the fix the first holds the event-registry row and waits for the audit lock,
    /// the second holds the audit lock and waits for the registry row: PostgreSQL answers 40P01 to one of them.
    /// </summary>
    [Fact]
    public async Task A_unit_that_writes_its_event_before_its_audit_does_not_deadlock_with_the_opening_of_a_comanda()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var org = new OrganizationContext(OrgA, UnitA);
        var request = new FakeRequest(DonoA, org);
        var unitOfWork = api.Services.GetRequiredService<IUnitOfWork>();
        var eventos = api.Services.GetRequiredService<IEventosDeComandas>();
        var audit = api.Services.GetRequiredService<IAuditLog>();

        var eventWritten = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceedToAudit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var other = unitOfWork.ExecuteAsync(org, async ct =>
        {
            await eventos.PublicarAsync(org, new ComandaAberta(Guid.CreateVersion7(), Guid.CreateVersion7(), UnitA, 99, "x", null, DonoA), ct);
            eventWritten.SetResult();
            await proceedToAudit.Task;
            await audit.RecordAsync(request, new AuditEntry { Action = ComandasAuditActions.AbrirComanda, ObjectType = "comanda", ObjectId = Guid.CreateVersion7().ToString("D") }, ct);
        });
        await eventWritten.Task;

        var opening = Task.Run(async () =>
        {
            using var answer = await SendAsync(client, HttpMethod.Post, "/comandas", t.Garcom, new { });
            return answer.StatusCode;
        });
        await WaitForALockWaitAsync(TimeSpan.FromSeconds(8));
        proceedToAudit.SetResult();

        var status = await opening;
        Exception? failure = null;
        try
        {
            await other;
        }
        catch (PostgresException ex)
        {
            failure = ex;
        }

        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Null(failure);
    }

    /// <summary>Waits until some session waits on a lock (the opening reached its event write), or gives up: after the fix nothing waits, and that is the point.</summary>
    private async Task WaitForALockWaitAsync(TimeSpan limit)
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        var until = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < until)
        {
            await using var command = source.CreateCommand("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND datname = current_database()");
            if ((long)(await command.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(50);
        }
    }

    private static async Task<List<(HttpStatusCode Status, string Body)>> Simultaneously(Func<int, Task<HttpResponseMessage>> request)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = Enumerable.Range(0, SimultaneousRequests).Select(async i =>
        {
            await gate.Task;
            using var response = await request(i);
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }).ToList();
        gate.SetResult();
        return [.. await Task.WhenAll(calls)];
    }
}
