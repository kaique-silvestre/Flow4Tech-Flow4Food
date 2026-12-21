using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

internal sealed record UnidadeResponse(Guid Id, string Nome);

/// <summary>Switch request. <c>UnidadeDestinoId</c> is the unit the user WANTS to move to (validated against their links); it is not the request context, which always comes from the session.</summary>
internal sealed record TrocarUnidadeRequest(Guid UnidadeDestinoId);

internal sealed record UnidadeAtivaResponse(Guid UnidadeId);

internal sealed record CriarUnidadeRequest(string? Nome);

internal sealed record UnidadeCriadaPeloDonoResponse(Guid UnidadeId, int Usadas, int? Limite);

/// <summary>The refusal of a new unit: <c>limite-de-unidades</c> (the organization has as many as its limit allows), <c>nome-em-uso</c> or <c>nome-invalido</c>; the numbers are what the server found.</summary>
internal sealed record UnidadeRecusadaResponse(string Codigo, int Usadas, int? Limite);

/// <summary>The names the app header shows: company, active unit and the signed-in person, all taken from the session.</summary>
internal sealed record ContextoDaSessaoResponse(string Organizacao, string Unidade, string Usuario);

internal static class OrganizacaoEndpoints
{
    public static void MapOrganizacao(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/unidades", async (RequestContextAccessor request, UnidadesDoUsuario unidades, CancellationToken cancellationToken) =>
            {
                var lista = await unidades.ListarAsync(request, cancellationToken);
                return TypedResults.Ok(lista.Select(u => new UnidadeResponse(u.Id, u.Nome)).ToList());
            })
            .WithName("listUnidades")
            .RequireSession(allowWithoutUnit: true)
            .RequirePermission(OrganizacaoPermissions.VerUnidades)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // F4-0277: the owner creates units up to the limit of the organization (own limit set by the platform, else the default). Same rule and same service the Control Tower uses in the organization's name.
        app.MapPost("/unidades", async (CriarUnidadeRequest body, RequestContextAccessor request, CriacaoDeUnidades criacao, CancellationToken cancellationToken) =>
            {
                var r = await criacao.CriarAsync(request.Organization, body.Nome, request.UserId, null, null, cancellationToken);
                return r.Status switch
                {
                    StatusDaCriacaoDeUnidade.Criada => Results.Json(new UnidadeCriadaPeloDonoResponse(r.UnidadeId!.Value, r.Usadas, r.Limite), statusCode: StatusCodes.Status201Created),
                    StatusDaCriacaoDeUnidade.LimiteAtingido => Results.Json(new UnidadeRecusadaResponse("limite-de-unidades", r.Usadas, r.Limite), statusCode: StatusCodes.Status409Conflict),
                    StatusDaCriacaoDeUnidade.NomeEmUso => Results.Json(new UnidadeRecusadaResponse("nome-em-uso", r.Usadas, r.Limite), statusCode: StatusCodes.Status409Conflict),
                    StatusDaCriacaoDeUnidade.NomeInvalido => Results.BadRequest(new UnidadeRecusadaResponse("nome-invalido", 0, 0)),
                    _ => Results.StatusCode(StatusCodes.Status403Forbidden),
                };
            })
            .WithName("criarUnidade")
            .RequireSession()
            .RequirePermission(OrganizacaoPermissions.Configurar)
            .WithBodyLimit(1024)
            .Produces<UnidadeCriadaPeloDonoResponse>(StatusCodes.Status201Created)
            .Produces<UnidadeRecusadaResponse>(StatusCodes.Status400BadRequest)
            .Produces<UnidadeRecusadaResponse>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/sessao/unidade-ativa", (RequestContextAccessor request) =>
                TypedResults.Ok(new UnidadeAtivaResponse(request.Organization.UnitId)))
            .WithName("getUnidadeAtiva")
            .RequireSession()
            .RequirePermission(OrganizacaoPermissions.VerUnidades)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/sessao/contexto", async (RequestContextAccessor request, ContextoDaSessao contexto, CancellationToken cancellationToken) =>
            {
                var nomes = await contexto.LerAsync(request, cancellationToken);
                return nomes is null ? Results.StatusCode(StatusCodes.Status403Forbidden) : Results.Ok(new ContextoDaSessaoResponse(nomes.Organizacao, nomes.Unidade, nomes.Usuario));
            })
            .WithName("getContextoDaSessao")
            .RequireSession()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces<ContextoDaSessaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/sessao/unidade-ativa", async (TrocarUnidadeRequest body, RequestContextAccessor request, UnidadesDoUsuario unidades, ISessionSource sessions, CancellationToken cancellationToken) =>
            {
                // Check, audit record and the session change share one unit of work; a refusal is recorded on its own transaction (spec 5.1.4, 5.6.4).
                var trocou = await unidades.TrocarAsync(
                    request,
                    body.UnidadeDestinoId,
                    ct => sessions.SetActiveUnitAsync(request.Session, body.UnidadeDestinoId, ct),
                    cancellationToken);
                if (!trocou)
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                return Results.Ok(new UnidadeAtivaResponse(body.UnidadeDestinoId));
            })
            .WithName("trocarUnidadeAtiva")
            .RequireSession(allowWithoutUnit: true)
            .AllowInReadOnlyImpersonation()
            .WithBodyLimit(1024)
            .RequirePermission(OrganizacaoPermissions.TrocarUnidade)
            .Produces<UnidadeAtivaResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
