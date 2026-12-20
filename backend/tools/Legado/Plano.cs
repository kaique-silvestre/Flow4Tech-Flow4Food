namespace Flow4Tech.Legado;

/// <summary>The entities that are loaded by a product importer and reconciled (count and sum).</summary>
internal static class Entidades
{
    public const string Categoria = "categoria";

    public const string Produto = "produto";

    public const string Insumo = "insumo";

    public const string Saldo = "saldo";

    public const string Ficha = "ficha";

    public const string Fornecedor = "fornecedor";

    public const string Comissao = "comissao";

    public const string Conta = "conta-a-pagar";

    public const string Dia = "dia";

    public static IReadOnlyList<string> Todas { get; } = [Categoria, Produto, Insumo, Saldo, Ficha, Fornecedor, Comissao, Conta, Dia];
}

internal static class Situacoes
{
    /// <summary>The register is NOT in any sheet: a person resolves it or types it in the new system.</summary>
    public const string NaoEnviado = "nao-enviado";

    /// <summary>The register went in its sheet, but something around it deserves a look (a field dropped, a balance that does not match its last movement).</summary>
    public const string EnviadoComAviso = "enviado-com-aviso";
}

/// <summary>One line of the pending list. <paramref name="ValorCentavos"/> is the amount the register carries when it is an exact number of cents (the reconciliation subtracts it).</summary>
internal sealed record Pendencia(string Entidade, long LegadoId, string Item, string Motivo, string Situacao, long? ValorCentavos);

/// <summary>The old-to-new identifier mapping of one register. <paramref name="Valor"/> and <paramref name="Quantidade"/> are what the new system must hold (cents; count of lines or quantity), null when not applicable.</summary>
internal sealed record Mapeamento(string Entidade, long LegadoId, string Chave, bool Enviado, long? Valor, decimal? Quantidade);

/// <summary>
/// A sheet and its rows. A block is the rows that must stay in the same file (all the lines of one recipe, all the rows of one day).
/// </summary>
internal sealed record Planilha(string Nome, IReadOnlyList<string> Colunas, IReadOnlyList<IReadOnlyList<string[]>> Blocos);

/// <summary>A list of registers that a person types in the new system's screens (a handful of rows): not a sheet of any importer.</summary>
internal sealed record Lista(string Nome, IReadOnlyList<string> Colunas, IReadOnlyList<string[]> Linhas);

/// <summary>A value sent rounded to the cent, declared: <paramref name="Exato"/> and <paramref name="Enviado"/> are in reais, <paramref name="Enviado"/> is what the sheet carries.</summary>
internal sealed record Arredondamento(string Entidade, long LegadoId, string Item, decimal Exato, decimal Enviado)
{
    public decimal Diferenca => Enviado - Exato;
}

/// <summary>The comandas of one status: how many and how much (cents), declared so that none disappears silently. <paramref name="Destino"/> says where they went.</summary>
internal sealed record ComandasDoStatus(string Status, int Quantidade, long TotalCentavos, string Destino);

/// <summary>Per operating day: sum of the comanda totals and sum of the payments (cents). The old total is after the discount and before the service charge; the payments carry the charge.</summary>
internal sealed record PagamentosDoDia(DateOnly Dia, long SomaDosTotais, long SomaDosPagamentos);

internal sealed record PlanoDeExtracao(
    IReadOnlyList<Planilha> Planilhas,
    IReadOnlyList<Lista> Listas,
    IReadOnlyList<Pendencia> Pendencias,
    IReadOnlyList<Mapeamento> Mapa,
    IReadOnlyList<string> Conversoes,
    IReadOnlyList<Arredondamento> Arredondamentos,
    IReadOnlyList<ComandasDoStatus> ComandasPorStatus,
    IReadOnlyList<PagamentosDoDia> PagamentosPorDia);
