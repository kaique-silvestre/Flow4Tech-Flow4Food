using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>The global parameters in force and their version (0 = never saved).</summary>
internal sealed record ControlParametrosResponse(int Versao, ParametrosDaPlataforma Parametros);

internal sealed record ControlSalvarParametrosRequest(int VersaoBase, string? Motivo, ParametrosDaPlataforma? Parametros);

internal sealed record ControlRestaurarParametrosRequest(int Versao, int VersaoBase, string? Motivo);

internal sealed record ControlProblemaDeParametro(string Campo, string Codigo);

/// <summary>A refusal of a write. <c>codigo</c>: <c>invalido</c> (with the problems), <c>sem-mudanca</c>, <c>versao-desatualizada</c> (with the version in force).</summary>
internal sealed record ControlParametrosErro(string Codigo, IReadOnlyList<ControlProblemaDeParametro> Problemas, int? VersaoAtual);

internal sealed record ControlHistoricoDeParametrosItem(int Versao, string Motivo, Guid AdministradorId, string AdministradorNome, DateTimeOffset CriadaEm, int? RestauraVersao, IReadOnlyList<string> Alterados, ParametrosDaPlataforma Parametros);

internal static class ControlParametrosEndpoints
{
    private const long Body = 32 * 1024;

    public static void MapControlParametros(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/parametros", async (HttpContext http, ConfiguracaoDaPlataforma configuracao, CancellationToken cancellationToken) =>
            {
                var vigentes = await configuracao.LerAsync(cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(new ControlParametrosResponse(vigentes.Versao, vigentes.Parametros));
            })
            .WithName("controlParametros")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<ControlParametrosResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/control/api/parametros", async (ControlSalvarParametrosRequest body, HttpContext http, ConfiguracaoDaPlataforma configuracao, CancellationToken cancellationToken) =>
            {
                if (body.Parametros is null)
                {
                    return Results.BadRequest(new ControlParametrosErro("invalido", [new ControlProblemaDeParametro("parametros", "obrigatorio")], null));
                }

                var resultado = await configuracao.SalvarAsync(http.Administrador()!.AdministradorId, body.VersaoBase, body.Motivo, body.Parametros, http.Connection.RemoteIpAddress, cancellationToken);
                return Responder(http, resultado);
            })
            .WithName("controlSalvarParametros")
            .RequireControlSession(PermissoesDaPlataforma.ConfiguracaoPlataformaEditar)
            .WithBodyLimit(Body)
            .Produces<ControlParametrosResponse>()
            .Produces<ControlParametrosErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ControlParametrosErro>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge);

        app.MapGet("/control/api/parametros/historico", async (HttpContext http, ConfiguracaoDaPlataforma configuracao, CancellationToken cancellationToken) =>
            {
                var historico = await configuracao.HistoricoAsync(cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(historico.Select(h => new ControlHistoricoDeParametrosItem(h.Versao, h.Motivo, h.AdministradorId, h.AdministradorNome, h.CriadaEm, h.RestauraVersao, h.Alterados, h.Parametros)).ToList());
            })
            .WithName("controlHistoricoParametros")
            .RequireControlSession(PermissoesDaPlataforma.PlataformaVer)
            .Produces<List<ControlHistoricoDeParametrosItem>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/control/api/parametros/restaurar", async (ControlRestaurarParametrosRequest body, HttpContext http, ConfiguracaoDaPlataforma configuracao, CancellationToken cancellationToken) =>
            {
                var resultado = await configuracao.RestaurarAsync(http.Administrador()!.AdministradorId, body.Versao, body.VersaoBase, body.Motivo, http.Connection.RemoteIpAddress, cancellationToken);
                return Responder(http, resultado);
            })
            .WithName("controlRestaurarParametros")
            .RequireControlSession(PermissoesDaPlataforma.ConfiguracaoPlataformaEditar)
            .WithBodyLimit(Body)
            .Produces<ControlParametrosResponse>()
            .Produces<ControlParametrosErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlParametrosErro>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge);
    }

    private static IResult Responder(HttpContext http, ResultadoDaConfiguracao resultado)
    {
        http.Response.Headers.CacheControl = "no-store";
        return resultado.Status switch
        {
            StatusDaConfiguracao.Salva => Results.Ok(new ControlParametrosResponse(resultado.Vigentes!.Versao, resultado.Vigentes.Parametros)),
            StatusDaConfiguracao.Invalida => Results.BadRequest(new ControlParametrosErro("invalido", [.. resultado.Problemas.Select(p => new ControlProblemaDeParametro(p.Campo, p.Codigo))], null)),
            StatusDaConfiguracao.SemMudanca => Results.BadRequest(new ControlParametrosErro("sem-mudanca", [], null)),
            StatusDaConfiguracao.VersaoDesatualizada => Results.Json(new ControlParametrosErro("versao-desatualizada", [], resultado.VersaoAtual), statusCode: StatusCodes.Status409Conflict),
            StatusDaConfiguracao.VersaoInexistente => Results.NotFound(),
            _ => Results.StatusCode(StatusCodes.Status403Forbidden),
        };
    }
}
