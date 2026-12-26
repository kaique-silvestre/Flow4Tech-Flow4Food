using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Cozinha.Application;

/// <summary>The instants of one item that passed by a station. An instant is null when nobody marked that step (or it was taken back). <c>AlvoMinutos</c> is the target time in force when it was sent.</summary>
public sealed record TempoDoItem(Guid PedidoId, Guid? PracaId, Guid ProdutoId, DateTimeOffset EnviadoEm, DateTimeOffset? IniciadoEm, DateTimeOffset? ProntoEm, DateTimeOffset? EntregueEm, int AlvoMinutos);

/// <summary>The items sent in a window and the names behind their ids (a product by the name it was last sent with). It carries no money.</summary>
public sealed record TemposDePreparo(IReadOnlyList<TempoDoItem> Itens, IReadOnlyDictionary<Guid, string> Pracas, IReadOnlyDictionary<Guid, string> Produtos);

/// <summary>Public contract of the kitchen for the reports: how long what was sent took. Runs inside the caller's unit of work, which it leaves read-only.</summary>
public interface IConsultaDeTemposDePreparo
{
    /// <summary>The items of the unit sent from <paramref name="desde"/> until before <paramref name="ate"/>. Cancelled and refused items are left out: the kitchen did not finish them.</summary>
    Task<TemposDePreparo> LerAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Port: the instants inside a window (its start left out) at which the target time of a unit may have changed, in any order. Adapted in the host, where the versions of the settings are.</summary>
public interface IMudancasDoTempoAlvo
{
    Task<IReadOnlyCollection<DateTimeOffset>> NoIntervaloAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Port: the stored instants, without the target.</summary>
public interface ITemposDePreparoStore
{
    Task<TemposDePreparo> LerAsync(Guid organizationId, Guid unitId, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Joins each item with the target that was in force when it was sent: a target changed today does not rewrite who was late yesterday.</summary>
public sealed class ConsultaDeTemposDePreparo(ITemposDePreparoStore store, IMudancasDoTempoAlvo mudancas, ISettings settings) : IConsultaDeTemposDePreparo
{
    public async Task<TemposDePreparo> LerAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        List<(DateTimeOffset Inicio, int Minutos)> alvos = [];
        foreach (var inicio in (await mudancas.NoIntervaloAsync(organization, desde, ate, cancellationToken)).Append(desde).Distinct().Order())
        {
            alvos.Add((inicio, (int)(await settings.ResolveAsync(CozinhaSettings.TempoAlvoMinutos, organization.OrganizationId, organization.UnitId, inicio, cancellationToken)).AsInteger()));
        }

        var lidos = await store.LerAsync(organization.OrganizationId, organization.UnitId, desde, ate, cancellationToken);
        return lidos with { Itens = [.. lidos.Itens.Select(i => i with { AlvoMinutos = alvos.FindLast(a => a.Inicio <= i.EnviadoEm).Minutos })] };
    }
}
