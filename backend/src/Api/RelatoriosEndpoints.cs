using System.Text;
using System.Text.Json.Serialization;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// Where the numbers of a report come from (F4-0254). <c>Origem</c>: <c>novo</c>, <c>legado</c> (the summary imported from the old system) or <c>misto</c>. <c>DiasImportados</c>: days of the period that came from the old system.
/// <c>IncluiLegado</c>: those days are inside this report's figures. <c>Completo</c> false: imported days exist that this report does NOT cover (its figures undercount the period). <c>Motivo</c> (absent when complete or included):
/// <c>filtro</c> (a waiter, method, operator or category filter cannot cut the daily totals) or <c>legado-sem-dados</c> (cash shifts, cost and expenses are not in the old system's summary).
/// </summary>
internal sealed record OrigemDoPeriodoDto(string Origem, int DiasImportados, bool IncluiLegado, bool Completo, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Motivo, List<string> Motivos, List<DateOnly> DiasEmConflito);

/// <summary>One line of an imported breakdown. <c>ReferenciaId</c> is the current product, method or account the name matched (absent: the name is only text); <c>Metodo</c> the key of the matched payment method. <c>Quantidade</c> is units, payments or comandas.</summary>
internal sealed record LinhaLegadaDto(string Nome, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReferenciaId, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Metodo, long Quantidade, long ValorCentavos);

/// <summary>The breakdowns the old system gave for an imported day. Each is a SEPARATE view of <c>TotalCentavos</c>: never add them together or to it.</summary>
internal sealed record VendasLegadasDoDiaDto(long TotalCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Comandas, List<LinhaLegadaDto> PorProduto, List<LinhaLegadaDto> PorMetodo, List<LinhaLegadaDto> PorGarcom, List<string> SemAbertura);

/// <summary>Money in integer cents. <c>LiquidoCentavos</c> is what was applied to the bills minus what was refunded; <c>TicketMedioCentavos</c> is the net sale per closed comanda (null with none).</summary>
internal sealed record TotaisDeVendasDto(long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos, int Pagamentos, int Estornos, int ComandasFechadas, int ComandasCanceladas, long? TicketMedioCentavos);

/// <summary><c>Metodo</c> is the payment method key (<c>dinheiro</c>, <c>pix</c>, ...).</summary>
internal sealed record VendasPorMetodoDto(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos);

/// <summary>Per operator (the account that registered the payment or the refund); the name is the screen's to resolve from the accounts.</summary>
internal sealed record VendasPorOperadorDto(Guid OperadorId, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long LiquidoCentavos, long GorjetaCentavos);

/// <summary>
/// The sales of one operating day of one unit, read from the pre-aggregated read model. <c>Fechado</c> is true once the operating day moved past <c>Dia</c>: a closed day never changes (a refund of its
/// payments appears on the day it happens).
/// </summary>
/// <remarks>For a day imported from the old system (<c>Origem.IncluiLegado</c>) <c>Totais</c> carries the day total and <c>Legado</c> the breakdowns; <c>PorMetodo</c> and <c>PorOperador</c> are the new system's only.</remarks>
internal sealed record VendasDoDiaDto(DateOnly Dia, Guid UnidadeId, bool Fechado, TotaisDeVendasDto Totais, List<VendasPorMetodoDto> PorMetodo, List<VendasPorOperadorDto> PorOperador, OrigemDoPeriodoDto Origem, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] VendasLegadasDoDiaDto? Legado);

/// <summary><c>Estado</c>: aberta, fechada or cancelada. <c>Dia</c> is the operating day it opened on while open, the day it closed or was cancelled on afterwards. <c>Metodos</c> are the payment method keys used.</summary>
internal sealed record ComandaDoHistoricoDto(Guid ComandaId, Guid UnidadeId, int Numero, string Estado, DateOnly Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, DateTimeOffset? AbertaEm, DateTimeOffset? EncerradaEm, List<string> Metodos);

/// <summary>Newest first. <c>Total</c> counts every comanda that matches the filters, not only this page.</summary>
internal sealed record HistoricoDeComandasDto(List<ComandaDoHistoricoDto> Comandas, int Total, OrigemDoPeriodoDto Origem);

/// <summary><c>Eventos</c> is how many events the rebuild applied; <c>Ignorados</c> how many orphan refunds (no payment event) it skipped and logged.</summary>
internal sealed record ReconstrucaoDto(int Eventos, int Ignorados);

/// <summary>One closed cash shift as the closing wrote it. <c>Diferenca = Contado - Esperado</c> (cash only); <c>Situacao</c>: concluida, pendente (waiting for approval) or aprovada.</summary>
internal sealed record TurnoDeCaixaDto(Guid TurnoId, Guid OperadorId, DateOnly Dia, DateTimeOffset? AbertoEm, DateTimeOffset FechadoEm, long FundoCentavos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, string Situacao, Guid? AprovadoPor, string? MotivoDaAprovacao);

internal sealed record CaixaPorOperadorDto(Guid OperadorId, int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos);

/// <summary>The shifts closed in the period, by the day they closed, with the totals and the totals per operator.</summary>
/// <remarks><c>Origem.Completo</c> false: the period has days imported from the old system, whose summary carries no cash shifts, so this closing does not cover them.</remarks>
internal sealed record FechamentoDeCaixaDto(DateOnly De, DateOnly Ate, Guid UnidadeId, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, List<CaixaPorOperadorDto> PorOperador, List<TurnoDeCaixaDto> Turnos, OrigemDoPeriodoDto Origem);

/// <summary><c>Tipo</c>: cortesia or brinde. <c>ValorDeTabelaCentavos</c> is the price the line would have charged (not a cost).</summary>
internal sealed record CortesiaDto(Guid ItemId, Guid ComandaId, DateOnly Dia, string Tipo, string ProdutoNome, int Quantidade, long ValorDeTabelaCentavos, string Motivo, Guid ResponsavelId);

/// <summary>A loss written off the stock. <c>ValorCentavos</c> is a cost: absent from the answer without <c>relatorio:ver-custos</c>.</summary>
internal sealed record PerdaDto(Guid MovimentoId, DateOnly Dia, Guid InsumoId, string InsumoNome, string? UnidadeBase, decimal Quantidade, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ValorCentavos, string Motivo, Guid ResponsavelId);

/// <summary>The lists hold at most 1000 lines; the totals always cover the whole period. <c>ValorDasPerdasCentavos</c> is absent without <c>relatorio:ver-custos</c>.</summary>
internal sealed record PerdasECortesiasDto(DateOnly De, DateOnly Ate, Guid UnidadeId, int TotalDeCortesias, long ValorDeTabelaDasCortesiasCentavos, int TotalDePerdas, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ValorDasPerdasCentavos, List<CortesiaDto> Cortesias, List<PerdaDto> Perdas, OrigemDoPeriodoDto Origem);

/// <summary>
/// One product of the CMV report. Without <c>relatorio:ver-custos</c> the cost, margin and CMV fields are ABSENT from the answer (not zero). <c>CmvPontosBase</c> is cost over revenue in basis points (3000 = 30%);
/// it and <c>MargemCentavos</c> are absent too while the cost is incomplete (<c>CustoCompleto</c> false: a unit sold without a recipe or with a missing price).
/// </summary>
internal sealed record CmvDoProdutoDto(
    Guid ProdutoId,
    string ProdutoNome,
    long Quantidade,
    long ReceitaCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CustoCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MargemCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CustoCompleto);

/// <summary>Courtesies and gifts are not part of it (their lines charge nothing). Without <c>relatorio:ver-custos</c> every cost, margin and CMV field is absent.</summary>
internal sealed record CmvPorProdutoDto(
    DateOnly De,
    DateOnly Ate,
    Guid UnidadeId,
    long ReceitaCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CustoCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MargemCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase,
    List<CmvDoProdutoDto> Produtos,
    OrigemDoPeriodoDto Origem);

/// <summary>One product of the menu engineering matrix. <c>Quadrante</c> is estrela, vaca-leiteira, abacaxi or cao; <c>ParticipacaoPontosBase</c> is its share of the matrix's units in basis points.</summary>
internal sealed record ProdutoDaMatrizDto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, long MargemCentavos, long MargemUnitariaCentavos, long ParticipacaoPontosBase, string Quadrante, string Acao);

/// <summary>A product with no complete cost: out of the matrix, with no margin at all.</summary>
internal sealed record ProdutoSemFichaDto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos);

/// <summary>The matrix needs <c>relatorio:ver-custos</c>. <c>MargemMediaUnitariaCentavos</c> (the margin threshold) is absent when no product has a complete cost.</summary>
internal sealed record EngenhariaDeCardapioDto(
    DateOnly De,
    DateOnly Ate,
    Guid UnidadeId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MargemMediaUnitariaCentavos,
    List<ProdutoDaMatrizDto> Produtos,
    List<ProdutoSemFichaDto> SemFicha,
    OrigemDoPeriodoDto Origem);

/// <summary>An expense category paid in the period (cash basis).</summary>
internal sealed record DespesaDoDreDto(Guid CategoriaId, string Categoria, long TotalCentavos, int Pagamentos);

/// <summary>
/// One period of the DRE, in cents. <c>ReceitaLiquidaCentavos = ReceitaBrutaCentavos - EstornosCentavos</c> (refunds count on the day they HAPPEN). Without <c>relatorio:ver-custos</c> <c>CmvCentavos</c>, <c>CustoCompleto</c>,
/// <c>LucroBrutoCentavos</c> and <c>ResultadoCentavos</c> are ABSENT; with it, gross profit and result are still absent while the cost is incomplete (<c>CustoCompleto</c> false).
/// </summary>
internal sealed record PeriodoDoDreDto(
    DateOnly De,
    DateOnly Ate,
    long ReceitaBrutaCentavos,
    long EstornosCentavos,
    long ReceitaLiquidaCentavos,
    int ComandasFechadas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CustoCompleto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LucroBrutoCentavos,
    long DespesasCentavos,
    List<DespesaDoDreDto> Despesas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ResultadoCentavos,
    OrigemDoPeriodoDto Origem,
    PlanoDoDre Plano);

/// <summary>One unit of a multi-unit DRE.</summary>
internal sealed record UnidadeNoDreDto(Guid UnidadeId, string Nome, PeriodoDoDreDto Atual);

/// <summary>
/// The DRE. <c>Atual</c> consolidates <c>Unidades</c>; <c>PorUnidade</c> is filled only for more than one unit. <c>RegimeDaReceita</c> is <c>competencia</c>; <c>RegimeDasDespesas</c> is <c>caixa</c> (default) or <c>competencia</c>: the screen must say so.
/// <c>Anterior</c> is the period of the same length right before <c>Atual</c>, <c>AnoAnterior</c> the same dates a year before. <c>Plano</c> of each period is the same figures by the chart of accounts.
/// </summary>
internal sealed record DreDto(Guid UnidadeId, string RegimeDaReceita, string RegimeDasDespesas, PeriodoDoDreDto Atual, PeriodoDoDreDto Anterior, PeriodoDoDreDto AnoAnterior, List<Guid> Unidades, List<UnidadeNoDreDto> PorUnidade);

/// <summary>Code: <c>invalido</c> (400: a method, a state, a period of more than 366 days or an offset that is not valid).</summary>
internal sealed record RelatorioErro(string Codigo);

/// <summary>A waiter in the period. <c>GarcomId</c> is null for comandas without one; the name is the screen's to resolve. <c>TotalCentavos</c> is what the closed comandas billed; <c>Itens</c> and <c>ReceitaDosItensCentavos</c> the lines sold (courtesies and gifts apart).</summary>
/// <remarks><c>Origem</c> of the line (novo, legado or misto); <c>ComandasLegado</c> and <c>TotalLegadoCentavos</c> are the part of <c>Comandas</c> and <c>TotalCentavos</c> that came from the old system; <c>Nome</c> is the name as imported, present only on a line that exists only in the old system (<c>GarcomId</c> is absent when the name matched no account; the screen resolves the name of a matched <c>GarcomId</c> from the accounts as always).</remarks>
internal sealed record VendaDoGarcomDto(Guid? GarcomId, int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos, string Origem, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Nome, int ComandasLegado, long TotalLegadoCentavos);

/// <summary>The period of the same length right before; <c>Variacao*PontosBase</c> is how much the current period moved (2500 = +25%), absent when the previous one had nothing.</summary>
internal sealed record AnteriorPorGarcomDto(
    DateOnly De,
    DateOnly Ate,
    int Comandas,
    long TotalCentavos,
    long Itens,
    long ReceitaDosItensCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VariacaoDoTotalPontosBase,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VariacaoDosItensPontosBase,
    OrigemDoPeriodoDto Origem);

internal sealed record VendasPorGarcomDto(DateOnly De, DateOnly Ate, Guid UnidadeId, int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos, AnteriorPorGarcomDto Anterior, List<VendaDoGarcomDto> Garcons, OrigemDoPeriodoDto Origem);

/// <summary><c>ParticipacaoPontosBase</c> is the share of the period's revenue in basis points (1000 = 10%), absent when the period earned nothing.</summary>
/// <remarks><c>ProdutoId</c> is the empty id (all zeros) for a product of the old system whose name matched no current product: the line is identified by <c>ProdutoNome</c> only. <c>Origem</c> of the line (novo, legado or misto); <c>QuantidadeLegado</c> and <c>ReceitaLegadoCentavos</c> are the part of <c>Quantidade</c> and <c>ReceitaCentavos</c> that came from the old system.</remarks>
internal sealed record VendaDoProdutoDto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ParticipacaoPontosBase, string Origem, long QuantidadeLegado, long ReceitaLegadoCentavos);

internal sealed record AnteriorPorProdutoDto(
    DateOnly De,
    DateOnly Ate,
    long Quantidade,
    long ReceitaCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VariacaoDaQuantidadePontosBase,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VariacaoDaReceitaPontosBase,
    OrigemDoPeriodoDto Origem);

/// <summary><c>Produtos</c> are the first <c>limite</c> by <c>Ordem</c> (quantidade or receita, the bestsellers); <c>TotalDeProdutos</c>, <c>Quantidade</c> and <c>ReceitaCentavos</c> cover every product sold in the period.</summary>
internal sealed record VendasPorProdutoDto(DateOnly De, DateOnly Ate, Guid UnidadeId, string Ordem, int TotalDeProdutos, long Quantidade, long ReceitaCentavos, AnteriorPorProdutoDto Anterior, List<VendaDoProdutoDto> Produtos, OrigemDoPeriodoDto Origem);

/// <summary><c>DiaDaSemana</c> 0 is Sunday (the weekday of the operating day); <c>Hora</c> 0-23 is the unit's wall clock when the comanda closed.</summary>
internal sealed record CelulaDePicoDto(int DiaDaSemana, int Hora, int Comandas, long TotalCentavos);

internal sealed record PicoPorHoraDto(int Hora, int Comandas, long TotalCentavos);

internal sealed record PicoPorDiaDaSemanaDto(int DiaDaSemana, int Comandas, long TotalCentavos);

/// <summary><c>Celulas</c> only holds the slots with sales; <c>PorHora</c> has the 24 hours and <c>PorDiaDaSemana</c> the 7 days. <c>Pico</c> is the busiest slot (absent without sales); <c>ComandasSemHorario</c> were closed before the hour was recorded (a rebuild fills it).</summary>
internal sealed record PicoDeVendasDto(DateOnly De, DateOnly Ate, Guid UnidadeId, int Comandas, int ComandasSemHorario, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CelulaDePicoDto? Pico, List<CelulaDePicoDto> Celulas, List<PicoPorHoraDto> PorHora, List<PicoPorDiaDaSemanaDto> PorDiaDaSemana, OrigemDoPeriodoDto Origem);

internal static class RelatoriosEndpoints
{
    public static void MapRelatorios(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/relatorios/vendas-do-dia", async (DateOnly? dia, Guid? operadorId, string? metodo, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.VendasDoDiaAsync(request, dia, operadorId, metodo, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Vendas!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getVendasDoDia")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<VendasDoDiaDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/historico-de-comandas", async (DateOnly? de, DateOnly? ate, Guid? operadorId, string? metodo, string? estado, int? limite, int? deslocamento, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.HistoricoDeComandasAsync(request, de, ate, operadorId, metodo, estado, limite, deslocamento, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Pagina!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getHistoricoDeComandas")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<HistoricoDeComandasDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/fechamento-de-caixa", async (DateOnly? de, DateOnly? ate, Guid? operadorId, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.FechamentoDeCaixaAsync(request, de, ate, operadorId, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Fechamento!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getFechamentoDeCaixa")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerCaixa)
            .Produces<FechamentoDeCaixaDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/perdas-e-cortesias", async (DateOnly? de, DateOnly? ate, Guid? responsavelId, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.PerdasECortesiasAsync(request, de, ate, responsavelId, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getPerdasECortesias")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerPerdas)
            .Produces<PerdasECortesiasDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/cmv-por-produto", async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.CmvPorProdutoAsync(request, de, ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getCmvPorProduto")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<CmvPorProdutoDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/cmv-teorico-x-real", async (Guid? contagemInicialId, Guid? contagemFinalId, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                if (contagemInicialId is not { } inicial)
                {
                    return Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest);
                }

                var r = await gestao.CmvTeoricoXRealAsync(request, inicial, contagemFinalId, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(r.Relatorio!),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getCmvTeoricoXReal")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerCustos)
            .Produces<CmvTeoricoXReal>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/engenharia-de-cardapio", async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.EngenhariaDeCardapioAsync(request, de, ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    ResultadoDoRelatorio.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getEngenhariaDeCardapio")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerCustos)
            .Produces<EngenhariaDeCardapioDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/vendas-por-garcom", async (DateOnly? de, DateOnly? ate, Guid? garcomId, string? metodo, Guid? categoriaId, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.VendasPorGarcomAsync(request, new ConsultaDeVendas(de, ate, garcomId, metodo, categoriaId), cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getVendasPorGarcom")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<VendasPorGarcomDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/vendas-por-produto", async (DateOnly? de, DateOnly? ate, Guid? garcomId, string? metodo, Guid? categoriaId, string? ordem, int? limite, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.VendasPorProdutoAsync(request, new ConsultaDeVendas(de, ate, garcomId, metodo, categoriaId), ordem, limite, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getVendasPorProduto")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<VendasPorProdutoDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/pico-de-vendas", async (DateOnly? de, DateOnly? ate, Guid? garcomId, string? metodo, Guid? categoriaId, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.PicoDeVendasAsync(request, new ConsultaDeVendas(de, ate, garcomId, metodo, categoriaId), cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Relatorio!)),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getPicoDeVendas")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerVendas)
            .Produces<PicoDeVendasDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // How long the kitchen and the bar took, by station, hour and product, for up to 92 operating days (F4-0333). No money in it.
        app.MapGet("/relatorios/tempos-da-cozinha", async (DateOnly? de, DateOnly? ate, RequestContextAccessor request, GestaoDosTemposDaCozinha gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.LerAsync(request, de, ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(r.Relatorio!),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getTemposDaCozinha")
            .RequireSession()
            .RequirePermission(RelatoriosPermissions.VerCozinha)
            .Produces<TemposDaCozinha>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // The CSV of a report (relatorio: vendas-por-garcom, vendas-por-produto, pico-de-vendas or tempos-da-cozinha), with the filters of the report. Needs relatorio:exportar and the permission to see the report; audited.
        app.MapGet("/relatorios/exportar", async (string? relatorio, DateOnly? de, DateOnly? ate, Guid? garcomId, string? metodo, Guid? categoriaId, string? ordem, RequestContextAccessor request, GestaoDeRelatorios gestao, GestaoDosTemposDaCozinha tempos, CancellationToken cancellationToken) =>
            {
                var r = relatorio == RelatoriosExportaveis.TemposDaCozinha ? await tempos.ExportarAsync(request, de, ate, cancellationToken) : await gestao.ExportarAsync(request, relatorio, new ConsultaDeVendas(de, ate, garcomId, metodo, categoriaId), ordem, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.File(Encoding.UTF8.GetBytes(r.Arquivo!.Conteudo), "text/csv; charset=utf-8", r.Arquivo.Nome),
                    ResultadoDoRelatorio.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("exportarRelatorio")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(RelatoriosPermissions.Exportar)
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Every comanda and every payment of a period of the active unit (arquivo=comandas or arquivo=pagamentos), for typing the sales into the old system if the house goes back (F4-0256).
        // Same two permissions as the other exports; audited; a period over a month or over the row limit is refused, never cut.
        app.MapGet("/relatorios/exportar-vendas", async (string? arquivo, DateOnly? de, DateOnly? ate, RequestContextAccessor request, ExportacaoDeVendasDoPeriodo exportacao, CancellationToken cancellationToken) =>
            {
                var r = await exportacao.ExportarAsync(request, arquivo, de, ate, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDaExportacaoDeVendas.Ok => Results.File(Encoding.UTF8.GetBytes(r.Arquivo!.Conteudo), "text/csv; charset=utf-8", r.Arquivo.Nome),
                    ResultadoDaExportacaoDeVendas.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    ResultadoDaExportacaoDeVendas.ExcedeOLimite => Results.Json(new RelatorioErro("excede-o-limite"), statusCode: StatusCodes.Status422UnprocessableEntity),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("exportarVendasDoPeriodo")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(RelatoriosPermissions.Exportar)
            .Produces<string>(StatusCodes.Status200OK, "text/csv")
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<RelatorioErro>(StatusCodes.Status422UnprocessableEntity);

        // Any exportable list (lista=contas-a-pagar, ...) as CSV or Excel (formato=csv|xlsx), with the filters of the screen as the other query values (F4-0314). Needs exportacao:executar and the permission to see the list; audited.
        app.MapGet("/exportacoes", async (string? lista, string? formato, HttpRequest http, RequestContextAccessor request, ExportacaoDeLista exportacao, CancellationToken cancellationToken) =>
            {
                var filtros = http.Query.Where(q => q.Key is not ("lista" or "formato") && q.Value.Count > 0).ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
                var r = await exportacao.ExportarAsync(request, lista, formato, filtros, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDaExportacaoDeLista.Ok => Results.Bytes(r.Arquivo!.Conteudo, r.Arquivo.TipoDoConteudo, r.Arquivo.Nome),
                    ResultadoDaExportacaoDeLista.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    ResultadoDaExportacaoDeLista.ExcedeOLimite => Results.Json(new RelatorioErro("excede-o-limite"), statusCode: StatusCodes.Status422UnprocessableEntity),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("exportarLista")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(ExportacaoPermissions.Executar)
            .Produces<byte[]>(StatusCodes.Status200OK, "text/csv", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<RelatorioErro>(StatusCodes.Status422UnprocessableEntity);


        app.MapGet("/relatorios/dre", async (DateOnly? de, DateOnly? ate, string? regime, Guid[]? unidades, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.DreAsync(request, de, ate, new ConsultaDoDre(regime, unidades), cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(Dto(r.Dre!)),
                    ResultadoDoRelatorio.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getDre")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerDre)
            .Produces<DreDto>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // What a line of the DRE is made of: the items add up to the value of the line.
        app.MapGet("/relatorios/dre/composicao", async (DateOnly? de, DateOnly? ate, string? regime, Guid[]? unidades, string? linha, RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.ComposicaoDoDreAsync(request, de, ate, new ConsultaDoDre(regime, unidades), linha, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoRelatorio.Ok => Results.Ok(r.Composicao),
                    ResultadoDoRelatorio.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("getComposicaoDoDre")
            .RequireSession()
            .RequirePermission(FinanceiroPermissions.VerDre)
            .Produces<ComposicaoDaLinha>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/relatorios/reconstruir", async (RequestContextAccessor request, GestaoDeRelatorios gestao, GestaoDeAgregadosMensais mensais, CancellationToken cancellationToken) =>
                await Reconstrucao(gestao, mensais, request, cancellationToken) is { } feito ? Results.Ok(feito) : Results.Json(new RelatorioErro("mes-arquivado"), statusCode: StatusCodes.Status409Conflict))
            .WithName("reconstruirRelatorios")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(RelatoriosPermissions.Reconstruir, sensitive: true)
            .Produces<ReconstrucaoDto>()
            .Produces<RelatorioErro>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    /// <summary>Null when a month is archived: the rebuild refuses (409) and touches nothing.</summary>
    private static async Task<ReconstrucaoDto?> Reconstrucao(GestaoDeRelatorios gestao, GestaoDeAgregadosMensais mensais, RequestContextAccessor request, CancellationToken cancellationToken)
    {
        var r = await gestao.ReconstruirAsync(request, cancellationToken);
        if (r.Recusada)
        {
            return null;
        }

        // The months already closed are rewritten from the rebuilt days (frozen months stay as they are).
        _ = await mensais.ReconstruirMesesQuentesAsync(request, cancellationToken);
        return new ReconstrucaoDto(r.Eventos, r.Ignorados);
    }

    private static FechamentoDeCaixaDto Dto(FechamentoDeCaixa f) =>
        new(
            f.De,
            f.Ate,
            f.UnidadeId,
            f.EsperadoCentavos,
            f.ContadoCentavos,
            f.DiferencaCentavos,
            [.. f.PorOperador.Select(o => new CaixaPorOperadorDto(o.OperadorId, o.Turnos, o.EsperadoCentavos, o.ContadoCentavos, o.DiferencaCentavos))],
            [.. f.Turnos.Select(t => new TurnoDeCaixaDto(t.TurnoId, t.OperadorId, t.Dia, t.AbertoEm, t.FechadoEm, t.FundoCentavos, t.EsperadoCentavos, t.ContadoCentavos, t.DiferencaCentavos, t.Situacao, t.AprovadoPor, t.MotivoDaAprovacao))],
            Dto(f.Origem));

    internal static OrigemDoPeriodoDto Dto(OrigemDoPeriodo o) => new(o.Origem, o.DiasImportados, o.IncluiLegado, o.Completo, o.Motivo, [.. o.Motivos], [.. o.DiasEmConflito]);

    private static LinhaLegadaDto Dto(LinhaLegada l) => new(l.Nome, l.ReferenciaId, l.MetodoChave, l.Quantidade, l.ValorCentavos);

    private static PerdasECortesiasDto Dto(PerdasECortesias p) =>
        new(
            p.De,
            p.Ate,
            p.UnidadeId,
            p.TotalDeCortesias,
            p.ValorDeTabelaDasCortesiasCentavos,
            p.TotalDePerdas,
            p.ValorDasPerdasCentavos,
            [.. p.Cortesias.Select(c => new CortesiaDto(c.ItemId, c.ComandaId, c.Dia, c.Tipo, c.ProdutoNome, c.Quantidade, c.ValorDeTabelaCentavos, c.Motivo, c.ResponsavelId))],
            [.. p.Perdas.Select(l => new PerdaDto(l.MovimentoId, l.Dia, l.InsumoId, l.InsumoNome, l.UnidadeBase, l.Quantidade, l.ValorCentavos, l.Motivo, l.ResponsavelId))],
            Dto(p.Origem));

    private static DreDto Dto(DreGerencial d) => new(d.UnidadeId, d.RegimeDaReceita, d.RegimeDasDespesas, Dto(d.Atual), Dto(d.Anterior), Dto(d.AnoAnterior), [.. d.Unidades], [.. d.PorUnidade.Select(u => new UnidadeNoDreDto(u.UnidadeId, u.Nome, Dto(u.Atual)))]);

    private static PeriodoDoDreDto Dto(PeriodoDoDre p) =>
        new(p.De, p.Ate, p.ReceitaBrutaCentavos, p.EstornosCentavos, p.ReceitaLiquidaCentavos, p.ComandasFechadas, p.CmvCentavos, p.CustoCompleto, p.LucroBrutoCentavos, p.DespesasCentavos, [.. p.Despesas.Select(x => new DespesaDoDreDto(x.CategoriaId, x.Categoria, x.TotalCentavos, x.Pagamentos))], p.ResultadoCentavos, Dto(p.Origem), p.Plano);

    private static EngenhariaDeCardapioDto Dto(EngenhariaDeCardapioDoPeriodo e) =>
        new(e.De, e.Ate, e.UnidadeId, e.Matriz.MargemMediaUnitariaCentavos, [.. e.Matriz.Produtos.Select(p => new ProdutoDaMatrizDto(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, p.CustoCentavos, p.MargemCentavos, p.MargemUnitariaCentavos, p.ParticipacaoPontosBase, NomeDoQuadrante(p.Quadrante), p.Acao))], [.. e.Matriz.SemFicha.Select(p => new ProdutoSemFichaDto(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos))], Dto(e.Origem));

    private static string NomeDoQuadrante(Quadrante q) => q switch
    {
        Quadrante.Estrela => "estrela",
        Quadrante.VacaLeiteira => "vaca-leiteira",
        Quadrante.Abacaxi => "abacaxi",
        _ => "cao",
    };

    private static CmvPorProdutoDto Dto(CmvPorProduto c) =>
        new(c.De, c.Ate, c.UnidadeId, c.ReceitaCentavos, c.CustoCentavos, c.MargemCentavos, c.CmvPontosBase, [.. c.Produtos.Select(p => new CmvDoProdutoDto(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, p.CustoCentavos, p.MargemCentavos, p.CmvPontosBase, p.CustoCompleto))], Dto(c.Origem));

    private static VendasPorGarcomDto Dto(VendasPorGarcom v) =>
        new(
            v.De,
            v.Ate,
            v.UnidadeId,
            v.Comandas,
            v.TotalCentavos,
            v.TicketMedioCentavos,
            v.Itens,
            v.ReceitaDosItensCentavos,
            new AnteriorPorGarcomDto(v.Anterior.De, v.Anterior.Ate, v.Anterior.Comandas, v.Anterior.TotalCentavos, v.Anterior.Itens, v.Anterior.ReceitaDosItensCentavos, v.Anterior.VariacaoDoTotalPontosBase, v.Anterior.VariacaoDosItensPontosBase, Dto(v.Anterior.Origem)),
            [.. v.Garcons.Select(g => new VendaDoGarcomDto(g.GarcomId, g.Comandas, g.TotalCentavos, g.TicketMedioCentavos, g.Itens, g.ReceitaDosItensCentavos, g.Origem, g.Nome, g.ComandasLegado, g.TotalLegadoCentavos))],
            Dto(v.Origem));

    private static VendasPorProdutoDto Dto(VendasPorProduto v) =>
        new(
            v.De,
            v.Ate,
            v.UnidadeId,
            v.Ordem,
            v.TotalDeProdutos,
            v.Quantidade,
            v.ReceitaCentavos,
            new AnteriorPorProdutoDto(v.Anterior.De, v.Anterior.Ate, v.Anterior.Quantidade, v.Anterior.ReceitaCentavos, v.Anterior.VariacaoDaQuantidadePontosBase, v.Anterior.VariacaoDaReceitaPontosBase, Dto(v.Anterior.Origem)),
            [.. v.Produtos.Select(p => new VendaDoProdutoDto(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, p.ParticipacaoPontosBase, p.Origem, p.QuantidadeLegado, p.ReceitaLegadoCentavos))],
            Dto(v.Origem));

    private static PicoDeVendasDto Dto(PicoDeVendas v) =>
        new(
            v.De,
            v.Ate,
            v.UnidadeId,
            v.Comandas,
            v.ComandasSemHorario,
            v.Pico is { } p ? new CelulaDePicoDto(p.DiaDaSemana, p.Hora, p.Comandas, p.TotalCentavos) : null,
            [.. v.Celulas.Select(c => new CelulaDePicoDto(c.DiaDaSemana, c.Hora, c.Comandas, c.TotalCentavos))],
            [.. v.PorHora.Select(h => new PicoPorHoraDto(h.Hora, h.Comandas, h.TotalCentavos))],
            [.. v.PorDiaDaSemana.Select(d => new PicoPorDiaDaSemanaDto(d.DiaDaSemana, d.Comandas, d.TotalCentavos))],
            Dto(v.Origem));

    private static VendasDoDiaDto Dto(VendasDoDia v) =>
        new(
            v.Dia,
            v.UnidadeId,
            v.Fechado,
            new TotaisDeVendasDto(v.Totais.AplicadoCentavos, v.Totais.EstornadoCentavos, v.Totais.LiquidoCentavos, v.Totais.GorjetaCentavos, v.Totais.Pagamentos, v.Totais.Estornos, v.Totais.ComandasFechadas, v.Totais.ComandasCanceladas, v.Totais.TicketMedioCentavos),
            [.. v.PorMetodo.Select(m => new VendasPorMetodoDto(m.Metodo, m.Pagamentos, m.Estornos, m.AplicadoCentavos, m.EstornadoCentavos, m.LiquidoCentavos, m.GorjetaCentavos))],
            [.. v.PorOperador.Select(o => new VendasPorOperadorDto(o.OperadorId, o.Pagamentos, o.Estornos, o.AplicadoCentavos, o.EstornadoCentavos, o.LiquidoCentavos, o.GorjetaCentavos))],
            Dto(v.Origem),
            v.Legado is { } l ? new VendasLegadasDoDiaDto(l.TotalCentavos, l.Comandas, [.. l.PorProduto.Select(Dto)], [.. l.PorMetodo.Select(Dto)], [.. l.PorGarcom.Select(Dto)], [.. l.SemAbertura]) : null);

    private static HistoricoDeComandasDto Dto(PaginaDoHistorico p) =>
        new([.. p.Comandas.Select(c => new ComandaDoHistoricoDto(c.ComandaId, c.UnidadeId, c.Numero, c.Estado, c.Dia, c.GarcomId, c.EncerradaPor, c.TotalCentavos, c.AbertaEm, c.EncerradaEm, [.. c.Metodos]))], p.Total, Dto(p.Origem));
}
