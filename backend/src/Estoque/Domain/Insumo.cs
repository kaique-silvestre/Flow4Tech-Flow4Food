namespace Flow4Tech.Estoque.Domain;

/// <summary>How many base units one package holds (a box of 12, a 5 kg bag stored as 5000 g). Exact decimal, never floating point.</summary>
public sealed record Embalagem(string Nome, decimal Quantidade);

/// <summary>A package as the person types it: the quantity may be in the base unit or in its metric multiple (kg for g, L for ml).</summary>
public sealed record NovaEmbalagem(string? Nome, decimal Quantidade, string? Unidade = null);

public sealed record Insumo(
    Guid Id,
    string Nome,
    string Categoria,
    string UnidadeBase,
    string? CodigoDeBarras,
    bool ControlaEstoque,
    bool Ativo,
    int Versao,
    IReadOnlyList<Embalagem> Embalagens);

/// <summary>
/// Conversion happens only on the way in and on the way out (ADR-023): what is stored is always the base unit. Quantities and factors have at most three decimals, so their product has at most
/// six and is exact in <see cref="decimal"/> and in <c>numeric(18,6)</c>.
/// </summary>
public static class Conversoes
{
    public const int Casas = 3;

    public const decimal Maximo = 1_000_000m;

    public static bool Valida(decimal quantidade) => quantidade > 0 && quantidade <= Maximo && decimal.Round(quantidade, Casas) == quantidade;

    /// <summary>How many base units one <paramref name="unidade"/> is worth; null when it is not of the same kind. A blank unit is the base unit.</summary>
    public static decimal? Fator(string unidadeBase, string? unidade) => (unidadeBase, unidade?.Trim()) switch
    {
        (_, null or "") => 1m,
        var (b, u) when b == u => 1m,
        ("g", "kg") => 1000m,
        ("ml", "L") => 1000m,
        _ => null,
    };

    public static decimal ParaBase(decimal quantidade, decimal fator) => quantidade * fator;

    public static decimal DaBase(decimal naBase, decimal fator) => naBase / fator;
}

/// <summary>What is left in the open bottle: a level in quarters (4 = full) or the millilitres. Exactly one of them.</summary>
public sealed record GarrafaAberta(int? Quartos, decimal? Ml);

/// <summary>Closed bottles plus the open one, in millilitres. A bottle holds at most three decimals and a quarter adds two, so the total is exact and fits <c>numeric(18,6)</c>.</summary>
public static class ContagemDeGarrafas
{
    public const int Cheia = 4;

    /// <summary>Null when the item is not kept in millilitres, the closed ones are not whole, or the open one is empty, over its bottle or given both ways.</summary>
    public static decimal? Total(string unidadeBase, decimal mlPorGarrafa, decimal fechadas, GarrafaAberta aberta)
    {
        ArgumentNullException.ThrowIfNull(aberta);
        if (unidadeBase != "ml" || fechadas < 0 || fechadas > Conversoes.Maximo || decimal.Truncate(fechadas) != fechadas)
        {
            return null;
        }

        decimal? naAberta = aberta switch
        {
            { Quartos: >= 1 and <= Cheia and var quartos, Ml: null } => mlPorGarrafa * quartos / Cheia,
            { Quartos: null, Ml: { } ml } when Conversoes.Valida(ml) && ml <= mlPorGarrafa => ml,
            _ => null,
        };
        return Conversoes.ParaBase(fechadas, mlPorGarrafa) + naAberta;
    }
}

/// <summary>The average cost is never stored: it is the stored total value over the stored quantity, with this one rounding rule.</summary>
public static class CustoMedio
{
    /// <summary>Cents per unit, per kilo or per litre (a gram costs less than a cent); null without a positive balance.</summary>
    public static long? Centavos(decimal quantidade, long valorCentavos, string unidadeBase) =>
        quantidade > 0 && valorCentavos >= 0
            ? (long)Math.Round(valorCentavos * (unidadeBase == "un" ? 1m : 1000m) / quantidade, MidpointRounding.AwayFromZero)
            : null;

    public static string Por(string unidadeBase) => unidadeBase switch
    {
        "g" => "kg",
        "ml" => "L",
        _ => "un",
    };
}

public static class RegrasDeInsumo
{
    public const int MaximoDeEmbalagens = 10;

    private static readonly string[] Unidades = ["un", "g", "ml", "kg", "l"];

    public static string? Nome(string? nome) => Texto(nome, 2, 80);

    public static string? Categoria(string? categoria) => Texto(categoria, 1, 60);

    public static bool UnidadeValida(string? unidadeBase) => unidadeBase is "un" or "g" or "ml";

    /// <summary>Optional: blank is no barcode. Otherwise 8 to 14 digits (EAN-8, UPC, EAN-13, GTIN-14).</summary>
    public static bool CodigoDeBarras(string? entrada, out string? codigo)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        var valido = limpo.Length == 0 || (limpo.Length is >= 8 and <= 14 && limpo.All(char.IsAsciiDigit));
        codigo = valido && limpo.Length > 0 ? limpo : null;
        return valido;
    }

    /// <summary>The packages in the base unit, in the given order; null when any of them is not acceptable.</summary>
    public static IReadOnlyList<Embalagem>? Embalagens(string unidadeBase, IReadOnlyList<NovaEmbalagem>? novas)
    {
        if (novas is null)
        {
            return [];
        }

        if (novas.Count > MaximoDeEmbalagens)
        {
            return null;
        }

        var prontas = new List<Embalagem>(novas.Count);
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var nova in novas)
        {
            if (nova is null
                || Texto(nova.Nome, 1, 40) is not { } nome
                || Unidades.Contains(nome, StringComparer.OrdinalIgnoreCase)
                || !nomes.Add(nome)
                || !Conversoes.Valida(nova.Quantidade)
                || Conversoes.Fator(unidadeBase, nova.Unidade) is not { } fator)
            {
                return null;
            }

            prontas.Add(new Embalagem(nome, Conversoes.ParaBase(nova.Quantidade, fator)));
        }

        return prontas;
    }

    private static string? Texto(string? entrada, int minimo, int maximo)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        return limpo.Length >= minimo && limpo.Length <= maximo ? limpo : null;
    }
}
