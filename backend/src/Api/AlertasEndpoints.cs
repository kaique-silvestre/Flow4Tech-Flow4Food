using System.Text.Json.Serialization;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary>A standing low stock warning; quantities in the item's base unit.</summary>
internal sealed record AvisoDeEstoqueDto(Guid InsumoId, string Nome, string UnidadeBase, decimal Disponivel, decimal Limite, DateTimeOffset Desde);

internal sealed record VersaoDaRegraDeAlertaDto(int Versao, string Tipo, decimal? Valor, decimal? Ideal, string Quem, DateTimeOffset Quando);

/// <summary>The rule of the item in the session's unit. <c>Limite</c> is the one in force (null: this item never warns). <c>Versao</c> goes back on the next change.</summary>
internal sealed record RegraDeAlertaDto(string Tipo, decimal? Valor, decimal? Ideal, decimal? Limite, int PercentualGeral, bool Silenciado, int Versao, List<VersaoDaRegraDeAlertaDto> Historico);

/// <summary><c>Tipo</c>: geral, fixo or percentual. <c>Medida</c> applies to the fixed value and the ideal stock: blank for the base unit, kg, L or a package.</summary>
internal sealed record DefinirAlertaRequest(string? Tipo, [property: JsonRequired] int Versao, decimal? Valor = null, decimal? Ideal = null, string? Medida = null);

internal sealed record SilenciarAlertaRequest([property: JsonRequired] bool Silenciado);

internal static class AlertasEndpoints
{
    private const long Body = 1024;

    public static void MapAlertas(this IEndpointRouteBuilder app)
    {
        app.MapGet("/estoque/alertas", async (RequestContextAccessor request, GestaoDeAlertas alertas, CancellationToken cancellationToken) =>
                Results.Ok(Dtos(await alertas.AvisosAsync(request, cancellationToken))))
            .WithName("listAlertasDeEstoque")
            .RequireSession()
            .RequirePermission(AlertaPermissions.Receber)
            .Produces<List<AvisoDeEstoqueDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // SSE event "alertas": the whole standing list, on opening and whenever it changes, so a reconnecting client misses nothing. Read only. Same timings as the comanda stream.
        app.MapGet("/estoque/alertas/fluxo", async (HttpContext http, RequestContextAccessor request, GestaoDeAlertas alertas, FluxoOptions options, ISessionSource sessions, IPermissaoDoEstoque permissoes, CancellationToken cancellationToken) =>
            {
                http.Response.ContentType = Sse.ContentType;
                http.Response.Headers.CacheControl = "no-cache";
                http.Response.Headers["X-Accel-Buffering"] = "no";
                http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();

                using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limite.CancelAfter(options.DuracaoMaxima);
                try
                {
                    string? enviado = null;
                    var ultimaEscrita = DateTimeOffset.UtcNow;
                    var ultimaChecagem = ultimaEscrita;
                    while (true)
                    {
                        if (DateTimeOffset.UtcNow - ultimaChecagem >= options.Revalidacao)
                        {
                            if (await sessions.ReadAsync(http, limite.Token) is not { } atual
                                || atual.SessionId != request.SessionId
                                || atual.ActiveUnitId != request.Organization.UnitId
                                || !await permissoes.PodeAsync(request, AlertaPermissions.Receber, limite.Token))
                            {
                                break;
                            }

                            ultimaChecagem = DateTimeOffset.UtcNow;
                        }

                        var evento = Sse.Evento("alertas", Dtos(await alertas.AvisosAsync(request, limite.Token)));
                        if (evento != enviado || DateTimeOffset.UtcNow - ultimaEscrita >= options.Batimento)
                        {
                            await http.Response.WriteAsync(evento != enviado ? evento : Sse.Comentario("batimento"), limite.Token);
                            await http.Response.Body.FlushAsync(limite.Token);
                            enviado = evento;
                            ultimaEscrita = DateTimeOffset.UtcNow;
                        }

                        await Task.Delay(options.Intervalo, limite.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    // The client left or the stream reached its maximum life.
                }

                return Results.Empty;
            })
            .WithName("streamAlertasDeEstoque")
            .RequireSession()
            .RequirePermission(AlertaPermissions.Receber)
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/estoque/insumos/{id:guid}/alerta", async (Guid id, RequestContextAccessor request, GestaoDeAlertas alertas, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                if (await alertas.RegraAsync(request, id, cancellationToken) is not { } regra)
                {
                    return Erro(ResultadoDoAlerta.NaoEncontrado);
                }

                var nomes = await unitOfWork.ExecuteAsync(request, async ct => (await contas.ListarAsync(request.Organization.OrganizationId, ct)).ToDictionary(c => c.Id, c => c.Nome), cancellationToken);
                var atual = regra.Atual;
                return Results.Ok(new RegraDeAlertaDto(
                    atual.Tipo,
                    atual.Valor,
                    atual.Ideal,
                    Flow4Tech.Estoque.Domain.RegrasDeAlerta.Limite(atual, regra.PercentualGeral),
                    regra.PercentualGeral,
                    regra.Silenciado,
                    regra.Versao,
                    [.. regra.Historico.Select(h => new VersaoDaRegraDeAlertaDto(h.Versao, h.Regra.Tipo, h.Regra.Valor, h.Regra.Ideal, nomes.GetValueOrDefault(h.UsuarioId, "Sistema"), h.CriadoEm))]));
            })
            .WithName("getAlertaDoInsumo")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<RegraDeAlertaDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);

        app.MapPut("/estoque/insumos/{id:guid}/alerta", async (Guid id, DefinirAlertaRequest body, RequestContextAccessor request, GestaoDeAlertas alertas, CancellationToken cancellationToken) =>
                Resposta(await alertas.DefinirAsync(request, id, new NovaRegraDeAlerta(body.Tipo, body.Valor, body.Ideal, body.Medida, body.Versao), cancellationToken)))
            .WithName("definirAlertaDoInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(AlertaPermissions.Configurar)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/insumos/{id:guid}/alerta/silencio", async (Guid id, SilenciarAlertaRequest body, RequestContextAccessor request, GestaoDeAlertas alertas, CancellationToken cancellationToken) =>
                Resposta(await alertas.SilenciarAsync(request, id, body.Silenciado, cancellationToken)))
            .WithName("silenciarAlertaDoInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(AlertaPermissions.Configurar)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);
    }

    private static List<AvisoDeEstoqueDto> Dtos(IReadOnlyList<Aviso> avisos) =>
        [.. avisos.Select(a => new AvisoDeEstoqueDto(a.InsumoId, a.Nome, a.UnidadeBase, a.Disponivel, a.Limite, a.Desde))];

    private static IResult Resposta(ResultadoDoAlerta resultado) => resultado == ResultadoDoAlerta.Ok ? Results.NoContent() : Erro(resultado);

    private static IResult Erro(ResultadoDoAlerta resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoAlerta.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoAlerta.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
