using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Infrastructure.Outbox;

/// <summary>
/// Writes a domain event into the outbox ON THE CALLER'S tenant transaction: the event commits or rolls back together with the state
/// change made in that transaction. It never commits and never opens a transaction of its own.
/// </summary>
public sealed class OutboxWriter(IClock clock)
{
    public async Task AddAsync(TenantTransaction transaction, OrganizationContext organization, IDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(domainEvent);

        await using var context = new OutboxContext(transaction);
        context.Eventos.Add(new OutboxEventRow
        {
            Id = domainEvent.EventId,
            OrganizacaoId = organization.OrganizationId,
            Tipo = domainEvent.EventType,
            Payload = Serializar(domainEvent),
            OcorridoEm = clock.UtcNow,
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The same rows as one <see cref="AddAsync"/> per event, in one command (F4-0272). The dispatcher orders by instant and then id, and ids made in the same millisecond have no order, so each event is at
    /// least one microsecond (what the column keeps) after the one before it: the given order is the delivery order even when the clock does not move.
    /// </summary>
    public async Task AddManyAsync(TenantTransaction transaction, OrganizationContext organization, IReadOnlyList<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(domainEvents);
        if (domainEvents.Count == 0)
        {
            return;
        }

        var instantes = new DateTimeOffset[domainEvents.Count];
        for (var i = 0; i < instantes.Length; i++)
        {
            var agora = clock.UtcNow;
            instantes[i] = i > 0 && agora < instantes[i - 1].AddMicroseconds(1) ? instantes[i - 1].AddMicroseconds(1) : agora;
        }

        var ids = domainEvents.Select(e => e.EventId).ToArray();
        var tipos = domainEvents.Select(e => e.EventType).ToArray();
        var payloads = domainEvents.Select(Serializar).ToArray();
        await using var context = new OutboxContext(transaction);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em, tentativas)
            SELECT e.id, {organization.OrganizationId}, e.tipo, e.payload::jsonb, e.ocorrido_em, 0
            FROM unnest({ids}::uuid[], {tipos}::text[], {payloads}::text[], {instantes}::timestamptz[]) AS e (id, tipo, payload, ocorrido_em)
            """,
            cancellationToken);
    }

    private static string Serializar(IDomainEvent domainEvent) => JsonSerializer.Serialize(domainEvent, domainEvent.GetType());
}
