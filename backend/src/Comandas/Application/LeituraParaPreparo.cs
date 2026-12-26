namespace Flow4Tech.Comandas.Application;

/// <summary>
/// An item as whoever prepares it needs it: what, how many, how and for which seat. It carries NO money (nor whether a price exists): the kitchen screen never shows values. <c>Tipo</c> is <c>normal</c>,
/// <c>cortesia</c> or <c>brinde</c> (all three are prepared); <c>Cancelado</c> is true for a cancelled item, an undone round included (then <c>Desfeito</c> is true too). The category is not here: it belongs to the menu.
/// </summary>
public sealed record ItemParaPreparo(Guid Id, Guid RodadaId, DateTimeOffset EnviadaEm, int Posicao, Guid ProdutoId, string ProdutoNome, int Quantidade, IReadOnlyList<string> Opcoes, string? Observacao, int? Assento, string Tipo, bool Cancelado, bool Desfeito);

/// <summary>The comanda the items belong to NOW, with its table (null without one) and its waiter, and the items asked for, in the order they were sent.</summary>
public sealed record ComandaParaPreparo(Guid Id, int Numero, string Identificacao, Guid? MesaId, string? MesaIdentificacao, Guid GarcomId, string GarcomNome, IReadOnlyList<ItemParaPreparo> Itens);

/// <summary>How a comanda is called now: its number, name, table and waiter. No event announces a new name or waiter, so whoever shows them reads them.</summary>
public sealed record ComandaIdentificada(Guid Id, int Numero, string Identificacao, Guid? MesaId, string? MesaIdentificacao, Guid GarcomId, string GarcomNome);

/// <summary>
/// Port: the items of a comanda for preparation, read from the records themselves (the round event only counts the items). Runs inside a unit of work; RLS filters the organization, and a round or comanda
/// of another unit is simply absent (null).
/// <para>Events can arrive late or out of order, and a transfer moves items to a COPY of their round: a round may come back without items that already left it. <see cref="DaComandaAsync"/> of the
/// destination has them, with the same item ids and the same send time.</para>
/// </summary>
public interface ILeituraParaPreparo
{
    /// <summary>The items still in the round, whatever their state.</summary>
    Task<ComandaParaPreparo?> DaRodadaAsync(Guid organizationId, Guid unitId, Guid rodadaId, CancellationToken cancellationToken);

    /// <summary>Every item of the comanda, whatever its state.</summary>
    Task<ComandaParaPreparo?> DaComandaAsync(Guid organizationId, Guid unitId, Guid comandaId, CancellationToken cancellationToken);

    /// <summary>The names of these comandas of the unit, in one query; one that no longer exists (archived) is absent.</summary>
    Task<IReadOnlyList<ComandaIdentificada>> IdentificarAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, CancellationToken cancellationToken);

    /// <summary>The open comandas of the unit, whoever holds them.</summary>
    Task<IReadOnlyList<Guid>> AbertasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);
}
