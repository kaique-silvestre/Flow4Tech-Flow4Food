using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Cozinha.Application;

public enum ResultadoDaEtapa
{
    Ok,

    Invalido,

    Negado,

    NaoEncontrado,

    /// <summary>Someone else moved it first; the answer carries the step it is at now.</summary>
    EtapaMudou,

    /// <summary>The step does not exist from there (short steps, or a delivery that is too old to take back).</summary>
    NaoPermitida,
}

/// <summary>One action on a whole order or on one item. <paramref name="AcaoId"/> comes from the client and makes a repeat harmless; <paramref name="De"/> is the step the person was looking at.</summary>
public sealed record PedidoDeEtapa(Guid AcaoId, AcaoDePreparo Acao, EtapaDoItem De);

/// <summary>The order after the action, or the step it is at when the action was refused for it.</summary>
public sealed record MudancaDeEtapa(ResultadoDaEtapa Resultado, PedidoNaFila? Pedido = null, ComandaIdentificada? Comanda = null, EtapaDoItem? EtapaAtual = null);

public sealed record TransicaoDePreparo(Guid AcaoId, AcaoDePreparo Acao, Guid AlvoId, Guid PedidoId, Guid ItemId, EtapaDoItem De, EtapaDoItem Para, Guid UsuarioId, DateTimeOffset Em);

/// <summary>
/// The steps people give to what is on the queue. An order moves the items that are at its step (the furthest behind); one item can also move alone. Every change takes the lock of the unit's queue, so of two
/// simultaneous touches one wins and the other learns the step it is at now.
/// </summary>
public sealed class GestaoDoPreparo(IUnitOfWork unitOfWork, IFilaDePreparoStore store, ILeituraParaPreparo comandas, IPermissaoDaCozinha permissoes, ISettings settings, IAuditLog audit, IClock clock)
{
    public Task<MudancaDeEtapa> DoPedidoAsync(IRequestContext request, Guid pedidoId, PedidoDeEtapa pedido, CancellationToken cancellationToken = default) => MudarAsync(request, pedidoId, null, pedido, cancellationToken);

    public Task<MudancaDeEtapa> DoItemAsync(IRequestContext request, Guid itemId, PedidoDeEtapa pedido, CancellationToken cancellationToken = default) => MudarAsync(request, null, itemId, pedido, cancellationToken);

    /// <summary>The permission of a step. Taking one back needs the permission of whoever gives it.</summary>
    public static string PermissaoDe(AcaoDePreparo acao, EtapaDoItem de) => (acao, de) switch
    {
        (AcaoDePreparo.Comecar, _) or (AcaoDePreparo.Voltar, EtapaDoItem.EmPreparo) => CozinhaPermissions.MarcarPreparo,
        (AcaoDePreparo.Entregue, _) or (AcaoDePreparo.Voltar, EtapaDoItem.Entregue) => CozinhaPermissions.MarcarEntregue,
        _ => CozinhaPermissions.MarcarPronto,
    };

    private Task<MudancaDeEtapa> MudarAsync(IRequestContext request, Guid? pedidoId, Guid? itemId, PedidoDeEtapa pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (pedido.AcaoId == Guid.Empty)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.Invalido);
                }

                if (!await permissoes.PodeAsync(request, PermissaoDe(pedido.Acao, pedido.De), ct))
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.Negado);
                }

                var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var versao = await store.TravarAsync(org, unit, ct) + 1;
                if (await store.AcharPedidoAsync(org, unit, pedidoId, itemId, ct) is not { } atual)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoEncontrado);
                }

                var alvo = pedidoId ?? itemId!.Value;
                if (await store.AcharAcaoAsync(org, pedido.AcaoId, ct) is { } feita)
                {
                    return feita.AlvoId == alvo && feita.Acao == pedido.Acao ? await ResponderAsync(org, unit, atual, ct) : new MudancaDeEtapa(ResultadoDaEtapa.Invalido);
                }

                var candidatos = atual.Itens.Where(i => itemId is null || i.ItemId == itemId).ToList();
                var etapa = itemId is null ? CicloDoItem.Menor(candidatos.Select(i => i.Etapa)) : candidatos.Single().Etapa;
                if (etapa != pedido.De)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.EtapaMudou, EtapaAtual: etapa ?? EtapaDoItem.Cancelado);
                }

                var agora = clock.UtcNow;
                var curta = (await settings.ResolveAsync(CozinhaSettings.Etapas, org, unit, agora, ct)).Value == CozinhaSettings.EtapasCurta;
                var transicoes = candidatos
                    .Where(i => i.Etapa == pedido.De)
                    .Select(i => (Item: i, Para: CicloDoItem.Proxima(i.Etapa, pedido.Acao, curta, i.EtapaEm, agora)))
                    .Where(x => x.Para is not null)
                    .Select(x => new TransicaoDePreparo(pedido.AcaoId, pedido.Acao, alvo, atual.Id, x.Item.ItemId, x.Item.Etapa, x.Para!.Value, request.UserId, agora))
                    .ToList();
                if (transicoes.Count == 0)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoPermitida, EtapaAtual: etapa);
                }

                await store.TransitarAsync(org, unit, transicoes, versao, ct);
                await store.GravarVersaoAsync(org, unit, versao, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = CozinhaAuditActions.EtapaMudar,
                        ObjectType = "pedido-de-preparo",
                        ObjectId = atual.Id.ToString("D"),
                        Before = new JsonObject { ["etapa"] = EtapaEmTexto.Para(pedido.De) },
                        After = new JsonObject
                        {
                            ["etapa"] = EtapaEmTexto.Para(transicoes[0].Para),
                            ["comandaId"] = atual.ComandaId.ToString("D"),
                            ["itens"] = new JsonArray([.. transicoes.Select(t => (JsonNode)t.ItemId.ToString("D"))]),
                        },
                    },
                    ct);
                return await ResponderAsync(org, unit, (await store.AcharPedidoAsync(org, unit, atual.Id, null, ct))!, ct);
            },
            cancellationToken);
    }

    private async Task<MudancaDeEtapa> ResponderAsync(Guid org, Guid unit, PedidoNaFila pedido, CancellationToken ct) =>
        (await comandas.IdentificarAsync(org, unit, [pedido.ComandaId], ct)) is [var comanda]
            ? new MudancaDeEtapa(ResultadoDaEtapa.Ok, pedido, comanda)
            : new MudancaDeEtapa(ResultadoDaEtapa.NaoEncontrado);
}
