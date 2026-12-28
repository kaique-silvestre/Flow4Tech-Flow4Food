namespace Flow4Tech.Estoque.Domain;

/// <summary>How the prices of the house end: any cents, or always the same ones.</summary>
public static class TerminacoesDoPreco
{
    public const string Livre = "livre";

    public static bool Valida(string? terminacao) => terminacao is Livre or "00" or "50" or "90" or "99";
}

/// <summary>The pure rules of a simulated price (F4-0358, ADR-040). A price is only ever rounded UP, so the ending never eats the margin it was asked for.</summary>
public static class RegrasDePrecoSimulado
{
    public const decimal AumentoMaximo = 100;

    public static bool AumentoValido(decimal percentual) => percentual is > 0 and <= AumentoMaximo;

    /// <summary>The first price from <paramref name="centavos"/> up that has the ending.</summary>
    public static long Arredondar(long centavos, string terminacao)
    {
        if (!TerminacoesDoPreco.Valida(terminacao))
        {
            throw new ArgumentOutOfRangeException(nameof(terminacao));
        }

        if (terminacao == TerminacoesDoPreco.Livre)
        {
            return centavos;
        }

        var fim = long.Parse(terminacao, System.Globalization.CultureInfo.InvariantCulture);
        var resto = centavos % 100;
        return centavos - resto + fim + (resto > fim ? 100 : 0);
    }

    /// <summary>The lowest price with the ending that leaves at least <paramref name="alvo"/> percent: cost / (1 - target). Null for something that costs nothing, because any price reaches the target.</summary>
    public static long? PrecoParaOAlvo(long custoCentavos, int alvo, string terminacao)
    {
        if (!RegrasDeMargem.AlvoValido(alvo))
        {
            throw new ArgumentOutOfRangeException(nameof(alvo));
        }

        return custoCentavos <= 0 ? null : Arredondar((long)Math.Ceiling(custoCentavos * 100m / (100 - alvo)), terminacao);
    }

    /// <summary>The price after a rise, with the ending. No price (zero) stays without one.</summary>
    public static long ComAumento(long precoCentavos, decimal percentual, string terminacao) =>
        precoCentavos <= 0 ? precoCentavos : Arredondar((long)Math.Ceiling(precoCentavos * (100 + percentual) / 100), terminacao);
}
