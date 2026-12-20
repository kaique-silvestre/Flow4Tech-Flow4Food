namespace Flow4Tech.Relatorios.Domain;

/// <summary>The totals of a sales day. Money is integer cents; the net sale is what was applied to the bills minus what was refunded.</summary>
public sealed record TotaisDeVendas(long AplicadoCentavos, long EstornadoCentavos, long GorjetaCentavos, int Pagamentos, int Estornos, int ComandasFechadas, int ComandasCanceladas, bool TicketIndisponivel = false)
{
    public long LiquidoCentavos => AplicadoCentavos - EstornadoCentavos;

    /// <summary>Net sale per closed comanda, rounded to the nearest cent (halves away from zero); null when no comanda closed, or when imported money has no number of comandas (<see cref="TicketIndisponivel"/>).</summary>
    public long? TicketMedioCentavos => TicketIndisponivel ? null : RegrasDeRelatorio.TicketMedio(LiquidoCentavos, ComandasFechadas);
}

public static class RegrasDeRelatorio
{
    /// <summary>The longest period one history query may cover (a year and a day), so a query stays bounded.</summary>
    public const int MaximoDeDias = 366;

    /// <summary>The longest period one export of comandas and payments may cover (F4-0256): a month, because the file is built whole in memory.</summary>
    public const int MaximoDeDiasDaExportacao = 31;

    /// <summary>The most rows one export file may hold; past it the request is refused, never cut.</summary>
    public const int MaximoDeLinhasDaExportacao = 50_000;

    public const int LimiteDaListaPadrao = 50;

    public const int LimiteDaListaMaximo = 200;

    public static long? TicketMedio(long liquidoCentavos, int comandas) =>
        comandas <= 0 ? null : (long)Math.Round((decimal)liquidoCentavos / comandas, MidpointRounding.AwayFromZero);

    /// <summary>A day is closed once the operating day moved past it: nothing is attributed to it any more, because every event lands on the day it OCCURS.</summary>
    public static bool Fechado(DateOnly dia, DateOnly hoje) => dia < hoje;

    public static bool PeriodoValido(DateOnly de, DateOnly ate) => de <= ate && ate.DayNumber - de.DayNumber < MaximoDeDias;

    public static bool PeriodoDeExportacaoValido(DateOnly de, DateOnly ate) => de <= ate && ate.DayNumber - de.DayNumber < MaximoDeDiasDaExportacao;

    public static int Limite(int? pedido) => pedido is null ? LimiteDaListaPadrao : Math.Clamp(pedido.Value, 1, LimiteDaListaMaximo);

    /// <summary>The payment methods are free keys (the owner creates them); a filter must look like one so it is never a free-text probe.</summary>
    public static bool MetodoValido(string? metodo) => !string.IsNullOrEmpty(metodo) && metodo.Length <= 40 && metodo.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_');

    /// <summary>Cost of goods sold over revenue, in basis points (1/100 of a percent), halves away from zero; null without revenue, because a share of nothing is not a number.</summary>
    public static long? CmvEmPontosBase(long custoCentavos, long receitaCentavos) =>
        receitaCentavos <= 0 ? null : (long)Math.Round((decimal)custoCentavos * 10_000 / receitaCentavos, MidpointRounding.AwayFromZero);

    /// <summary>Revenue minus cost, but only when every unit sold had its cost frozen in full: with a partial cost the "margin" would be a lie, so none is shown.</summary>
    public static long? MargemCentavos(long receitaCentavos, long custoCentavos, bool custoCompleto) => custoCompleto ? receitaCentavos - custoCentavos : null;

    /// <summary>Net revenue: what the closed comandas charged minus what refunds took back in the period.</summary>
    public static long ReceitaLiquida(long receitaBrutaCentavos, long estornosCentavos) => receitaBrutaCentavos - estornosCentavos;

    /// <summary>The result of the period: net revenue minus cost of goods sold minus expenses paid. Null while the cost is incomplete (it would be a lie, as the margin of the CMV report).</summary>
    public static long? Resultado(long receitaLiquidaCentavos, long cmvCentavos, bool custoCompleto, long despesasCentavos) =>
        custoCompleto ? receitaLiquidaCentavos - cmvCentavos - despesasCentavos : null;

    public static bool EstadoDeComandaValido(string? estado) => estado is "aberta" or "fechada" or "cancelada";

    public const string OrdemPorQuantidade = "quantidade";

    public const string OrdemPorReceita = "receita";

    public static bool OrdemDeProdutoValida(string? ordem) => ordem is OrdemPorQuantidade or OrdemPorReceita;

    /// <summary>The period of the same length that ends the day before <paramref name="de"/>: what a period is compared with.</summary>
    public static (DateOnly De, DateOnly Ate) PeriodoAnterior(DateOnly de, DateOnly ate)
    {
        var dias = ate.DayNumber - de.DayNumber + 1;
        return (de.AddDays(-dias), de.AddDays(-1));
    }

    /// <summary>How much <paramref name="atual"/> moved from <paramref name="anterior"/>, in basis points (2500 = +25%), halves away from zero; null when there was nothing before (a change from zero is not a percentage).</summary>
    public static long? VariacaoEmPontosBase(long atual, long anterior) =>
        anterior <= 0 ? null : (long)Math.Round((decimal)(atual - anterior) * 10_000 / anterior, MidpointRounding.AwayFromZero);

    /// <summary>The share of <paramref name="parte"/> in <paramref name="total"/>, in basis points; null without a total.</summary>
    public static long? ParticipacaoEmPontosBase(long parte, long total) =>
        total <= 0 ? null : (long)Math.Round((decimal)parte * 10_000 / total, MidpointRounding.AwayFromZero);
}
