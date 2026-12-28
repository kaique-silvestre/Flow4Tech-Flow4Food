using Flow4Tech.Estoque.Domain;
using Flow4Tech.Relatorios.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0358: the pure rules of the simulator (the suggested price, the ending, the effect on the sales of a period).</summary>
public sealed class PrecoSimuladoRulesTests
{
    private static readonly string[] Terminacoes = [TerminacoesDoPreco.Livre, "00", "50", "90", "99"];

    /// <summary>The suggestion reaches the target, ends as asked, and no lower price with that ending would do.</summary>
    [Property(MaxTest = 1000)]
    public bool The_suggested_price_reaches_the_target_with_the_ending_and_is_the_lowest_that_does(uint custo, byte alvo, byte qual)
    {
        var (centavos, percentual, terminacao) = (1 + (custo % 1_000_000L), alvo % 100, Terminacoes[qual % Terminacoes.Length]);

        var preco = RegrasDePrecoSimulado.PrecoParaOAlvo(centavos, percentual, terminacao)!.Value;

        var passo = terminacao == TerminacoesDoPreco.Livre ? 1 : 100;
        return Alcanca(preco) && Termina(preco, terminacao) && !Alcanca(preco - passo) && RegrasDeFicha.Margem(preco, centavos) >= percentual;

        // price x (100 - target) >= cost x 100, in whole numbers.
        bool Alcanca(long p) => p > 0 && p * (100 - percentual) >= centavos * 100;
    }

    [Property]
    public bool A_rise_never_gives_less_than_asked_and_keeps_the_ending(uint preco, byte percentual, byte qual)
    {
        var (centavos, aumento, terminacao) = (1 + (preco % 1_000_000L), 1 + (percentual % 100), Terminacoes[qual % Terminacoes.Length]);

        var novo = RegrasDePrecoSimulado.ComAumento(centavos, aumento, terminacao);

        return novo * 100 >= centavos * (100 + aumento) && Termina(novo, terminacao) && novo - (centavos * (100 + aumento) / 100) <= 100;
    }

    [Theory]
    [InlineData(890, "90", 890)]
    [InlineData(891, "90", 990)]
    [InlineData(1000, "00", 1000)]
    [InlineData(1001, "00", 1100)]
    [InlineData(1234, "50", 1250)]
    [InlineData(1299, "99", 1299)]
    [InlineData(1234, "livre", 1234)]
    public void The_ending_only_rounds_up(long de, string terminacao, long para) => Assert.Equal(para, RegrasDePrecoSimulado.Arredondar(de, terminacao));

    [Fact]
    public void What_costs_nothing_has_no_suggestion_and_what_has_no_price_does_not_rise()
    {
        Assert.Null(RegrasDePrecoSimulado.PrecoParaOAlvo(0, 30, "90"));
        Assert.Equal(0, RegrasDePrecoSimulado.ComAumento(0, 5, "90"));
    }

    [Fact]
    public void Only_the_known_endings_targets_and_rises_are_accepted()
    {
        Assert.All(Terminacoes, t => Assert.True(TerminacoesDoPreco.Valida(t)));
        Assert.False(TerminacoesDoPreco.Valida("10"));
        Assert.False(TerminacoesDoPreco.Valida(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => RegrasDePrecoSimulado.Arredondar(100, "10"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RegrasDePrecoSimulado.PrecoParaOAlvo(100, 100, "90"));
        Assert.Equal((false, true, true, false), (RegrasDePrecoSimulado.AumentoValido(0), RegrasDePrecoSimulado.AumentoValido(0.5m), RegrasDePrecoSimulado.AumentoValido(100), RegrasDePrecoSimulado.AumentoValido(100.1m)));
        Assert.Equal((false, true, true, false), (RegrasDoSimulador.DiasValidos(0), RegrasDoSimulador.DiasValidos(1), RegrasDoSimulador.DiasValidos(92), RegrasDoSimulador.DiasValidos(93)));
        Assert.Equal((false, true, true, false), (RegrasDoSimulador.QuedaValida(-1), RegrasDoSimulador.QuedaValida(0), RegrasDoSimulador.QuedaValida(100), RegrasDoSimulador.QuedaValida(101)));
    }

    /// <summary>Losing up to the limit still pays (to the cent of each rounding); a little over it does not.</summary>
    [Property(MaxTest = 1000)]
    public bool The_largest_drop_is_where_the_new_price_stops_paying(ushort antes, ushort depois, ushort custo, ushort quantidade)
    {
        var venda = new VendaSimulada(1 + (antes % 5000), 1 + (depois % 5000), custo % 5000, 1 + (quantidade % 2000));
        var (lucroAntes, lucroDepois) = (Lucro(venda.PrecoAntesCentavos), Lucro(venda.PrecoDepoisCentavos));

        return RegrasDoSimulador.QuedaMaxima([venda]) switch
        {
            null => lucroDepois <= lucroAntes || lucroDepois <= 0,
            100 => lucroAntes <= 0 && lucroDepois > 0,
            { } q => q >= 0 && lucroDepois * (100 - q) / 100 >= lucroAntes && lucroDepois * (100 - q - 0.1m) / 100 < lucroAntes,
        };

        decimal Lucro(long preco) => (preco - venda.CustoCentavos) * venda.Quantidade;
    }

    [Fact]
    public void The_drop_falls_only_on_what_changed_price_and_the_total_is_the_sum_of_the_lines()
    {
        var subiu = new VendaSimulada(1000, 1200, 600, 100);
        var igual = new VendaSimulada(500, 500, 200, 10);

        Assert.Equal(new ResultadoSimulado(100_000, 60_000), RegrasDoSimulador.Antes(subiu));
        Assert.Equal(new ResultadoSimulado(108_000, 54_000), RegrasDoSimulador.Depois(subiu, 10));
        Assert.Equal((54_000L, (long?)5000L), (RegrasDoSimulador.Depois(subiu, 10).LucroCentavos, RegrasDoSimulador.Depois(subiu, 10).CmvPontosBase));
        Assert.Equal(RegrasDoSimulador.Antes(igual), RegrasDoSimulador.Depois(igual, 10));
        Assert.Equal(new ResultadoSimulado(113_000, 56_000), ResultadoSimulado.Somar([RegrasDoSimulador.Depois(subiu, 10), RegrasDoSimulador.Depois(igual, 10)]));
        // 40,000 before, 60,000 after: a third can go. What did not change does not dilute it.
        Assert.Equal(33.3m, RegrasDoSimulador.QuedaMaxima([subiu, igual]));
        Assert.Null(RegrasDoSimulador.QuedaMaxima([igual]));
        Assert.Null(RegrasDoSimulador.QuedaMaxima([]));
    }

    private static bool Termina(long preco, string terminacao) => terminacao == TerminacoesDoPreco.Livre || (preco % 100).ToString("00", System.Globalization.CultureInfo.InvariantCulture) == terminacao;
}
