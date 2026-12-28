using Flow4Tech.Estoque.Application;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// Which products: <c>ProdutoIds</c> (1 to 1000) OR <c>CategoriaId</c> (with its subcategories). <c>Modo</c>: <c>alvo</c> (who is below the target goes to the price that reaches it), <c>percentual</c> (needs
/// <c>Percentual</c>, above 0 up to 100) or <c>preco</c> (needs <c>PrecoCentavos</c>, the same for all). <c>Terminacao</c>: <c>livre</c>, <c>00</c>, <c>50</c>, <c>90</c>, <c>99</c>, or null for the house's. <c>QuedaPercentual</c>: sales
/// expected to be lost (0 to 100). <c>Dias</c>: 1 to 92 operating days up to today, null for 30.
/// </summary>
internal sealed record SimularPrecosRequest(List<Guid>? ProdutoIds, Guid? CategoriaId, string Modo, decimal? Percentual, long? PrecoCentavos, string? Terminacao, decimal? QuedaPercentual, int? Dias);

/// <summary><c>CmvPontosBase</c>: cost over revenue, 1/100 of a percent.</summary>
internal sealed record ResultadoSimuladoDto(long ReceitaCentavos, long CustoCentavos, long LucroCentavos, long? CmvPontosBase);

/// <summary>The sales of the period at today's price and cost, and at the simulated price. <c>QuedaMaximaPercentual</c>: how much of the sales can be lost before it stops paying; null when the new prices do not leave more.</summary>
internal sealed record EfeitoNoPeriodoDto(long Quantidade, ResultadoSimuladoDto Antes, ResultadoSimuladoDto Depois, decimal? QuedaMaximaPercentual);

/// <summary>Cost and margins are null while the cost is not known in full; <c>Efeito</c> also when nothing was sold.</summary>
internal sealed record ProdutoSimuladoDto(
    Guid ProdutoId,
    string Codigo,
    string Nome,
    int AlvoPercentual,
    long PrecoAntesCentavos,
    long PrecoDepoisCentavos,
    long? CustoCentavos,
    decimal? MargemAntesPercentual,
    decimal? MargemDepoisPercentual,
    long Quantidade,
    EfeitoNoPeriodoDto? Efeito);

/// <summary><c>Total</c> covers only the products with an <c>Efeito</c>. <c>TerminacaoDaCasa</c> is the setting <c>margem.terminacao-do-preco</c>.</summary>
internal sealed record SimulacaoDePrecosDto(DateOnly De, DateOnly Ate, string Terminacao, string TerminacaoDaCasa, List<ProdutoSimuladoDto> Produtos, EfeitoNoPeriodoDto? Total, OrigemDoPeriodoDto Origem);

/// <summary>The price simulator (F4-0358). A POST because the list of products does not fit an address; it writes nothing. It is in the area <c>margem</c> by its address.</summary>
internal static class SimuladorEndpoints
{
    private const long Body = 64 * 1024;

    public static void MapSimulador(this IEndpointRouteBuilder app) =>
        app.MapPost("/cardapio/margem/simulacao", async (SimularPrecosRequest body, RequestContextAccessor request, SimuladorDePrecos simulador, CancellationToken cancellationToken) =>
            {
                var precos = new PedidoDePrecos(body.ProdutoIds, body.CategoriaId, body.Modo, body.Percentual, body.PrecoCentavos, body.Terminacao);
                var r = await simulador.SimularAsync(request, new PedidoDeSimulacao(precos, body.QuedaPercentual, body.Dias), cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDaSimulacao.Ok => Results.Ok(Dto(r.Simulacao!)),
                    ResultadoDaSimulacao.Invalido => Results.Json(new EstoqueErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                    _ => Results.Json(new EstoqueErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
                };
            })
            .WithName("simularPrecos")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(MargemPermissions.Simular)
            .Produces<SimulacaoDePrecosDto>()
            .Produces<EstoqueErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EstoqueErro>(StatusCodes.Status404NotFound);

    private static SimulacaoDePrecosDto Dto(SimulacaoDoPeriodo s) => new(
        s.De,
        s.Ate,
        s.Terminacao,
        s.TerminacaoDaCasa,
        [.. s.Produtos.Select(p => new ProdutoSimuladoDto(
            p.Preco.ProdutoId,
            p.Preco.Codigo,
            p.Preco.Nome,
            p.Preco.AlvoPercentual,
            p.Preco.PrecoAntesCentavos,
            p.Preco.PrecoDepoisCentavos,
            p.Preco.CustoCentavos,
            p.Preco.MargemAntes,
            p.Preco.MargemDepois,
            p.Quantidade,
            Dto(p.Efeito)))],
        Dto(s.Total),
        RelatoriosEndpoints.Dto(s.Origem));

    private static EfeitoNoPeriodoDto? Dto(EfeitoNoPeriodo? e) => e is null ? null : new EfeitoNoPeriodoDto(e.Quantidade, Dto(e.Antes), Dto(e.Depois), e.QuedaMaximaPercentual);

    private static ResultadoSimuladoDto Dto(ResultadoSimulado r) => new(r.ReceitaCentavos, r.CustoCentavos, r.LucroCentavos, r.CmvPontosBase);
}
