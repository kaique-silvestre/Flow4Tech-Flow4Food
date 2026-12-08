using System.Text.Json.Serialization;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Api;

/// <summary><c>Quantidade</c> is in the item's base unit, exact.</summary>
internal sealed record EmbalagemDto(string Nome, decimal Quantidade);

/// <summary>Average cost per <c>CustoMedioPor</c> (un, kg or L) and the value in stock of the session's unit.</summary>
internal sealed record CustoDoInsumoDto(long ValorEmEstoqueCentavos, long CustoMedioCentavos, string CustoMedioPor);

/// <summary><c>Custo</c> is null without <c>estoque:ver-custo</c> or while the unit holds no balance of the item.</summary>
internal sealed record InsumoDto(
    Guid Id,
    string Nome,
    string Categoria,
    string UnidadeBase,
    string? CodigoDeBarras,
    bool ControlaEstoque,
    bool Ativo,
    int Versao,
    List<EmbalagemDto> Embalagens,
    CustoDoInsumoDto? Custo);

/// <summary><c>Medida</c> is the base unit (default) or its multiple: kg for g, L for ml.</summary>
internal sealed record EmbalagemRequest(string? Nome, decimal Quantidade, string? Medida = null);

internal sealed record CriarInsumoRequest(string? Nome, string? Categoria, string? UnidadeBase, string? CodigoDeBarras = null, bool ControlaEstoque = true, List<EmbalagemRequest>? Embalagens = null);

internal sealed record AlterarInsumoRequest(string? Nome, string? Categoria, int Versao, string? CodigoDeBarras = null, bool ControlaEstoque = true, List<EmbalagemRequest>? Embalagens = null);

internal sealed record AtivarInsumoRequest([property: JsonRequired] bool Ativo, int Versao);

internal sealed record EstoqueErro(string Codigo);

internal static class EstoqueEndpoints
{
    private const long Body = 8 * 1024;

    public static void MapEstoque(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/estoque/insumos", async (RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
                Results.Ok((await insumos.ListarAsync(request, cancellationToken)).Select(i => Dto(i.Insumo, i.Saldo)).ToList()))
            .WithName("listInsumos")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Ver)
            .Produces<List<InsumoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/estoque/insumos", async (CriarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.CriarAsync(request, new DadosDoInsumo(body.Nome, body.Categoria, body.CodigoDeBarras, body.ControlaEstoque, Domain(body.Embalagens)), body.UnidadeBase, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Json(Dto(r.Insumo!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.CriarInsumo)
            .Produces<InsumoDto>(StatusCodes.Status201Created)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/insumos/{id:guid}", async (Guid id, AlterarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.AlterarAsync(request, id, new DadosDoInsumo(body.Nome, body.Categoria, body.CodigoDeBarras, body.ControlaEstoque, Domain(body.Embalagens)), body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Ok(Dto(r.Insumo!)) : Erro(r.Resultado);
            })
            .WithName("alterarInsumo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.EditarInsumo)
            .Produces<InsumoDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/insumos/{id:guid}/ativo", async (Guid id, AtivarInsumoRequest body, RequestContextAccessor request, GestaoDeInsumos insumos, CancellationToken cancellationToken) =>
            {
                var r = await insumos.DefinirAtivoAsync(request, id, body.Ativo, body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoInsumo.Ok ? Results.Ok(Dto(r.Insumo!)) : Erro(r.Resultado);
            })
            .WithName("definirInsumoAtivo")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.DesativarInsumo)
            .Produces<InsumoDto>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);
    }

    private static List<NovaEmbalagem>? Domain(List<EmbalagemRequest>? embalagens) => embalagens?.Select(e => new NovaEmbalagem(e?.Nome, e?.Quantidade ?? 0, e?.Medida)).ToList();

    private static InsumoDto Dto(Insumo i, Saldo? saldo = null) => new(
        i.Id,
        i.Nome,
        i.Categoria,
        i.UnidadeBase,
        i.CodigoDeBarras,
        i.ControlaEstoque,
        i.Ativo,
        i.Versao,
        i.Embalagens.Select(e => new EmbalagemDto(e.Nome, e.Quantidade)).ToList(),
        saldo is not null && CustoMedio.Centavos(saldo.Quantidade, saldo.ValorCentavos, i.UnidadeBase) is { } medio
            ? new CustoDoInsumoDto(saldo.ValorCentavos, medio, CustoMedio.Por(i.UnidadeBase))
            : null);

    private static IResult Erro(ResultadoDoInsumo resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoInsumo.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoInsumo.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDoInsumo.CodigoDeBarrasEmUso => (StatusCodes.Status409Conflict, "codigo-de-barras-em-uso"),
            ResultadoDoInsumo.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
