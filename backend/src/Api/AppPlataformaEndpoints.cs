using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel.Plataforma;

namespace Flow4Tech.Api;

internal sealed record FuncionalidadesLigadasResponse(IReadOnlyList<string> Ligadas);

internal sealed record ComunicadoResponse(Guid Id, string Titulo, string Corpo, string Tipo, DateTimeOffset PublicadoEm, DateTimeOffset ExpiraEm);

/// <summary>What the platform hands to the app (F4-0283, F4-0284): the areas that are on and the announcements to show. Only the session says who asks; the answer needs no permission beyond it.</summary>
internal static class AppPlataformaEndpoints
{
    public static void MapAppPlataforma(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/funcionalidades", async (HttpContext http, RequestContextAccessor request, IFuncionalidades funcionalidades, CancellationToken cancellationToken) =>
            {
                var organizacao = request.Organization;
                var ligadas = await funcionalidades.LigadasAsync(organizacao.OrganizationId, organizacao.UnitId == Guid.Empty ? null : organizacao.UnitId, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new FuncionalidadesLigadasResponse([.. ligadas.Order(StringComparer.Ordinal)]));
            })
            .WithName("getFuncionalidades")
            .RequireSession()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces<FuncionalidadesLigadasResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/comunicados", async (HttpContext http, RequestContextAccessor request, IComunicadosDoApp comunicados, CancellationToken cancellationToken) =>
            {
                var itens = await comunicados.PendentesAsync(request, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(itens.Select(c => new ComunicadoResponse(c.Id, c.Titulo, c.Corpo, c.Tipo, c.PublicadoEm, c.ExpiraEm)).ToList());
            })
            .WithName("listComunicados")
            .RequireSession()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces<List<ComunicadoResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/comunicados/{comunicadoId:guid}/lido", async (Guid comunicadoId, RequestContextAccessor request, IComunicadosDoApp comunicados, CancellationToken cancellationToken) =>
                await comunicados.MarcarLidoAsync(request, comunicadoId, cancellationToken) ? Results.NoContent() : Results.NotFound())
            .WithName("marcarComunicadoComoLido")
            .RequireSession()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
