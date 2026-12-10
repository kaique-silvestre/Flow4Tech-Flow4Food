using System.Text.Json.Serialization;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Relatorios.Application;

[PermissionCatalog]
public static class PainelAoVivoPermissions
{
    /// <summary>Open the live panel of the session's unit. Each section still needs the permission of what it shows.</summary>
    public const string Ver = "painel-ao-vivo:ver";

    /// <summary>See the panel summed over every unit of the organization (the unit stays the session's for the day and the hour).</summary>
    public const string VerConsolidado = "painel-ao-vivo:ver-consolidado";
}

/// <summary>How long a computed panel is shared by every open screen of the same kind, so reads grow with the number of kinds, not of screens.</summary>
public sealed record PainelAoVivoOptions
{
    public TimeSpan Validade { get; init; } = TimeSpan.FromSeconds(2);
}

public sealed record ComandaDoPainel(Guid ComandaId, int Numero, Guid? GarcomId, DateTimeOffset AbertaEm, int MinutosAberta);

/// <summary><c>Paradas</c>: open for two hours or more. <c>Atalho</c> (the screen) is present only for who may act there.</summary>
public sealed record ComandasDoPainel(int Abertas, int Paradas, int FechadasHoje, IReadOnlyList<ComandaDoPainel> MaisAntigas, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Atalho);

/// <summary>
/// <c>DiaCentavos</c> is the net received today (the sales report's figure); <c>HoraCentavos</c> is the total of the comandas closed since the unit's current hour began. Cost, CMV and profit are ABSENT (null)
/// without <c>relatorio:ver-custos</c>, and the CMV and the profit also while the cost is incomplete.
/// </summary>
public sealed record FaturamentoDoPainel(long DiaCentavos, long HoraCentavos, int ComandasDaHora, long? TicketMedioCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CustoCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? LucroEstimadoCentavos, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CustoCompleto);

public sealed record CaixaDoPainel(int Abertos, int DivergenciasPendentes, DateTimeOffset? AbertoDesde, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Atalho);

/// <summary>One warning of one unit: the same item low in two units is two rows (and counts twice in <c>Total</c>), told apart by <c>UnidadeId</c>.</summary>
public sealed record ItemCriticoDoPainel(Guid UnidadeId, Guid InsumoId, string Nome, string UnidadeBase, decimal Disponivel, decimal Limite);

public sealed record EstoqueCriticoDoPainel(int Total, IReadOnlyList<ItemCriticoDoPainel> Itens, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Atalho);

/// <summary>A section is present only when the caller holds the permission of what it shows: absent means "not for you", never zero.</summary>
public sealed record PainelAoVivo(
    DateTimeOffset GeradoEm,
    DateOnly Hoje,
    bool Consolidado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? UnidadeId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FaturamentoDoPainel? Faturamento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ComandasDoPainel? Comandas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaixaDoPainel? Caixa,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EstoqueCriticoDoPainel? Estoque);

/// <summary>What the caller may see; also the key the computed panel is shared under. Resolved by <see cref="GestaoDoPainelAoVivo.VarianteAsync"/>.</summary>
public sealed record VarianteDoPainel(bool Consolidado, bool Vendas, bool Caixa, bool Estoque, bool Custos, bool AtalhoComandas, bool AtalhoCaixa, bool AtalhoEstoque);

public sealed record FaturamentoLido(long DiaCentavos, int FechadasHoje, long HoraCentavos, int ComandasDaHora);

public sealed record ComandasLidas(int Abertas, int Paradas, IReadOnlyList<LinhaDeComandaAberta> MaisAntigas);

public sealed record CaixaLido(int Abertos, int DivergenciasPendentes, DateTimeOffset? AbertoDesde);

/// <summary>Port: the pre-aggregated reads of the live panel, from the read model only (never the operational tables). <c>null</c> unit = every unit of the organization. Runs inside a unit of work; RLS scopes the organization.</summary>
public interface IPainelAoVivoStore
{
    Task<FaturamentoLido> FaturamentoAsync(Guid organizationId, Guid? unitId, DateOnly hoje, DateTimeOffset inicioDaHora, CancellationToken cancellationToken);

    Task<ComandasLidas> ComandasAsync(Guid organizationId, Guid? unitId, DateTimeOffset paradasAntesDe, int limite, CancellationToken cancellationToken);

    Task<CaixaLido> CaixaAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken);

    /// <summary>Revenue, frozen cost and whether the cost is complete, of what was sold on the day (courtesies and gifts apart).</summary>
    Task<(long Receita, long Custo, bool Completo)> CustoDoDiaAsync(Guid organizationId, Guid? unitId, DateOnly hoje, CancellationToken cancellationToken);
}
