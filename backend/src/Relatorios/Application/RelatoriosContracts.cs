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
}

[AuditCatalog]
public static class RelatoriosAuditActions
{
    public const string Reconstruir = "relatorio:reconstruir";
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

/// <summary>Port: the read model of the current organization. Runs inside a unit of work; RLS filters, nothing here names the organization. Reads touch ONLY the read-model tables.</summary>
public interface IRelatoriosStore
{
    Task<IReadOnlyList<VendasPorMetodo>> VendasPorMetodoAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<IReadOnlyList<VendasPorOperador>> VendasPorOperadorAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<(int Fechadas, int Canceladas)> ContarComandasAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken);

    Task<PaginaDoHistorico> HistoricoAsync(Guid organizationId, FiltroDeHistorico filtro, CancellationToken cancellationToken);
}

/// <summary>Port: replays every event of the organization into the read model, in the unit of work in progress (implemented where the outbox lives).</summary>
public interface IReconstrutorDeRelatorios
{
    Task<ResultadoDaReconstrucao> ReconstruirAsync(OrganizationContext organization, CancellationToken cancellationToken);
}
