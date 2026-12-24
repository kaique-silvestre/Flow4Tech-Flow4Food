namespace Flow4Tech.Pagamentos.Domain;

public enum TipoDeMetodo
{
    /// <summary>Cash: the only method with change, and the only one that enters the expected cash of the shift.</summary>
    Dinheiro,

    /// <summary>Any other method: recorded without cash movement, never with change.</summary>
    Outro,
}

/// <summary>A payment method of an organization. <see cref="Chave"/> is the stable key of a factory method (null for one the organization created); the name is the organization's to change.</summary>
public sealed record MetodoDePagamento(Guid Id, string? Chave, string Nome, TipoDeMetodo Tipo, bool Ativo, int Ordem, RepasseDoMetodo? Repasse = null);

/// <summary>What the operator of a method charges and when it pays (F4-0301): percent fee in basis points, fixed fee in cents and the term D+N in calendar or business days.</summary>
public sealed record RepasseDoMetodo(string? Operadora, int TaxaBp, long TaxaFixaCentavos, int PrazoDias, bool PrazoUtil)
{
    public static RepasseDoMetodo Nenhum { get; } = new(null, 0, 0, 0, false);
}

/// <summary>A factory method every organization starts with. <c>PrazoDias</c> is the default settlement term (calendar days) the owner may change.</summary>
public sealed record MetodoDeFabrica(string Chave, string Nome, TipoDeMetodo Tipo, bool AtivoNoInicio, int Ordem, int PrazoDias = 0);

/// <summary>Pure rules of the payment methods.</summary>
public static class RegrasDeMetodo
{
    public const int NomeMaximo = 40;

    public const string Personalizado = "personalizado";

    /// <summary>Factory methods. Voucher (<c>vale</c>) and credit account (<c>conta-credito</c>) start inactive: the organization turns them on, and a line of one of them spends a customer's balance (<see cref="RegrasDeCredito"/>).</summary>
    public static IReadOnlyList<MetodoDeFabrica> Fabrica { get; } =
    [
        new("dinheiro", "Dinheiro", TipoDeMetodo.Dinheiro, true, 1),
        new("credito", "Crédito", TipoDeMetodo.Outro, true, 2, 30),
        new("debito", "Débito", TipoDeMetodo.Outro, true, 3, 1),
        new("pix", "Pix", TipoDeMetodo.Outro, true, 4),
        new("vale-refeicao", "Vale-refeição", TipoDeMetodo.Outro, true, 5, 30),
        new("vale", "Vale", TipoDeMetodo.Outro, false, 6, 30),
        new("conta-credito", "Conta crédito", TipoDeMetodo.Outro, false, 7),
    ];

    /// <summary>The name trimmed, or null when empty or longer than <see cref="NomeMaximo"/> or with control characters.</summary>
    public static string? NomeValido(string? nome)
    {
        var limpo = nome?.Trim();
        return string.IsNullOrEmpty(limpo) || limpo.Length > NomeMaximo || limpo.Any(char.IsControl) ? null : limpo;
    }

    /// <summary>The key stored on a payment: the factory key, or <see cref="Personalizado"/> for a method the organization created.</summary>
    public static string ChaveDoPagamento(string? chave) => chave ?? Personalizado;

    public const int TaxaMaximaBp = 10_000;

    public const long TaxaFixaMaximaCentavos = 100_000;

    public const int PrazoMaximoDias = 365;

    private static readonly string[] ChavesDeRepasse = ["credito", "debito", "vale-refeicao", "vale"];

    /// <summary>The settings cleaned, or null when out of range, with the operator name trimmed (empty means none) or too long or with control characters.</summary>
    public static RepasseDoMetodo? RepasseValido(string? operadora, int taxaBp, long taxaFixaCentavos, int prazoDias, bool prazoUtil)
    {
        var nome = string.IsNullOrWhiteSpace(operadora) ? null : operadora.Trim();
        return taxaBp is < 0 or > TaxaMaximaBp
            || taxaFixaCentavos is < 0 or > TaxaFixaMaximaCentavos
            || prazoDias is < 0 or > PrazoMaximoDias
            || (nome is not null && (nome.Length is < 2 or > 40 || nome.Any(char.IsControl)))
            ? null
            : new RepasseDoMetodo(nome, taxaBp, taxaFixaCentavos, prazoDias, prazoUtil);
    }

    /// <summary>True when a payment by this method becomes a receivable of the operator: card and voucher methods, or any method the owner tied to an operator. Cash, Pix and the credit account never do.</summary>
    public static bool GeraRepasse(string? chave, RepasseDoMetodo? repasse) =>
        (chave is not null && ChavesDeRepasse.Contains(chave, StringComparer.Ordinal)) || (chave != "dinheiro" && chave != "pix" && chave != "conta-credito" && repasse?.Operadora is not null);
}
