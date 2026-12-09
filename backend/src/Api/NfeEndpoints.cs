using System.Text.Json.Serialization;
using Flow4Tech.Compras.Application;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary><c>Arquivo</c>: the XML of the note, in base64.</summary>
internal sealed record LerNotaRequest([property: JsonRequired] byte[] Arquivo);

/// <summary><c>InsumoId</c> null: the line does not enter the stock. <c>Quantidade</c> is in <c>Medida</c> (blank for the base unit).</summary>
internal sealed record EscolhaDaNotaRequest([property: JsonRequired] int Linha, Guid? InsumoId = null, decimal? Quantidade = null, string? Medida = null);

/// <summary>
/// Every line of the note goes in <c>Itens</c>. <c>CompraId</c>: the scheduled purchase it delivers; without it a new purchase, <c>Tipo</c> vista (default) or prazo. <c>Chave</c> makes a repeat harmless.
/// </summary>
internal sealed record ImportarNotaRequest([property: JsonRequired] byte[] Arquivo, [property: JsonRequired] Guid Chave, List<EscolhaDaNotaRequest>? Itens = null, Guid? CompraId = null, string? Tipo = null, DateOnly? VenceEm = null, string? Observacao = null);

internal sealed record ItemDaNotaDto(int Linha, string Codigo, string Descricao, string Unidade, decimal Quantidade, long ValorCentavos, Guid? InsumoId, decimal? QuantidadeSugerida, string? Medida, string? CasadoPor, bool Ignorado);

internal sealed record CompraPendenteDto(Guid Id, long Numero, DateTimeOffset? PrevistoPara);

internal sealed record NotaDto(string ChaveDeAcesso, long Numero, string Cnpj, string Emitente, long TotalCentavos, DateOnly? VenceEm, Guid? FornecedorId, string? Fornecedor, long? JaImportadaNaCompra, List<ItemDaNotaDto> Itens, List<CompraPendenteDto> Pendentes);

internal static class NfeEndpoints
{
    // The file in base64 plus the choices of up to 100 lines.
    private const long Body = (LeitorDeNfe.MaximoDeBytes * 4 / 3) + (32 * 1024);

    public static void MapNfe(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost("/compras/nfe/leitura", async (LerNotaRequest body, RequestContextAccessor request, ImportacaoDeNfe nfe, CancellationToken cancellationToken) =>
            {
                var (recusa, lida) = await nfe.LerAsync(request, body.Arquivo ?? [], cancellationToken);
                return lida is null ? Erro(recusa!.Value) : Results.Ok(Dto(lida));
            })
            .WithName("lerNfe")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.ImportarNfe)
            .Produces<NotaDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status413PayloadTooLarge);

        app.MapPost("/compras/nfe", async (ImportarNotaRequest body, RequestContextAccessor request, ImportacaoDeNfe nfe, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var itens = body.Itens?.Select(i => i is null ? null! : new EscolhaDaNota(i.Linha, i.InsumoId, i.Quantidade, i.Medida)).ToList();
                var r = await nfe.ImportarAsync(request, body.Arquivo ?? [], new PedidoDeImportacao(body.Chave, itens, body.CompraId, body.Tipo, body.VenceEm, body.Observacao), cancellationToken);
                if (r.Arquivo is { } arquivo)
                {
                    return Erro(arquivo);
                }

                if (r.Recusa is { } recusa)
                {
                    return Erro(recusa);
                }

                if (r.Compra is not { } feita)
                {
                    return ComprasEndpoints.Erro(r.Resultado);
                }

                var dto = ComprasEndpoints.Dto(feita.Itens[0], feita, await ComprasEndpoints.NomesAsync(request, contas, unitOfWork, cancellationToken));
                return Results.Json(dto, statusCode: r.Resultado == ResultadoDaCompra.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            })
            .WithName("importarNfe")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.ImportarNfe)
            .Produces<CompraDto>(StatusCodes.Status201Created)
            .Produces<CompraDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status413PayloadTooLarge);
    }

    private static NotaDto Dto(NotaParaConferir n) => new(
        n.Nota.ChaveDeAcesso,
        n.Nota.Numero,
        n.Nota.Cnpj,
        n.Nota.Emitente,
        n.Nota.TotalCentavos,
        n.Nota.Vencimento,
        n.Fornecedor?.Id,
        n.Fornecedor?.Nome,
        n.JaImportadaNaCompra,
        [.. n.Itens.Select(s => new ItemDaNotaDto(s.Item.Linha, s.Item.Codigo, s.Item.Descricao, s.Item.Unidade, s.Item.Quantidade, s.Item.ValorCentavos, s.InsumoId, s.Quantidade, s.Medida, s.CasadoPor, s.Ignorado))],
        [.. n.Pendentes.Select(c => new CompraPendenteDto(c.Id, c.Numero, c.PrevistoPara))]);

    private static IResult Erro(RecusaDaNota recusa) => Results.Json(
        new ComprasErro(recusa switch
        {
            RecusaDaNota.ArquivoGrande => "arquivo-grande",
            RecusaDaNota.NaoEhNfe => "nao-e-nfe",
            RecusaDaNota.NaoAutorizada => "nota-nao-autorizada",
            RecusaDaNota.ItensDemais => "itens-demais",
            _ => "arquivo-invalido",
        }),
        statusCode: StatusCodes.Status400BadRequest);

    private static IResult Erro(RecusaDaImportacao recusa) => Results.Json(
        new ComprasErro(recusa switch
        {
            RecusaDaImportacao.JaImportada => "nota-ja-importada",
            RecusaDaImportacao.FornecedorNaoCadastrado => "fornecedor-nao-cadastrado",
            RecusaDaImportacao.ItemForaDaCompra => "item-fora-da-compra",
            _ => "quantidade-nao-cabe",
        }),
        statusCode: StatusCodes.Status409Conflict);
}
