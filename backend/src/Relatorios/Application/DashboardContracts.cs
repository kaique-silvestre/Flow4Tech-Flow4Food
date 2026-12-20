using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Relatorios.Application;

[PermissionCatalog]
public static class DashboardPermissions
{
    /// <summary>Open the dashboard. Each widget and each to-do item still needs the permission of what it shows.</summary>
    public const string Ver = "dashboard:ver";

    /// <summary>Choose which widgets each profile sees (sensitive: it decides what other people are shown).</summary>
    public const string Configurar = "dashboard:configurar";
}

[AuditCatalog]
public static class DashboardAuditActions
{
    public const string DefinirWidgets = "dashboard:widgets-definir";

    public const string RestaurarWidgets = "dashboard:widgets-restaurar";
}

/// <summary>Port: the custom profiles of the caller and whether one exists, adapted by the host so this module references no profile code.</summary>
public interface IPerfisDoDashboard
{
    Task<IReadOnlyList<Guid>> PerfisDoChamadorAsync(IRequestContext request, CancellationToken cancellationToken);

    Task<bool> PerfilExisteAsync(OrganizationContext organization, Guid perfilId, CancellationToken cancellationToken);
}

/// <summary>Port: the offset of the unit's wall clock from UTC at an instant, so an hour of the day is the unit's hour (adapted by the host from the unit's time zone).</summary>
public interface IHoraLocalDoRelatorio
{
    Task<TimeSpan> DeslocamentoAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken);
}

public sealed record LiquidoDoDia(DateOnly Dia, long LiquidoCentavos);

public sealed record LinhaDeComandaAberta(Guid ComandaId, int Numero, Guid? GarcomId, DateTimeOffset AbertaEm);

/// <summary><c>DiaDaSemana</c>: 0 Sunday to 6 Saturday; <c>Hora</c> 0 to 23 on the unit's clock.</summary>
public sealed record FechadasPorHora(int DiaDaSemana, int Hora, int Comandas, long TotalCentavos);

public sealed record TotalDoGarcom(Guid GarcomId, int Comandas, long TotalCentavos);

/// <summary>A shift opened and not yet closed, as the events say.</summary>
public sealed record CaixaAbertoNoRelatorio(Guid TurnoId, Guid OperadorId, DateTimeOffset AbertoEm);

/// <summary>The closed shifts waiting for an approver: how many, the sum of their differences (absolute) and when the oldest closed.</summary>
public sealed record DivergenciasPendentes(int Quantidade, long DiferencaAbsolutaCentavos, DateTimeOffset? Desde);

public sealed record ConfiguracaoDeWidgets(Guid PerfilId, IReadOnlyList<string> Widgets, DateTimeOffset AtualizadoEm);

/// <summary>Port: reads of the dashboard that the report store does not have, from the read model only, and the widget choices per profile. Runs inside a unit of work; RLS scopes the organization.</summary>
public interface IDashboardStore
{
    /// <summary>Net sales (applied minus refunded) of each day of the unit that has any, between the two days inclusive.</summary>
    Task<IReadOnlyList<LiquidoDoDia>> LiquidoPorDiaAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>The open comandas of the unit (any operating day), oldest first, at most <paramref name="limite"/>, with how many there are.</summary>
    Task<(int Total, IReadOnlyList<LinhaDeComandaAberta> Linhas)> ComandasAbertasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);

    Task<IReadOnlyList<FechadasPorHora>> FechadasPorHoraAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, TimeSpan deslocamento, CancellationToken cancellationToken);

    /// <summary>Comandas closed in the period per waiter (those with no waiter apart), biggest total first.</summary>
    Task<IReadOnlyList<TotalDoGarcom>> FechadasPorGarcomAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, int limite, CancellationToken cancellationToken);

    Task<IReadOnlyList<CaixaAbertoNoRelatorio>> CaixasAbertosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<DivergenciasPendentes> DivergenciasPendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ConfiguracaoDeWidgets>> ConfiguracoesAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ConfiguracaoDeWidgets>> ConfiguracoesDosPerfisAsync(Guid organizationId, IReadOnlyCollection<Guid> perfis, CancellationToken cancellationToken);

    Task DefinirAsync(Guid organizationId, Guid perfilId, IReadOnlyList<string> widgets, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>False when the profile had no choice stored.</summary>
    Task<bool> RestaurarAsync(Guid organizationId, Guid perfilId, CancellationToken cancellationToken);
}

/// <summary>Faturamento (net sales, in cents) of today, yesterday, the month so far and the previous month: the same figure the sales report shows for those days.</summary>
public sealed record PlacarDoDashboard(long HojeCentavos, long OntemCentavos, long MesCentavos, long MesAnteriorCentavos);

/// <summary>The health of the day. Without <c>relatorio:ver-custos</c> the cost, the CMV and the profit are ABSENT (null); with an incomplete cost (a product without recipe) the CMV and the profit are absent too.</summary>
public sealed record SaudeDoDia(long LiquidoCentavos, int ComandasFechadas, long? TicketMedioCentavos, long? CustoCentavos, long? CmvPontosBase, long? LucroEstimadoCentavos, bool? CustoCompleto);

public sealed record ComandaAbertaDoDashboard(Guid ComandaId, int Numero, Guid? GarcomId, DateTimeOffset AbertaEm, int MinutosAberta);

public sealed record ComandasDoDashboard(int Abertas, int FechadasHoje, IReadOnlyList<ComandaAbertaDoDashboard> MaisAntigas);

/// <summary>Closed comandas by hour of the unit's day; the value is the bill total of the comandas, not the payments.</summary>
public sealed record PontoPorHora(int Hora, int Comandas, long TotalCentavos);

public sealed record GarcomDoDashboard(Guid GarcomId, int Comandas, long TotalCentavos);

public sealed record GarconsDoDashboard(IReadOnlyList<GarcomDoDashboard> DoDia, IReadOnlyList<GarcomDoDashboard> TopDoMes);

/// <summary><c>CmvPontosBase</c> (3000 = 30%) is absent without <c>relatorio:ver-custos</c> and while the cost is incomplete.</summary>
public sealed record ProdutoDoDashboard(Guid ProdutoId, string Nome, long Quantidade, long ReceitaCentavos, long? CmvPontosBase);

public sealed record ItemEmAtencao(Guid InsumoId, string Nome, string UnidadeBase, decimal Disponivel, decimal Limite);

public sealed record EstoqueEmAtencao(int Total, IReadOnlyList<ItemEmAtencao> Itens);

public sealed record CompraAgendada(Guid CompraId, long Numero, Guid FornecedorId, DateTimeOffset? PrevistoPara);

public sealed record ComprasAgendadasDoDashboard(int Total, IReadOnlyList<CompraAgendada> Proximas);

/// <summary>The month's courtesies (at table price, not a cost) and losses; the value of the losses is a cost and is absent without <c>relatorio:ver-custos</c>.</summary>
public sealed record CortesiasEPerdasDoMes(int Cortesias, long ValorDeTabelaDasCortesiasCentavos, int Perdas, long? ValorDasPerdasCentavos);

public sealed record ComissoesDoDashboard(long AbertaCentavos, int Garcons);

public sealed record MesDoResumo(int Mes, long LiquidoCentavos);

/// <summary>One thing to do. <c>Tipo</c> names it, <c>Rota</c> is the screen where it is solved. Only what the caller may solve is listed.</summary>
public sealed record Pendencia(string Tipo, int Quantidade, long? ValorCentavos, string Rota, DateTimeOffset? Desde);

/// <summary><c>Origem</c> covers the window the series of the dashboard read (previous month, year, last 30 days): imported days of the old system are not in its figures (F4-0254), so a window that holds any says incomplete instead of showing them as zero sales. Everything is optional but <c>Widgets</c>, <c>Pendencias</c> and <c>Origem</c>: a section is present only when its widget is on for the caller AND the caller holds the permission of what it shows.</summary>
public sealed record Dashboard(
    DateOnly Hoje,
    Guid UnidadeId,
    IReadOnlyList<string> Widgets,
    PlacarDoDashboard? Placar,
    SaudeDoDia? SaudeDoDia,
    ComandasDoDashboard? Comandas,
    IReadOnlyList<PontoPorHora>? PorHora,
    IReadOnlyList<FechadasPorHora>? MapaDeCalor,
    IReadOnlyList<VendasPorMetodo>? FormasDePagamento,
    GarconsDoDashboard? Garcons,
    IReadOnlyList<ProdutoDoDashboard>? TopProdutos,
    EstoqueEmAtencao? EstoqueEmAtencao,
    ComprasAgendadasDoDashboard? ComprasAgendadas,
    CortesiasEPerdasDoMes? CortesiasEPerdas,
    ComissoesDoDashboard? Comissoes,
    IReadOnlyList<LiquidoDoDia>? HistoricoDiario,
    IReadOnlyList<MesDoResumo>? ResumoAnual,
    IReadOnlyList<Pendencia> Pendencias,
    OrigemDoPeriodo Origem);

public sealed record WidgetDoCatalogo(string Id, string Permissao);

/// <summary>The catalog (what exists and what each needs) and the choice stored per custom profile; a profile with no choice sees every widget it may.</summary>
public sealed record ConfiguracaoDoDashboard(IReadOnlyList<WidgetDoCatalogo> Catalogo, IReadOnlyList<ConfiguracaoDeWidgets> PorPerfil);

public enum ResultadoDoDashboard
{
    Ok,

    Invalido,

    NaoEncontrado,
}

public sealed record RespostaDaConfiguracao(ResultadoDoDashboard Resultado, ConfiguracaoDeWidgets? Configuracao = null);
