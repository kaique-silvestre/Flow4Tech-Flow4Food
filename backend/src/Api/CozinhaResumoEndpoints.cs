using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;

namespace Flow4Tech.Api;

/// <summary><c>Etapa</c>: novo, em-preparo, pronto, entregue or recusado.</summary>
internal sealed record EtapaDoItemDto(Guid ItemId, string Etapa);

/// <summary>An open comanda in the kitchen, at the step of its item furthest behind (null: all were refused). An item that does not pass by a station is not here.</summary>
internal sealed record ComandaNaCozinhaDto(Guid ComandaId, string? Etapa, List<EtapaDoItemDto> Itens);

/// <summary>The kitchen seen from the floor, with no money. <c>NaoProntos</c>: when each order not ready yet was sent, oldest first; it is late <c>TempoAlvoMinutos</c> later, by the server's clock (<c>Agora</c>). <c>Prontos</c>: orders waiting for the waiter.</summary>
internal sealed record ResumoDaCozinhaDto(bool UsaFila, long Versao, int TempoAlvoMinutos, DateTimeOffset Agora, List<DateTimeOffset> NaoProntos, int Prontos, List<ComandaNaCozinhaDto> Comandas);

internal static class CozinhaResumoEndpoints
{
    public static void MapResumoDaCozinha(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Kept current by /cozinha/fluxo: every "pedido" event says the version of the queue and the comanda; a client behind it reads this again.
        app.MapGet("/cozinha/resumo", async (RequestContextAccessor request, ResumoDaCozinha resumo, CancellationToken cancellationToken) =>
                Results.Ok(Dto(await resumo.LerAsync(request, cancellationToken))))
            .WithName("getResumoDaCozinha")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<ResumoDaCozinhaDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static ResumoDaCozinhaDto Dto(ResumoDaUnidade r) => new(
        r.UsaFila,
        r.Versao,
        r.TempoAlvoMinutos,
        r.Agora,
        [.. r.NaoProntos],
        r.Prontos,
        [.. r.Comandas.Select(c => new ComandaNaCozinhaDto(
            c.ComandaId,
            c.Etapa is { } etapa ? EtapaEmTexto.Para(etapa) : null,
            [.. c.Itens.Select(i => new EtapaDoItemDto(i.ItemId, EtapaEmTexto.Para(i.Etapa)))]))]);
}
