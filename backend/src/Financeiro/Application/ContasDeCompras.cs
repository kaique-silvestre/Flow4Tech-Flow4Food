using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Compras.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// What the purchase events do to the bills (the consumer hands in the organization and the unit of the event). Both run from the outbox, so there is no person: the bill is created by the system (<see cref="Sistema"/>). A redelivery is harmless: the event id marks the bills it generated,
/// and a bill already cancelled or flagged is left as it is. Each change and its audit record are ONE unit of work.
/// </summary>
public sealed class ContasDeCompras(IUnitOfWork unitOfWork, IContaPagarStore store, ICategoriaDeDespesaStore categorias, IAuditLog audit, IClock clock)
{
    /// <summary>The author recorded on what no person did.</summary>
    public static readonly Guid Sistema = Guid.Empty;

    private const string CategoriaPadrao = "Insumos";

    /// <summary>One bill per receipt, with the value that came in. Nothing is generated for a receipt of no value.</summary>
    public Task GerarAsync(OrganizationContext organization, CompraRecebida evento)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        if (organization.UnitId != evento.UnidadeId)
        {
            throw new ArgumentException("The context must be the organization of the event and its unit.", nameof(organization));
        }

        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                if (!RegrasDeContaAPagar.ValorValido(evento.TotalCentavos))
                {
                    return;
                }

                // Under the purchase lock a parallel delivery of the same event waits, then finds the bill; a reversal seen first leaves nothing to generate.
                await store.TravarCompraAsync(organization.OrganizationId, evento.CompraId, ct);
                if (await store.ExisteDoEventoAsync(organization.OrganizationId, evento.EventId, ct) || await store.CompraEstornadaAsync(organization.OrganizationId, evento.CompraId, ct))
                {
                    return;
                }

                var agora = clock.UtcNow;
                await categorias.GarantirPadroesAsync(organization.OrganizationId, agora, ct);
                var todas = await categorias.ListarAsync(organization.OrganizationId, ct);
                var categoria = todas.FirstOrDefault(c => c.Ativo && c.Nome == CategoriaPadrao) ?? todas.First(c => c.Ativo);
                var vence = RegrasDeContaAPagar.VencimentoDaCompra(evento.Tipo == Compra.APrazo, evento.VenceEm, RegrasDeContaAPagar.Hoje(agora));
                var id = EntityId.New().Value;
                var conta = new ContaAPagar(id, evento.UnidadeId, id, 1, 1, ContaAPagar.Avulsa, evento.Numero > 0 ? $"Compra #{evento.Numero}" : "Compra recebida", categoria.Id, evento.TotalCentavos, vence, 0, ContaAPagar.Aberta, 1, Sistema, agora)
                {
                    CompraId = evento.CompraId,
                    EventoId = evento.EventId,
                };
                await store.InserirAsync(organization.OrganizationId, [conta], agora, ct);
                await audit.RecordAsync(
                    organization,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.GerarContaDeCompra,
                        UnitId = evento.UnidadeId,
                        ObjectType = "conta-pagar",
                        ObjectId = id.ToString("D"),
                        After = new JsonObject
                        {
                            ["compraId"] = evento.CompraId.ToString("D"),
                            ["valorCentavos"] = evento.TotalCentavos,
                            ["venceEm"] = vence.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        },
                    },
                    ct);
            },
            CancellationToken.None);
    }

    /// <summary>Cancels the bills of the purchase that have nothing paid; one that has a payment stays and is flagged, because a payment is never erased.</summary>
    public Task EstornarAsync(OrganizationContext organization, CompraEstornada evento)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        if (organization.UnitId != evento.UnidadeId)
        {
            throw new ArgumentException("The context must be the organization of the event and its unit.", nameof(organization));
        }

        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                await store.TravarCompraAsync(organization.OrganizationId, evento.CompraId, ct);
                await store.MarcarCompraEstornadaAsync(organization.OrganizationId, evento.CompraId, clock.UtcNow, ct);
                var ids = await store.IdsDaCompraAsync(organization.OrganizationId, evento.CompraId, ct);

                // Every bill is locked, in id order, before the first audit record (ADR-003, lock order). Lock first, read second: a payment racing the reversal is either seen below or waits for it.
                foreach (var id in ids.Order())
                {
                    await store.TravarAsync(organization.OrganizationId, id, ct);
                }

                foreach (var id in ids)
                {
                    if (await store.AcharAsync(organization.OrganizationId, id, ct) is not { } conta)
                    {
                        continue;
                    }

                    var agora = clock.UtcNow;
                    switch (RegrasDeContaAPagar.DestinoNoEstorno(conta.Situacao, conta.PagoCentavos, conta.PendenciaMotivo is not null))
                    {
                        case DestinoDaContaNoEstorno.Cancelar:
                            await store.CancelarAsync(organization.OrganizationId, id, new CancelamentoDaConta(MotivoDoEstorno, Sistema, agora), ct);
                            await Auditar(organization, FinanceiroAuditActions.CancelarContaDeCompra, conta, ContaAPagar.Cancelada, ct);
                            break;
                        case DestinoDaContaNoEstorno.Pendenciar:
                            await store.PendenciarAsync(organization.OrganizationId, id, MotivoDaPendencia, agora, ct);
                            await Auditar(organization, FinanceiroAuditActions.PendenciarContaDeCompra, conta, conta.Situacao, ct);
                            break;
                        case DestinoDaContaNoEstorno.Nada:
                        default:
                            break;
                    }
                }
            },
            CancellationToken.None);
    }

    private const string MotivoDoEstorno = "Compra estornada";

    private const string MotivoDaPendencia = "Compra estornada com pagamento: acertar com o fornecedor";

    private Task Auditar(OrganizationContext organization, string acao, ContaAPagar antes, string depois, CancellationToken ct) =>
        audit.RecordAsync(
            organization,
            new AuditEntry
            {
                Action = acao,
                UnitId = antes.UnidadeId,
                ObjectType = "conta-pagar",
                ObjectId = antes.Id.ToString("D"),
                Before = new JsonObject { ["situacao"] = antes.Situacao, ["pagoCentavos"] = antes.PagoCentavos },
                After = new JsonObject { ["situacao"] = depois, ["compraId"] = antes.CompraId?.ToString("D") },
            },
            ct);
}
