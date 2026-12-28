using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;

namespace Flow4Tech.Api;

/// <summary><c>Origem</c>: <c>produto</c>, <c>categoria</c> (then <c>CategoriaId</c> says which one) or <c>casa</c>.</summary>
internal sealed record AlvoDeMargemDto(int Percentual, string Origem, Guid? CategoriaId);

/// <summary>The item that takes the largest part of the cost of one portion.</summary>
internal sealed record InsumoQueMaisPesaDto(Guid InsumoId, string Nome, long CustoCentavos);

/// <summary>
/// <c>Situacao</c>: <c>abaixo</c>, <c>no-alvo</c>, <c>sem-ficha</c>, <c>custo-incompleto</c> or <c>sem-preco</c>. Cost, profit and margin are null whenever the cost is not known in full; <c>Herdado</c> is the target the
/// product would have without its own.
/// </summary>
internal sealed record MargemDoProdutoDto(
    Guid ProdutoId,
    string Codigo,
    string Nome,
    Guid CategoriaId,
    string Situacao,
    long PrecoCentavos,
    long? CustoCentavos,
    long? LucroCentavos,
    decimal? MargemPercentual,
    AlvoDeMargemDto Alvo,
    AlvoDeMargemDto Herdado,
    InsumoQueMaisPesaDto? MaisPesa);

internal sealed record MargemDaCategoriaDto(Guid Id, string Nome, Guid? CategoriaPaiId, bool Ativa, AlvoDeMargemDto Alvo, AlvoDeMargemDto Herdado);

/// <summary>The active products in the active unit. <c>AlvoDaCasa</c> is the setting <c>estoque.margem-minima</c>.</summary>
internal sealed record PainelDeMargemDto(int AlvoDaCasa, List<MargemDoProdutoDto> Produtos, List<MargemDaCategoriaDto> Categorias);

/// <summary><c>Percentual</c> (0 to 99) null: no target of its own, inherit again.</summary>
internal sealed record DefinirAlvoDeMargemRequest(int? Percentual);

/// <summary>Target margin and the products that leave little (F4-0356). The area <c>margem</c> is born off; the module is Estoque, the address is under the menu because the screen is a tab of it.</summary>
internal static class MargemEndpoints
{
    private const long Body = 1024;

    public static void MapMargem(this IEndpointRouteBuilder app)
    {
        app.MapGet("/cardapio/margem", async (RequestContextAccessor request, GestaoDeMargem margem, CancellationToken cancellationToken) =>
                Results.Ok(Dto(await margem.PainelAsync(request, cancellationToken))))
            .WithName("getMargemDosProdutos")
            .RequireSession()
            .RequirePermission(MargemPermissions.Ver)
            .Produces<PainelDeMargemDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        MapAlvo(app, "produtos", "Produto", false);
        MapAlvo(app, "categorias", "Categoria", true);
    }

    private static void MapAlvo(IEndpointRouteBuilder app, string segmento, string nome, bool ehCategoria) =>
        app.MapPut($"/cardapio/margem/alvos/{segmento}/{{id:guid}}", async (Guid id, DefinirAlvoDeMargemRequest body, RequestContextAccessor request, GestaoDeMargem margem, CancellationToken cancellationToken) =>
                await margem.DefinirAlvoAsync(request, new AlvoConfigurado(id, ehCategoria), body.Percentual, cancellationToken) switch
                {
                    ResultadoDoAlvo.Ok => Results.NoContent(),
                    ResultadoDoAlvo.Invalido => Results.Json(new EstoqueErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                    _ => Results.Json(new EstoqueErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
                })
            .WithName($"definirAlvoDeMargemDe{nome}")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(MargemPermissions.ConfigurarAlvo)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);

    internal static PainelDeMargemDto Dto(PainelDeMargem painel) => new(
        painel.AlvoDaCasa,
        [.. painel.Produtos.Select(p => Dto(p, painel.Insumos))],
        [.. painel.Categorias.Select(c => new MargemDaCategoriaDto(c.Id, c.Nome, c.CategoriaPaiId, c.Ativa, Dto(c.Alvo), Dto(c.Herdado)))]);

    private static MargemDoProdutoDto Dto(MargemDoProduto m, IReadOnlyDictionary<Guid, string> insumos)
    {
        var (situacao, custo, margem, maisPesa) = m.Avaliacao;
        long? centavos = custo is { Completo: true } ? custo.Centavos : null;
        return new MargemDoProdutoDto(
            m.ProdutoId,
            m.Codigo,
            m.Nome,
            m.CategoriaId,
            situacao switch
            {
                SituacaoDaMargem.Abaixo => "abaixo",
                SituacaoDaMargem.NoAlvo => "no-alvo",
                SituacaoDaMargem.SemFicha => "sem-ficha",
                SituacaoDaMargem.CustoIncompleto => "custo-incompleto",
                _ => "sem-preco",
            },
            m.PrecoCentavos,
            centavos,
            margem is null ? null : m.PrecoCentavos - centavos,
            margem,
            Dto(m.Alvo),
            Dto(m.Herdado),
            maisPesa is null ? null : new InsumoQueMaisPesaDto(maisPesa.InsumoId, insumos[maisPesa.InsumoId], maisPesa.Centavos));
    }

    private static AlvoDeMargemDto Dto(AlvoDeMargem alvo) => new(
        alvo.Percentual,
        alvo.Origem switch
        {
            OrigemDoAlvo.Produto => "produto",
            OrigemDoAlvo.Categoria => "categoria",
            _ => "casa",
        },
        alvo.CategoriaId);
}
