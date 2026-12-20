namespace Flow4Tech.Carga;

/// <summary>
/// The shape of a house's year, in one place so a test can pin it. Sao Paulo has no daylight saving since 2019, so the local time is a fixed UTC-3 and the operating day (default rollover 05:00,
/// <c>dia-operacional.virada</c>) is the local date of the instant minus five hours, which is what the host's resolver gives for the default settings.
/// </summary>
internal static class CurvaDeVolume
{
    public static readonly TimeSpan Fuso = TimeSpan.FromHours(-3);

    public static readonly TimeSpan Virada = TimeSpan.FromHours(5);

    /// <summary>Hours after the operating day's midnight at which comandas open: 11:00 to 03:59 of the next day. Weight = share of the day's openings in that hour (dinner peak at 21:00).</summary>
    public static readonly IReadOnlyList<double> PesoPorHora = [2, 6, 8, 5, 3, 3, 4, 6, 9, 12, 14, 13, 10, 7, 4, 2, 1];

    public const int PrimeiraHora = 11;

    /// <summary>Monday to Sunday share of the busiest day.</summary>
    private static readonly double[] PorDiaDaSemana = [0.45, 0.50, 0.55, 0.70, 0.95, 1.00, 0.80];

    public static DateOnly DiaOperacional(DateTimeOffset instante) => DateOnly.FromDateTime((instante.ToUniversalTime() + Fuso - Virada).DateTime);

    public static int HoraLocal(DateTimeOffset instante) => (instante.ToUniversalTime() + Fuso).Hour;

    /// <summary>The instant, in UTC, of <paramref name="horas"/> hours after the operating day's local midnight.</summary>
    public static DateTimeOffset Instante(DateOnly dia, double horas) =>
        new DateTimeOffset(dia.Year, dia.Month, dia.Day, 0, 0, 0, Fuso).AddHours(horas).ToUniversalTime();

    /// <summary>
    /// Comandas of the day: a share of the busiest day by weekday, with 85-100% noise, and the first Saturday of each month plus New Year's Eve at exactly the maximum
    /// (so "up to 1,500 a day" is reached, not just approached).
    /// </summary>
    public static int ComandasDoDia(int maximo, DateOnly dia, Prng prng)
    {
        ArgumentNullException.ThrowIfNull(prng);
        var ruido = 0.85 + (0.15 * prng.ProximoDouble());
        if ((dia.DayOfWeek == DayOfWeek.Saturday && dia.Day <= 7) || (dia.Month == 12 && dia.Day == 31))
        {
            return maximo;
        }

        var indice = ((int)dia.DayOfWeek + 6) % 7;
        return Math.Max(1, (int)Math.Round(maximo * PorDiaDaSemana[indice] * ruido));
    }

    /// <summary>When a comanda opens, as hours after the day's local midnight.</summary>
    public static double HoraDeAbertura(Prng prng)
    {
        ArgumentNullException.ThrowIfNull(prng);
        return PrimeiraHora + prng.Ponderado(PesoPorHora) + prng.ProximoDouble();
    }
}
