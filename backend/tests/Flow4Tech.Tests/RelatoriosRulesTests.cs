using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0227: the pure rules of the sales reports (no I/O, no database).</summary>
public sealed class RelatoriosRulesTests
{
    [Theory]
    [InlineData(10_000L, 3, 3333L)]
    [InlineData(10_001L, 2, 5001L)]
    [InlineData(-1000L, 3, -333L)]
    [InlineData(0L, 4, 0L)]
    public void The_average_ticket_is_the_net_sale_per_closed_comanda_rounded_to_the_nearest_cent(long liquido, int comandas, long esperado) =>
        Assert.Equal(esperado, RegrasDeRelatorio.TicketMedio(liquido, comandas));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void There_is_no_average_ticket_without_a_closed_comanda(int comandas) =>
        Assert.Null(RegrasDeRelatorio.TicketMedio(5000, comandas));

    [Fact]
    public void The_net_sale_is_what_was_applied_minus_what_was_refunded()
    {
        var totais = new TotaisDeVendas(AplicadoCentavos: 4500, EstornadoCentavos: 1000, GorjetaCentavos: 200, Pagamentos: 3, Estornos: 1, ComandasFechadas: 2, ComandasCanceladas: 1);

        Assert.Equal((3500L, (long?)1750L), (totais.LiquidoCentavos, totais.TicketMedioCentavos));
        Assert.Equal(-1000L, new TotaisDeVendas(0, 1000, 0, 0, 1, 0, 0).LiquidoCentavos);
    }

    [Fact]
    public void A_day_is_closed_only_once_the_operating_day_moved_past_it()
    {
        var hoje = new DateOnly(2026, 3, 11);

        Assert.True(RegrasDeRelatorio.Fechado(new DateOnly(2026, 3, 10), hoje));
        Assert.False(RegrasDeRelatorio.Fechado(hoje, hoje));
        Assert.False(RegrasDeRelatorio.Fechado(new DateOnly(2026, 3, 12), hoje));
    }

    [Fact]
    public void A_period_is_valid_when_ordered_and_at_most_a_year_and_a_day_long()
    {
        var dia = new DateOnly(2026, 1, 1);

        Assert.True(RegrasDeRelatorio.PeriodoValido(dia, dia));
        Assert.True(RegrasDeRelatorio.PeriodoValido(dia, dia.AddDays(365)));
        Assert.False(RegrasDeRelatorio.PeriodoValido(dia, dia.AddDays(366)));
    }

    [Fact]
    public void An_export_period_is_at_most_a_month_and_never_backwards()
    {
        var dia = new DateOnly(2026, 3, 10);
        Assert.True(RegrasDeRelatorio.PeriodoDeExportacaoValido(dia, dia));
        Assert.True(RegrasDeRelatorio.PeriodoDeExportacaoValido(dia, dia.AddDays(30)));
        Assert.False(RegrasDeRelatorio.PeriodoDeExportacaoValido(dia, dia.AddDays(31)));
        Assert.False(RegrasDeRelatorio.PeriodoDeExportacaoValido(dia, dia.AddDays(-1)));
        Assert.False(RegrasDeRelatorio.PeriodoValido(dia.AddDays(1), dia));
    }

    [Theory]
    [InlineData(null, 50)]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(30, 30)]
    [InlineData(9999, 200)]
    public void The_page_size_is_clamped(int? pedido, int esperado) =>
        Assert.Equal(esperado, RegrasDeRelatorio.Limite(pedido));

    [Theory]
    [InlineData("dinheiro", true)]
    [InlineData("pix", true)]
    [InlineData("cartao-credito", true)]
    [InlineData("vale_refeicao", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("Pix", false)]
    [InlineData("pix; drop", false)]
    [InlineData("a b", false)]
    public void A_method_filter_must_look_like_a_method_key(string? metodo, bool valido) =>
        Assert.Equal(valido, RegrasDeRelatorio.MetodoValido(metodo));

    [Fact]
    public void A_method_filter_longer_than_forty_characters_is_refused() =>
        Assert.False(RegrasDeRelatorio.MetodoValido(new string('a', 41)));

    [Theory]
    [InlineData("aberta", true)]
    [InlineData("fechada", true)]
    [InlineData("cancelada", true)]
    [InlineData("Fechada", false)]
    [InlineData("qualquer", false)]
    [InlineData(null, false)]
    public void Only_the_three_comanda_states_are_accepted_as_a_filter(string? estado, bool valido) =>
        Assert.Equal(valido, RegrasDeRelatorio.EstadoDeComandaValido(estado));

    [Theory]
    [InlineData(1000L, 6000L, 1667L)]
    [InlineData(500L, 1000L, 5000L)]
    [InlineData(1L, 3L, 3333L)]
    [InlineData(0L, 500L, 0L)]
    [InlineData(700L, 500L, 14000L)]
    public void The_cmv_is_cost_over_revenue_in_basis_points_rounded_half_away_from_zero(long custo, long receita, long esperado) =>
        Assert.Equal(esperado, RegrasDeRelatorio.CmvEmPontosBase(custo, receita));

    [Theory]
    [InlineData(0L)]
    [InlineData(-100L)]
    public void There_is_no_cmv_without_revenue(long receita) =>
        Assert.Null(RegrasDeRelatorio.CmvEmPontosBase(100, receita));

    [Fact]
    public void The_margin_is_revenue_minus_cost_only_when_the_cost_is_complete()
    {
        Assert.Equal(5000L, RegrasDeRelatorio.MargemCentavos(6000, 1000, true));
        Assert.Equal(-200L, RegrasDeRelatorio.MargemCentavos(800, 1000, true));
        Assert.Null(RegrasDeRelatorio.MargemCentavos(6000, 1000, false));
    }

    [Fact]
    public void The_previous_period_has_the_same_length_and_ends_the_day_before()
    {
        Assert.Equal((new DateOnly(2026, 3, 8), new DateOnly(2026, 3, 9)), RegrasDeRelatorio.PeriodoAnterior(new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 11)));
        Assert.Equal((new DateOnly(2026, 3, 9), new DateOnly(2026, 3, 9)), RegrasDeRelatorio.PeriodoAnterior(new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 10)));
        Assert.Equal((new DateOnly(2025, 12, 25), new DateOnly(2025, 12, 31)), RegrasDeRelatorio.PeriodoAnterior(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 7)));
        Assert.Equal((new DateOnly(2026, 2, 28), new DateOnly(2026, 2, 28)), RegrasDeRelatorio.PeriodoAnterior(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 1)));
        Assert.Equal((new DateOnly(2026, 1, 29), new DateOnly(2026, 2, 28)), RegrasDeRelatorio.PeriodoAnterior(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)));
    }

    [Theory]
    [InlineData(1250L, 1000L, 2500L)]
    [InlineData(750L, 1000L, -2500L)]
    [InlineData(1000L, 1000L, 0L)]
    [InlineData(1L, 3L, -6667L)]
    public void The_variation_is_the_change_over_the_previous_period_in_basis_points(long atual, long anterior, long esperado) =>
        Assert.Equal(esperado, RegrasDeRelatorio.VariacaoEmPontosBase(atual, anterior));

    [Theory]
    [InlineData(500L, 0L)]
    [InlineData(0L, 0L)]
    public void There_is_no_variation_from_nothing(long atual, long anterior)
    {
        Assert.Null(RegrasDeRelatorio.VariacaoEmPontosBase(atual, anterior));
        Assert.Null(RegrasDeRelatorio.ParticipacaoEmPontosBase(atual, anterior));
    }

    [Fact]
    public void A_share_is_the_part_over_the_total_in_basis_points() =>
        Assert.Equal((long?)3333L, RegrasDeRelatorio.ParticipacaoEmPontosBase(1, 3));

    [Theory]
    [InlineData("quantidade", true)]
    [InlineData("receita", true)]
    [InlineData("nome", false)]
    [InlineData("", false)]
    public void Only_quantity_and_revenue_rank_the_products(string ordem, bool valida) =>
        Assert.Equal(valida, RegrasDeRelatorio.OrdemDeProdutoValida(ordem));

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "\"'=HYPERLINK(\"\"http://x\"\")\"")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tx", "'\tx")]
    [InlineData("\rx", "\"'\rx\"")]
    [InlineData("Pizza", "Pizza")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("diz \"oi\"", "\"diz \"\"oi\"\"\"")]
    [InlineData("", "")]
    public void A_text_cell_is_defused_against_formulas_and_quoted_when_it_needs_to_be(string entrada, string esperado) =>
        Assert.Equal(esperado, CsvDeRelatorio.Texto(entrada));

    [Fact]
    public void A_null_text_is_an_empty_cell() => Assert.Equal("", CsvDeRelatorio.Texto(null));

    [Theory]
    [InlineData(0L, "0,00")]
    [InlineData(5L, "0,05")]
    [InlineData(1234L, "12,34")]
    [InlineData(-1205L, "-12,05")]
    [InlineData(-5L, "-0,05")]
    [InlineData(100000L, "1000,00")]
    public void Money_is_written_with_a_decimal_comma(long centavos, string esperado) => Assert.Equal(esperado, CsvDeRelatorio.Dinheiro(centavos));

    [Fact]
    public void The_document_starts_with_a_byte_order_mark_and_ends_every_line_with_crlf() =>
        Assert.Equal("\uFEFFa;b\r\n1;2\r\n", CsvDeRelatorio.Documento([["a", "b"], ["1", "2"]]));

    [Theory]
    [InlineData(6600L, 1000L, 2700L, 2900L)]
    [InlineData(5600L, 0L, 0L, 5600L)]
    [InlineData(100L, 0L, 500L, -400L)]
    public void The_result_is_net_revenue_minus_cost_minus_expenses(long liquida, long cmv, long despesas, long esperado) =>
        Assert.Equal(esperado, RegrasDeRelatorio.Resultado(liquida, cmv, true, despesas));

    [Fact]
    public void The_net_revenue_takes_the_refunds_back() =>
        Assert.Equal(5600L, RegrasDeRelatorio.ReceitaLiquida(6600, 1000));

    [Fact]
    public void There_is_no_result_while_the_cost_is_incomplete() =>
        Assert.Null(RegrasDeRelatorio.Resultado(5000, 100, false, 0));
}
