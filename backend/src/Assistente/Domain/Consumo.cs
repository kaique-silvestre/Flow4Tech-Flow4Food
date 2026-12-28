namespace Flow4Tech.Assistente.Domain;

/// <summary>What the house allows. <c>TetoMensal</c>, in tokens, null: no ceiling.</summary>
public sealed record LimitesDeUso(int MensagensPorDia, long? TetoMensal)
{
    public static readonly LimitesDeUso Padrao = new(50, null);

    public bool Valido => MensagensPorDia is >= 1 and <= 1000 && TetoMensal is null or (>= RegrasDoConsumo.MenorTeto and <= RegrasDoConsumo.MaiorTeto);
}

public enum FaixaDoTeto
{
    Livre,

    /// <summary>80% or more.</summary>
    Perto,

    /// <summary>What is left does not pay for one more question: the assistant stops.</summary>
    NoTeto,
}

public enum DecisaoDaReserva
{
    Cabe,

    /// <summary>It would fit if the answers being written now were not there: worth trying again in a minute.</summary>
    Ocupado,

    NoTeto,
}

/// <summary>The pure rules of the ceiling, in tokens. What a step may use is taken as the most it could be, so whatever runs at the same time the sum never passes the ceiling; what it did use replaces it afterwards.</summary>
public static class RegrasDoConsumo
{
    public const long MenorTeto = 100_000;

    public const long MaiorTeto = 100_000_000_000;

    /// <summary>The most a step may write, thinking included: what every provider is told.</summary>
    public const int SaidaPorPasso = 16_000;

    /// <summary>What the provider adds by itself around the messages and the tools.</summary>
    private const int Moldura = 1000;

    /// <summary>
    /// The most the provider may count for what is sent. <paramref name="bytesNossos"/>, the instructions and the tools, is Portuguese written by us: two bytes per token is already twice as dense as it gets.
    /// <paramref name="bytesLivres"/> is whatever people and records say, where a token may be as short as one byte.
    /// </summary>
    public static long MaximoDaEntrada(long bytesNossos, long bytesLivres) => (bytesNossos / 2) + bytesLivres + Moldura;

    public static DecisaoDaReserva Decidir(long? teto, long usado, long reservado, long pedido) =>
        teto is not { } t || usado + reservado + pedido <= t ? DecisaoDaReserva.Cabe
        : usado + pedido <= t ? DecisaoDaReserva.Ocupado
        : DecisaoDaReserva.NoTeto;

    /// <summary><paramref name="menorPergunta"/>: the most the shortest question may use.</summary>
    public static FaixaDoTeto Faixa(long? teto, long usado, long menorPergunta) =>
        teto is not { } t ? FaixaDoTeto.Livre
        : usado + menorPergunta > t ? FaixaDoTeto.NoTeto
        : usado >= t / 5 * 4 ? FaixaDoTeto.Perto
        : FaixaDoTeto.Livre;

    /// <summary>
    /// What a step is charged. What the provider said is what counts. When it did not finish (<paramref name="terminou"/> false: stopped, cut or dropped), what it wrote since its last count is estimated from the text. When it never said
    /// anything, all of it is an estimate, except for a failure (<paramref name="falhou"/>) without a word written: that one cost nothing.
    /// </summary>
    public static long Gasto((long Entrada, long Saida)? informado, bool terminou, bool falhou, long maximoDaEntrada, long bytesEscritos)
    {
        // Portuguese is around three bytes per token; the maximum of the input is around twice what it really is.
        var escrito = (bytesEscritos + 2) / 3;
        return informado is { } i ? i.Entrada + (terminou ? i.Saida : Math.Max(i.Saida, escrito))
            : falhou && bytesEscritos == 0 ? 0
            : (maximoDaEntrada / 2) + escrito;
    }
}
