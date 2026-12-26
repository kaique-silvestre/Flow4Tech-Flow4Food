using System.Globalization;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>An archived month. <c>Situacao</c>: arquivado (can be asked), pedida (waiting for the routine), restaurada (back in the database until <c>ExpiraEm</c>) or falhou (the file did not match; nothing was inserted).</summary>
internal sealed record MesArquivadoResponse(string Mes, string Situacao, DateTimeOffset? PedidaEm, DateTimeOffset? RestauradaEm, DateTimeOffset? ExpiraEm);

internal sealed record MesesArquivadosResponse(List<MesArquivadoResponse> Itens);

/// <summary><c>Meses</c>: months as <c>AAAA-MM</c> (1 to 12). The detail of an archived period of a report is the list of its months.</summary>
internal sealed record PedirRestauracaoRequest(List<string>? Meses);

/// <summary><c>Resultado</c>: pedida, ja-pedida, ja-restaurada or nao-arquivado.</summary>
internal sealed record PedidoDeMesResponse(string Mes, string Resultado);

internal sealed record PedidosDeRestauracaoResponse(List<PedidoDeMesResponse> Pedidos);

internal sealed record RestauracaoErro(string Codigo);

internal sealed record PedirRestauracaoNoControlRequest(string? Mes, string? Motivo);

/// <summary>Adapts the center of notices: the owner is told a month is back (mandatory kind, whoever may restore archives gets the Action). Joins the unit of work of the restoration.</summary>
internal sealed class AvisoDeRestauracaoNoCentro(IAvisos avisos) : IAvisoDeRestauracao
{
    public Task AvisarAsync(OrganizationContext organizacao, DateOnly mes, DateTimeOffset expiraEm, CancellationToken cancellationToken) =>
        avisos.PublicarAsync(
            organizacao,
            new PedidoDeAviso(
                TiposDoAviso.RestauracaoPronta,
                $"restauracao:{mes:yyyy-MM}:{expiraEm:yyyyMMdd}",
                organizacao.UnitId,
                "Um mês arquivado foi restaurado",
                $"Os dados de {mes:MM/yyyy} voltaram para o sistema até {expiraEm:dd/MM/yyyy}. Depois dessa data eles são arquivados de novo.",
                "/relatorios"),
            cancellationToken);
}

/// <summary>Adapts the request of the Control Tower to the archiving of the organization (the same register the owner's request writes).</summary>
internal sealed class PedidoDeRestauracaoDoControl(PedidosDeRestauracao pedidos) : IPedidoDeRestauracaoDeArquivo
{
    public async Task<ResultadoDoPedidoDeArquivo> PedirAsync(OrganizationContext organizacao, DateOnly mes, string solicitante, string motivo, CancellationToken cancellationToken) =>
        await pedidos.PedirAsync(organizacao, mes, OrigemDaRestauracao.Suporte, solicitante, motivo, cancellationToken) switch
        {
            ResultadoDoPedido.Pedida => ResultadoDoPedidoDeArquivo.Pedida,
            ResultadoDoPedido.JaPedida => ResultadoDoPedidoDeArquivo.JaPedida,
            ResultadoDoPedido.JaRestaurada => ResultadoDoPedidoDeArquivo.JaRestaurada,
            _ => ResultadoDoPedidoDeArquivo.NaoArquivado,
        };
}

/// <summary>Restoration of archived months (F4-0319, ADR-036). The owner asks in the app (<c>dados:restaurar-arquivo</c>); the routine restores in the background and tells the owner; the support asks in the Control Tower.</summary>
internal static class RestauracaoDeArquivoEndpoints
{
    private const long Body = 4096;
    private const int MaximoDeMeses = 12;

    public static bool TryMes(string? texto, out DateOnly mes) => DateOnly.TryParseExact($"{texto}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out mes);

    public static void MapRestauracaoDeArquivo(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/dados/arquivos", async (RequestContextAccessor request, IUnitOfWork unitOfWork, PedidosDeRestauracao pedidos, CancellationToken cancellationToken) =>
            {
                var meses = await unitOfWork.ExecuteAsync(request.Organization, ct => pedidos.ListarNaUnidadeAsync(request.Organization, ct), cancellationToken);
                return Results.Ok(new MesesArquivadosResponse([.. meses.Select(m => new MesArquivadoResponse($"{m.Mes:yyyy-MM}", Situacao(m.Situacao), m.PedidaEm, m.RestauradaEm, m.ExpiraEm))]));
            })
            .WithName("listarMesesArquivados")
            .RequireSession()
            .RequirePermission(OrganizacaoPermissions.RestaurarArquivo)
            .Produces<MesesArquivadosResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/dados/arquivos/restauracoes", async (PedirRestauracaoRequest body, RequestContextAccessor request, IUnitOfWork unitOfWork, PedidosDeRestauracao pedidos, CancellationToken cancellationToken) =>
            {
                var meses = new List<DateOnly>();
                foreach (var texto in body.Meses ?? [])
                {
                    if (!TryMes(texto, out var mes))
                    {
                        return Results.BadRequest(new RestauracaoErro("mes-invalido"));
                    }

                    if (!meses.Contains(mes))
                    {
                        meses.Add(mes);
                    }
                }

                if (meses.Count is 0 or > MaximoDeMeses)
                {
                    return Results.BadRequest(new RestauracaoErro("meses-invalidos"));
                }

                var organizacao = request.Organization;
                var resultados = await unitOfWork.ExecuteAsync(
                    organizacao,
                    async ct =>
                    {
                        var lista = new List<PedidoDeMesResponse>();
                        foreach (var mes in meses)
                        {
                            var r = await pedidos.PedirAsync(organizacao, mes, OrigemDaRestauracao.App, $"conta:{request.UserId:D}", null, ct);
                            lista.Add(new PedidoDeMesResponse($"{mes:yyyy-MM}", Resultado(r)));
                        }

                        return lista;
                    },
                    cancellationToken);
                return resultados.TrueForAll(p => p.Resultado == "nao-arquivado")
                    ? Results.Json(new RestauracaoErro("mes-nao-arquivado"), statusCode: StatusCodes.Status409Conflict)
                    : Results.Json(new PedidosDeRestauracaoResponse(resultados), statusCode: StatusCodes.Status202Accepted);
            })
            .WithName("pedirRestauracaoDeArquivo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(OrganizacaoPermissions.RestaurarArquivo, sensitive: true)
            .Produces<PedidosDeRestauracaoResponse>(StatusCodes.Status202Accepted)
            .Produces<RestauracaoErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<RestauracaoErro>(StatusCodes.Status409Conflict);

        app.MapPost("/control/api/organizacoes/{id:guid}/arquivos/restauracoes", async (Guid id, PedirRestauracaoNoControlRequest body, HttpContext http, RestauracoesDasOrganizacoes restauracoes, CancellationToken cancellationToken) =>
            {
                if (!TryMes(body.Mes, out var mes))
                {
                    return Results.BadRequest(new ControlRecusaResponse("invalido"));
                }

                var r = await restauracoes.PedirAsync(new AtorDaPlataforma(http.Administrador()!.AdministradorId, http.Connection.RemoteIpAddress?.ToString()), id, mes, body.Motivo, cancellationToken);
                return r.Status switch
                {
                    StatusDaAcao.Feito or StatusDaAcao.JaEstava => Results.NoContent(),
                    StatusDaAcao.Invalida => Results.BadRequest(new ControlRecusaResponse("invalido")),
                    StatusDaAcao.NaoEncontrada => Results.NotFound(),
                    _ => Results.Json(new ControlRecusaResponse(r.Codigo ?? "recusada"), statusCode: StatusCodes.Status409Conflict),
                };
            })
            .WithName("controlPedirRestauracaoDeArquivo")
            .RequireControlSession(PermissoesDaPlataforma.ExportacaoDadosCliente)
            .WithBodyLimit(Body)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<ControlRecusaResponse>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<ControlRecusaResponse>(StatusCodes.Status409Conflict);
    }

    private static string Situacao(SituacaoDoMes s) =>
        s switch
        {
            SituacaoDoMes.Pedida => "pedida",
            SituacaoDoMes.Restaurada => "restaurada",
            SituacaoDoMes.Falhou => "falhou",
            _ => "arquivado",
        };

    private static string Resultado(ResultadoDoPedido r) =>
        r switch
        {
            ResultadoDoPedido.Pedida => "pedida",
            ResultadoDoPedido.JaPedida => "ja-pedida",
            ResultadoDoPedido.JaRestaurada => "ja-restaurada",
            _ => "nao-arquivado",
        };
}
