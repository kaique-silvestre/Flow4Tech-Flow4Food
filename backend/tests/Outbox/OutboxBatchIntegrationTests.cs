using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Isolation.Tests;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;
using Npgsql;
using static Flow4Tech.Isolation.Tests.TestDatabase;

namespace Flow4Tech.Outbox.Tests;

/// <summary>F4-0272: <see cref="OutboxWriter.AddManyAsync"/> is N <see cref="OutboxWriter.AddAsync"/> in one command: same rows, same registration, same delivery. Real PostgreSQL.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class OutboxBatchIntegrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_batch_stores_and_delivers_exactly_what_single_writes_do()
    {
        // The ids are the primary key, so the same events go into two databases; the clock moves at every read, as the real one does.
        await using var single = await Env.CreateAsync(postgres);
        await using var batch = await Env.CreateAsync(postgres);
        IDomainEvent[] events =
        [
            .. Enumerable.Range(0, 40).Select(i => new ItemCriado(EntityId.New().Value, EntityId.New().Value, $"n{i} \"aspas\" 'simples' {{a,b}} \\ ção\n")),
            new OutroEvento(EntityId.New().Value, 12.3400m, null, new DateTimeOffset(2026, 11, 2, 9, 30, 0, TimeSpan.FromHours(-3))),
            new ItemCriado(EntityId.New().Value, EntityId.New().Value, "last"),
        ];

        var writer = new OutboxWriter(new TickingClock());
        await using (var tx = await single.Tenant.BeginAsync(Ctx(OrgA)))
        {
            foreach (var e in events)
            {
                await writer.AddAsync(tx, Ctx(OrgA), e);
            }

            await tx.CommitAsync();
        }

        await AddManyAsync(batch, events, new TickingClock());

        var rows = await RowsAsync(single);
        Assert.Equal(events.Length, rows.Count);
        Assert.Equal(rows, await RowsAsync(batch));
        Assert.Equal([OrgA], await single.PendingIdsAsync());
        Assert.Equal([OrgA], await batch.PendingIdsAsync());

        var expected = events.OfType<ItemCriado>().Select(e => e.EventId).ToArray();
        foreach (var env in new[] { single, batch })
        {
            var consumer = new RecordingConsumer();
            await env.Sweeper(consumer).SweepAsync();
            await env.Sweeper(consumer).SweepAsync();
            Assert.Equal(expected, consumer.Deliveries);
            Assert.Equal(0, await env.PendingEventsAsync(Ctx(OrgA)));
            Assert.Empty(await env.PendingIdsAsync());
        }
    }

    [Fact]
    public async Task A_batch_is_delivered_in_the_given_order_even_when_the_clock_does_not_move()
    {
        await using var env = await Env.CreateAsync(postgres);
        var events = Enumerable.Range(0, 50).Select(i => new ItemCriado(Guid.NewGuid(), Guid.NewGuid(), $"n{i}")).ToArray();

        await AddManyAsync(env, events, env.Clock);

        var consumer = new RecordingConsumer();
        await env.Sweeper(consumer).SweepAsync();
        Assert.Equal(events.Select(e => e.EventId), consumer.Deliveries);
    }

    [Fact]
    public async Task A_batch_with_one_repeated_event_stores_nothing_and_registers_nobody()
    {
        await using var env = await Env.CreateAsync(postgres);
        var repeated = new ItemCriado(Guid.NewGuid(), Guid.NewGuid(), "twice");

        await Assert.ThrowsAsync<PostgresException>(() => AddManyAsync(env, [new ItemCriado(Guid.NewGuid(), Guid.NewGuid(), "ok"), repeated, repeated], env.Clock));
        await AddManyAsync(env, [], env.Clock);

        Assert.Equal(0, await env.AllEventsAsync(Ctx(OrgA)));
        Assert.Empty(await env.PendingIdsAsync());
    }

    [Fact]
    public async Task A_batch_for_another_organization_than_the_transaction_is_refused()
    {
        await using var env = await Env.CreateAsync(postgres);
        await using var tx = await env.Tenant.BeginAsync(Ctx(OrgA));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => env.Writer.AddManyAsync(tx, Ctx(OrgB), [new ItemCriado(Guid.NewGuid(), Guid.NewGuid(), "x")]));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private static async Task AddManyAsync(Env env, IReadOnlyList<IDomainEvent> events, IClock clock)
    {
        await using var tx = await env.Tenant.BeginAsync(Ctx(OrgA));
        await new OutboxWriter(clock).AddManyAsync(tx, Ctx(OrgA), events);
        await tx.CommitAsync();
    }

    /// <summary>Every column of every event, in the order of the dispatcher.</summary>
    private static async Task<List<string>> RowsAsync(Env env)
    {
        await using var tx = await env.Tenant.BeginAsync(Ctx(OrgA));
        await using var command = new NpgsqlCommand("SELECT to_jsonb(e)::text FROM outbox_eventos e ORDER BY ocorrido_em, id", tx.Connection, tx.Transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private sealed class TickingClock : IClock
    {
        private DateTimeOffset _now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => _now = _now.AddTicks(12_345);
    }

    private sealed record OutroEvento(Guid EventId, decimal Quantidade, string? Motivo, DateTimeOffset Quando) : IDomainEvent
    {
        public string EventType => "amostra.outro";
    }
}
