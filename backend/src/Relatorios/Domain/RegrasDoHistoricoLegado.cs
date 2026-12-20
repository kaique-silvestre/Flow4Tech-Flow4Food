using System.Globalization;

namespace Flow4Tech.Relatorios.Domain;

/// <summary>Where a figure of a report comes from (F4-0254): the new system, the history imported from the old one, or both in the same figure.</summary>
public static class OrigensDeRelatorio
{
    public const string Novo = "novo";

    public const string Legado = "legado";

    public const string Misto = "misto";

    public static string De(bool temNovo, bool temLegado) => (temNovo, temLegado) switch
    {
        (true, true) => Misto,
        (false, true) => Legado,
        _ => Novo,
    };
}

/// <summary>The ways the imported daily total is broken down. Each one is a separate view of the SAME day total, never a part of another.</summary>
public static class DimensoesDoLegado
{
    public const string Produto = "produto";

    public const string Metodo = "metodo";

    public const string Garcom = "garcom";

    public static IReadOnlyList<string> Todas { get; } = [Produto, Metodo, Garcom];

    /// <summary>The plural the owner reads in a message ("a soma dos produtos").</summary>
    public static string Plural(string dimensao) => dimensao switch
    {
        Produto => "produtos",
        Metodo => "métodos de pagamento",
        _ => "garçons",
    };
}

/// <summary>Pure rules of the imported history.</summary>
public static class RegrasDoHistoricoLegado
{
    public const int NomeMaximo = 120;

    public const long QuantidadeMaxima = 9_999_999;

    /// <summary>The oldest day accepted: older than this is a typo (a year typed with two digits), not history.</summary>
    public static readonly DateOnly DiaMinimo = new(2000, 1, 1);

    /// <summary>A breakdown agrees with the day when its values add up to the day total, to the cent. It is never adjusted: a difference is reported as it is.</summary>
    public static bool Fecha(long totalDoDiaCentavos, IEnumerable<long> valoresCentavos)
    {
        ArgumentNullException.ThrowIfNull(valoresCentavos);
        return valoresCentavos.Sum() == totalDoDiaCentavos;
    }

    /// <summary>Cents as the owner reads money in a message: <c>R$ 1.234,56</c>.</summary>
    public static string Reais(long centavos) => string.Create(CultureInfo.GetCultureInfo("pt-BR"), $"R$ {centavos / 100m:N2}");

    /// <summary>An imported day may only be a day that is over: the day in progress is still being sold in the new system.</summary>
    public static bool DiaEncerrado(DateOnly dia, DateOnly hoje) => dia < hoje;
}
