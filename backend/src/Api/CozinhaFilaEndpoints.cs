using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;

namespace Flow4Tech.Api;

/// <summary>An item to prepare. <c>Etapa</c>: novo, em-preparo, pronto, entregue, recusado or cancelado, since <c>EtapaEm</c>. <c>Alterado</c>: its quantity or note changed after it was sent. <c>Ciente</c> is only set for a cancelled item: false until the station says it saw it. <c>MotivoDaRecusa</c> (acabou, problema or outro) and <c>TextoDaRecusa</c> only for a refused one.</summary>
internal sealed record ItemDePreparoDto(Guid Id, string ProdutoNome, int Quantidade, IReadOnlyList<string> Opcoes, string? Observacao, int? Assento, string Etapa, DateTimeOffset EtapaEm, bool Alterado, bool? Ciente, string? MotivoDaRecusa, string? TextoDaRecusa);

/// <summary>The items of one round for one station (<c>PracaId</c> null: the unit had no station). The comanda, table and waiter are the current ones. <c>ReenviadoEm</c>: the last time somebody sent it again. A client that holds a lower <c>Versao</c> reloads.</summary>
internal sealed record PedidoDePreparoDto(
    Guid Id,
    long Versao,
    Guid? PracaId,
    Guid ComandaId,
    int ComandaNumero,
    string ComandaIdentificacao,
    string? Mesa,
    Guid GarcomId,
    string GarcomNome,
    DateTimeOffset EnviadoEm,
    DateTimeOffset? ReenviadoEm,
    List<ItemDePreparoDto> Itens);

internal sealed record PracaDaFilaDto(Guid Id, string Nome, int Ordem);

/// <summary>What the active unit has to prepare, oldest order first, with no money anywhere. <c>Agora</c> is the server's clock, so every screen counts the same time; <c>Etapas</c> is completa or curta; <c>TemMais</c>: only the oldest orders came.</summary>
internal sealed record FilaDePreparoDto(bool UsaFila, long Versao, int TempoAlvoMinutos, string Etapas, DateTimeOffset Agora, List<PracaDaFilaDto> Pracas, List<PedidoDePreparoDto> Pedidos, bool TemMais);

internal sealed record VersaoDoPedidoDto(Guid PedidoId, long Versao, Guid ComandaId);

/// <summary>SSE event <c>resync</c> of the kitchen, sent on every connection: the version of the queue and the orders on it. The client reloads when it holds a lower version of any, or an order that is not here.</summary>
internal sealed record ResyncDaCozinhaDto(long Versao, List<VersaoDoPedidoDto> Pedidos);

/// <summary><c>AcaoId</c>: a new UUID v7 per touch; repeating it answers what already happened. <c>De</c>: the step on the screen when the person touched it.</summary>
internal sealed record MudarEtapaRequest(Guid AcaoId, string? De);

/// <summary>As <see cref="MudarEtapaRequest"/>, with why: <c>Motivo</c> is acabou, problema or outro, and <c>Texto</c> (up to 200) is required with outro.</summary>
internal sealed record RecusarItemRequest(Guid AcaoId, string? De, string? Motivo, string? Texto = null);

/// <summary><c>AcaoId</c>: a new UUID v7 per touch; repeating it does not send the order again.</summary>
internal sealed record ReenviarPedidoRequest(Guid AcaoId);

/// <summary><c>Codigo</c> etapa-mudou (someone was faster) or nao-permitida, with the step it is at now; nao-encontrado; invalido.</summary>
internal sealed record EtapaErro(string Codigo, string? EtapaAtual);

internal static class CozinhaFilaEndpoints
{
    private const long Body = 1024;

    public static void MapFilaDePreparo(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // A station of another unit or organization simply has no order here: the answer is an empty queue, the same as for one that does not exist.
        app.MapGet("/cozinha/fila", async (Guid? pracaId, RequestContextAccessor request, FilaDePreparo fila, CancellationToken cancellationToken) =>
                Results.Ok(Dto(await fila.LerAsync(request, pracaId, cancellationToken))))
            .WithName("getFilaDePreparo")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<FilaDePreparoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // SSE event "pedido" for each order that changed, in the order of the changes, also when it left the queue. Read only. Same timings as the comanda stream.
        app.MapGet("/cozinha/fluxo", async (Guid? pracaId, HttpContext http, RequestContextAccessor request, FilaDePreparo fila, FluxoOptions options, ISessionSource sessions, IPermissaoDaCozinha permissoes, CancellationToken cancellationToken) =>
            {
                var vista = 0L;
                return await Sse.TransmitirAsync(
                    http,
                    request,
                    options,
                    sessions,
                    ct => permissoes.PodeAsync(request, CozinhaPermissions.VerFila, ct),
                    async ct =>
                    {
                        var (versao, pedidos) = await fila.AbrirFluxoAsync(request, pracaId, ct);
                        vista = versao;
                        return Sse.Evento("resync", new ResyncDaCozinhaDto(versao, [.. pedidos.Select(Dto)]));
                    },
                    async ct =>
                    {
                        var mudados = await fila.MudadosAsync(request, pracaId, vista, ct);
                        vista = mudados.Count > 0 ? mudados[^1].Versao : vista;
                        return string.Concat(mudados.Select(p => Sse.Evento("pedido", Dto(p))));
                    },
                    cancellationToken);
            })
            .WithName("streamCozinha")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // One route per action, so each declares its own permission. Taking a step back needs the permission of the step, which the handler decides from "De".
        MapEtapa(app, AcaoDePreparo.Comecar, "comecar", CozinhaPermissions.MarcarPreparo);
        MapEtapa(app, AcaoDePreparo.Pronto, "marcarPronto", CozinhaPermissions.MarcarPronto);
        MapEtapa(app, AcaoDePreparo.Entregue, "marcarEntregue", CozinhaPermissions.MarcarEntregue);
        MapEtapa(app, AcaoDePreparo.Voltar, "voltarEtapaDo", CozinhaPermissions.VerFila);

        // With "acabou", whoever may also takes the product off the menu of the unit; without that permission the item is refused all the same.
        Declarar(
            app.MapPost("/cozinha/itens/{itemId:guid}/recusar", async (Guid itemId, RecusarItemRequest body, RequestContextAccessor request, GestaoDoPreparo preparo, CancellationToken cancellationToken) =>
                EtapaEmTexto.Tentar(body.De) is { } de && Recusa.Tentar(body.Motivo, body.Texto) is { } recusa
                    ? Responder(await preparo.DoItemAsync(request, itemId, new PedidoDeEtapa(body.AcaoId, AcaoDePreparo.Recusar, de, recusa), cancellationToken))
                    : Responder(new MudancaDeEtapa(ResultadoDaEtapa.Invalido))),
            "recusarItemDePreparo",
            CozinhaPermissions.MarcarPronto);

        // No action id: saying "seen" twice is the same as once.
        Declarar(
            app.MapPost("/cozinha/itens/{itemId:guid}/ciente", async (Guid itemId, RequestContextAccessor request, GestaoDoPreparo preparo, CancellationToken cancellationToken) =>
                Responder(await preparo.CienteAsync(request, itemId, cancellationToken))),
            "cienteDoItemCancelado",
            CozinhaPermissions.VerFila);

        Declarar(
            app.MapPost("/cozinha/pedidos/{pedidoId:guid}/reenviar", async (Guid pedidoId, ReenviarPedidoRequest body, RequestContextAccessor request, GestaoDoPreparo preparo, CancellationToken cancellationToken) =>
                Responder(await preparo.ReenviarAsync(request, pedidoId, body.AcaoId, cancellationToken))),
            "reenviarPedidoDePreparo",
            CozinhaPermissions.ReenviarPedido);
    }

    private static void MapEtapa(IEndpointRouteBuilder app, AcaoDePreparo acao, string nome, string permissao)
    {
        Declarar(
            app.MapPost($"/cozinha/pedidos/{{pedidoId:guid}}/{AcaoEmTexto.Para(acao)}", async (Guid pedidoId, MudarEtapaRequest body, RequestContextAccessor request, GestaoDoPreparo preparo, CancellationToken cancellationToken) =>
                EtapaEmTexto.Tentar(body.De) is { } de
                    ? Responder(await preparo.DoPedidoAsync(request, pedidoId, new PedidoDeEtapa(body.AcaoId, acao, de), cancellationToken))
                    : Responder(new MudancaDeEtapa(ResultadoDaEtapa.Invalido))),
            nome + "PedidoDePreparo",
            permissao);
        Declarar(
            app.MapPost($"/cozinha/itens/{{itemId:guid}}/{AcaoEmTexto.Para(acao)}", async (Guid itemId, MudarEtapaRequest body, RequestContextAccessor request, GestaoDoPreparo preparo, CancellationToken cancellationToken) =>
                EtapaEmTexto.Tentar(body.De) is { } de
                    ? Responder(await preparo.DoItemAsync(request, itemId, new PedidoDeEtapa(body.AcaoId, acao, de), cancellationToken))
                    : Responder(new MudancaDeEtapa(ResultadoDaEtapa.Invalido))),
            nome + "ItemDePreparo",
            permissao);
    }

    private static void Declarar(RouteHandlerBuilder rota, string nome, string permissao) => rota
        .WithName(nome)
        .RequireSession()
        .WithBodyLimit(Body)
        .RequirePermission(permissao)
        .Produces<PedidoDePreparoDto>()
        .Produces<EtapaErro>(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .Produces<EtapaErro>(StatusCodes.Status404NotFound)
        .Produces<EtapaErro>(StatusCodes.Status409Conflict);

    private static IResult Responder(MudancaDeEtapa m)
    {
        var atual = m.EtapaAtual is { } e ? EtapaEmTexto.Para(e) : null;
        return m.Resultado switch
        {
            ResultadoDaEtapa.Ok => Results.Ok(Dto(m.Pedido!, m.Comanda!)),
            ResultadoDaEtapa.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
            ResultadoDaEtapa.NaoEncontrado => Results.Json(new EtapaErro("nao-encontrado", null), statusCode: StatusCodes.Status404NotFound),
            ResultadoDaEtapa.EtapaMudou => Results.Json(new EtapaErro("etapa-mudou", atual), statusCode: StatusCodes.Status409Conflict),
            ResultadoDaEtapa.NaoPermitida => Results.Json(new EtapaErro("nao-permitida", atual), statusCode: StatusCodes.Status409Conflict),
            _ => Results.Json(new EtapaErro("invalido", null), statusCode: StatusCodes.Status400BadRequest),
        };
    }

    private static VersaoDoPedidoDto Dto(VersaoDoPedido p) => new(p.PedidoId, p.Versao, p.ComandaId);

    private static FilaDePreparoDto Dto(FilaDaUnidade f) => new(
        f.UsaFila,
        f.Versao,
        f.TempoAlvoMinutos,
        f.Etapas,
        f.Agora,
        [.. f.Pracas.Select(p => new PracaDaFilaDto(p.Id, p.Nome, p.Ordem))],
        [.. f.Pedidos.Select(p => Dto(p, f.Comandas[p.ComandaId]))],
        f.TemMais);

    private static PedidoDePreparoDto Dto(PedidoNaFila p, ComandaIdentificada c) => new(
        p.Id,
        p.Versao,
        p.PracaId,
        p.ComandaId,
        c.Numero,
        c.Identificacao,
        c.MesaIdentificacao,
        c.GarcomId,
        c.GarcomNome,
        p.EnviadoEm,
        p.ReenviadoEm,
        [.. p.Itens.Select(i => new ItemDePreparoDto(i.ItemId, i.ProdutoNome, i.Quantidade, i.Opcoes, i.Observacao, i.Assento, EtapaEmTexto.Para(i.Etapa), i.EtapaEm, i.Alterado, i.Ciente, i.Recusa?.Motivo, i.Recusa?.Texto))]);
}
