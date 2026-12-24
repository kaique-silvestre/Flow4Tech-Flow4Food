using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>The period of a long report. The unit is the session's; it never comes from here.</summary>
internal sealed record PedirPeriodoRequest([property: System.Text.Json.Serialization.JsonRequired] DateOnly De, [property: System.Text.Json.Serialization.JsonRequired] DateOnly Ate);

internal static class RelatoriosAgregadosEndpoints
{
    public static void MapRelatoriosAgregados(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // A period up to 62 days answers at once (200). A longer one (up to five years) is a request: 202 with the request, which the job prepares from the monthly aggregates and the days around them (F4-0307).
        app.MapPost("/relatorios/periodo", async (PedirPeriodoRequest body, RequestContextAccessor request, GestaoDeAgregadosMensais gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.PeriodoAsync(request, body.De, body.Ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoPeriodo.Ok => Results.Ok(r.Periodo),
                    ResultadoDoPeriodo.Pedido => Results.Accepted($"/relatorios/periodo/pedidos/{r.Pedido!.Id:D}", r.Pedido),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("pedirRelatorioDoPeriodo")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<PeriodoLongo>()
            .Produces<PedidoDeRelatorio>(StatusCodes.Status202Accepted)
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // The request as its owner sees it: state, progress and, once ready and until it expires, the result. Somebody else's request is 404.
        app.MapGet("/relatorios/periodo/pedidos/{id:guid}", async (Guid id, RequestContextAccessor request, GestaoDeAgregadosMensais gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.PedidoAsync(request, id, cancellationToken);
                return r.Resultado == ResultadoDoPeriodo.Pedido ? Results.Ok(r.Pedido) : Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound);
            })
            .WithName("getPedidoDeRelatorio")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<PedidoDeRelatorio>()
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Sales of every unit of the organization side by side.
        app.MapGet("/relatorios/comparativo-unidades", async (DateOnly de, DateOnly ate, RequestContextAccessor request, GestaoDeAgregadosMensais gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.ComparativoAsync(request, de, ate, cancellationToken);
                return r.Resultado == ResultadoDoPeriodo.Ok ? Results.Ok(r.Comparativo) : Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
            })
            .WithName("getComparativoDeUnidades")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerTodasUnidades)
            .Produces<ComparativoDeUnidades>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
