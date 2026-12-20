using System.Text.Json.Serialization;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>The health of the day. The cost, the CMV (basis points, 3000 = 30%) and the profit are ABSENT without <c>relatorio:ver-custos</c> (and the CMV and the profit while the cost is incomplete).</summary>
internal sealed record SaudeDoDiaDto(
    long LiquidoCentavos,
    int ComandasFechadas,
    long? TicketMedioCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CustoCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LucroEstimadoCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CustoCompleto);

/// <summary><c>CmvPontosBase</c> is absent without <c>relatorio:ver-custos</c> and while the cost of the product is incomplete.</summary>
internal sealed record ProdutoDoDashboardDto(Guid ProdutoId, string Nome, long Quantidade, long ReceitaCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase);

/// <summary>The value of the losses is a cost: absent without <c>relatorio:ver-custos</c>.</summary>
internal sealed record CortesiasEPerdasDoMesDto(int Cortesias, long ValorDeTabelaDasCortesiasCentavos, int Perdas, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ValorDasPerdasCentavos);

/// <summary>
/// One answer for the whole dashboard. <c>Widgets</c> are the ones ON for the caller (their profiles' choice, then what their permissions allow); a section is present only when its widget is on, so an absent
/// section is "not for you", never zero. <c>Pendencias</c> is the to-do list: only what the caller may solve, each with the <c>Rota</c> of the screen where it is solved.
/// </summary>
internal sealed record DashboardDto(
    DateOnly Hoje,
    Guid UnidadeId,
    List<string> Widgets,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PlacarDoDashboard? Placar,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SaudeDoDiaDto? SaudeDoDia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComandasDoDashboard? Comandas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<PontoPorHora>? PorHora,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<FechadasPorHora>? MapaDeCalor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<VendasPorMetodo>? FormasDePagamento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GarconsDoDashboard? Garcons,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<ProdutoDoDashboardDto>? TopProdutos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EstoqueEmAtencao? EstoqueEmAtencao,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComprasAgendadasDoDashboard? ComprasAgendadas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CortesiasEPerdasDoMesDto? CortesiasEPerdas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComissoesDoDashboard? Comissoes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<LiquidoDoDia>? HistoricoDiario,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<MesDoResumo>? ResumoAnual,
    List<Pendencia> Pendencias,
    OrigemDoPeriodoDto Origem);

/// <summary>The widget keys the profile sees; any key outside the catalog is refused (400). An empty list shows none.</summary>
internal sealed record DefinirWidgetsRequest([property: JsonRequired] List<string> Widgets);

internal static class DashboardEndpoints
{
    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/relatorios/dashboard", async (RequestContextAccessor request, GestaoDoDashboard gestao, CancellationToken cancellationToken) =>
                Results.Ok(Dto(await gestao.VerAsync(request, cancellationToken))))
            .WithName("getDashboard")
            .RequireSession()
            .RequirePermission(DashboardPermissions.Ver)
            .Produces<DashboardDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/relatorios/dashboard/widgets", async (RequestContextAccessor request, GestaoDoDashboard gestao, CancellationToken cancellationToken) =>
                Results.Ok(await gestao.ConfiguracaoAsync(request, cancellationToken)))
            .WithName("getWidgetsDoDashboard")
            .RequireSession()
            .RequirePermission(DashboardPermissions.Configurar)
            .Produces<ConfiguracaoDoDashboard>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/relatorios/dashboard/widgets/{perfilId:guid}", async (Guid perfilId, DefinirWidgetsRequest body, RequestContextAccessor request, GestaoDoDashboard gestao, CancellationToken cancellationToken) =>
            {
                var r = await gestao.DefinirAsync(request, perfilId, body.Widgets, cancellationToken);
                return r.Resultado switch
                {
                    ResultadoDoDashboard.Ok => Results.Ok(r.Configuracao),
                    ResultadoDoDashboard.NaoEncontrado => Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound),
                    _ => Results.Json(new RelatorioErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("definirWidgetsDoDashboard")
            .RequireSession()
            .WithBodyLimit(4096)
            .RequirePermission(DashboardPermissions.Configurar, sensitive: true)
            .Produces<ConfiguracaoDeWidgets>()
            .Produces<RelatorioErro>(StatusCodes.Status400BadRequest)
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapDelete("/relatorios/dashboard/widgets/{perfilId:guid}", async (Guid perfilId, RequestContextAccessor request, GestaoDoDashboard gestao, CancellationToken cancellationToken) =>
                await gestao.RestaurarAsync(request, perfilId, cancellationToken) == ResultadoDoDashboard.Ok
                    ? Results.NoContent()
                    : Results.Json(new RelatorioErro("nao-encontrado"), statusCode: StatusCodes.Status404NotFound))
            .WithName("restaurarWidgetsDoDashboard")
            .RequireSession()
            .RequirePermission(DashboardPermissions.Configurar, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<RelatorioErro>(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static DashboardDto Dto(Dashboard d) =>
        new(
            d.Hoje,
            d.UnidadeId,
            [.. d.Widgets],
            d.Placar,
            d.SaudeDoDia is { } s ? new SaudeDoDiaDto(s.LiquidoCentavos, s.ComandasFechadas, s.TicketMedioCentavos, s.CustoCentavos, s.CmvPontosBase, s.LucroEstimadoCentavos, s.CustoCompleto) : null,
            d.Comandas,
            d.PorHora is null ? null : [.. d.PorHora],
            d.MapaDeCalor is null ? null : [.. d.MapaDeCalor],
            d.FormasDePagamento is null ? null : [.. d.FormasDePagamento],
            d.Garcons,
            d.TopProdutos is null ? null : [.. d.TopProdutos.Select(p => new ProdutoDoDashboardDto(p.ProdutoId, p.Nome, p.Quantidade, p.ReceitaCentavos, p.CmvPontosBase))],
            d.EstoqueEmAtencao,
            d.ComprasAgendadas,
            d.CortesiasEPerdas is { } c ? new CortesiasEPerdasDoMesDto(c.Cortesias, c.ValorDeTabelaDasCortesiasCentavos, c.Perdas, c.ValorDasPerdasCentavos) : null,
            d.Comissoes,
            d.HistoricoDiario is null ? null : [.. d.HistoricoDiario],
            d.ResumoAnual is null ? null : [.. d.ResumoAnual],
            [.. d.Pendencias],
            RelatoriosEndpoints.Dto(d.Origem));
}

/// <summary>Adapts the profile store (Permissoes) to the port the dashboard declares, so Relatorios references no profile code.</summary>
internal sealed class PerfisDoDashboardDaConta(IPerfilStore perfis) : IPerfisDoDashboard
{
    public async Task<IReadOnlyList<Guid>> PerfisDoChamadorAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await perfis.PerfisDoUsuarioAsync(request.Organization.OrganizationId, request.UserId, cancellationToken);
    }

    public async Task<bool> PerfilExisteAsync(OrganizationContext organization, Guid perfilId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return await perfis.ObterAsync(organization.OrganizationId, perfilId, cancellationToken) is not null;
    }
}

/// <summary>Adapts the unit's agenda to the port the dashboard declares: how far the unit's wall clock is from UTC, to put a closing in the unit's hour.</summary>
internal sealed class HoraLocalDoRelatorioDaAgenda(AgendaDaUnidade agenda) : IHoraLocalDoRelatorio
{
    public async Task<TimeSpan> DeslocamentoAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var local = await agenda.HoraLocalAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, at, cancellationToken);
        return local - at.UtcDateTime;
    }
}
