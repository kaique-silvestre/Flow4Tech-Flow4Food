using System.Text.Json.Serialization;
using Flow4Tech.Estoque.Application;

namespace Flow4Tech.Api;

/// <summary>Exactly one of <c>InsumoId</c> (<c>Medida</c> as in an entry) or <c>ProdutoId</c> (portions of its recipe). <c>Chave</c> makes a repeat harmless.</summary>
internal sealed record BaixaRequest(
    [property: JsonRequired] decimal Quantidade,
    string? Motivo,
    [property: JsonRequired] Guid Chave,
    Guid? InsumoId = null,
    Guid? ProdutoId = null,
    string? Medida = null,
    string? Consumidor = null);

internal sealed record EstornoDeBaixaRequest(string? Motivo, [property: JsonRequired] Guid Chave);

/// <summary><c>Quantidade</c> in the item's base unit, or portions. <c>CustoCentavos</c> is null without <c>estoque:ver-custo</c>.</summary>
internal sealed record BaixaDto(Guid Id, string Tipo, decimal Quantidade, string Motivo, string? Consumidor, long? CustoCentavos, bool CustoCompleto, DateTimeOffset Quando);

internal static class BaixasEndpoints
{
    private const long Body = 8 * 1024;

    public static void MapBaixas(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/estoque/perdas", async (BaixaRequest body, RequestContextAccessor request, GestaoDeBaixas baixas, CancellationToken cancellationToken) =>
                Resposta(await baixas.RegistrarAsync(request, TiposDeBaixa.Perda, Dados(body), cancellationToken)))
            .WithName("registrarPerda")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.RegistrarPerda)
            .Produces<BaixaDto>(StatusCodes.Status201Created)
            .Produces<BaixaDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        // The route only asks to see the stock: the consumption permission is limited, so the service asks it with the cost.
        app.MapPost("/estoque/consumos", async (BaixaRequest body, RequestContextAccessor request, GestaoDeBaixas baixas, CancellationToken cancellationToken) =>
                Resposta(await baixas.RegistrarAsync(request, TiposDeBaixa.ConsumoInterno, Dados(body), cancellationToken)))
            .WithName("registrarConsumoInterno")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<BaixaDto>(StatusCodes.Status201Created)
            .Produces<BaixaDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        // Which reversal permission applies depends on what was registered: the service asks it.
        app.MapPost("/estoque/baixas/{id:guid}/estorno", async (Guid id, EstornoDeBaixaRequest body, RequestContextAccessor request, GestaoDeBaixas baixas, CancellationToken cancellationToken) =>
                Resposta(await baixas.EstornarAsync(request, id, body.Motivo, body.Chave, cancellationToken)))
            .WithName("estornarBaixa")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<BaixaDto>(StatusCodes.Status201Created)
            .Produces<BaixaDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);
    }

    private static DadosDaBaixa Dados(BaixaRequest b) => new(b.InsumoId, b.ProdutoId, b.Quantidade, b.Medida, b.Motivo, b.Consumidor, b.Chave);

    private static IResult Resposta(RespostaDaBaixa r)
    {
        if (r.Baixa is { } b)
        {
            return Results.Json(
                new BaixaDto(b.Id, b.Tipo, b.Quantidade, b.Motivo, b.Consumidor, r.VeCusto ? b.CustoCentavos : null, b.CustoCompleto, b.CriadaEm),
                statusCode: r.Resultado == ResultadoDaBaixa.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
        }

        if (r.Resultado == ResultadoDaBaixa.SemPermissao)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = r.Resultado switch
        {
            ResultadoDaBaixa.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaBaixa.InsumoInativo => (StatusCodes.Status409Conflict, "insumo-inativo"),
            ResultadoDaBaixa.SemControle => (StatusCodes.Status409Conflict, "sem-controle"),
            ResultadoDaBaixa.SemFicha => (StatusCodes.Status409Conflict, "sem-ficha"),
            ResultadoDaBaixa.ChaveReutilizada => (StatusCodes.Status409Conflict, "chave-reutilizada"),
            ResultadoDaBaixa.JaEstornada => (StatusCodes.Status409Conflict, "ja-estornado"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
