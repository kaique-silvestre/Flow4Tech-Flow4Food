namespace Flow4Tech.Relatorios.Domain;

/// <summary>Pure rules of the live panel (F4-0237).</summary>
public static class RegrasDoPainel
{
    /// <summary>An open comanda this old (or older) is "parada" (assumption of the agent, not confirmed by the owner: the read model keeps no last-activity time).</summary>
    public const int MinutosParaFicarParada = 120;

    /// <summary>The instant a comanda opened before which it counts as stopped, at <paramref name="agora"/>.</summary>
    public static DateTimeOffset ParadaAntesDe(DateTimeOffset agora) => agora.AddMinutes(-MinutosParaFicarParada);

    /// <summary>The UTC instant where the current hour of the unit's wall clock began; <paramref name="deslocamento"/> is how far that clock is from UTC.</summary>
    public static DateTimeOffset InicioDaHora(DateTimeOffset agora, TimeSpan deslocamento)
    {
        var local = agora.UtcDateTime + deslocamento;
        var inicioLocal = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0, DateTimeKind.Utc);
        return new DateTimeOffset(inicioLocal - deslocamento, TimeSpan.Zero);
    }
}
