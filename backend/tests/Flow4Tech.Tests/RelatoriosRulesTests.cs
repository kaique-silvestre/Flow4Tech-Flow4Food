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
}
