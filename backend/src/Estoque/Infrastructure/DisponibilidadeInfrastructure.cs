using System.Text.Json;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;

namespace Flow4Tech.Estoque.Infrastructure;

/// <summary>
/// Updates the menu after a movement. It works in a unit of work of its own, not in the delivery transaction (the menu's port joins a unit of work): a failure still keeps the event for another
/// try, and running twice is harmless (see <see cref="DisponibilidadeDosProdutos"/>).
/// </summary>
public sealed class DisponibilidadeNoMovimento(DisponibilidadeDosProdutos disponibilidade) : IOutboxConsumer
{
    public string Name => "estoque.disponibilidade";

    public string EventType => EstoqueMovimentado.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<EstoqueMovimentado>(message.Payload)!;
        return disponibilidade.AposMudancaNoSaldoAsync(message.Organization, new ChaveDoSaldo(evento.UnidadeId, evento.InsumoId), cancellationToken);
    }
}

/// <summary>The same for a reservation made or released.</summary>
public sealed class DisponibilidadeNaReserva(DisponibilidadeDosProdutos disponibilidade) : IOutboxConsumer
{
    public string Name => "estoque.disponibilidade-reserva";

    public string EventType => ReservaDeEstoqueAlterada.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<ReservaDeEstoqueAlterada>(message.Payload)!;
        return disponibilidade.AposMudancaNoSaldoAsync(message.Organization, new ChaveDoSaldo(evento.UnidadeId, evento.InsumoId), cancellationToken);
    }
}
