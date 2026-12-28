using System.Text.Json.Serialization;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary><c>Divergencias</c> and <c>ValorCentavos</c> are null for whoever may not approve and while the count is open (the count is blind).</summary>
internal sealed record InventarioResumoDto(Guid Id, string Situacao, DateTimeOffset AbertaEm, string AbertaPor, string? DecididaPor, string? Motivo, int Itens, int? Divergencias, long? ValorCentavos);

/// <summary>
/// Quantities in the base unit. <c>Saldo</c> (the balance when the line was saved), <c>Diferenca</c>, <c>Reservado</c> and <c>ValorCentavos</c> are null for whoever may not approve and while the count is
/// open. <c>MovimentadoDepois</c>: the item moved after it was counted; the adjustment keeps that movement.
/// </summary>
internal sealed record InventarioItemDto(
    Guid InsumoId,
    string Nome,
    string Categoria,
    string UnidadeBase,
    List<EmbalagemDto> Embalagens,
    decimal? Contado,
    decimal? Saldo,
    decimal? Diferenca,
    decimal? Reservado,
    long? ValorCentavos,
    bool MovimentadoDepois);

internal sealed record InventarioDto(Guid Id, string Situacao, DateTimeOffset AbertaEm, List<InventarioItemDto> Itens);

internal sealed record InventarioAbertoDto(Guid Id);

/// <summary>
/// <c>Medida</c>: blank for the base unit, kg, L or the name of a package. With <c>Aberta</c> (only items in ml), <c>Medida</c> is the package and <c>Quantidade</c> the closed bottles.
/// </summary>
internal sealed record ContarItemRequest([property: JsonRequired] decimal Quantidade, string? Medida = null, GarrafaAbertaRequest? Aberta = null);

/// <summary>What is left in the open bottle, one of the two: <c>Quartos</c> (1 to 4, 4 = full) or <c>Ml</c> (up to the size of the bottle).</summary>
internal sealed record GarrafaAbertaRequest(int? Quartos = null, decimal? Ml = null);

internal sealed record DecidirContagemRequest(string? Motivo);

internal static class ContagensEndpoints
{
    private const long Body = 4 * 1024;

    public static void MapContagens(this IEndpointRouteBuilder app)
    {
        app.MapGet("/estoque/contagens", async (RequestContextAccessor request, GestaoDeContagens contagens, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var lista = await contagens.ListarAsync(request, cancellationToken);
                var nomes = await EstoqueEndpoints.NomesAsync(request, contas, unitOfWork, cancellationToken);
                return Results.Ok(lista.Select(r => new InventarioResumoDto(
                    r.Contagem.Id,
                    r.Contagem.Situacao,
                    r.Contagem.AbertaEm,
                    nomes.GetValueOrDefault(r.Contagem.AbertaPor, "Sistema"),
                    r.Contagem.DecididaPor is { } quem ? nomes.GetValueOrDefault(quem, "Sistema") : null,
                    r.Contagem.Motivo,
                    r.Itens,
                    r.Divergencias,
                    r.ValorCentavos)).ToList());
            })
            .WithName("listContagens")
            .RequireSession()
            .RequirePermission(EstoquePermissions.ContarInventario)
            .Produces<List<InventarioResumoDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/estoque/contagens/{id:guid}", async (Guid id, RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
                await contagens.VerAsync(request, id, cancellationToken) is { } c
                    ? Results.Ok(new InventarioDto(c.Contagem.Id, c.Contagem.Situacao, c.Contagem.AbertaEm, [.. c.Itens.Select(Dto)]))
                    : Erro(ResultadoDaContagem.NaoEncontrado))
            .WithName("verContagem")
            .RequireSession()
            .RequirePermission(EstoquePermissions.ContarInventario)
            .Produces<InventarioDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);

        app.MapPost("/estoque/contagens", async (RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
            {
                var r = await contagens.AbrirAsync(request, cancellationToken);
                return r.Resultado == ResultadoDaContagem.Ok ? Results.Json(new InventarioAbertoDto(r.Id!.Value), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("abrirContagem")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EstoquePermissions.ContarInventario)
            .Produces<InventarioAbertoDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

        Escrita(
            app.MapPut("/estoque/contagens/{id:guid}/itens/{insumoId:guid}", async (Guid id, Guid insumoId, ContarItemRequest body, RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
                Resposta(await contagens.ContarAsync(request, id, insumoId, body.Quantidade, body.Medida, body.Aberta is { } a ? new GarrafaAberta(a.Quartos, a.Ml) : null, cancellationToken))),
            "contarItem",
            EstoquePermissions.ContarInventario);

        Escrita(
            app.MapPost("/estoque/contagens/{id:guid}/enviar", async (Guid id, RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
                Resposta(await contagens.EnviarAsync(request, id, cancellationToken))),
            "enviarContagem",
            EstoquePermissions.ContarInventario);

        Escrita(
            app.MapPost("/estoque/contagens/{id:guid}/aprovar", async (Guid id, DecidirContagemRequest body, RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
                Resposta(await contagens.AprovarAsync(request, id, body.Motivo, cancellationToken))),
            "aprovarContagem",
            EstoquePermissions.AprovarInventario);

        Escrita(
            app.MapPost("/estoque/contagens/{id:guid}/recusar", async (Guid id, DecidirContagemRequest body, RequestContextAccessor request, GestaoDeContagens contagens, CancellationToken cancellationToken) =>
                Resposta(await contagens.RecusarAsync(request, id, body.Motivo, cancellationToken))),
            "recusarContagem",
            EstoquePermissions.AprovarInventario);
    }

    private static void Escrita(RouteHandlerBuilder rota, string nome, string permissao) => rota
        .WithName(nome)
        .RequireSession()
        .WithBodyLimit(Body)
        .RequirePermission(permissao)
        .Produces(StatusCodes.Status204NoContent)
        .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status403Forbidden)
        .Produces<EstoqueErro>(StatusCodes.Status404NotFound)
        .Produces<EstoqueErro>(StatusCodes.Status409Conflict);

    private static InventarioItemDto Dto(ItemDaContagem i) => new(
        i.Insumo.Id,
        i.Insumo.Nome,
        i.Insumo.Categoria,
        i.Insumo.UnidadeBase,
        [.. i.Insumo.Embalagens.Select(e => new EmbalagemDto(e.Nome, e.Quantidade))],
        i.Contado,
        i.Saldo,
        i.Diferenca,
        i.Reservado,
        i.ValorCentavos,
        i.MovimentadoDepois);

    private static IResult Resposta(RespostaDaContagem r) => r.Resultado == ResultadoDaContagem.Ok ? Results.NoContent() : Erro(r.Resultado);

    private static IResult Erro(ResultadoDaContagem resultado)
    {
        if (resultado == ResultadoDaContagem.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaContagem.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaContagem.EmAndamento => (StatusCodes.Status409Conflict, "contagem-em-andamento"),
            ResultadoDaContagem.SituacaoNaoPermite => (StatusCodes.Status409Conflict, "situacao-nao-permite"),
            ResultadoDaContagem.Vazia => (StatusCodes.Status409Conflict, "contagem-vazia"),
            ResultadoDaContagem.AutoaprovacaoNegada => (StatusCodes.Status409Conflict, "autoaprovacao-nao-permitida"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EstoqueErro(codigo), statusCode: status);
    }
}
