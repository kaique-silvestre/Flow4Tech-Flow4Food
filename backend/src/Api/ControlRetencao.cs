using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record RetencaoDoPlanoResponse(Guid PlanoId, int? QuenteMeses, int QuenteEfetivoMeses);

internal sealed record DefinirRetencaoDoPlanoRequest(int? QuenteMeses, string? Motivo);

internal sealed record RetencaoGlobalResponse(
    int QuenteMeses,
    int FinanceiroMeses,
    int VendasMeses,
    int AuditoriaMeses,
    int AnexosMeses,
    int NotificacoesDias,
    int LogTecnicoDias,
    int AvisoDias);

internal sealed record RetencaoDaOrganizacaoResponse(RetencaoGlobalResponse Global, Guid? PlanoId, string? PlanoNome, int? QuenteDoPlanoMeses, int QuenteEfetivoMeses, bool ExclusaoDefinitivaLigada);

/// <summary>
/// Retention periods in the Control Tower (F4-0317). The global periods are the <c>retencao</c> group of <c>/control/api/parametros</c>; here the hot period a plan overrides and what is in force for an
/// organization. There is NO route that turns the definitive deletion on: it is a constant off in code.
/// </summary>
internal static class ControlRetencao
{
    private const long SmallBody = 4096;

    public static void MapControlRetencao(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/planos/{id:guid}/retencao", async (Guid id, HttpContext http, RetencaoDaPlataforma retencao, CancellationToken cancellationToken) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return DoPlano(await retencao.DoPlanoAsync(id, cancellationToken));
            })
            .WithName("controlLerRetencaoDoPlano")
            .RequireControlSession(PermissoesDaPlataforma.CobrancaVer)
            .Produces<RetencaoDoPlanoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPut("/control/api/planos/{id:guid}/retencao", async (Guid id, DefinirRetencaoDoPlanoRequest body, HttpContext http, RetencaoDaPlataforma retencao, CancellationToken cancellationToken) =>
                DoPlano(await retencao.DefinirDoPlanoAsync(new AtorDaPlataforma(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString()), id, body.QuenteMeses, body.Motivo, cancellationToken)))
            .WithName("controlDefinirRetencaoDoPlano")
            .RequireControlSession(PermissoesDaPlataforma.PlanoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<RetencaoDoPlanoResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapGet("/control/api/organizacoes/{id:guid}/retencao", async (Guid id, HttpContext http, RetencaoDaPlataforma retencao, CancellationToken cancellationToken) =>
            {
                var r = await retencao.DaOrganizacaoAsync(http.Administrador()!.AdministradorId, id, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                if (r.Status != StatusDaAcao.Feito)
                {
                    return Results.NotFound();
                }

                var v = r.Valor!;
                var g = v.Global;
                return Results.Ok(new RetencaoDaOrganizacaoResponse(
                    new RetencaoGlobalResponse(g.QuenteMeses, g.FinanceiroMeses, g.VendasMeses, g.AuditoriaMeses, g.AnexosMeses, g.NotificacoesDias, g.LogTecnicoDias, g.AvisoDias),
                    v.PlanoId,
                    v.PlanoNome,
                    v.QuenteDoPlanoMeses,
                    v.QuenteEfetivoMeses,
                    v.ExclusaoDefinitivaLigada));
            })
            .WithName("controlLerRetencaoDaOrganizacao")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<RetencaoDaOrganizacaoResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static IResult DoPlano(ResultadoDaAcao<RetencaoDoPlano> r) =>
        r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Ok(new RetencaoDoPlanoResponse(r.Valor!.PlanoId, r.Valor.QuenteMeses, r.Valor.QuenteEfetivoMeses)),
            StatusDaAcao.Invalida => Results.BadRequest(),
            _ => Results.NotFound(),
        };
}
