using System.Text.Json.Serialization;
using Flow4Tech.Estoque.Application;

namespace Flow4Tech.Api;

internal sealed record UnidadeDeDestinoDto(Guid Id, string Nome);

/// <summary><c>Medida</c>: blank for the base unit, kg, L or the name of a package. <c>Chave</c> makes a repeat harmless. The stock leaves from the session's unit.</summary>
internal sealed record TransferirEstoqueRequest(
    [property: JsonRequired] Guid UnidadeDestinoId,
    [property: JsonRequired] decimal Quantidade,
    [property: JsonRequired] Guid Chave,
    string? Medida = null,
    string? Observacao = null);

internal static class TransferenciasEndpoints
{
    private const long Body = 4 * 1024;

    public static void MapTransferencias(this IEndpointRouteBuilder app)
    {
        app.MapGet("/estoque/transferencias/destinos", async (RequestContextAccessor request, GestaoDeTransferencias transferencias, CancellationToken cancellationToken) =>
                Results.Ok((await transferencias.DestinosAsync(request, cancellationToken)).Select(u => new UnidadeDeDestinoDto(u.Id, u.Nome)).ToList()))
            .WithName("listDestinosDeTransferencia")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Transferir)
            .Produces<List<UnidadeDeDestinoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/estoque/insumos/{id:guid}/transferencias", async (Guid id, TransferirEstoqueRequest body, RequestContextAccessor request, GestaoDeTransferencias transferencias, CancellationToken cancellationToken) =>
                Resposta(await transferencias.TransferirAsync(request, id, new PedidoDeTransferencia(body.UnidadeDestinoId, body.Quantidade, body.Medida, body.Observacao, body.Chave), cancellationToken)))
            .WithName("transferirEstoque")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.Transferir)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);
    }

    private static IResult Resposta(ResultadoDaTransferencia resultado)
    {
        if (resultado is ResultadoDaTransferencia.Ok)
        {
            return Results.NoContent();
        }

        if (resultado == ResultadoDaTransferencia.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaTransferencia.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaTransferencia.InsumoInativo => (StatusCodes.Status409Conflict, "insumo-inativo"),
            ResultadoDaTransferencia.SemControle => (StatusCodes.Status409Conflict, "sem-controle"),
            ResultadoDaTransferencia.SaldoInsuficiente => (StatusCodes.Status409Conflict, "saldo-insuficiente"),
            ResultadoDaTransferencia.ChaveReutilizada => (StatusCodes.Status409Conflict, "chave-reutilizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
