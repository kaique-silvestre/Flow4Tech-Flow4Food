using Flow4Tech.Financeiro.Application;
using Flow4Tech.Identidade.Application;

namespace Flow4Tech.Api;

/// <summary>One week or month. Entries and exits are positive amounts (realized from the ledger, projected from open bills and receivables); <c>DiaNegativo</c> marks a period with a day, today or later, that closes with a negative projected balance.</summary>
internal sealed record PeriodoDoFluxoDto(DateOnly Inicio, DateOnly Fim, long SaldoInicialCentavos, long RealizadoEntradasCentavos, long RealizadoSaidasCentavos, long ProjetadoEntradasCentavos, long ProjetadoSaidasCentavos, long SaldoFinalCentavos, bool DiaNegativo);

internal sealed record DiaNegativoDoFluxoDto(DateOnly Data, long SaldoCentavos);

/// <summary>
/// A line behind the totals. <c>Origem</c> says what to open: <c>conta-pagar</c>, <c>repasse</c>, <c>avulsa</c> or <c>fiado</c> (projected, <c>OrigemId</c> is the bill, the receivable or the credit sale) and
/// <c>avulso</c>, <c>conta-pagar-estorno</c> or others (realized, a ledger posting; <c>OrigemId</c> is its source when it has one). <c>ValorCentavos</c> is signed (in positive).
/// </summary>
internal sealed record ItemDoFluxoDto(DateOnly Data, long ValorCentavos, string Origem, Guid? OrigemId, string Descricao, bool Projetado);

/// <summary>
/// The cash flow of the active unit between <c>De</c> and <c>Ate</c>. <c>SaldoInicialCentavos</c> is the balance of the accounts before <c>De</c> (plus projected lines dated before it when the period starts after today).
/// <c>ComProjecao</c> is false when one account was asked for (bills and receivables have no account). <c>ItensCortados</c> says the list of lines hit its cap; the totals never are.
/// </summary>
internal sealed record FluxoDeCaixaDto(DateOnly De, DateOnly Ate, string Agrupar, long SaldoInicialCentavos, long SaldoFinalCentavos, bool ComProjecao, List<PeriodoDoFluxoDto> Periodos, List<DiaNegativoDoFluxoDto> DiasNegativos, List<ItemDoFluxoDto> Itens, bool ItensCortados);

internal static class FinanceiroFluxoEndpoints
{
    public static void MapFluxoDeCaixa(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/financeiro/fluxo-de-caixa", async (DateOnly? de, DateOnly? ate, string? agrupar, Guid? contaFinanceiraId, RequestContextAccessor request, GestaoDoFluxoDeCaixa fluxo, CancellationToken cancellationToken) =>
            {
                var r = await fluxo.ConsultarAsync(request, de, ate, agrupar, contaFinanceiraId, cancellationToken);
                if (r is not { Resultado: ResultadoDoFluxo.Ok, Fluxo: { } f })
                {
                    return r.Resultado == ResultadoDoFluxo.NaoEncontrada
                        ? Results.Json(new FinanceiroErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound)
                        : Results.Json(new FinanceiroErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                return Results.Ok(new FluxoDeCaixaDto(
                    f.Fluxo.De,
                    f.Fluxo.Ate,
                    agrupar ?? Flow4Tech.Financeiro.Domain.RegrasDeFluxoDeCaixa.Semana,
                    f.Fluxo.SaldoInicialCentavos,
                    f.Fluxo.SaldoFinalCentavos,
                    f.ComProjecao,
                    [.. f.Fluxo.Periodos.Select(p => new PeriodoDoFluxoDto(p.Inicio, p.Fim, p.SaldoInicialCentavos, p.RealizadoEntradasCentavos, p.RealizadoSaidasCentavos, p.ProjetadoEntradasCentavos, p.ProjetadoSaidasCentavos, p.SaldoFinalCentavos, p.DiaNegativo))],
                    [.. f.Fluxo.DiasNegativos.Select(d => new DiaNegativoDoFluxoDto(d.Data, d.SaldoCentavos))],
                    [.. f.Itens.Select(i => new ItemDoFluxoDto(i.Data, i.ValorCentavos, i.Origem, i.OrigemId, i.Descricao, i.Projetado))],
                    f.ItensCortados));
            })
            .WithName("getFluxoDeCaixa")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerFluxoDeCaixa)
            .Produces<FluxoDeCaixaDto>()
            .Produces<FinanceiroErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<FinanceiroErro>(StatusCodes.Status404NotFound);
    }
}
