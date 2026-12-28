using System.Text;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

/// <summary>What the event cost. <c>UsadoCentavos</c> enters the result: the real value of each cost when there is one, otherwise the planned one; <c>SemReal</c> counts the costs still without it.</summary>
internal sealed record CustosDoResultadoDto(long PrevistoCentavos, long? RealCentavos, long UsadoCentavos, int SemReal);

/// <summary>What was launched during the event, after discounts, without service fee or tip. The cover charge is not in <c>ConsumoCentavos</c>. <c>ProdutosSemCusto</c>: products sold whose cost is not known.</summary>
internal sealed record VendasDoResultadoDto(long ConsumoCentavos, long CouvertCentavos, long CouvertQuantidade, long CustoDoVendidoCentavos, int ProdutosSemCusto);

/// <summary>
/// The ordinary dates (<c>Datas</c>: same weekday, same hours, house open, no event) the event is compared with, and the average sold on them. <c>VendasAMaisCentavos</c> and <c>ResultadoAMaisCentavos</c> (negative =
/// less) only exist once the event is final; the second counts the costs of the event and is null when some product sold has no complete cost.
/// </summary>
internal sealed record ComparacaoDoEventoDto(List<DateOnly> Datas, long VendasMediaCentavos, long? VendasAMaisCentavos, long? ResultadoAMaisCentavos);

/// <summary>
/// Was the event worth it. <c>Estado</c>: nao-comecou, provisorio (still going on, or <c>ComandasAbertas</c>), fechado (what was sold no longer changes), mes-arquivado (the comandas are gone and nothing was kept).
/// <c>Motivo</c> (as in the money side of the event) says why it has no result; then <c>Estado</c> is null. <c>ResultadoCentavos</c> negative = it cost more than it brought. <c>NaMesmaHora</c>: other events at the same
/// time, each of which gets the whole sale. <c>Comparacao</c> is null with fewer than two ordinary dates. <c>EmpateCentavos</c>: how much it has to sell to pay for itself, null when it costs nothing or the margin is
/// not known; <c>EmpateFaltaCusto</c> says it is because of products without a complete cost.
/// </summary>
internal sealed record ResultadoDoEventoDto(
    Guid ItemId,
    DateOnly? Data,
    string? Motivo,
    string? Estado,
    long? ResultadoCentavos,
    VendasDoResultadoDto? Vendas,
    CustosDoResultadoDto? Custos,
    int Comandas,
    int ComandasAbertas,
    List<string> NaMesmaHora,
    bool PodeRecalcular,
    ComparacaoDoEventoDto? Comparacao,
    long? EmpateCentavos,
    bool EmpateFaltaCusto);

internal static class ResultadoDoEventoEndpoints
{
    /// <summary>Under the money side of the event, so the same optional area turns both on.</summary>
    private const string Rota = "/calendario/itens/{id:guid}/financeiro/resultado";

    private const string Ranking = "/relatorios/eventos";

    public static void MapResultadoDoEvento(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapGet(Rota, async (Guid id, DateOnly? data, RequestContextAccessor request, GestaoDoResultadoDoEvento resultados, CancellationToken cancellationToken) =>
                Resposta(id, data, await resultados.LerAsync(request, id, data, cancellationToken)))
            .WithName("getResultadoDoEvento")
            .RequireSession()
            .RequirePermission(EventoPermissions.VerResultado)
            .Produces<ResultadoDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound);

        app.MapPost(Rota + "/recalcular", async (Guid id, DateOnly? data, RequestContextAccessor request, GestaoDoResultadoDoEvento resultados, CancellationToken cancellationToken) =>
            {
                var r = await resultados.RecalcularAsync(request, id, data, cancellationToken);
                return r.MesArquivado ? Erro("mes-arquivado", StatusCodes.Status409Conflict)
                    : r.Motivo is { } motivo ? Erro(motivo, StatusCodes.Status409Conflict)
                    : Resposta(id, data, r);
            })
            .WithName("recalcularResultadoDoEvento")
            .RequireSession()
            .RequirePermission(EventoPermissions.EditarFinanceiro)
            .Produces<ResultadoDoEventoDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);

        // Which act and which kind of event leave the most, for up to a year (F4-0364); without dates, the last 90 days.
        app.MapGet(Ranking, async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDoRankingDeEventos ranking, CancellationToken cancellationToken) =>
                await ranking.LerAsync(request, de, ate, cancellationToken) is { Ranking: { } r }
                    ? Results.Ok(r)
                    : Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest))
            .WithName("getRankingDeEventos")
            .RequireSession()
            .RequirePermission(EventoPermissions.VerResultado)
            .Produces<RankingDeEventos>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // The same as CSV. Needs relatorio:exportar and, in the handler, evento:ver-resultado; audited.
        app.MapGet(Ranking + "/exportar", async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDoRankingDeEventos ranking, CancellationToken cancellationToken) =>
            {
                var r = await ranking.ExportarAsync(request, de, ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.File(Encoding.UTF8.GetBytes(r.Arquivo!.Conteudo), "text/csv; charset=utf-8", r.Arquivo.Nome),
                    ResultadoDoRelatorio.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("exportarRankingDeEventos")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(RelatoriosPermissions.Exportar)
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static IResult Erro(string codigo, int status) => Results.Json(new CalendarioErro(codigo), statusCode: status);

    // An event that cannot have a result is an answer here (the screen explains what is missing), not an error.
    private static IResult Resposta(Guid id, DateOnly? data, RespostaDoResultado r) => r switch
    {
        { Evento: { } e } => Results.Ok(Dto(id, data, e)),
        { Motivo: { } motivo } => Results.Ok(new ResultadoDoEventoDto(id, data, motivo, null, null, null, null, 0, 0, [], false, null, null, false)),
        { Resultado: ResultadoDoFinanceiro.NaoEncontrado } => Erro("nao-encontrado", StatusCodes.Status404NotFound),
        _ => Erro("invalido", StatusCodes.Status400BadRequest),
    };

    private static ResultadoDoEventoDto Dto(Guid id, DateOnly? data, ResultadoDeUmEvento e) =>
        new(
            id,
            data,
            null,
            e.Estado switch
            {
                EstadoDoResultado.NaoComecou => "nao-comecou",
                EstadoDoResultado.Provisorio => "provisorio",
                EstadoDoResultado.Fechado => "fechado",
                _ => "mes-arquivado",
            },
            e.ResultadoCentavos,
            e.Vendas is { } v ? new VendasDoResultadoDto(v.ConsumoCentavos, v.CouvertCentavos, v.CouvertQuantidade, v.CustoDoVendidoCentavos, v.ProdutosSemCusto) : null,
            new CustosDoResultadoDto(e.Custos.PrevistoCentavos, e.Custos.RealCentavos, e.Custos.ValorCentavos, e.Custos.SemReal),
            e.Comandas,
            e.ComandasAbertas,
            [.. e.NaMesmaHora],
            e.PodeRecalcular,
            e.Comparacao is { } c ? new ComparacaoDoEventoDto([.. c.Datas], c.VendasMediaCentavos, c.VendasAMaisCentavos, c.ResultadoAMaisCentavos) : null,
            e.Empate.VendasCentavos,
            e.Empate.FaltaCusto);
}
