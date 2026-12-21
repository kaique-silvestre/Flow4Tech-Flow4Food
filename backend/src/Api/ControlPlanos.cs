using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

internal sealed record PlanoResponse(
    Guid Id,
    string Nome,
    long? PrecoMensalEmCentavos,
    string Moeda,
    int? LimiteUsuarios,
    int? LimiteUnidades,
    bool Ativo,
    int Organizacoes,
    int MaiorUsoDeUsuarios,
    int MaiorUsoDeUnidades,
    DateTimeOffset CriadoEm,
    DateTimeOffset AtualizadoEm);

internal sealed record PlanoRequest(string? Nome, long? PrecoMensalEmCentavos, int? LimiteUsuarios, int? LimiteUnidades, bool? Ativo, string? Motivo);

/// <summary>A business refusal of the plan catalog: the stable code and, for a limit below the use, the highest use found and the limit asked for.</summary>
internal sealed record PlanoRecusaResponse(string Codigo, int? Usadas = null, int? Limite = null);

/// <summary>The plan catalog of the Control Tower (F4-0285): editable on the screen, never deleted. Reading asks <c>cobranca:ver</c>, changing asks <c>plano:gerenciar</c>.</summary>
internal static class ControlPlanos
{
    private const long SmallBody = 4096;

    public static void MapControlPlanos(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/control/api/planos", async (HttpContext http, PlanosDaPlataforma planos, CancellationToken cancellationToken) =>
            {
                var lista = await planos.ListarAsync(cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Ok(lista.Select(Resumir).ToList());
            })
            .WithName("controlListarPlanos")
            .RequireControlSession(PermissoesDaPlataforma.CobrancaVer)
            .Produces<List<PlanoResponse>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPost("/control/api/planos", async (PlanoRequest body, HttpContext http, PlanosDaPlataforma planos, CancellationToken cancellationToken) =>
                Resposta(await planos.CriarAsync(Ator(http), Comando(body), cancellationToken), StatusCodes.Status201Created))
            .WithName("controlCriarPlano")
            .RequireControlSession(PermissoesDaPlataforma.PlanoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<PlanoResponse>(StatusCodes.Status201Created)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status503ServiceUnavailable);

        app.MapPut("/control/api/planos/{id:guid}", async (Guid id, PlanoRequest body, HttpContext http, PlanosDaPlataforma planos, CancellationToken cancellationToken) =>
                Resposta(await planos.EditarAsync(Ator(http), id, Comando(body), cancellationToken), StatusCodes.Status200OK))
            .WithName("controlEditarPlano")
            .RequireControlSession(PermissoesDaPlataforma.PlanoGerenciar)
            .WithBodyLimit(SmallBody)
            .Produces<PlanoResponse>()
            .Produces<PlanoRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status409Conflict)
            .Produces<PlanoRecusaResponse>(StatusCodes.Status503ServiceUnavailable);
    }

    private static AtorDaPlataforma Ator(HttpContext http) => new(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString());

    private static ComandoDePlano Comando(PlanoRequest b) => new(b.Nome, b.PrecoMensalEmCentavos, b.LimiteUsuarios, b.LimiteUnidades, b.Ativo ?? true, b.Motivo);

    private static PlanoResponse Resumir(PlanoComUso p) =>
        new(p.Plano.Id, p.Plano.Nome, p.Plano.PrecoMensal?.Cents, p.Plano.PrecoMensal?.Currency ?? RegrasDePlanos.Moeda, p.Plano.LimiteUsuarios, p.Plano.LimiteUnidades, p.Plano.Ativo, p.Organizacoes, p.MaiorUsoDeUsuarios, p.MaiorUsoDeUnidades, p.Plano.CriadoEm, p.Plano.AtualizadoEm);

    private static IResult Resposta(ResultadoDaAcao<PlanoComUso> r, int statusDoSucesso) =>
        r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.Json(Resumir(r.Valor!), statusCode: statusDoSucesso),
            StatusDaAcao.Invalida => Results.BadRequest(new PlanoRecusaResponse("invalido")),
            StatusDaAcao.NaoEncontrada => Results.NotFound(),
            StatusDaAcao.Recusada => Results.Json(
                new PlanoRecusaResponse(r.Codigo ?? "recusada", r.Detalhes?.GetValueOrDefault("usadas") as int?, r.Detalhes?.GetValueOrDefault("limite") as int?),
                statusCode: StatusCodes.Status409Conflict),
            _ => throw new InvalidOperationException($"Unmapped status {r.Status}."),
        };
}
