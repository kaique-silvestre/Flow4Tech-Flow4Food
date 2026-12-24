using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>The template of a register sheet: the columns, the formats, a small valid example (CSV with ";") and the limits.</summary>
internal sealed record ModeloDaImportacaoDeCadastroDto(List<string> Colunas, List<string> Formatos, string ExemploCsv, int LinhasMaximas, int BytesMaximos);

/// <summary>What one data row does: <c>Acao</c> is <c>criar</c>, <c>atualizar</c> or <c>sem-mudanca</c>. <c>Chave</c> is a label (a name), never a contact or a document.</summary>
internal sealed record ItemDaPreviaDeCadastroDto(int Linha, string Chave, string Acao);

/// <summary><c>TotalCentavos</c> is the money the rows that are written carry (0 for customers): the owner checks it against the old system.</summary>
internal sealed record ResumoDeCadastroDto(int Criados, int Atualizados, int SemMudanca, long TotalCentavos);

/// <summary>The preview, or the report of a refused apply: <c>Valida</c> is false when <c>Erros</c> is not empty. Nothing was written.</summary>
internal sealed record PreviaDeCadastroDto(bool Valida, List<ErroDeLinhaDto> Erros, List<ItemDaPreviaDeCadastroDto> Itens, ResumoDeCadastroDto Resumo);

/// <summary><c>JaAplicada</c> is true when the import id had already been applied (same file). A sheet that changes nothing answers 200 with zero counts and records no import (there is nothing to undo).</summary>
internal sealed record CadastroAplicadoDto(Guid ImportacaoId, bool JaAplicada, ResumoDeCadastroDto Resumo);

internal sealed record CadastroDesfeitoDto(Guid ImportacaoId, int Revertidos);

/// <summary>An import of the summarized sales history, as the screen that undoes one lists it. <c>PrimeiroDia</c> and <c>UltimoDia</c> are the days it created; <c>Desfeita</c> is true once undone.</summary>
internal sealed record ImportacaoDoHistoricoDto(Guid Id, DateTimeOffset CriadoEm, Guid CriadoPor, string? CriadoPorNome, Guid UnidadeId, string? UnidadeNome, DateOnly PrimeiroDia, DateOnly UltimoDia, int Dias, long TotalCentavos, bool Desfeita, DateTimeOffset? DesfeitaEm);

internal sealed record ImportacoesDoHistoricoDto(List<ImportacaoDoHistoricoDto> Importacoes);

/// <summary>
/// Preview, apply and undo of the registers imported by sheet (F4-0235): customers, open commissions, open bills and recipes (F4-0253) share one shape, one engine and the file limits of the other imports. Error codes:
/// <c>formato-invalido</c>, <c>arquivo-invalido</c>, <c>arquivo-grande</c>, <c>linhas-demais</c>, <c>arquivo-com-macro</c>, <c>arquivo-com-formula</c> (with <c>Linha</c>), <c>invalido</c> (400);
/// <c>importacao-nao-encontrada</c> (404); <c>importacao-id-reutilizado</c>, <c>cadastro-desatualizado</c>, <c>importacao-ja-desfeita</c>, <c>importacao-nao-recente</c> and, when an undo is blocked, the reason
/// (<c>cliente-com-fiado</c>, <c>comissao-ja-paga</c>, <c>conta-com-pagamento</c>, <c>ficha-alterada-depois</c>, <c>ficha-ja-usada-em-venda</c>), and <c>fichas-ocupadas</c> when sales in flight keep the recipes lock busy for about a second (apply and undo, nothing written: try again) (409). The summarized sales history (F4-0254) shares the shape under <c>/relatorios/historico-legado/importacao</c> (its undo is never blocked).
/// </summary>
internal static class CadastrosImportacaoEndpoints
{
    // 1 MiB of file is 1.4 MiB in base64.
    private const long Body = 1_500_000;

    public static void MapImportacaoDeCadastros(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        Mapear<ImportadorDeClientes>(app, "/clientes/importacao", "DeClientes", ClientesPermissions.Importar, ModeloDaImportacaoDeClientes.Colunas, ModeloDaImportacaoDeClientes.ExemploCsv);
        Mapear<ImportadorDeComissoes>(app, "/equipe/comissoes/importacao", "DeComissoes", EquipePermissions.ImportarComissoes, ModeloDaImportacaoDeComissoes.Colunas, ModeloDaImportacaoDeComissoes.ExemploCsv);
        Mapear<ImportadorDeContasAPagar>(app, "/financeiro/contas-a-pagar/importacao", "DeContasAPagar", FinanceiroPermissions.ImportarContas, ModeloDaImportacaoDeContas.Colunas, ModeloDaImportacaoDeContas.ExemploCsv);
        Mapear<ImportadorDeFichas>(app, "/estoque/fichas/importacao", "DeFichas", FichaPermissions.Importar, ModeloDaImportacaoDeFichas.Colunas, ModeloDaImportacaoDeFichas.ExemploCsv);
        Mapear<ImportadorDoHistoricoLegado>(app, "/relatorios/historico-legado/importacao", "DoHistoricoLegado", RelatoriosPermissions.ImportarHistorico, ModeloDoHistoricoLegado.Colunas, ModeloDoHistoricoLegado.ExemploCsv);

        // The imports of the history, newest first, undone ones included: any of them can be undone at any time, so the screen needs to find the old ones.
        app.MapGet("/relatorios/historico-legado/importacoes", async (RequestContextAccessor request, ConsultaDasImportacoesDoHistorico consulta, CancellationToken cancellationToken) =>
                Results.Ok(new ImportacoesDoHistoricoDto([.. (await consulta.ListarAsync(request, cancellationToken)).Select(i => new ImportacaoDoHistoricoDto(i.Id, i.CriadoEm, i.CriadoPor, i.CriadoPorNome, i.UnidadeId, i.UnidadeNome, i.PrimeiroDia, i.UltimoDia, i.Dias, i.TotalCentavos, i.Desfeita, i.DesfeitaEm))])))
            .WithName("listarImportacoesDoHistoricoLegado")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.ImportarHistorico)
            .Produces<ImportacoesDoHistoricoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static void Mapear<T>(IEndpointRouteBuilder app, string rota, string nome, string permissao, IReadOnlyList<string> colunas, string exemplo)
        where T : class, IImportadorDeCadastro
    {
        app.MapGet(rota + "/modelo", () => Results.Ok(new ModeloDaImportacaoDeCadastroDto([.. colunas], ["csv", "xlsx"], exemplo, PlanilhaDeCadastro.LinhasMaximas, PlanilhaDeCadastro.BytesMaximos)))
            .WithName("modeloDaImportacao" + nome)
            .RequireSession()
            .RequirePermission(permissao)
            .Produces<ModeloDaImportacaoDeCadastroDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Reads and plans every row against the stored data. Writes nothing (no row, no audit record, no event).
        app.MapPost(rota + "/previa", async (PreviaDaImportacaoRequest body, RequestContextAccessor request, MotorDeImportacaoDeCadastros motor, T importador, CancellationToken cancellationToken) =>
            {
                if (CardapioImportacaoEndpoints.Arquivo(body.Formato, body.ConteudoBase64) is not var (formato, conteudo))
                {
                    return Results.Json(new ImportacaoErro("formato-invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await motor.ValidarAsync(request, importador, formato, conteudo, cancellationToken);
                return r.Resultado == ResultadoDoCadastro.ArquivoInvalido ? CardapioImportacaoEndpoints.ErroDeArquivo(r.Leitura!) : Results.Ok(Previa(r.Plano!));
            })
            .WithName("previaDaImportacao" + nome)
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(permissao)
            .Produces<PreviaDeCadastroDto>()
            .Produces<ImportacaoErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // All or nothing and idempotent by ImportacaoId. 201 when written, 200 when nothing needed writing or the id had already been applied, 422 with the report when a row is wrong.
        app.MapPost(rota, async (AplicarImportacaoRequest body, RequestContextAccessor request, MotorDeImportacaoDeCadastros motor, T importador, CancellationToken cancellationToken) =>
            {
                if (body.ImportacaoId == Guid.Empty || CardapioImportacaoEndpoints.Arquivo(body.Formato, body.ConteudoBase64) is not var (formato, conteudo))
                {
                    return Results.Json(new ImportacaoErro(body.ImportacaoId == Guid.Empty ? "invalido" : "formato-invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await motor.AplicarAsync(request, importador, body.ImportacaoId, formato, conteudo, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoCadastro.Ok when r.Resumo!.SemEscrita => Results.Ok(new CadastroAplicadoDto(body.ImportacaoId, false, Dto(r.Resumo))),
                    ResultadoDoCadastro.Ok => Results.Json(new CadastroAplicadoDto(body.ImportacaoId, false, Dto(r.Resumo!)), statusCode: StatusCodes.Status201Created),
                    ResultadoDoCadastro.JaAplicada => Results.Ok(new CadastroAplicadoDto(body.ImportacaoId, true, Dto(r.Resumo!))),
                    ResultadoDoCadastro.ComErros => Results.Json(Previa(r.Plano!), statusCode: StatusCodes.Status422UnprocessableEntity),
                    ResultadoDoCadastro.ArquivoInvalido => CardapioImportacaoEndpoints.ErroDeArquivo(r.Leitura!),
                    ResultadoDoCadastro.IdReutilizado => Results.Json(new ImportacaoErro("importacao-id-reutilizado"), statusCode: StatusCodes.Status409Conflict),
                    ResultadoDoCadastro.Desatualizada => Results.Json(new ImportacaoErro("cadastro-desatualizado"), statusCode: StatusCodes.Status409Conflict),
                    ResultadoDoCadastro.Ocupada => Results.Json(new ImportacaoErro(r.Motivo ?? "ocupado"), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Json(new ImportacaoErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("importar" + nome)
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(permissao)
            .Produces<CadastroAplicadoDto>(StatusCodes.Status201Created)
            .Produces<CadastroAplicadoDto>()
            .Produces<ImportacaoErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ImportacaoErro>(StatusCodes.Status409Conflict)
            .Produces<PreviaDeCadastroDto>(StatusCodes.Status422UnprocessableEntity);

        // Undoes the newest import of the kind (within a day), as a whole; nothing is changed when any piece of it has moved on.
        app.MapPost(rota + "/{importacaoId:guid}/desfazer", async (Guid importacaoId, RequestContextAccessor request, MotorDeImportacaoDeCadastros motor, T importador, CancellationToken cancellationToken) =>
            {
                var r = await motor.DesfazerAsync(request, importador, importacaoId, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoCadastro.Ok => Results.Ok(new CadastroDesfeitoDto(importacaoId, r.Revertidos)),
                    ResultadoDoCadastro.NaoEncontrada => Results.Json(new ImportacaoErro("importacao-nao-encontrada"), statusCode: StatusCodes.Status404NotFound),
                    ResultadoDoCadastro.JaDesfeita => Results.Json(new ImportacaoErro("importacao-ja-desfeita"), statusCode: StatusCodes.Status409Conflict),
                    ResultadoDoCadastro.NaoRecente => Results.Json(new ImportacaoErro("importacao-nao-recente"), statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Json(new ImportacaoErro(r.Motivo ?? "desfazer-bloqueado"), statusCode: StatusCodes.Status409Conflict),
                };
            })
            .WithName("desfazerImportacao" + nome)
            .RequireSession()
            .RequirePermission(permissao)
            .Produces<CadastroDesfeitoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ImportacaoErro>(StatusCodes.Status404NotFound)
            .Produces<ImportacaoErro>(StatusCodes.Status409Conflict);
    }

    internal static PreviaDeCadastroDto Previa(PlanoDeCadastro plano) => new(
        plano.Valido,
        [.. plano.Erros.Select(e => new ErroDeLinhaDto(e.Linha, e.Coluna, e.Mensagem))],
        [.. plano.Itens.Select(i => new ItemDaPreviaDeCadastroDto(i.Linha, i.Chave, i.Acao))],
        Dto(plano.Resumo));

    internal static ResumoDeCadastroDto Dto(ResumoDeCadastro r) => new(r.Criados, r.Atualizados, r.SemMudanca, r.TotalCentavos);
}
