using System.Text.Json.Serialization;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

[PermissionCatalog]
public static class RelatoriosPermissions
{
    /// <summary>See the sales of a day and the history of the comandas (read model, never the operational tables).</summary>
    public const string VerVendas = "relatorio:ver-vendas";

    /// <summary>Rebuild the read model of the organization from the events (sensitive: it rewrites every figure the reports show).</summary>
    public const string Reconstruir = "relatorio:reconstruir";

    /// <summary>See the cash closing report (expected, counted and difference per shift and operator).</summary>
    public const string VerCaixa = "relatorio:ver-caixa";

    /// <summary>See the losses and courtesies (reason and who is responsible).</summary>
    public const string VerPerdas = "relatorio:ver-perdas";

    /// <summary>See what things cost: the cost of goods sold, profit and margin, and the value of a loss. Without it the server sends none of those figures (F4-0229).</summary>
    public const string VerCustos = "relatorio:ver-custos";

    /// <summary>Export a report as CSV (F4-0228). It does not replace the permission to SEE the report: both are needed, and every export is audited.</summary>
    public const string Exportar = "relatorio:exportar";

    /// <summary>Import the summarized sales history of the old system (daily totals with the breakdowns, F4-0254): it puts figures in the owner's reports, so it is its own permission and not a model profile's.</summary>
    public const string ImportarHistorico = "relatorio:importar-historico";

    /// <summary>Compare the units of the organization side by side (F4-0307). Without it a report shows only the unit of the session.</summary>
    public const string VerTodasUnidades = "relatorio:ver-todas-unidades";

    /// <summary>See how long the kitchen and the bar took (F4-0333). It shows no money.</summary>
    public const string VerCozinha = "relatorio:ver-cozinha";
}

[AuditCatalog]
public static class RelatoriosAuditActions
{
    public const string Reconstruir = "relatorio:reconstruir";

    public const string Exportar = "relatorio:exportar";

    public const string ImportarHistorico = "relatorio:importar-historico";

    public const string DesfazerImportacaoDoHistorico = "relatorio:desfazer-importacao-historico";

    public const string PedirPeriodo = "relatorio:pedir-periodo";

    public const string ReconstruirMensais = "relatorio:reconstruir-mensais";
}

/// <summary>Port: asks the one authorization engine whether the caller holds a permission, so this module reads no profile.</summary>
public interface IPermissaoDeRelatorios
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>Port: the product ids of a menu category and of the categories under it, so a report filters by category without this module reading the menu. Null when the category does not exist. Runs inside a unit of work.</summary>
public interface ICategoriasDoRelatorio
{
    Task<IReadOnlyList<Guid>?> ProdutosDaCategoriaAsync(OrganizationContext organization, Guid categoriaId, CancellationToken cancellationToken);
}

/// <summary>Port: the display names of the accounts of the organization (waiters), for the CSV an accountant reads. Runs inside a unit of work.</summary>
public interface INomesDeContas
{
    Task<IReadOnlyDictionary<Guid, string>> ListarAsync(OrganizationContext organization, CancellationToken cancellationToken);
}

/// <summary>Port: the operating day of a unit at an instant (the unit's time zone and rollover), adapted by the host so this module reads no setting.</summary>
public interface IDiaDoRelatorio
{
    Task<DateOnly> DoInstanteAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// The unit's time zone and rollover read ONCE for a whole window, so a caller that places thousands of instants on their operating day asks the settings a handful of times, not once per row. When the zone or
    /// the rollover changed inside the window, each instant is placed by the rule that was in force at it.
    /// </summary>
    Task<IClassificadorDeDia> ClassificadorAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>Places an instant of a window on its operating day without reading anything.</summary>
public interface IClassificadorDeDia
{
    DateOnly DoInstante(DateTimeOffset at);

    /// <summary>The unit's wall clock at the instant.</summary>
    DateTime HoraLocal(DateTimeOffset at);
}

public sealed record FiltroDeVendas(DateOnly Dia, Guid UnidadeId, Guid? OperadorId, string? Metodo);

public sealed record VendasPorMetodo(string Metodo, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long GorjetaCentavos)
{
    public long LiquidoCentavos => AplicadoCentavos - EstornadoCentavos;
}

public sealed record VendasPorOperador(Guid OperadorId, int Pagamentos, int Estornos, long AplicadoCentavos, long EstornadoCentavos, long GorjetaCentavos)
{
    public long LiquidoCentavos => AplicadoCentavos - EstornadoCentavos;
}

/// <summary>The sales of one operating day of one unit. <c>Fechado</c>: the day is past, so its figures no longer move.</summary>
/// <remarks><c>Origem</c> tells where the day comes from (F4-0254); for an imported day <c>Totais</c> carries the day total and <c>Legado</c> the breakdowns the old system gave (separate views of that total).</remarks>
public sealed record VendasDoDia(DateOnly Dia, Guid UnidadeId, bool Fechado, TotaisDeVendas Totais, IReadOnlyList<VendasPorMetodo> PorMetodo, IReadOnlyList<VendasPorOperador> PorOperador, OrigemDoPeriodo Origem, VendasLegadasDoDia? Legado);

public sealed record FiltroDeHistorico(DateOnly De, DateOnly Ate, Guid UnidadeId, Guid? OperadorId, string? Metodo, string? Estado, int Limite, int Deslocamento);

/// <summary>One comanda of the history. <c>Dia</c> is the operating day it opened on while open, the day it closed or was cancelled on afterwards.</summary>
public sealed record ComandaDoHistorico(Guid ComandaId, Guid UnidadeId, int Numero, string Estado, DateOnly Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, DateTimeOffset? AbertaEm, DateTimeOffset? EncerradaEm, IReadOnlyList<string> Metodos);

public sealed record PaginaDoHistorico(IReadOnlyList<ComandaDoHistorico> Comandas, int Total, OrigemDoPeriodo Origem);

public enum ResultadoDoRelatorio
{
    Ok,

    Invalido,

    /// <summary>The caller may not see the report it asked to export (the export permission alone is not enough).</summary>
    Negado,
}

public sealed record RespostaDeVendas(ResultadoDoRelatorio Resultado, VendasDoDia? Vendas = null);

public sealed record RespostaDoHistorico(ResultadoDoRelatorio Resultado, PaginaDoHistorico? Pagina = null);

/// <summary>What the rebuild did: how many events it applied and how many orphans it skipped (a refund whose payment event does not exist). <see cref="Recusada"/>: a month is archived (F4-0318), its events left the database, so nothing was touched.</summary>
public sealed record ResultadoDaReconstrucao(int Eventos, int Ignorados = 0, bool Recusada = false);

/// <summary>A period of operating days in one unit, optionally of one person (the operator of a shift, the one responsible for a loss).</summary>
public sealed record FiltroDePeriodo(DateOnly De, DateOnly Ate, Guid UnidadeId, Guid? PessoaId);

/// <summary>A closed cash shift as it was closed (F4-0229): <c>Diferenca = Contado - Esperado</c> is the cash difference the closing wrote; <c>AprovadoPor</c> is who approved it afterwards, if anyone did.</summary>
public sealed record TurnoDeCaixa(Guid TurnoId, Guid OperadorId, DateOnly Dia, DateTimeOffset? AbertoEm, DateTimeOffset FechadoEm, long FundoCentavos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, string Situacao, Guid? AprovadoPor, string? MotivoDaAprovacao);

public sealed record CaixaPorOperador(Guid OperadorId, int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos);

public sealed record FechamentoDeCaixa(DateOnly De, DateOnly Ate, Guid UnidadeId, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, IReadOnlyList<CaixaPorOperador> PorOperador, IReadOnlyList<TurnoDeCaixa> Turnos, OrigemDoPeriodo Origem);

/// <summary>A courtesy or a gift given on a comanda that was not cancelled. <c>ValorDeTabelaCentavos</c> is what the line would have charged; it is the table price, not a cost.</summary>
public sealed record CortesiaDoRelatorio(Guid ItemId, Guid ComandaId, DateOnly Dia, string Tipo, string ProdutoNome, int Quantidade, long ValorDeTabelaCentavos, string Motivo, Guid ResponsavelId);

/// <summary>A loss written off the stock and not reversed. <c>ValorCentavos</c> is the cost of what was lost, so it is null without <c>relatorio:ver-custos</c>.</summary>
public sealed record PerdaDoRelatorio(Guid MovimentoId, DateOnly Dia, Guid InsumoId, string InsumoNome, string? UnidadeBase, decimal Quantidade, long? ValorCentavos, string Motivo, Guid ResponsavelId);

public sealed record PerdasECortesias(DateOnly De, DateOnly Ate, Guid UnidadeId, int TotalDeCortesias, long ValorDeTabelaDasCortesiasCentavos, int TotalDePerdas, long? ValorDasPerdasCentavos, IReadOnlyList<CortesiaDoRelatorio> Cortesias, IReadOnlyList<PerdaDoRelatorio> Perdas, OrigemDoPeriodo Origem);

/// <summary>One product of the CMV report. The three cost figures are null without <c>relatorio:ver-custos</c>; <c>CmvPontosBase</c> and <c>MargemCentavos</c> are also null while the cost is incomplete (a unit sold without a recipe or with a missing price).</summary>
public sealed record CmvDoProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, bool? CustoCompleto);

public sealed record CmvPorProduto(DateOnly De, DateOnly Ate, Guid UnidadeId, long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, IReadOnlyList<CmvDoProduto> Produtos, OrigemDoPeriodo Origem);

public sealed record RespostaDeCaixa(ResultadoDoRelatorio Resultado, FechamentoDeCaixa? Fechamento = null);

public sealed record RespostaDePerdas(ResultadoDoRelatorio Resultado, PerdasECortesias? Relatorio = null);

public sealed record RespostaDeCmv(ResultadoDoRelatorio Resultado, CmvPorProduto? Relatorio = null);

/// <summary>The menu engineering matrix of a period (F4-0308). Needs <c>relatorio:ver-custos</c>: without it the answer is <c>Negado</c>.</summary>
public sealed record EngenhariaDeCardapioDoPeriodo(DateOnly De, DateOnly Ate, Guid UnidadeId, MatrizDeCardapio Matriz, OrigemDoPeriodo Origem);

public sealed record RespostaDeEngenhariaDeCardapio(ResultadoDoRelatorio Resultado, EngenhariaDeCardapioDoPeriodo? Relatorio = null);

/// <summary>What the read model keeps of a product: a row per (product) with the cost summed from the lines whose cost was frozen. <c>CustoCompleto</c> is false when any line had no recipe or a missing price.</summary>
public sealed record LinhaDeCmv(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, bool CustoCompleto);

public sealed record LinhaDePerda(Guid MovimentoId, DateOnly Dia, Guid InsumoId, decimal Quantidade, long ValorCentavos, string Motivo, Guid ResponsavelId);

public sealed record TotaisDeCortesias(int Linhas, long ValorDeTabelaCentavos);

public sealed record TotaisDePerdas(int Linhas, long ValorCentavos);

/// <summary>Revenue of a period from the read model: <c>BrutaCentavos</c> is the total of the comandas closed on those days (accrual), <c>EstornosCentavos</c> what the refunds that HAPPENED on those days took back.</summary>
public sealed record ReceitaDoPeriodo(long BrutaCentavos, int ComandasFechadas, long EstornosCentavos, long DescontosCentavos = 0);

/// <summary>One category of expense paid. Expenses are on a CASH basis.</summary>
public sealed record DespesaDoDre(Guid CategoriaId, string Categoria, long TotalCentavos, int Pagamentos);

/// <summary>The expenses of one fixed DRE group of the chart of accounts, with the categories that make it up.</summary>
public sealed record GrupoDeDespesaDoDre(string Grupo, long TotalCentavos, IReadOnlyList<DespesaDoDre> Categorias);

/// <summary>
/// The DRE by the chart of accounts (F4-0304), in cents. <c>ReceitaBrutaCentavos</c> is the sale at table price (what the comandas charged plus the discounts and the courtesies given); the deductions are discounts, courtesies, refunds,
/// operator fees and the expense group <c>deducoes</c>; <c>ReceitaLiquidaCentavos = ReceitaBrutaCentavos - DeducoesCentavos</c>. The cost lines (<c>CmvCentavos</c>, <c>MargemDeContribuicaoCentavos</c>, <c>ResultadoCentavos</c>) are null without
/// <c>relatorio:ver-custos</c> and, for the last two, while the cost is incomplete. <c>Grupos</c> are the expense groups other than the frozen cost (<c>cmv</c>) and the deductions; their sum is <c>DespesasCentavos</c>.
/// </summary>
public sealed record PlanoDoDre(
    long ReceitaBrutaCentavos,
    long DescontosCentavos,
    long CortesiasCentavos,
    long EstornosCentavos,
    long TaxasDeOperadoraCentavos,
    long OutrasDeducoesCentavos,
    long DeducoesCentavos,
    long ReceitaLiquidaCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MargemDeContribuicaoCentavos,
    long DespesasCentavos,
    IReadOnlyList<GrupoDeDespesaDoDre> Grupos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ResultadoCentavos);

/// <summary>One period of the DRE. <c>CmvCentavos</c>, <c>LucroBrutoCentavos</c> and <c>ResultadoCentavos</c> are costs-derived and null without <c>relatorio:ver-custos</c>; the last two are also null while the cost is incomplete. <c>Plano</c> is the same period by the chart of accounts.</summary>
public sealed record PeriodoDoDre(DateOnly De, DateOnly Ate, long ReceitaBrutaCentavos, long EstornosCentavos, long ReceitaLiquidaCentavos, int ComandasFechadas, long? CmvCentavos, bool? CustoCompleto, long? LucroBrutoCentavos, long DespesasCentavos, IReadOnlyList<DespesaDoDre> Despesas, long? ResultadoCentavos, OrigemDoPeriodo Origem, PlanoDoDre Plano);

/// <summary>One unit of a multi-unit DRE, side by side.</summary>
public sealed record UnidadeNoDre(Guid UnidadeId, string Nome, PeriodoDoDre Atual);

/// <summary>What the DRE asks besides the period: the expense regime (<c>caixa</c> by default, or <c>competencia</c>) and the units (none: the session's unit). Anything beyond the session's unit needs <c>relatorio:ver-todas-unidades</c>.</summary>
public sealed record ConsultaDoDre(string? Regime, IReadOnlyList<Guid>? Unidades);

/// <summary>
/// The DRE. <c>RegimeDaReceita</c> is <c>competencia</c> (comandas closed in the period, CMV at the cost frozen at the sale); <c>RegimeDasDespesas</c> is <c>caixa</c> (paid in the period) or <c>competencia</c> (the bill's accrual date).
/// <c>Atual</c> is the consolidation of <c>Unidades</c>; <c>Anterior</c> the period of the same length right before; <c>AnoAnterior</c> the same dates a year before. <c>PorUnidade</c> has one entry per unit when there is more than one.
/// </summary>
public sealed record DreGerencial(Guid UnidadeId, string RegimeDaReceita, string RegimeDasDespesas, PeriodoDoDre Atual, PeriodoDoDre Anterior, PeriodoDoDre AnoAnterior, IReadOnlyList<Guid> Unidades, IReadOnlyList<UnidadeNoDre> PorUnidade);

public sealed record RespostaDoDre(ResultadoDoRelatorio Resultado, DreGerencial? Dre = null);

/// <summary>One entry that makes up a DRE line: an expense line, a fee of an operator, a product's cost.</summary>
public sealed record ItemDaComposicao(Guid UnidadeId, string Descricao, string? Detalhe, DateOnly? Dia, long ValorCentavos);

/// <summary>What a DRE line is made of. <c>Linha</c> is <c>despesas:&lt;grupo&gt;</c>, <c>taxas-de-operadora</c> or <c>cmv</c>; the items add up to <c>TotalCentavos</c>, the value the line shows.</summary>
public sealed record ComposicaoDaLinha(string Linha, long TotalCentavos, IReadOnlyList<ItemDaComposicao> Itens);

public sealed record RespostaDaComposicao(ResultadoDoRelatorio Resultado, ComposicaoDaLinha? Composicao = null);

/// <summary>Port: the read model of the current organization. Runs inside a unit of work; RLS filters, nothing here names the organization. Reads touch ONLY the read-model tables.</summary>
public interface IRelatoriosStore
{
    Task<IReadOnlyList<VendasPorMetodo>> VendasPorMetodoAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<IReadOnlyList<VendasPorOperador>> VendasPorOperadorAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<(int Fechadas, int Canceladas)> ContarComandasAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<PaginaDoHistorico> HistoricoAsync(Guid organizationId, FiltroDeHistorico filtro, CancellationToken cancellationToken);

    /// <summary>The shifts closed in the period (by the day they closed), oldest first.</summary>
    Task<IReadOnlyList<TurnoDeCaixa>> TurnosFechadosAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken);

    Task<(TotaisDeCortesias Totais, IReadOnlyList<CortesiaDoRelatorio> Linhas)> CortesiasAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken);

    Task<(TotaisDePerdas Totais, IReadOnlyList<LinhaDePerda> Linhas)> PerdasAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken);

    /// <summary>The products sold at their price (courtesies and gifts apart) in the period, most revenue first.</summary>
    Task<IReadOnlyList<LinhaDeCmv>> CmvAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken);

    /// <summary>Per waiter of the closed comandas of the period, the biggest bill first.</summary>
    Task<IReadOnlyList<LinhaDeGarcom>> VendasPorGarcomAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken);

    /// <summary>The products sold at their price (courtesies and gifts apart), most revenue first; every product, the caller cuts the list.</summary>
    Task<IReadOnlyList<LinhaDeProduto>> VendasPorProdutoAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken);

    /// <summary>Closed comandas by weekday and hour.</summary>
    Task<IReadOnlyList<LinhaDePico>> PicoAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken);

    /// <summary>Revenue of the period (F4-0230): closed comandas by the day they closed, refunds by the day they happened.</summary>
    Task<ReceitaDoPeriodo> ReceitaAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken);
}

/// <summary>Port: replays every event of the organization into the read model, in the unit of work in progress (implemented where the outbox lives).</summary>
public interface IReconstrutorDeRelatorios
{
    Task<ResultadoDaReconstrucao> ReconstruirAsync(OrganizationContext organization, CancellationToken cancellationToken);
}

/// <summary>What a sales report is asked: the period (today when none), the waiter of the comanda, a payment method key and a menu category. The unit is never here: it is the session's.</summary>
public sealed record ConsultaDeVendas(DateOnly? De, DateOnly? Ate, Guid? GarcomId, string? Metodo, Guid? CategoriaId);

/// <summary>The filter the store runs: <c>ProdutoIds</c> is the product set of the category (null: no category filter; empty: a category without products, so nothing matches).</summary>
public sealed record FiltroDeVendasDoPeriodo(DateOnly De, DateOnly Ate, Guid UnidadeId, Guid? GarcomId, string? Metodo, IReadOnlyList<Guid>? ProdutoIds);

/// <summary>What the read model keeps per waiter of closed comandas: the comandas and what they billed, and the lines sold on them (courtesies and gifts apart).</summary>
public sealed record LinhaDeGarcom(Guid? GarcomId, int Comandas, long TotalCentavos, long Itens, long ReceitaDosItensCentavos);

public sealed record LinhaDeProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos);

/// <summary>Closed comandas of one weekday of the operating day and hour of the unit's wall clock at the closing; <c>Hora</c> is null for a comanda closed before the hour was recorded (a rebuild fills it).</summary>
public sealed record LinhaDePico(int DiaDaSemana, int? Hora, int Comandas, long TotalCentavos);

/// <summary>A waiter in the period. <c>TotalCentavos</c> is what the closed comandas billed; <c>Itens</c> and <c>ReceitaDosItensCentavos</c> are the lines sold (with a category filter only that category's, and then only the comandas that sold something of it count).</summary>
public sealed record VendaDoGarcom(Guid? GarcomId, int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos, string Origem, string? Nome, int ComandasLegado, long TotalLegadoCentavos);

/// <summary>The period of the same length right before. <c>Variacao*PontosBase</c>: how much the current period moved (2500 = +25%); null when the previous one had nothing.</summary>
public sealed record AnteriorPorGarcom(DateOnly De, DateOnly Ate, int Comandas, long TotalCentavos, long Itens, long ReceitaDosItensCentavos, long? VariacaoDoTotalPontosBase, long? VariacaoDosItensPontosBase, OrigemDoPeriodo Origem);

public sealed record VendasPorGarcom(DateOnly De, DateOnly Ate, Guid UnidadeId, int Comandas, long TotalCentavos, long? TicketMedioCentavos, long Itens, long ReceitaDosItensCentavos, AnteriorPorGarcom Anterior, IReadOnlyList<VendaDoGarcom> Garcons, OrigemDoPeriodo Origem);

/// <summary>A product sold. <c>ParticipacaoPontosBase</c> is its share of the revenue of the period (null when the period earned nothing).</summary>
public sealed record VendaDoProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long? ParticipacaoPontosBase, string Origem, long QuantidadeLegado, long ReceitaLegadoCentavos);

public sealed record AnteriorPorProduto(DateOnly De, DateOnly Ate, long Quantidade, long ReceitaCentavos, long? VariacaoDaQuantidadePontosBase, long? VariacaoDaReceitaPontosBase, OrigemDoPeriodo Origem);

/// <summary><c>Produtos</c> are the first <c>limite</c> by <c>Ordem</c> (quantidade or receita); <c>TotalDeProdutos</c>, <c>Quantidade</c> and <c>ReceitaCentavos</c> cover every product sold in the period.</summary>
public sealed record VendasPorProduto(DateOnly De, DateOnly Ate, Guid UnidadeId, string Ordem, int TotalDeProdutos, long Quantidade, long ReceitaCentavos, AnteriorPorProduto Anterior, IReadOnlyList<VendaDoProduto> Produtos, OrigemDoPeriodo Origem);

public sealed record CelulaDePico(int DiaDaSemana, int Hora, int Comandas, long TotalCentavos);

public sealed record PicoPorHora(int Hora, int Comandas, long TotalCentavos);

public sealed record PicoPorDiaDaSemana(int DiaDaSemana, int Comandas, long TotalCentavos);

/// <summary>Where the house sells most. Weekday 0 is Sunday (the weekday of the operating day), hour 0-23 the unit's wall clock when the comanda closed. <c>Pico</c> is the busiest cell (most comandas, then the largest total).</summary>
public sealed record PicoDeVendas(DateOnly De, DateOnly Ate, Guid UnidadeId, int Comandas, int ComandasSemHorario, CelulaDePico? Pico, IReadOnlyList<CelulaDePico> Celulas, IReadOnlyList<PicoPorHora> PorHora, IReadOnlyList<PicoPorDiaDaSemana> PorDiaDaSemana, OrigemDoPeriodo Origem);

public sealed record RespostaDeVendasPorGarcom(ResultadoDoRelatorio Resultado, VendasPorGarcom? Relatorio = null);

public sealed record RespostaDeVendasPorProduto(ResultadoDoRelatorio Resultado, VendasPorProduto? Relatorio = null);

public sealed record RespostaDePico(ResultadoDoRelatorio Resultado, PicoDeVendas? Relatorio = null);

/// <summary>The CSV of an export, ready to send: <c>Nome</c> is the file name.</summary>
public sealed record ArquivoCsv(string Nome, string Conteudo);

public sealed record RespostaDeExportacao(ResultadoDoRelatorio Resultado, ArquivoCsv? Arquivo = null);

/// <summary>
/// One item of the theoretical x real CMV (F4-0309). Without a count at an end (<c>SemContagem</c>) the figures are null: no number is better than an invented one. Quantities are in the item's base unit.
/// Real = initial balance + entries - final balance; unexplained = real - theoretical - losses (losses and internal consumption have their own columns).
/// </summary>
public sealed record InsumoNoCmvReal(
    Guid InsumoId,
    string Nome,
    string Categoria,
    string? UnidadeBase,
    bool SemContagem,
    decimal? SaldoInicialQuantidade,
    long? SaldoInicialCentavos,
    decimal? EntradasQuantidade,
    long? EntradasCentavos,
    decimal? SaldoFinalQuantidade,
    long? SaldoFinalCentavos,
    decimal? TeoricoQuantidade,
    long? TeoricoCentavos,
    decimal? RealQuantidade,
    long? RealCentavos,
    decimal? PerdasQuantidade,
    long? PerdasCentavos,
    decimal? NaoExplicadaQuantidade,
    long? NaoExplicadaCentavos);

/// <summary>The sum of the counted items of one category (items without a count are left out).</summary>
public sealed record CategoriaNoCmvReal(string Categoria, int Insumos, long TeoricoCentavos, long RealCentavos, long PerdasCentavos, long NaoExplicadaCentavos);

/// <summary>The theoretical x real CMV of the active unit between two approved counts; with no final count (<c>Fim</c> null) the end is today's ledger balance.</summary>
public sealed record CmvTeoricoXReal(Guid UnidadeId, Guid ContagemInicialId, Guid? ContagemFinalId, DateTimeOffset Inicio, DateTimeOffset? Fim, long TeoricoCentavos, long RealCentavos, long PerdasCentavos, long NaoExplicadaCentavos, IReadOnlyList<CategoriaNoCmvReal> Categorias, IReadOnlyList<InsumoNoCmvReal> Insumos);

public sealed record RespostaDoCmvTeoricoXReal(ResultadoDoRelatorio Resultado, CmvTeoricoXReal? Relatorio = null);
