namespace Flow4Tech.Cozinha.Domain;

/// <summary>A station of the organization (kitchen, bar, pantry): where items are prepared. A retired one keeps its history.</summary>
public sealed record Praca(Guid Id, string Nome, int Ordem, bool Ativa);

/// <summary>The stations one unit works with (only active ones) and its default (null when it has none).</summary>
public sealed record PracasDaUnidade(IReadOnlySet<Guid> Ativas, Guid? Padrao);

/// <summary>What was set for a product or a category: a station, or (null) that it does not pass by any.</summary>
public sealed record DestinoDefinido(Guid? PracaId);

public enum TipoDeDestino
{
    /// <summary>Goes to <see cref="DestinoResolvido.PracaId"/>.</summary>
    Praca,

    /// <summary>Nobody prepares it: the waiter serves it.</summary>
    NaoPassa,

    /// <summary>It should be prepared, but the unit has no station at all.</summary>
    SemPraca,
}

public sealed record DestinoResolvido(TipoDeDestino Tipo, Guid? PracaId = null)
{
    public static readonly DestinoResolvido NaoPassa = new(TipoDeDestino.NaoPassa);

    public static readonly DestinoResolvido SemPraca = new(TipoDeDestino.SemPraca);
}

/// <summary>Pure rules of the stations (no I/O).</summary>
public static class RegrasDePraca
{
    public const int NomeMaximo = 40;

    public const int OrdemMaxima = 999;

    /// <summary>The name trimmed, or null when it is blank, too long or has control characters.</summary>
    public static string? Nome(string? bruto)
    {
        var nome = bruto?.Trim();
        return string.IsNullOrEmpty(nome) || nome.Length > NomeMaximo || nome.Any(char.IsControl) ? null : nome;
    }

    public static bool OrdemValida(int ordem) => ordem is >= 1 and <= OrdemMaxima;

    /// <summary>
    /// Where an item is prepared in a unit. The closest setting wins: product, category, parent category; with none, the default station of the unit. A station the unit does not work with falls back to that
    /// default, so no item is ever lost to a station nobody looks at.
    /// </summary>
    public static DestinoResolvido Resolver(DestinoDefinido? produto, DestinoDefinido? categoria, DestinoDefinido? categoriaPai, PracasDaUnidade unidade)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var definido = produto ?? categoria ?? categoriaPai;
        if (definido is { PracaId: null })
        {
            return DestinoResolvido.NaoPassa;
        }

        var praca = definido?.PracaId is { } escolhida && unidade.Ativas.Contains(escolhida) ? escolhida : unidade.Padrao;
        return praca is { } p ? new DestinoResolvido(TipoDeDestino.Praca, p) : DestinoResolvido.SemPraca;
    }
}
