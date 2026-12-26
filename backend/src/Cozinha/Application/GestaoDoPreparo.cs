using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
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

/// <summary>One action on a whole order or on one item. <paramref name="AcaoId"/> comes from the client and makes a repeat harmless; <paramref name="De"/> is the step the person was looking at. <paramref name="Recusa"/>: only, and always, when refusing.</summary>
public sealed record PedidoDeEtapa(Guid AcaoId, AcaoDePreparo Acao, EtapaDoItem De, Recusa? Recusa = null);

/// <summary>The order after the action, or the step it is at when the action was refused for it.</summary>
public sealed record MudancaDeEtapa(ResultadoDaEtapa Resultado, PedidoNaFila? Pedido = null, ComandaIdentificada? Comanda = null, EtapaDoItem? EtapaAtual = null);

public sealed record TransicaoDePreparo(Guid AcaoId, AcaoDePreparo Acao, Guid AlvoId, Guid PedidoId, Guid ItemId, EtapaDoItem De, EtapaDoItem Para, Guid UsuarioId, DateTimeOffset Em, Recusa? Recusa = null);

/// <summary>
/// The steps people give to what is on the queue. An order moves the items that are at its step (the furthest behind); one item can also move alone. Every change takes the lock of the unit's queue, so of two
/// simultaneous touches one wins and the other learns the step it is at now. Only one item at a time is refused.
/// </summary>
public sealed class GestaoDoPreparo(IUnitOfWork unitOfWork, IFilaDePreparoStore store, ILeituraParaPreparo comandas, AvisosDaCozinha avisos, ImpressaoDePreparo impressao, GestaoDoCardapio cardapio, IPermissaoDaCozinha permissoes, ISettings settings, IAuditLog audit, IClock clock)
{
    public Task<MudancaDeEtapa> DoPedidoAsync(IRequestContext request, Guid pedidoId, PedidoDeEtapa pedido, CancellationToken cancellationToken = default) => MudarAsync(request, pedidoId, null, pedido, cancellationToken);

    public Task<MudancaDeEtapa> DoItemAsync(IRequestContext request, Guid itemId, PedidoDeEtapa pedido, CancellationToken cancellationToken = default) => MudarAsync(request, null, itemId, pedido, cancellationToken);

    /// <summary>The station saw that an item was cancelled after it was sent, so it leaves the queue. Saying it again changes nothing, whoever says it.</summary>
    public Task<MudancaDeEtapa> CienteAsync(IRequestContext request, Guid itemId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var versao = await store.TravarAsync(org, unit, ct) + 1;
                if (await store.AcharPedidoAsync(org, unit, null, itemId, ct) is not { } atual)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoEncontrado);
                }

                var item = atual.Itens.Single(i => i.ItemId == itemId);
                if (item.Etapa != EtapaDoItem.Cancelado)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoPermitida, EtapaAtual: item.Etapa);
                }

                if (item.Ciente == true)
                {
                    return await ResponderAsync(org, unit, atual, ct);
                }

                await store.MarcarCienteAsync(org, itemId, versao, ct);
                await store.GravarVersaoAsync(org, unit, versao, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = CozinhaAuditActions.CancelamentoCiente,
                        ObjectType = "pedido-de-preparo",
                        ObjectId = atual.Id.ToString("D"),
                        After = new JsonObject { ["comandaId"] = atual.ComandaId.ToString("D"), ["itemId"] = itemId.ToString("D") },
                    },
                    ct);
                return await ResponderAsync(org, unit, (await store.AcharPedidoAsync(org, unit, atual.Id, null, ct))!, ct);
            },
            cancellationToken);
    }

    /// <summary>
    /// Sends an order to its station again (the paper was lost, or the screen did not show it): it goes to the top of the queue marked as sent again, at the step it is at. Only while there is something of it
    /// left to prepare. Each <paramref name="acaoId"/> counts once.
    /// </summary>
    public Task<MudancaDeEtapa> ReenviarAsync(IRequestContext request, Guid pedidoId, Guid acaoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (acaoId == Guid.Empty)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.Invalido);
                }

                var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var versao = await store.TravarAsync(org, unit, ct) + 1;
                if (await store.AcharPedidoAsync(org, unit, pedidoId, null, ct) is not { } atual)
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoEncontrado);
                }

                if (await store.AcharReenvioAsync(org, acaoId, ct) is { } feito)
                {
                    return feito == pedidoId ? await ResponderAsync(org, unit, atual, ct) : new MudancaDeEtapa(ResultadoDaEtapa.Invalido);
                }

                var etapa = CicloDoItem.Menor(atual.Itens.Select(i => i.Etapa));
                if (etapa is not (EtapaDoItem.Novo or EtapaDoItem.EmPreparo))
                {
                    return new MudancaDeEtapa(ResultadoDaEtapa.NaoPermitida, EtapaAtual: etapa ?? EtapaDoItem.Cancelado);
                }

                await store.ReenviarAsync(org, unit, pedidoId, acaoId, request.UserId, clock.UtcNow, versao, ct);
                if (await comandas.IdentificarAsync(org, unit, [atual.ComandaId], ct) is [var comanda])
                {
                    await impressao.AoReenviarAsync(org, unit, comanda, [.. atual.Itens.Where(i => i.Etapa is EtapaDoItem.Novo or EtapaDoItem.EmPreparo).Select(i => i.ItemId)], ct);
                }

                await store.GravarVersaoAsync(org, unit, versao, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = CozinhaAuditActions.PedidoReenviar,
                        ObjectType = "pedido-de-preparo",
                        ObjectId = pedidoId.ToString("D"),
                        After = new JsonObject { ["comandaId"] = atual.ComandaId.ToString("D"), ["etapa"] = EtapaEmTexto.Para(etapa.Value) },
                    },
                    ct);
                return await ResponderAsync(org, unit, (await store.AcharPedidoAsync(org, unit, pedidoId, null, ct))!, ct);
            },
            cancellationToken);
    }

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
                if (pedido.AcaoId == Guid.Empty || (pedido.Acao == AcaoDePreparo.Recusar) != (pedido.Recusa is not null && itemId is not null))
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
                    .Select(x => new TransicaoDePreparo(pedido.AcaoId, pedido.Acao, alvo, atual.Id, x.Item.ItemId, x.Item.Etapa, x.Para!.Value, request.UserId, agora, pedido.Recusa))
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
                        After = Depois(atual, transicoes, pedido.Recusa),
                    },
                    ct);
                if (pedido.Recusa?.Motivo == Recusa.Acabou && await permissoes.PodeAsync(request, CardapioPermissions.MarcarIndisponivel, ct))
                {
                    await cardapio.MarcarAcabouAsync(request, candidatos.Single().ProdutoId, true, ct);
                }

                var novo = (await store.AcharPedidoAsync(org, unit, atual.Id, null, ct))!;
                await avisos.AtualizarAsync(request.Organization, [atual], [novo], ct);
                return await ResponderAsync(org, unit, novo, ct);
            },
            cancellationToken);
    }

    private static JsonObject Depois(PedidoNaFila pedido, List<TransicaoDePreparo> transicoes, Recusa? recusa)
    {
        var depois = new JsonObject
        {
            ["etapa"] = EtapaEmTexto.Para(transicoes[0].Para),
            ["comandaId"] = pedido.ComandaId.ToString("D"),
            ["itens"] = new JsonArray([.. transicoes.Select(t => (JsonNode)t.ItemId.ToString("D"))]),
        };
        if (recusa is not null)
        {
            depois["motivo"] = recusa.Motivo;
            depois["texto"] = recusa.Texto;
        }

        return depois;
    }

    private async Task<MudancaDeEtapa> ResponderAsync(Guid org, Guid unit, PedidoNaFila pedido, CancellationToken ct) =>
        (await comandas.IdentificarAsync(org, unit, [pedido.ComandaId], ct)) is [var comanda]
            ? new MudancaDeEtapa(ResultadoDaEtapa.Ok, pedido, comanda)
            : new MudancaDeEtapa(ResultadoDaEtapa.NaoEncontrado);
}
