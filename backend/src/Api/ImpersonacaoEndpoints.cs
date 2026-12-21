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

        app.MapPost("/impersonacao/entrar", async (EntrarImpersonacaoRequest body, HttpContext http, Sessoes sessoes, ImpersonacaoDaPlataforma plataforma, IClock clock, ILoggerFactory logs, CancellationToken cancellationToken) =>
            {
                var r = await sessoes.EntrarComCodigoAsync(body.Codigo, SessaoEndpoints.Cliente(http), cancellationToken);
                switch (r.Status)
                {
                    case StatusDaEntrada.Desligada:
                        return Results.Json(new ImpersonacaoRecusaResponse("impersonacao-desligada"), statusCode: StatusCodes.Status409Conflict);
                    case StatusDaEntrada.Entrou:
                        await TentarRegistrarAsync(logs, () => plataforma.RegistrarEntradaAsync(r.AdministradorId!.Value, r.OrganizacaoId!.Value, r.ContaId!.Value, r.ImpersonacaoId!.Value, http.Connection.RemoteIpAddress?.ToString(), cancellationToken));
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

        app.MapPost("/impersonacao/encerrar", async (RequestContextAccessor request, HttpContext http, Sessoes sessoes, ImpersonacaoDaPlataforma plataforma, ILoggerFactory logs, CancellationToken cancellationToken) =>
            {
                if (request.Session.Impersonation is not { } imp)
                {
                    // A normal session has nothing to end here (it ends with /logout).
                    return Results.NotFound();
                }

                await sessoes.EncerrarImpersonacaoAsync(request, imp, cancellationToken);
                RefreshCookie.Clear(http.Response);
                await TentarRegistrarAsync(logs, () => plataforma.RegistrarSaidaAsync(imp.AdministradorId, request.Organization.OrganizationId, request.UserId, imp.Id, http.Connection.RemoteIpAddress?.ToString(), cancellationToken));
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

    /// <summary>The platform trail is best effort here: the organization's own trail (same unit of work as the entry or the exit) is the record that cannot be missing, and a failure of the other must not undo or hide the session. It goes to the technical log.</summary>
    private static async Task TentarRegistrarAsync(ILoggerFactory logs, Func<Task<bool>> registrar)
    {
        try
        {
            await registrar();
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
        {
            logs.CreateLogger("Impersonacao").LogWarning("impersonacao.plataforma-sem-registro {Tipo}", ex.GetType().Name);
        }
    }
}
