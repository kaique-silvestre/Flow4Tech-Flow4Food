namespace Flow4Tech.Estoque.Domain;

/// <summary>How fast an item goes, from what left the stock lately (F4-0367).</summary>
public static class ConsumoMedio
{
    public const int JanelaEmDias = 28;

    /// <summary>
    /// The exits of the window per day, in the base unit; zero without exits. An item known for less than the window is divided by the days it has, at least one: over the whole window it would seem to last
    /// much longer than it does in a house that has just started.
    /// </summary>
    public static decimal PorDia(decimal saidas, DateTimeOffset? primeiroMovimento, DateTimeOffset agora) =>
        saidas > 0 && primeiroMovimento is { } primeiro ? saidas / (decimal)Math.Clamp((agora - primeiro).TotalDays, 1, JanelaEmDias) : 0;
}
