using Flow4Tech.Comandas.Domain;

namespace Flow4Tech.Comandas.Application;

/// <summary>
/// The one door of a versioned write of a comanda (F4-0382). A handler reads the comanda, its items and its payments BEFORE the row lock, and the lock alone only compares the stored version with the
/// one the client sent. So the version the client sent must also be the version this unit of work READ: otherwise another write committed between the read and the lock, and everything the handler
/// decided on (items, balance, discounts) is older than the row it is about to change.
/// </summary>
internal static class VersaoDaComanda
{
    /// <summary>
    /// Bumps the version of <paramref name="lida"/> (taking its row lock until the unit of work ends) only when <paramref name="versaoEnviada"/> is the version that was read and is still the stored
    /// one; false otherwise, and nothing changes. With both equal and the bump taken, no versioned write committed since the read: each one advances the version in its own transaction.
    /// </summary>
    public static async Task<bool> AvancarAsync(this IComandasStore comandas, Guid organizationId, Comanda lida, int versaoEnviada, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comandas);
        ArgumentNullException.ThrowIfNull(lida);
        return RegrasDeComanda.VersaoConfere(versaoEnviada, lida.Versao) && await comandas.AvancarVersaoAsync(organizationId, lida.Id, versaoEnviada, cancellationToken);
    }
}
