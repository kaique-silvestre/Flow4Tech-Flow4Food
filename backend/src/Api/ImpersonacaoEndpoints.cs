using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Api;

/// <summary>The one-time code the Control Tower handed over. It is a credential: it prints as a placeholder.</summary>
internal sealed record EntrarImpersonacaoRequest(string? Codigo)
{
    public override string ToString() => "[impersonacao]";
}

internal sealed record ImpersonacaoRecusaResponse(string Codigo);

/// <summary>
/// Impersonation as the APP sees it (F4-0288). The code travels in the body of a POST (never in a URL that a log would keep): the Control Tower opens the app with the code in the URL FRAGMENT, which no server receives,
/// and the app reads it, removes it from the address and posts it here. The answer is a normal session answer (access token in the body, refresh in the cookie) plus the data of the fixed strip.
/// </summary>
internal static class ImpersonacaoEndpoints
{
    private const long SmallBody = 1024;

    public static void MapImpersonacao(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/impersonacao/entrar", async (EntrarImpersonacaoRequest body, HttpContext http, Sessoes sessoes, IClock clock, CancellationToken cancellationToken) =>
            {
                var r = await sessoes.EntrarComCodigoAsync(body.Codigo, SessaoEndpoints.Cliente(http), cancellationToken);
                switch (r.Status)
                {
                    case StatusDaEntrada.Desligada:
                        return Results.Json(new ImpersonacaoRecusaResponse("impersonacao-desligada"), statusCode: StatusCodes.Status409Conflict);
                    case StatusDaEntrada.Entrou:
                        return SessaoEndpoints.Entregar(http, r.Sessao!, clock);
                    default:
                        // One answer for unknown, malformed, used, expired and ended codes.
                        return Results.Unauthorized();
                }
            })
            .WithName("impersonacaoEntrar")
            .RequirePermission(ImpersonacaoPermissions.Entrar)
            .RequireCsrfGuard()
            .WithBodyLimit(SmallBody)
            .Produces<SessaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ImpersonacaoRecusaResponse>(StatusCodes.Status409Conflict);

        app.MapPost("/impersonacao/encerrar", async (RequestContextAccessor request, HttpContext http, Sessoes sessoes, CancellationToken cancellationToken) =>
            {
                if (request.Session.Impersonation is not { } imp)
                {
                    // A normal session has nothing to end here (it ends with /logout).
                    return Results.NotFound();
                }

                await sessoes.EncerrarImpersonacaoAsync(request, imp, http.Connection.RemoteIpAddress?.ToString(), cancellationToken);
                RefreshCookie.Clear(http.Response);
                return Results.NoContent();
            })
            .WithName("impersonacaoEncerrar")
            .RequireSession(allowWithoutUnit: true)
            .AllowInReadOnlyImpersonation()
            .RequirePermission(SessaoPermissions.RevogarPropria)
            .WithBodyLimit(SmallBody)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
