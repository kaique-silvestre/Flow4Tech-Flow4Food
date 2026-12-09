using Flow4Tech.Compras.Application;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;

namespace Flow4Tech.Api;

/// <summary>The template of the stock sheet: the columns, the row types, a small valid example (CSV with ";") and the limits.</summary>
internal sealed record ModeloDaImportacaoDeEstoqueDto(List<string> Colunas, List<string> Tipos, List<string> Formatos, string ExemploCsv, int LinhasMaximas, int BytesMaximos);

/// <summary>A sheet sent as JSON: <c>Formato</c> is <c>csv</c> or <c>xlsx</c>, <c>ConteudoBase64</c> the file bytes in base64 (up to 1 MiB of file).</summary>
internal sealed record ArquivoDeEstoqueRequest(string? Formato, string? ConteudoBase64);

/// <summary>What one data row does. <c>Tipo</c> is insumo, fornecedor or saldo; <c>Acao</c> is <c>criar</c> or <c>sem-mudanca</c>.</summary>
internal sealed record ItemDaPreviaDeEstoqueDto(string Tipo, string Chave, string Acao, int Linha);

internal sealed record ResumoDaImportacaoDeEstoqueDto(int InsumosCriados, int InsumosExistentes, int FornecedoresCriados, int FornecedoresExistentes, int SaldosLancados, int SaldosJaLancados);

/// <summary>The preview, or the report of a refused apply: <c>Valida</c> is false when <c>Erros</c> is not empty. Nothing was written.</summary>
internal sealed record PreviaDaImportacaoDeEstoqueDto(bool Valida, List<ErroDeLinhaDto> Erros, List<ItemDaPreviaDeEstoqueDto> Itens, ResumoDaImportacaoDeEstoqueDto Resumo);

internal sealed record ImportacaoDeEstoqueAplicadaDto(ResumoDaImportacaoDeEstoqueDto Resumo);

internal static class EstoqueImportacaoEndpoints
{
    // 1 MiB of file is 1.4 MiB in base64.
    private const long Body = 1_500_000;

    public static void MapImportacaoDeEstoque(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/estoque/importacao/modelo", () => Results.Ok(new ModeloDaImportacaoDeEstoqueDto(
                [.. ModeloDaImportacaoDeEstoque.Colunas],
                [.. ModeloDaImportacaoDeEstoque.Tipos],
                ["csv", "xlsx"],
                ModeloDaImportacaoDeEstoque.ExemploCsv,
                ModeloDaImportacaoDeEstoque.LinhasMaximas,
                ModeloDaImportacaoDeEstoque.BytesMaximos)))
            .WithName("modeloDaImportacaoDeEstoque")
            .RequireSession()
            .RequirePermission(EstoquePermissions.Importar)
            .Produces<ModeloDaImportacaoDeEstoqueDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Reads and checks every row against the stock and says what would be created. Writes nothing (no row, no audit record, no event).
        app.MapPost("/estoque/importacao/previa", async (ArquivoDeEstoqueRequest body, RequestContextAccessor request, GestaoDaImportacaoDeEstoque importacao, CancellationToken cancellationToken) =>
            {
                if (CardapioImportacaoEndpoints.Arquivo(body.Formato, body.ConteudoBase64) is not var (formato, conteudo))
                {
                    return Results.Json(new ImportacaoErro("formato-invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await importacao.ValidarAsync(request, formato, conteudo, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDaImportacaoDeEstoque.ArquivoInvalido => CardapioImportacaoEndpoints.ErroDeArquivo(r.Leitura!),
                    ResultadoDaImportacaoDeEstoque.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Ok(Previa(r.Plano!)),
                };
            })
            .WithName("previaDaImportacaoDeEstoque")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.Importar)
            .Produces<PreviaDaImportacaoDeEstoqueDto>()
            .Produces<ImportacaoErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // All or nothing. 200 with the counts (all zero for a repeat of the same sheet), 422 with the report when a row is wrong.
        app.MapPost("/estoque/importacao", async (ArquivoDeEstoqueRequest body, RequestContextAccessor request, GestaoDaImportacaoDeEstoque importacao, CancellationToken cancellationToken) =>
            {
                if (CardapioImportacaoEndpoints.Arquivo(body.Formato, body.ConteudoBase64) is not var (formato, conteudo))
                {
                    return Results.Json(new ImportacaoErro("formato-invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await importacao.AplicarAsync(request, formato, conteudo, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDaImportacaoDeEstoque.Ok => Results.Ok(new ImportacaoDeEstoqueAplicadaDto(Dto(r.Resumo!))),
                    ResultadoDaImportacaoDeEstoque.ComErros => Results.Json(Previa(r.Plano!), statusCode: StatusCodes.Status422UnprocessableEntity),
                    ResultadoDaImportacaoDeEstoque.ArquivoInvalido => CardapioImportacaoEndpoints.ErroDeArquivo(r.Leitura!),
                    ResultadoDaImportacaoDeEstoque.Desatualizada => Results.Json(new ImportacaoErro("estoque-desatualizado"), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.StatusCode(StatusCodes.Status403Forbidden),
                };
            })
            .WithName("importarEstoque")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.Importar)
            .Produces<ImportacaoDeEstoqueAplicadaDto>()
            .Produces<ImportacaoErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ImportacaoErro>(StatusCodes.Status409Conflict)
            .Produces<PreviaDaImportacaoDeEstoqueDto>(StatusCodes.Status422UnprocessableEntity);
    }

    private static PreviaDaImportacaoDeEstoqueDto Previa(PlanoDaImportacaoDeEstoque plano) => new(
        plano.Valido,
        [.. plano.Erros.Select(e => new ErroDeLinhaDto(e.Linha, e.Coluna, e.Mensagem))],
        [.. plano.Itens.Select(i => new ItemDaPreviaDeEstoqueDto(i.Tipo, i.Chave, i.Acao, i.Linha))],
        Dto(plano.Resumo));

    private static ResumoDaImportacaoDeEstoqueDto Dto(ResumoDaImportacaoDeEstoque r) =>
        new(r.InsumosCriados, r.InsumosExistentes, r.FornecedoresCriados, r.FornecedoresExistentes, r.SaldosLancados, r.SaldosJaLancados);
}
