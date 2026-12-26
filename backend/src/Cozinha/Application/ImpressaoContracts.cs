using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Cozinha.Application;

/// <summary>A printer as the unit sees it: when a printing station last listened for it and when it last confirmed a paper.</summary>
public sealed record ImpressoraDaUnidade(Impressora Impressora, DateTimeOffset? EstacaoVistaEm, DateTimeOffset? UltimaImpressaoEm);

/// <summary>An order with the items that go on its paper.</summary>
public sealed record PedidoParaPapel(Guid PedidoId, Guid ComandaId, Guid? PracaId, DateTimeOffset EnviadoEm, IReadOnlyList<ItemDoPapel> Itens);

/// <summary>A paper to print, whole.</summary>
public sealed record NovoTrabalho(Guid Id, Guid ImpressoraId, Guid PedidoId, TipoDePapel Tipo, string Conteudo, int Largura);

public sealed record TrabalhoDeImpressao(Guid Id, Guid ImpressoraId, Guid PedidoId, TipoDePapel Tipo, string Conteudo, int Largura, EstadoDoTrabalho Estado, int Tentativa, Guid? EstacaoId);

/// <summary>A paper a station has to print; <c>Tentativa</c> tells a paper asked for again from the one it already printed.</summary>
public sealed record TrabalhoNaEstacao(Guid Id, int Tentativa);

/// <summary>A paper nobody confirmed, of an order that is still on the queue.</summary>
public sealed record PapelQueFalhou(Guid TrabalhoId, Guid PedidoId, Guid ComandaId, Guid ImpressoraId, Guid? PracaId, DateTimeOffset EnfileiradoEm);

/// <summary>
/// Port: how a paper reaches a printer. The adapter of today only leaves it on the list of the unit, where the printing station (a browser left open beside the printer) takes it. A network printer or a cloud
/// one is another adapter, with its own ADR; nothing else changes.
/// </summary>
public interface IImpressoraDePreparo
{
    /// <summary>Joins the unit of work in progress: a paper exists exactly when its order does.</summary>
    Task EnviarAsync(Guid organizationId, Guid unitId, NovoTrabalho trabalho, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Port: the units that have a printer, found without an organization context.</summary>
public interface IUnidadesComImpressora
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>Port: printers and papers. Runs inside a unit of work (RLS filters; nothing here names the organization in a filter).</summary>
public interface IImpressaoStore
{
    /// <summary>Makes the writers of the unit's printers wait for each other until the unit of work ends.</summary>
    Task TravarImpressorasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Every printer of the unit, by name, switched off ones too.</summary>
    Task<IReadOnlyList<ImpressoraDaUnidade>> ListarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Creates the printer or replaces what it is.</summary>
    Task GravarAsync(Guid organizationId, Guid unitId, Impressora impressora, DateTimeOffset now, CancellationToken cancellationToken);

    Task MarcarPresencaAsync(Guid organizationId, Guid impressoraId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The orders these items are in, each with only these items.</summary>
    Task<IReadOnlyList<PedidoParaPapel>> DosItensAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);

    /// <summary>The order of the unit with the items still to be made or already made, not the cancelled or refused ones; null when the unit has no such order.</summary>
    Task<PedidoParaPapel?> DoPedidoAsync(Guid organizationId, Guid unitId, Guid pedidoId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TrabalhoDeImpressao>> DoPedidoTravandoAsync(Guid organizationId, Guid pedidoId, CancellationToken cancellationToken);

    Task ReenfileirarAsync(Guid organizationId, Guid trabalhoId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>What the station has to deal with, oldest first: what nobody took, and what it took itself and did not confirm.</summary>
    Task<IReadOnlyList<TrabalhoNaEstacao>> ParaEstacaoAsync(Guid organizationId, Guid unitId, Guid impressoraId, Guid estacaoId, CancellationToken cancellationToken);

    /// <summary>The paper of the unit, its row locked until the unit of work ends.</summary>
    Task<TrabalhoDeImpressao?> AcharTravandoAsync(Guid organizationId, Guid unitId, Guid trabalhoId, CancellationToken cancellationToken);

    Task EntregarAsync(Guid organizationId, Guid trabalhoId, Guid estacaoId, DateTimeOffset now, CancellationToken cancellationToken);

    Task ConfirmarAsync(Guid organizationId, Guid trabalhoId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Marks as failed every paper asked for up to <paramref name="limite"/> that nobody confirmed, and returns them.</summary>
    Task<IReadOnlyList<TrabalhoDeImpressao>> VencerAsync(Guid organizationId, Guid unitId, DateTimeOffset limite, CancellationToken cancellationToken);

    /// <summary>Opens the alert of a printer in use that has none; false when it was open already.</summary>
    Task<bool> AbrirAlertaAsync(Guid organizationId, Guid impressoraId, Guid trabalhoId, CancellationToken cancellationToken);

    /// <summary>Closes the alert of the printer and returns the paper that had opened it; null when none was open.</summary>
    Task<Guid?> FecharAlertaAsync(Guid organizationId, Guid impressoraId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PapelQueFalhou>> FalhasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);
}
