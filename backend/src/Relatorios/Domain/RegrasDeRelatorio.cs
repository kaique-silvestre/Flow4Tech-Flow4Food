namespace Flow4Tech.Relatorios.Domain;

/// <summary>The totals of a sales day. Money is integer cents; the net sale is what was applied to the bills minus what was refunded.</summary>
public sealed record TotaisDeVendas(long AplicadoCentavos, long EstornadoCentavos, long GorjetaCentavos, int Pagamentos, int Estornos, int ComandasFechadas, int ComandasCanceladas)
{
    public long LiquidoCentavos => AplicadoCentavos - EstornadoCentavos;

    /// <summary>Net sale per closed comanda, rounded to the nearest cent (halves away from zero); null when no comanda closed.</summary>
    public long? TicketMedioCentavos => RegrasDeRelatorio.TicketMedio(LiquidoCentavos, ComandasFechadas);
}

public static class RegrasDeRelatorio
{
    /// <summary>The longest period one history query may cover (a year and a day), so a query stays bounded.</summary>
    public const int MaximoDeDias = 366;

    public const int LimiteDaListaPadrao = 50;

    public const int LimiteDaListaMaximo = 200;

    public static long? TicketMedio(long liquidoCentavos, int comandas) =>
        comandas <= 0 ? null : (long)Math.Round((decimal)liquidoCentavos / comandas, MidpointRounding.AwayFromZero);

    /// <summary>A day is closed once the operating day moved past it: nothing is attributed to it any more, because every event lands on the day it OCCURS.</summary>
    public static bool Fechado(DateOnly dia, DateOnly hoje) => dia < hoje;

    public static bool PeriodoValido(DateOnly de, DateOnly ate) => de <= ate && ate.DayNumber - de.DayNumber < MaximoDeDias;

    public static int Limite(int? pedido) => pedido is null ? LimiteDaListaPadrao : Math.Clamp(pedido.Value, 1, LimiteDaListaMaximo);

    /// <summary>The payment methods are free keys (the owner creates them); a filter must look like one so it is never a free-text probe.</summary>
    public static bool MetodoValido(string? metodo) => !string.IsNullOrEmpty(metodo) && metodo.Length <= 40 && metodo.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_');

    public static bool EstadoDeComandaValido(string? estado) => estado is "aberta" or "fechada" or "cancelada";
}
