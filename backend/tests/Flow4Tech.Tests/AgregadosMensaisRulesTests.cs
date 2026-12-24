using Flow4Tech.Relatorios.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0307: the pure rules of the monthly aggregates (how a period is split, how aggregates add up). No I/O.</summary>
public sealed class AgregadosMensaisRulesTests
{
    private static readonly Guid Pizza = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Suco = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private static Agregado Parte(int comandas, long bruta, long estornado, long pizza, bool completo = true) =>
        new(
            comandas,
            bruta,
            [new MetodoAgregado("pix", comandas, estornado > 0 ? 1 : 0, bruta, estornado, 0)],
            [new ProdutoAgregado(Pizza, "Pizza", 2, pizza, pizza / 3, completo)],
            [new DespesaAgregada(Suco, "Energia", 700, 1)],
            [new EstoqueAgregado(Pizza, 10m, 5000, 2.5m, 1250)]);

    [Fact]
    public void A_year_reads_closed_months_from_the_aggregates_and_the_days_around_them_from_the_daily_model()
    {
        var fechados = new HashSet<DateOnly> { new(2026, 1, 1), new(2026, 2, 1), new(2026, 3, 1) };

        // From Jan 15 to Apr 10: Jan is cut at the start, Feb and Mar are whole and closed, April is cut at the end.
        var plano = RegrasDeAgregados.Dividir(new DateOnly(2026, 1, 15), new DateOnly(2026, 4, 10), fechados.Contains);

        Assert.Equal([new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1)], plano.Meses);
        Assert.Equal([(new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 31)), (new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 10))], plano.Pontas);
        Assert.Equal(17 + 10, plano.DiasDasPontas);
    }

    [Fact]
    public void A_whole_month_that_is_not_closed_is_read_from_the_days_and_a_short_period_never_uses_the_aggregates()
    {
        var plano = RegrasDeAgregados.Dividir(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), _ => false);
        Assert.Empty(plano.Meses);
        Assert.Equal([(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31))], plano.Pontas);

        var curto = RegrasDeAgregados.Dividir(new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 3), _ => true);
        Assert.Empty(curto.Meses);
        Assert.Equal([(new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 3))], curto.Pontas);
    }

    [Theory]
    [InlineData(62, false)]
    [InlineData(63, true)]
    public void A_period_past_the_target_becomes_a_request(int dias, bool pedido)
    {
        var de = new DateOnly(2026, 1, 1);
        Assert.Equal(pedido, RegrasDeAgregados.ExigePedido(de, de.AddDays(dias - 1)));
    }

    [Fact]
    public void The_months_that_ended_are_the_ones_before_the_current_operating_month()
    {
        Assert.Equal([new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1)], RegrasDeAgregados.MesesEncerrados(new DateOnly(2026, 1, 20), new DateOnly(2026, 3, 1)));
        Assert.Equal([new DateOnly(2026, 1, 1)], RegrasDeAgregados.MesesEncerrados(new DateOnly(2026, 1, 20), new DateOnly(2026, 2, 1)));
        Assert.Empty(RegrasDeAgregados.MesesEncerrados(new DateOnly(2026, 1, 20), new DateOnly(2026, 1, 31)));
    }

    [Fact]
    public void Adding_aggregates_adds_every_section_by_its_key_and_the_cost_is_complete_only_if_every_part_is()
    {
        var soma = Agregado.Somar([Parte(2, 6600, 1000, 6000), Parte(1, 3300, 0, 3000, completo: false)]);

        Assert.Equal((3, 9900L, 1000L, 8900L), (soma.Comandas, soma.BrutaCentavos, soma.EstornosCentavos, soma.LiquidaCentavos));
        var pix = Assert.Single(soma.Metodos);
        Assert.Equal((3, 1, 9900L, 1000L), (pix.Pagamentos, pix.Estornos, pix.AplicadoCentavos, pix.EstornadoCentavos));
        var pizza = Assert.Single(soma.Produtos);
        Assert.Equal((4L, 9000L, 3000L, false), (pizza.Quantidade, pizza.ReceitaCentavos, pizza.CustoCentavos, pizza.CustoCompleto));
        Assert.Equal(1400L, Assert.Single(soma.Despesas).TotalCentavos);
        var estoque = Assert.Single(soma.Estoque);
        Assert.Equal((20m, 10000L, 5m, 2500L), (estoque.EntradasQuantidade, estoque.EntradasCentavos, estoque.SaidasQuantidade, estoque.SaidasCentavos));
    }

    [Property]
    public Property The_plan_covers_every_day_of_the_period_exactly_once(byte inicio, ushort tamanho, bool[] fechados)
    {
        var de = new DateOnly(2025, 1, 1).AddDays(inicio);
        var ate = de.AddDays(tamanho % 500);
        var plano = RegrasDeAgregados.Dividir(de, ate, mes => (mes.Month + (fechados.Length > 0 && fechados[0] ? 1 : 0)) % 2 == 0);
        var dias = plano.Meses.SelectMany(m => Enumerable.Range(0, DateTime.DaysInMonth(m.Year, m.Month)).Select(m.AddDays))
            .Concat(plano.Pontas.SelectMany(p => Enumerable.Range(0, p.Ate.DayNumber - p.De.DayNumber + 1).Select(p.De.AddDays)))
            .Order()
            .ToList();
        var esperado = Enumerable.Range(0, ate.DayNumber - de.DayNumber + 1).Select(de.AddDays).ToList();

        return (dias.SequenceEqual(esperado)).ToProperty();
    }
}
