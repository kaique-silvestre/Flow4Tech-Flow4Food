using System.Text.Json.Serialization;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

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
internal sealed record VendasDoDiaDto(DateOnly Dia, Guid UnidadeId, bool Fechado, TotaisDeVendasDto Totais, List<VendasPorMetodoDto> PorMetodo, List<VendasPorOperadorDto> PorOperador);

/// <summary><c>Estado</c>: aberta, fechada or cancelada. <c>Dia</c> is the operating day it opened on while open, the day it closed or was cancelled on afterwards. <c>Metodos</c> are the payment method keys used.</summary>
internal sealed record ComandaDoHistoricoDto(Guid ComandaId, Guid UnidadeId, int Numero, string Estado, DateOnly Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, DateTimeOffset? AbertaEm, DateTimeOffset? EncerradaEm, List<string> Metodos);

/// <summary>Newest first. <c>Total</c> counts every comanda that matches the filters, not only this page.</summary>
internal sealed record HistoricoDeComandasDto(List<ComandaDoHistoricoDto> Comandas, int Total);

/// <summary><c>Eventos</c> is how many events the rebuild applied; <c>Ignorados</c> how many orphan refunds (no payment event) it skipped and logged.</summary>
internal sealed record ReconstrucaoDto(int Eventos, int Ignorados);

/// <summary>One closed cash shift as the closing wrote it. <c>Diferenca = Contado - Esperado</c> (cash only); <c>Situacao</c>: concluida, pendente (waiting for approval) or aprovada.</summary>
internal sealed record TurnoDeCaixaDto(Guid TurnoId, Guid OperadorId, DateOnly Dia, DateTimeOffset? AbertoEm, DateTimeOffset FechadoEm, long FundoCentavos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, string Situacao, Guid? AprovadoPor, string? MotivoDaAprovacao);

internal sealed record CaixaPorOperadorDto(Guid OperadorId, int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos);

/// <summary>The shifts closed in the period, by the day they closed, with the totals and the totals per operator.</summary>
internal sealed record FechamentoDeCaixaDto(DateOnly De, DateOnly Ate, Guid UnidadeId, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, List<CaixaPorOperadorDto> PorOperador, List<TurnoDeCaixaDto> Turnos);

/// <summary><c>Tipo</c>: cortesia or brinde. <c>ValorDeTabelaCentavos</c> is the price the line would have charged (not a cost).</summary>
internal sealed record CortesiaDto(Guid ItemId, Guid ComandaId, DateOnly Dia, string Tipo, string ProdutoNome, int Quantidade, long ValorDeTabelaCentavos, string Motivo, Guid ResponsavelId);

/// <summary>A loss written off the stock. <c>ValorCentavos</c> is a cost: absent from the answer without <c>relatorio:ver-custos</c>.</summary>
internal sealed record PerdaDto(Guid MovimentoId, DateOnly Dia, Guid InsumoId, string InsumoNome, string? UnidadeBase, decimal Quantidade, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ValorCentavos, string Motivo, Guid ResponsavelId);

/// <summary>The lists hold at most 1000 lines; the totals always cover the whole period. <c>ValorDasPerdasCentavos</c> is absent without <c>relatorio:ver-custos</c>.</summary>
internal sealed record PerdasECortesiasDto(DateOnly De, DateOnly Ate, Guid UnidadeId, int TotalDeCortesias, long ValorDeTabelaDasCortesiasCentavos, int TotalDePerdas, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ValorDasPerdasCentavos, List<CortesiaDto> Cortesias, List<PerdaDto> Perdas);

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
    List<CmvDoProdutoDto> Produtos);

/// <summary>Code: <c>invalido</c> (400: a method, a state, a period of more than 366 days or an offset that is not valid).</summary>
internal sealed record RelatorioErro(string Codigo);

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

        app.MapPost("/relatorios/reconstruir", async (RequestContextAccessor request, GestaoDeRelatorios gestao, CancellationToken cancellationToken) =>
                Results.Ok(await Reconstrucao(gestao, request, cancellationToken)))
            .WithName("reconstruirRelatorios")
            .RequireSession()
            .WithBodyLimit(1024)
            .RequirePermission(RelatoriosPermissions.Reconstruir, sensitive: true)
            .Produces<ReconstrucaoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<ReconstrucaoDto> Reconstrucao(GestaoDeRelatorios gestao, RequestContextAccessor request, CancellationToken cancellationToken)
    {
        var r = await gestao.ReconstruirAsync(request, cancellationToken);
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
            [.. f.Turnos.Select(t => new TurnoDeCaixaDto(t.TurnoId, t.OperadorId, t.Dia, t.AbertoEm, t.FechadoEm, t.FundoCentavos, t.EsperadoCentavos, t.ContadoCentavos, t.DiferencaCentavos, t.Situacao, t.AprovadoPor, t.MotivoDaAprovacao))]);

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
            [.. p.Perdas.Select(l => new PerdaDto(l.MovimentoId, l.Dia, l.InsumoId, l.InsumoNome, l.UnidadeBase, l.Quantidade, l.ValorCentavos, l.Motivo, l.ResponsavelId))]);

    private static CmvPorProdutoDto Dto(CmvPorProduto c) =>
        new(c.De, c.Ate, c.UnidadeId, c.ReceitaCentavos, c.CustoCentavos, c.MargemCentavos, c.CmvPontosBase, [.. c.Produtos.Select(p => new CmvDoProdutoDto(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, p.CustoCentavos, p.MargemCentavos, p.CmvPontosBase, p.CustoCompleto))]);

    private static VendasDoDiaDto Dto(VendasDoDia v) =>
        new(
            v.Dia,
            v.UnidadeId,
            v.Fechado,
            new TotaisDeVendasDto(v.Totais.AplicadoCentavos, v.Totais.EstornadoCentavos, v.Totais.LiquidoCentavos, v.Totais.GorjetaCentavos, v.Totais.Pagamentos, v.Totais.Estornos, v.Totais.ComandasFechadas, v.Totais.ComandasCanceladas, v.Totais.TicketMedioCentavos),
            [.. v.PorMetodo.Select(m => new VendasPorMetodoDto(m.Metodo, m.Pagamentos, m.Estornos, m.AplicadoCentavos, m.EstornadoCentavos, m.LiquidoCentavos, m.GorjetaCentavos))],
            [.. v.PorOperador.Select(o => new VendasPorOperadorDto(o.OperadorId, o.Pagamentos, o.Estornos, o.AplicadoCentavos, o.EstornadoCentavos, o.LiquidoCentavos, o.GorjetaCentavos))]);

    private static HistoricoDeComandasDto Dto(PaginaDoHistorico p) =>
        new([.. p.Comandas.Select(c => new ComandaDoHistoricoDto(c.ComandaId, c.UnidadeId, c.Numero, c.Estado, c.Dia, c.GarcomId, c.EncerradaPor, c.TotalCentavos, c.AbertaEm, c.EncerradaEm, [.. c.Metodos]))], p.Total);
}
