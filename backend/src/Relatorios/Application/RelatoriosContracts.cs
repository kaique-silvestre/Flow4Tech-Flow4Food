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
}

[AuditCatalog]
public static class RelatoriosAuditActions
{
    public const string Reconstruir = "relatorio:reconstruir";
}

/// <summary>Port: asks the one authorization engine whether the caller holds a permission, so this module reads no profile.</summary>
public interface IPermissaoDeRelatorios
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>Port: the operating day of a unit at an instant (the unit's time zone and rollover), adapted by the host so this module reads no setting.</summary>
public interface IDiaDoRelatorio
{
    Task<DateOnly> DoInstanteAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken);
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
public sealed record VendasDoDia(DateOnly Dia, Guid UnidadeId, bool Fechado, TotaisDeVendas Totais, IReadOnlyList<VendasPorMetodo> PorMetodo, IReadOnlyList<VendasPorOperador> PorOperador);

public sealed record FiltroDeHistorico(DateOnly De, DateOnly Ate, Guid UnidadeId, Guid? OperadorId, string? Metodo, string? Estado, int Limite, int Deslocamento);

/// <summary>One comanda of the history. <c>Dia</c> is the operating day it opened on while open, the day it closed or was cancelled on afterwards.</summary>
public sealed record ComandaDoHistorico(Guid ComandaId, Guid UnidadeId, int Numero, string Estado, DateOnly Dia, Guid? GarcomId, Guid? EncerradaPor, long? TotalCentavos, DateTimeOffset? AbertaEm, DateTimeOffset? EncerradaEm, IReadOnlyList<string> Metodos);

public sealed record PaginaDoHistorico(IReadOnlyList<ComandaDoHistorico> Comandas, int Total);

public enum ResultadoDoRelatorio
{
    Ok,

    Invalido,
}

public sealed record RespostaDeVendas(ResultadoDoRelatorio Resultado, VendasDoDia? Vendas = null);

public sealed record RespostaDoHistorico(ResultadoDoRelatorio Resultado, PaginaDoHistorico? Pagina = null);

/// <summary>What the rebuild did: how many events it applied and how many orphans it skipped (a refund whose payment event does not exist).</summary>
public sealed record ResultadoDaReconstrucao(int Eventos, int Ignorados = 0);

/// <summary>A period of operating days in one unit, optionally of one person (the operator of a shift, the one responsible for a loss).</summary>
public sealed record FiltroDePeriodo(DateOnly De, DateOnly Ate, Guid UnidadeId, Guid? PessoaId);

/// <summary>A closed cash shift as it was closed (F4-0229): <c>Diferenca = Contado - Esperado</c> is the cash difference the closing wrote; <c>AprovadoPor</c> is who approved it afterwards, if anyone did.</summary>
public sealed record TurnoDeCaixa(Guid TurnoId, Guid OperadorId, DateOnly Dia, DateTimeOffset? AbertoEm, DateTimeOffset FechadoEm, long FundoCentavos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, string Situacao, Guid? AprovadoPor, string? MotivoDaAprovacao);

public sealed record CaixaPorOperador(Guid OperadorId, int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos);

public sealed record FechamentoDeCaixa(DateOnly De, DateOnly Ate, Guid UnidadeId, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, IReadOnlyList<CaixaPorOperador> PorOperador, IReadOnlyList<TurnoDeCaixa> Turnos);

/// <summary>A courtesy or a gift given on a comanda that was not cancelled. <c>ValorDeTabelaCentavos</c> is what the line would have charged; it is the table price, not a cost.</summary>
public sealed record CortesiaDoRelatorio(Guid ItemId, Guid ComandaId, DateOnly Dia, string Tipo, string ProdutoNome, int Quantidade, long ValorDeTabelaCentavos, string Motivo, Guid ResponsavelId);

/// <summary>A loss written off the stock and not reversed. <c>ValorCentavos</c> is the cost of what was lost, so it is null without <c>relatorio:ver-custos</c>.</summary>
public sealed record PerdaDoRelatorio(Guid MovimentoId, DateOnly Dia, Guid InsumoId, string InsumoNome, string? UnidadeBase, decimal Quantidade, long? ValorCentavos, string Motivo, Guid ResponsavelId);

public sealed record PerdasECortesias(DateOnly De, DateOnly Ate, Guid UnidadeId, int TotalDeCortesias, long ValorDeTabelaDasCortesiasCentavos, int TotalDePerdas, long? ValorDasPerdasCentavos, IReadOnlyList<CortesiaDoRelatorio> Cortesias, IReadOnlyList<PerdaDoRelatorio> Perdas);

/// <summary>One product of the CMV report. The three cost figures are null without <c>relatorio:ver-custos</c>; <c>CmvPontosBase</c> and <c>MargemCentavos</c> are also null while the cost is incomplete (a unit sold without a recipe or with a missing price).</summary>
public sealed record CmvDoProduto(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, bool? CustoCompleto);

public sealed record CmvPorProduto(DateOnly De, DateOnly Ate, Guid UnidadeId, long ReceitaCentavos, long? CustoCentavos, long? MargemCentavos, long? CmvPontosBase, IReadOnlyList<CmvDoProduto> Produtos);

public sealed record RespostaDeCaixa(ResultadoDoRelatorio Resultado, FechamentoDeCaixa? Fechamento = null);

public sealed record RespostaDePerdas(ResultadoDoRelatorio Resultado, PerdasECortesias? Relatorio = null);

public sealed record RespostaDeCmv(ResultadoDoRelatorio Resultado, CmvPorProduto? Relatorio = null);

/// <summary>What the read model keeps of a product: a row per (product) with the cost summed from the lines whose cost was frozen. <c>CustoCompleto</c> is false when any line had no recipe or a missing price.</summary>
public sealed record LinhaDeCmv(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long CustoCentavos, bool CustoCompleto);

public sealed record LinhaDePerda(Guid MovimentoId, DateOnly Dia, Guid InsumoId, decimal Quantidade, long ValorCentavos, string Motivo, Guid ResponsavelId);

public sealed record TotaisDeCortesias(int Linhas, long ValorDeTabelaCentavos);

public sealed record TotaisDePerdas(int Linhas, long ValorCentavos);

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
}

/// <summary>Port: replays every event of the organization into the read model, in the unit of work in progress (implemented where the outbox lives).</summary>
public interface IReconstrutorDeRelatorios
{
    Task<ResultadoDaReconstrucao> ReconstruirAsync(OrganizationContext organization, CancellationToken cancellationToken);
}
