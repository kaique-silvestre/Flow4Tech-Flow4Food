namespace Flow4Tech.Estoque.Domain;

/// <summary>What a unit holds of one item: quantity in the base unit (may be negative) and the total value of it in cents.</summary>
public sealed record Posicao(decimal Quantidade, long ValorCentavos);

/// <summary>
/// The one rule of how a movement changes a balance (ADR-023). Value belongs only to units that are in stock: it is never negative and is zero when the quantity is not positive. A movement records
/// exactly the difference between the balance before and after, so the balance is always the sum of the movements.
/// </summary>
public static class RegrasDeSaldo
{
    /// <summary>Entry. <paramref name="pagoCentavos"/> null comes in at the average cost (nothing without one). Units that only cover a negative balance carry no value.</summary>
    public static Posicao Entrar(Posicao saldo, decimal quantidade, long? pagoCentavos)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        var depois = saldo.Quantidade + quantidade;
        if (depois <= 0)
        {
            return new Posicao(depois, 0);
        }

        var valor = pagoCentavos ?? (saldo.Quantidade > 0 ? Parte(saldo.ValorCentavos, quantidade, saldo.Quantidade) : 0);
        return new Posicao(depois, saldo.Quantidade < 0 ? Parte(valor, depois, quantidade) : saldo.ValorCentavos + valor);
    }

    /// <summary>Exit at the average cost. May leave the balance negative.</summary>
    public static Posicao Sair(Posicao saldo, decimal quantidade)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        var depois = saldo.Quantidade - quantidade;
        return new Posicao(depois, depois <= 0 ? 0 : saldo.ValorCentavos - Parte(saldo.ValorCentavos, quantidade, saldo.Quantidade));
    }

    /// <summary>Takes back what one movement did (its signed quantity and value). Right after that movement this restores the earlier balance exactly.</summary>
    public static Posicao Estornar(Posicao saldo, decimal quantidadeDoMovimento, long valorDoMovimento)
    {
        ArgumentNullException.ThrowIfNull(saldo);
        var depois = saldo.Quantidade - quantidadeDoMovimento;
        return new Posicao(depois, depois <= 0 ? 0 : Math.Max(0, saldo.ValorCentavos - valorDoMovimento));
    }

    private static long Parte(long valor, decimal parte, decimal todo) => (long)Math.Round(valor * parte / todo, MidpointRounding.AwayFromZero);
}
