using Flow4Tech.Cardapio.Application;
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

/// <summary>Cost and margins are null while the cost is not known in full; <c>Efeito</c> also when nothing was sold. <c>PrecoDaUnidade</c>: the price is the unit's own, so applying changes only this unit.</summary>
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
    EfeitoNoPeriodoDto? Efeito,
    int Versao,
    bool PrecoDaUnidade);

/// <summary><c>Total</c> covers only the products with an <c>Efeito</c>. <c>TerminacaoDaCasa</c> is the setting <c>margem.terminacao-do-preco</c>.</summary>
internal sealed record SimulacaoDePrecosDto(DateOnly De, DateOnly Ate, string Terminacao, string TerminacaoDaCasa, List<ProdutoSimuladoDto> Produtos, EfeitoNoPeriodoDto? Total, OrigemDoPeriodoDto Origem);

/// <summary><c>Versao</c> and <c>PrecoAtualCentavos</c> are the ones the simulation showed (<c>Versao</c>, <c>PrecoAntesCentavos</c>): if either moved, nothing is applied.</summary>
internal sealed record PrecoAAplicarDto(Guid ProdutoId, int Versao, long PrecoAtualCentavos, long PrecoCentavos);

/// <summary>1 to 100 products, each once.</summary>
internal sealed record AplicarPrecosRequest(List<PrecoAAplicarDto>? Precos);

internal sealed record PrecosAplicadosDto(int Alterados);

/// <summary><c>Motivo</c>: <c>nao-encontrado</c>, <c>mudou</c> (someone changed the product), <c>limite</c> (more than the person may change) or <c>promocao</c> (not above the promotional price).</summary>
internal sealed record PrecoRecusadoDto(Guid ProdutoId, string Motivo);

/// <summary>No price changed. <c>Codigo</c> is the main reason (<c>invalido</c>: the request itself) and <c>Recusados</c> every product refused.</summary>
internal sealed record PrecosRecusadosDto(string Codigo, List<PrecoRecusadoDto> Recusados);

/// <summary>The price simulator (F4-0358) and putting its prices in force (F4-0359). Simulating is a POST because the list of products does not fit an address; it writes nothing. Both are in the area <c>margem</c> by their address.</summary>
internal static class SimuladorEndpoints
{
    private const long Body = 64 * 1024;

    public static void MapSimulador(this IEndpointRouteBuilder app)
    {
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

        // The same door as the product form: produto:gerenciar here, cardapio:preco-alterar (percent limit) asked of the engine for each product.
        app.MapPost("/cardapio/margem/precos", async (AplicarPrecosRequest body, RequestContextAccessor request, AplicacaoDePrecos aplicacao, CancellationToken cancellationToken) =>
            {
                var r = await aplicacao.AplicarAsync(request, body.Precos?.Select(p => p is null ? null! : new PrecoAAplicar(p.ProdutoId, p.Versao, p.PrecoAtualCentavos, p.PrecoCentavos)).ToList(), cancellationToken);
                return r.Resultado == ResultadoDoCardapio.Ok
                    ? Results.Ok(new PrecosAplicadosDto(r.Alterados))
                    : Results.Json(
                        new PrecosRecusadosDto(r.Recusados.Count == 0 ? "invalido" : Motivo(r.Resultado), [.. r.Recusados.Select(x => new PrecoRecusadoDto(x.ProdutoId, Motivo(x.Motivo)))]),
                        statusCode: r.Resultado switch
                        {
                            ResultadoDoCardapio.NaoEncontrado => StatusCodes.Status404NotFound,
                            ResultadoDoCardapio.VersaoDesatualizada => StatusCodes.Status409Conflict,
                            ResultadoDoCardapio.Negado => StatusCodes.Status403Forbidden,
                            _ => StatusCodes.Status400BadRequest,
                        });
            })
            .WithName("aplicarPrecosSimulados")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CardapioPermissions.Gerenciar)
            .Produces<PrecosAplicadosDto>()
            .Produces<PrecosRecusadosDto>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<PrecosRecusadosDto>(StatusCodes.Status403Forbidden)
            .Produces<PrecosRecusadosDto>(StatusCodes.Status404NotFound)
            .Produces<PrecosRecusadosDto>(StatusCodes.Status409Conflict);
    }

    private static string Motivo(ResultadoDoCardapio motivo) => motivo switch
    {
        ResultadoDoCardapio.NaoEncontrado => "nao-encontrado",
        ResultadoDoCardapio.VersaoDesatualizada => "mudou",
        ResultadoDoCardapio.Negado => "limite",
        _ => "promocao",
    };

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
            Dto(p.Efeito),
            p.Preco.Versao,
            p.Preco.PrecoDaUnidade))],
        Dto(s.Total),
        RelatoriosEndpoints.Dto(s.Origem));

    private static EfeitoNoPeriodoDto? Dto(EfeitoNoPeriodo? e) => e is null ? null : new EfeitoNoPeriodoDto(e.Quantidade, Dto(e.Antes), Dto(e.Depois), e.QuedaMaximaPercentual);

    private static ResultadoSimuladoDto Dto(ResultadoSimulado r) => new(r.ReceitaCentavos, r.CustoCentavos, r.LucroCentavos, r.CmvPontosBase);
}
