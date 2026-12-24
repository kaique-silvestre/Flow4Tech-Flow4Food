using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>Where a long report read its figures: whole closed months from the monthly aggregates, <c>DiasLidos</c> days from the daily read model.</summary>
public sealed record FonteDoPeriodo(int MesesDosAgregados, int DiasLidos);

/// <summary>A product of the long report. The cost is null without <c>relatorio:ver-custos</c>.</summary>
public sealed record ProdutoDoPeriodo(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long? CustoCentavos, bool? CustoCompleto);

/// <summary>
/// The long report of the active unit: sales (revenue, refunds, methods, products), cost, expenses PAID (needs <c>financeiro:ver-dre</c>; null without it) and the stock ledger flows (carry cost: need
/// <c>relatorio:ver-custos</c>). It is the same figure whether it came from closed months or from days.
/// </summary>
public sealed record PeriodoLongo(
    DateOnly De,
    DateOnly Ate,
    Guid UnidadeId,
    FonteDoPeriodo Fonte,
    int ComandasFechadas,
    long ReceitaBrutaCentavos,
    long EstornosCentavos,
    long ReceitaLiquidaCentavos,
    long? TicketMedioCentavos,
    IReadOnlyList<MetodoAgregado> PorMetodo,
    IReadOnlyList<ProdutoDoPeriodo> Produtos,
    long? CmvCentavos,
    bool? CustoCompleto,
    IReadOnlyList<DespesaAgregada>? Despesas,
    long? DespesasCentavos,
    IReadOnlyList<EstoqueAgregado>? Estoque,
    OrigemDoPeriodo Origem);

public static class EstadosDoPedido
{
    public const string Pendente = "pendente";

    public const string Pronto = "pronto";

    public const string Falhou = "falhou";

    public const string Expirado = "expirado";
}

/// <summary>A request for a long report. <c>Resultado</c> is there only while it is ready and not expired, and only for who asked.</summary>
public sealed record PedidoDeRelatorio(
    Guid Id,
    Guid UnidadeId,
    Guid UsuarioId,
    DateOnly De,
    DateOnly Ate,
    bool ComCustos,
    bool ComDespesas,
    string Estado,
    int Progresso,
    DateTimeOffset CriadoEm,
    DateTimeOffset? ProntoEm,
    DateTimeOffset? ExpiraEm,
    PeriodoLongo? Resultado);

/// <summary>A unit in the side by side comparison of sales.</summary>
public sealed record UnidadeNoComparativo(Guid UnidadeId, string Nome, int ComandasFechadas, long ReceitaBrutaCentavos, long EstornosCentavos, long ReceitaLiquidaCentavos, long? TicketMedioCentavos);

public sealed record ComparativoDeUnidades(DateOnly De, DateOnly Ate, IReadOnlyList<UnidadeNoComparativo> Unidades);

public enum ResultadoDoPeriodo
{
    /// <summary>The figure is in <c>Periodo</c> (a period short enough to answer at once).</summary>
    Ok,

    /// <summary>The period is long: a request was created (or found) and the job prepares it.</summary>
    Pedido,

    Invalido,

    NaoEncontrado,
}

public sealed record RespostaDoPeriodo(ResultadoDoPeriodo Resultado, PeriodoLongo? Periodo = null, PedidoDeRelatorio? Pedido = null);

public sealed record RespostaDoComparativo(ResultadoDoPeriodo Resultado, ComparativoDeUnidades? Comparativo = null);

/// <summary>Port: the monthly aggregates and the requests for long reports. Runs inside a unit of work; RLS filters by organization. The daily reads touch ONLY the read-model tables plus the stock ledger.</summary>
public interface IAgregadosStore
{
    /// <summary>The figure of a window of days of the unit from the daily read model and the stock ledger. <c>Despesas</c> is empty (the expenses come from the finance port).</summary>
    Task<Agregado> DosDiasAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>The closed months of the unit whose first day is inside [de, ate].</summary>
    Task<IReadOnlyDictionary<DateOnly, Agregado>> MesesAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken);

    /// <summary>Writes the month; a frozen (archived) month is left alone and false is returned.</summary>
    Task<bool> GravarMesAsync(Guid organizationId, Guid unitId, DateOnly mes, Agregado agregado, DateTimeOffset geradoEm, CancellationToken cancellationToken);

    /// <summary>The months already closed (any state) of the unit.</summary>
    Task<IReadOnlyCollection<DateOnly>> MesesGravadosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Every closed month of the organization that is not frozen: the ones a rebuild redoes.</summary>
    Task<IReadOnlyList<(Guid UnidadeId, DateOnly Mes)>> MesesQuentesAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<DateOnly?> PrimeiroDiaComVendasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<(Guid UnidadeId, string Nome)>> UnidadesAsync(Guid organizationId, CancellationToken cancellationToken);

    Task InserirPedidoAsync(Guid organizationId, PedidoDeRelatorio pedido, CancellationToken cancellationToken);

    Task<PedidoDeRelatorio?> ObterPedidoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The same request of the same person still pending or ready (not expired): asking again returns it instead of a second job.</summary>
    Task<PedidoDeRelatorio?> AcharPedidoAsync(Guid organizationId, PedidoDeRelatorio igual, DateTimeOffset agora, CancellationToken cancellationToken);

    Task<IReadOnlyList<PedidoDeRelatorio>> PedidosPendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task AtualizarProgressoAsync(Guid organizationId, Guid id, int progresso, CancellationToken cancellationToken);

    Task ConcluirPedidoAsync(Guid organizationId, Guid id, PeriodoLongo resultado, DateTimeOffset prontoEm, DateTimeOffset expiraEm, CancellationToken cancellationToken);

    Task FalharPedidoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Drops the result of the requests past their expiry (the state becomes <c>expirado</c>); returns how many.</summary>
    Task<int> ExpirarPedidosAsync(Guid organizationId, DateTimeOffset agora, CancellationToken cancellationToken);
}
