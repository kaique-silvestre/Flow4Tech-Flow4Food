using Flow4Tech.Calendario.Domain;
using Flow4Tech.Relatorios.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0364: the pure rules of what an event is compared with, how much it has to sell and how the ranking adds up.</summary>
public sealed class ComparacaoDoEventoRulesTests
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly DateOnly Sexta = new(2026, 11, 27);
    private static readonly Guid Chope = Guid.Parse("0197c000-0000-7000-8000-000000000001");

    private static DataComparavel Data(int semanas, long vendas, long custo, bool completo = true) =>
        new(Sexta.AddDays(-7 * semanas), vendas == 0 ? [] : [new ProdutoDaJanela(Chope, "Chope", 1, vendas, custo, completo)]);

    private static VendasDoResultado Vendas(long consumo, long custo, long couvert = 0, int semCusto = 0) => new(consumo, couvert, couvert > 0 ? 1 : 0, custo, semCusto);

    private static CustosDoResultado Custos(long valor) => new(valor, null, valor, 1);

    /// <summary>Whenever it is asked, about a past or a far future event: the same weekday, before the event, already over, the latest ones without a gap.</summary>
    [Property]
    public bool The_dates_to_compare_with_are_the_latest_same_weekdays_that_are_over(short diferencaEmDias, ushort minutos, bool atravessa)
    {
        var agora = new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero).AddMinutes(minutos);
        var dia = Sexta.AddDays(diferencaEmDias % 1000);
        var (inicio, fim) = (new TimeOnly(20, 0), atravessa ? new TimeOnly(2, 0) : new TimeOnly(23, 0));

        var datas = RegrasDaComparacao.Candidatas(dia, inicio, fim, SaoPaulo, agora);

        bool Acabou(DateOnly d) => JanelaDoEvento.De(d, inicio, fim, SaoPaulo).Ate <= agora;
        return datas.Count == RegrasDaComparacao.SemanasParaTras
            && datas.All(d => d < dia && d.DayOfWeek == dia.DayOfWeek && Acabou(d))
            && datas.Zip(datas.Skip(1)).All(p => p.First.AddDays(-7) == p.Second)
            && (datas[0].AddDays(7) == dia || !Acabou(datas[0].AddDays(7)));
    }

    [Fact]
    public void One_date_is_no_base_and_an_open_house_that_sold_nothing_counts_as_zero()
    {
        Assert.Null(RegrasDaComparacao.Comparar([], null));
        Assert.Null(RegrasDaComparacao.Comparar([Data(1, 1_000, 300)], null));

        var c = RegrasDaComparacao.Comparar([Data(2, 0, 0), Data(1, 1_001, 300)], null)!;
        Assert.Equal([Sexta.AddDays(-7), Sexta.AddDays(-14)], c.Datas);
        Assert.Equal((501L, 351L, null, null), (c.VendasMediaCentavos, c.SobraMediaCentavos, c.VendasAMaisCentavos, c.ResultadoAMaisCentavos));

        var final = c.Com(Vendas(2_000, 600), 400);
        Assert.Equal((1_499L, 49L), (final.VendasAMaisCentavos, final.ResultadoAMaisCentavos));
        Assert.Equal(-501L, c.Com(Vendas(0, 0), -200).VendasAMaisCentavos);
    }

    [Fact]
    public void What_was_left_is_not_compared_when_some_cost_is_not_known()
    {
        var semCusto = RegrasDaComparacao.Comparar([Data(1, 1_000, 300), Data(2, 1_000, 0, completo: false)], null)!;
        Assert.Equal((1_000L, null, null), semCusto.Com(Vendas(2_000, 600), 400) is var a ? (a.VendasAMaisCentavos, a.SobraMediaCentavos, a.ResultadoAMaisCentavos) : default);

        var completa = RegrasDaComparacao.Comparar([Data(1, 1_000, 300), Data(2, 1_000, 300)], null)!;
        Assert.Null(completa.Com(Vendas(2_000, 600, semCusto: 1), 400).ResultadoAMaisCentavos);
    }

    /// <summary>Selling what it says pays for the event, one cent less does not.</summary>
    [Property]
    public bool The_break_even_is_the_least_that_pays_for_the_event(uint custos, ushort vendas, ushort custo)
    {
        var vendido = Vendas(vendas, custo);
        var empate = RegrasDaComparacao.Empate(Custos(custos), vendido);
        var margem = vendas - custo;
        return custos == 0 || margem <= 0
            ? empate == new PontoDeEquilibrio(null, false)
            : empate is { FaltaCusto: false, VendasCentavos: { } v } && (decimal)v * margem >= (decimal)custos * vendas && (decimal)(v - 1) * margem < (decimal)custos * vendas;
    }

    [Fact]
    public void Without_a_known_margin_there_is_no_break_even()
    {
        Assert.Equal(new PontoDeEquilibrio(null, true), RegrasDaComparacao.Empate(Custos(1_000), Vendas(2_000, 100, semCusto: 1)));
        Assert.Equal(new PontoDeEquilibrio(null, false), RegrasDaComparacao.Empate(Custos(1_000), Vendas(0, 0)));
        Assert.Equal(new PontoDeEquilibrio(1_250, false), RegrasDaComparacao.Empate(Custos(1_000), Vendas(700, 200, couvert: 300)));
    }

    [Fact]
    public void An_event_takes_the_hours_it_touches_and_a_whole_day_one_its_day()
    {
        var horas = (Sexta, new TimeOnly(20, 0), new TimeOnly(2, 0));
        OcorrenciaDoCalendario O(DateOnly data, string? inicio, string? fim) =>
            new(Guid.NewGuid(), "evento", "X", null, data, inicio is null, inicio is null ? null : TimeOnly.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture), fim is null ? null : TimeOnly.Parse(fim, System.Globalization.CultureInfo.InvariantCulture), null, null, [], false, data, false, false, false);

        Assert.True(RegrasDoCalendario.Ocupa(O(Sexta, "18:00", "20:01"), horas));
        Assert.True(RegrasDoCalendario.Ocupa(O(Sexta.AddDays(1), "01:00", "04:00"), horas));
        Assert.True(RegrasDoCalendario.Ocupa(O(Sexta, "20:00", null), horas));
        Assert.True(RegrasDoCalendario.Ocupa(O(Sexta, null, null), horas));
        Assert.False(RegrasDoCalendario.Ocupa(O(Sexta, "18:00", "20:00"), horas));
        Assert.False(RegrasDoCalendario.Ocupa(O(Sexta, "19:59", null), horas));
        Assert.False(RegrasDoCalendario.Ocupa(O(Sexta.AddDays(1), "02:00", null), horas));
        Assert.False(RegrasDoCalendario.Ocupa(O(Sexta.AddDays(1), null, null), horas));
    }

    /// <summary>However the events are named, every one is in exactly one line and the lines add up to the events.</summary>
    [Property]
    public bool The_ranking_neither_loses_nor_repeats_an_event((byte Nome, short Resultado, bool Junto)[] entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        string?[] nomes = [null, "Pagode", "PAGODE", "Jogo"];
        var eventos = entrada.Select((e, i) => new EventoDoRanking(Guid.NewGuid(), Sexta.AddDays(i), "X", nomes[e.Nome % 4], null, e.Junto, 100, 10, 5, e.Resultado, false)).ToList();

        var linhas = RegrasDoRanking.Agrupar(eventos, e => e.Tipo);

        var comNome = linhas.Where(l => l.Nome is not null).ToList();
        return linhas.Sum(l => l.Eventos) == eventos.Count
            && linhas.Sum(l => l.ResultadoCentavos) == eventos.Sum(e => e.ResultadoCentavos)
            && linhas.Sum(l => l.NaMesmaHora) == eventos.Count(e => e.NaMesmaHora)
            && linhas.Count <= 3
            && comNome.SequenceEqual(comNome.OrderByDescending(l => l.ResultadoMedioCentavos))
            && linhas.SkipWhile(l => l.Nome is not null).Count() <= 1;
    }
}
