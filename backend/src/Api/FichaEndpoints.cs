using Flow4Tech.Cardapio.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary>An item (quantity in its base unit) or a sub-recipe (in its measure), one of the two ids.</summary>
internal sealed record LinhaDaFichaRequest(decimal Quantidade, Guid? InsumoId = null, Guid? ReceitaId = null, decimal PerdaPercentual = 0);

/// <summary>No lines removes the recipe. <c>Versao</c> is the one read, 0 when there was none.</summary>
internal sealed record FichaRequest(List<LinhaDaFichaRequest>? Itens, int Versao = 0, decimal Rendimento = 1);

/// <summary>A sub-recipe: <c>Medida</c> (un, g, ml) is the measure of <c>Rendimento</c>. No lines removes it.</summary>
internal sealed record ReceitaRequest(List<LinhaDaFichaRequest>? Itens, string? Nome = null, string? Medida = null, decimal Rendimento = 1, int Versao = 0);

internal sealed record FichaSalvaDto(Guid Id, int Versao);

internal sealed record LinhaDaFichaDto(Guid? InsumoId, Guid? ReceitaId, decimal Quantidade, decimal PerdaPercentual, long? CustoCentavos);

/// <summary>
/// <c>Id</c> is the product's, the option's or the sub-recipe's. <c>Producao</c> is null for a sub-recipe or when no item is controlled. Cost and margin are null without <c>cardapio:custo-ver</c>;
/// the margin is also null while the cost is incomplete.
/// </summary>
internal sealed record FichaDto(
    Guid Id,
    string Tipo,
    string? Nome,
    string? Medida,
    decimal Rendimento,
    int Versao,
    List<LinhaDaFichaDto> Itens,
    int? Producao,
    long? CustoCentavos,
    bool CustoIncompleto,
    decimal? MargemPercentual,
    bool? MargemBaixa);

internal sealed record InsumoDaFichaDto(Guid Id, string Nome, string UnidadeBase, bool Ativo, bool ControlaEstoque, decimal Disponivel);

internal sealed record FichasDto(List<FichaDto> Fichas, List<InsumoDaFichaDto> Insumos);

/// <summary>A product with a recipe; <c>Quantidade</c> null: nothing limits it. A product not listed has no recipe.</summary>
internal sealed record ProducaoDto(Guid ProdutoId, int? Quantidade);

internal static class FichaEndpoints
{
    private const long Body = 16 * 1024;

    public static void MapFichas(this IEndpointRouteBuilder app)
    {
        app.MapGet("/estoque/fichas", async (RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
            {
                var painel = await fichas.PainelAsync(request, cancellationToken);
                return Results.Ok(new FichasDto(
                    [.. painel.Fichas.Select(Dto)],
                    [.. painel.Insumos.Select(i => new InsumoDaFichaDto(i.Insumo.Id, i.Insumo.Nome, i.Insumo.UnidadeBase, i.Insumo.Ativo, i.Insumo.ControlaEstoque, i.Disponivel))]));
            })
            .WithName("listFichas")
            .RequireSession()
            .RequirePermission(FichaPermissions.Ver)
            .Produces<FichasDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/estoque/producao", async (RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
                Results.Ok((await fichas.ProducaoAsync(request, cancellationToken)).Select(p => new ProducaoDto(p.ProdutoId, p.Quantidade)).ToList()))
            .WithName("listProducaoPossivel")
            .RequireSession()
            .RequirePermission(CardapioPermissions.Ver)
            .Produces<List<ProducaoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/estoque/fichas/produtos/{id:guid}", (Guid id, FichaRequest body, RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
                SalvarAsync(fichas, request, TiposDeFicha.Produto, id, new DadosDaFicha(null, null, body.Rendimento, body.Versao, Linhas(body.Itens)), cancellationToken))
            .WithName("salvarFichaDoProduto")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FichaPermissions.Editar)
            .Produces<FichaSalvaDto>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/fichas/opcoes/{id:guid}", (Guid id, FichaRequest body, RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
                SalvarAsync(fichas, request, TiposDeFicha.Opcao, id, new DadosDaFicha(null, null, body.Rendimento, body.Versao, Linhas(body.Itens)), cancellationToken))
            .WithName("salvarFichaDaOpcao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FichaPermissions.Editar)
            .Produces<FichaSalvaDto>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPost("/estoque/fichas/receitas", (ReceitaRequest body, RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
                body.Itens is { Count: > 0 }
                    ? SalvarAsync(fichas, request, TiposDeFicha.Receita, null, Dados(body) with { Versao = 0 }, cancellationToken)
                    : Task.FromResult(Erro(ResultadoDaFicha.Invalido)))
            .WithName("criarReceita")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FichaPermissions.Editar)
            .Produces<FichaSalvaDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        app.MapPut("/estoque/fichas/receitas/{id:guid}", (Guid id, ReceitaRequest body, RequestContextAccessor request, GestaoDeFichas fichas, CancellationToken cancellationToken) =>
                SalvarAsync(fichas, request, TiposDeFicha.Receita, id, Dados(body), cancellationToken))
            .WithName("salvarReceita")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(FichaPermissions.Editar)
            .Produces<FichaSalvaDto>()
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> SalvarAsync(GestaoDeFichas fichas, IRequestContext request, string tipo, Guid? id, DadosDaFicha dados, CancellationToken cancellationToken)
    {
        var r = await fichas.SalvarAsync(request, tipo, id, dados, cancellationToken);
        return r.Resultado switch
        {
            ResultadoDaFicha.Ok => Results.Ok(new FichaSalvaDto(r.Id, r.Versao)),
            ResultadoDaFicha.Removida => Results.NoContent(),
            _ => Erro(r.Resultado),
        };
    }

    private static IResult Erro(ResultadoDaFicha resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDaFicha.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaFicha.Ciclo => (StatusCodes.Status409Conflict, "ciclo"),
            ResultadoDaFicha.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDaFicha.Ocupado => (StatusCodes.Status409Conflict, "fichas-ocupadas"),
            ResultadoDaFicha.ReceitaEmUso => (StatusCodes.Status409Conflict, "receita-em-uso"),
            ResultadoDaFicha.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }

    private static DadosDaFicha Dados(ReceitaRequest body) => new(body.Nome, body.Medida, body.Rendimento, body.Versao, Linhas(body.Itens));

    private static List<Componente> Linhas(List<LinhaDaFichaRequest>? itens) =>
        itens?.Select(i => new Componente(i?.InsumoId, i?.ReceitaId, i?.Quantidade ?? 0, i?.PerdaPercentual ?? 0)).ToList() ?? [];

    private static FichaDto Dto(FichaNaUnidade f) => new(
        f.Ficha.Id,
        f.Ficha.Tipo,
        f.Ficha.Nome,
        f.Ficha.Unidade,
        f.Ficha.Rendimento,
        f.Ficha.Versao,
        [.. f.Ficha.Itens.Select((i, n) => new LinhaDaFichaDto(i.InsumoId, i.ReceitaId, i.Quantidade, i.PerdaPercentual, f.CustoDasLinhas?[n]))],
        f.Producao,
        f.Custo?.Centavos,
        f.Custo is { Completo: false },
        f.Margem,
        f.MargemBaixa);
}
