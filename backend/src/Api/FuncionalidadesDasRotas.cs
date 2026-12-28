using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// The ONE place that says which area (feature) each route of the app belongs to (F4-0283). <see cref="FuncionalidadeMiddleware"/> refuses a route whose area is switched off for the session's organization and
/// unit; no handler repeats the check. The match is on the ROUTE PATTERN (never the raw path). Routes the screens of several areas share (the product reads of the comanda screen, the payment methods, the
/// session and the account routes) belong to no switchable area and stay out on purpose.
/// </summary>
internal static class FuncionalidadesDasRotas
{
    // (prefix, area, onlyWrites). Longest prefix wins; the first entries are the more specific ones.
    private static readonly (string Prefixo, string Area, bool SoEscrita)[] Regras =
    [
        ("/relatorios/dashboard", CatalogoDeFuncionalidades.Dashboard, false),
        ("/relatorios/ao-vivo", CatalogoDeFuncionalidades.PainelAoVivo, false),
        ("/relatorios/eventos", CatalogoDeFuncionalidades.ResultadoDeEvento, false),
        ("/relatorios", CatalogoDeFuncionalidades.Relatorios, false),
        ("/comandas", CatalogoDeFuncionalidades.Comandas, false),
        ("/mesas", CatalogoDeFuncionalidades.Mesas, false),
        ("/caixa", CatalogoDeFuncionalidades.Caixa, false),
        ("/cardapio/produtos/gestao", CatalogoDeFuncionalidades.Cardapio, false),
        ("/cardapio/importacao", CatalogoDeFuncionalidades.Cardapio, false),
        ("/cardapio/margem", CatalogoDeFuncionalidades.Margem, false),
        ("/cardapio", CatalogoDeFuncionalidades.Cardapio, true),
        ("/clientes", CatalogoDeFuncionalidades.Clientes, false),
        ("/reservas", CatalogoDeFuncionalidades.Reservas, false),
        ("/estoque", CatalogoDeFuncionalidades.Estoque, false),
        ("/compras", CatalogoDeFuncionalidades.Compras, false),
        ("/financeiro/orcamento", CatalogoDeFuncionalidades.Orcamento, false),
        ("/financeiro", CatalogoDeFuncionalidades.Financeiro, false),
        ("/promocoes", CatalogoDeFuncionalidades.Promocoes, false),
        ("/equipe", CatalogoDeFuncionalidades.Equipe, false),
        ("/calendario/itens/{id:guid}/financeiro", CatalogoDeFuncionalidades.ResultadoDeEvento, false),
        ("/calendario", CatalogoDeFuncionalidades.Calendario, false),
        ("/cozinha", CatalogoDeFuncionalidades.Cozinha, false),
        ("/assistente", CatalogoDeFuncionalidades.Assistente, false),
    ];

    /// <summary>The area of a route pattern and method, or null when the route belongs to no switchable area.</summary>
    public static string? De(string method, string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        foreach (var (prefixo, area, soEscrita) in Regras)
        {
            if ((pattern == prefixo || pattern.StartsWith(prefixo + "/", StringComparison.Ordinal)) && (!soEscrita || !HttpMethods.IsGet(method)))
            {
                return area;
            }
        }

        return null;
    }

    public static IEnumerable<string> Areas => Regras.Select(r => r.Area).Distinct();
}

/// <summary>Endpoint metadata is not needed: the area comes from <see cref="FuncionalidadesDasRotas"/>. Runs after the permission step; a route of a switched-off area answers 403 with a stable code.</summary>
internal sealed class FuncionalidadeMiddleware(RequestDelegate next)
{
    public const string Codigo = "funcionalidade-desligada";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.GetEndpoint() is RouteEndpoint endpoint
            && endpoint.Metadata.GetMetadata<SessionRequiredMetadata>() is not null
            && endpoint.Metadata.GetMetadata<ControlRouteMetadata>() is null
            && FuncionalidadesDasRotas.De(context.Request.Method, endpoint.RoutePattern.RawText ?? "") is { } area)
        {
            var request = context.RequestServices.GetRequiredService<RequestContextAccessor>();
            var organizacao = request.Organization;
            var ligadas = await context.RequestServices.GetRequiredService<IFuncionalidades>()
                .LigadasAsync(organizacao.OrganizationId, organizacao.UnitId == Guid.Empty ? null : organizacao.UnitId, context.RequestAborted);
            if (!ligadas.Contains(area))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new FuncionalidadeDesligadaResponse(Codigo, area), context.RequestAborted);
                return;
            }
        }

        await next(context);
    }
}

internal sealed record FuncionalidadeDesligadaResponse(string Codigo, string Funcionalidade);
