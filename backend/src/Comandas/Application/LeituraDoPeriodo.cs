namespace Flow4Tech.Comandas.Application;

/// <summary>
/// A comanda that left the open state in a window (or opened in it and is still open), with the bill as the comanda itself computes it (items still launched, discounts, service fee on what is left). Money is filled only for a closed comanda:
/// a cancelled or merged one carries zero. <c>Estado</c> is the stored word (<c>fechada</c>, <c>cancelada</c>, <c>juntada</c>).
/// </summary>
public sealed record ComandaDoPeriodo(Guid Id, int Numero, string Estado, DateTimeOffset AbertaEm, DateTimeOffset? EncerradaEm, Guid GarcomId, long ConsumoCentavos, long DescontoCentavos, long TaxaServicoCentavos, long TotalCentavos);

/// <summary>The number a comanda shows on the floor and the operating day it opened on (a number repeats from one day to the next).</summary>
public sealed record NumeroDaComanda(int Numero, DateOnly DiaDeAbertura);

/// <summary>
/// Port: the comandas of one unit read from the records themselves, never from the outbox or a read model. Runs inside a unit of work; RLS filters the organization and the unit comes from the session. At most
/// <c>limite</c> comandas come back, so a caller that asks for one more than it accepts can refuse a period that is too big.
/// </summary>
public interface ILeituraDeComandasDoPeriodo
{
    /// <summary>The comandas of the unit that left the open state in [<paramref name="desde"/>, <paramref name="ate"/>) and the ones that opened in it and are still open, oldest first, each with its bill.</summary>
    Task<IReadOnlyList<ComandaDoPeriodo>> EncerradasAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, int limite, CancellationToken cancellationToken);

    /// <summary>The number and opening day of each comanda of the unit among <paramref name="comandaIds"/> (one read; an id of another unit is simply absent).</summary>
    Task<IReadOnlyDictionary<Guid, NumeroDaComanda>> NumerosAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, CancellationToken cancellationToken);
}
