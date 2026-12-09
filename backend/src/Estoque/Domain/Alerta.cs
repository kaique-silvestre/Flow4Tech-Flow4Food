namespace Flow4Tech.Estoque.Domain;

/// <summary>
/// The warning rule of one item in one unit. <paramref name="Tipo"/> is <c>geral</c> (follow the unit's percentage), <c>fixo</c> (<paramref name="Valor"/> in the base unit) or
/// <c>percentual</c> (<paramref name="Valor"/> percent of <paramref name="Ideal"/>, the optional ideal stock in the base unit).
/// </summary>
public sealed record RegraDeAlerta(string Tipo, decimal? Valor, decimal? Ideal);

public static class RegrasDeAlerta
{
    public const string Geral = "geral";

    public const string Fixo = "fixo";

    public const string Percentual = "percentual";

    public static bool Valida(RegraDeAlerta regra)
    {
        ArgumentNullException.ThrowIfNull(regra);
        return regra.Ideal is null or > 0 && regra.Tipo switch
        {
            Geral => regra.Valor is null,
            Fixo => regra.Valor is >= 0,
            Percentual => regra.Valor is > 0 and <= 100 && regra.Ideal is not null,
            _ => false,
        };
    }

    /// <summary>The balance at or below which the item is low; null when nothing applies (no ideal stock, or the general rule is off).</summary>
    public static decimal? Limite(RegraDeAlerta regra, int percentualGeral)
    {
        ArgumentNullException.ThrowIfNull(regra);
        var percentual = regra.Tipo == Percentual ? regra.Valor : percentualGeral;
        if (regra.Tipo == Fixo)
        {
            return regra.Valor;
        }

        return percentual > 0 && regra.Ideal is { } ideal ? decimal.Round(ideal * percentual.Value / 100m, 6) : null;
    }
}
