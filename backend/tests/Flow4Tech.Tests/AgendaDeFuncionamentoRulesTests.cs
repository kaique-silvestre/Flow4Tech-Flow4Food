using Flow4Tech.Organizacao.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0348: the stored text of the opening hours. A text that is not exactly the form is refused, never half read.</summary>
public sealed class AgendaDeFuncionamentoRulesTests
{
    private const string Semana = "1100-2300;1100-2300;-;1100-2300;1800-0200;1800-0200;0000-0000";

    private static readonly DateOnly Sexta = new(2026, 12, 25);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1100-2300")]
    [InlineData("1100-2300;1100-2300;-;1100-2300;1800-0200;1800-0200;")]
    [InlineData("1100-2300;1100-2300;-;1100-2300;1800-0200;1800-0200;1100")]
    [InlineData("2400-2300;1100-2300;-;1100-2300;1800-0200;1800-0200;-")]
    [InlineData("1160-2300;1100-2300;-;1100-2300;1800-0200;1800-0200;-")]
    [InlineData("1100-23h0;1100-2300;-;1100-2300;1800-0200;1800-0200;-")]
    [InlineData("1100-230;1100-2300;-;1100-2300;1800-0200;1800-0200;-")]
    public void A_week_that_is_not_seven_windows_is_refused(string? texto)
    {
        Assert.False(AgendaDeFuncionamento.TentarSemana(texto, out var semana));
        Assert.Empty(semana);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("261225")]
    [InlineData("261225=1100")]
    [InlineData("26122=-")]
    [InlineData("26122x=-")]
    [InlineData("261325=-")]
    [InlineData("260025=-")]
    [InlineData("261200=-")]
    [InlineData("260229=-")]
    [InlineData("261225=-;261225=1100-2300")]
    public void Exceptions_with_a_wrong_or_repeated_date_or_window_are_refused(string? texto)
    {
        Assert.False(AgendaDeFuncionamento.TentarExcecoes(texto, out var excecoes));
        Assert.Empty(excecoes);
    }

    [Fact]
    public void At_most_ten_exceptions_are_kept_and_none_is_a_dash()
    {
        static string Dias(int quantos) => string.Join(';', Enumerable.Range(1, quantos).Select(d => $"2612{d:00}=-"));
        Assert.True(AgendaDeFuncionamento.TentarExcecoes(Dias(AgendaDeFuncionamento.MaximoDeExcecoes), out _));
        Assert.False(AgendaDeFuncionamento.TentarExcecoes(Dias(AgendaDeFuncionamento.MaximoDeExcecoes + 1), out _));
        Assert.True(AgendaDeFuncionamento.TentarExcecoes("-", out var nenhuma));
        Assert.Equal("-", AgendaDeFuncionamento.FormatarExcecoes(nenhuma));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("-")]
    [InlineData("261225=2560")]
    [InlineData("261232=2300")]
    public void An_extension_needs_a_day_and_a_closing_time(string? texto) => Assert.False(AgendaDeFuncionamento.TentarExtensao(texto, out _, out _));

    [Fact]
    public void The_extension_moves_only_the_closing_of_its_own_day_and_the_exception_wins_over_the_week()
    {
        Assert.True(AgendaDeFuncionamento.TentarSemana(Semana, out var semana));
        Assert.Equal(Semana, AgendaDeFuncionamento.FormatarSemana(semana));
        Assert.True(AgendaDeFuncionamento.TentarExcecoes("261224=-;261226=1000-1500", out var excecoes));
        Assert.True(AgendaDeFuncionamento.TentarExtensao("261225=0400", out var dia, out var fecha));
        var extensao = (dia, fecha);

        Assert.Equal(new JanelaDeFuncionamento(new TimeOnly(18, 0), new TimeOnly(4, 0)), AgendaDeFuncionamento.Efetiva(Sexta, semana, excecoes, extensao));
        Assert.Equal(new JanelaDeFuncionamento(new TimeOnly(18, 0), new TimeOnly(2, 0)), AgendaDeFuncionamento.Efetiva(Sexta, semana, excecoes, null));
        Assert.Null(AgendaDeFuncionamento.Efetiva(Sexta.AddDays(-1), semana, excecoes, (Sexta.AddDays(-1), fecha)));
        Assert.Equal(new JanelaDeFuncionamento(new TimeOnly(10, 0), new TimeOnly(15, 0)), AgendaDeFuncionamento.Efetiva(Sexta.AddDays(1), semana, excecoes, extensao));

        // A day without a limit has no closing to move.
        var domingo = Sexta.AddDays(2);
        Assert.True(AgendaDeFuncionamento.Efetiva(domingo, semana, excecoes, (domingo, fecha))!.Value.DiaInteiro);
    }

    [Theory]
    [InlineData("0000", "0000", true)]
    [InlineData("0800", "2300", true)]
    [InlineData("1800", "0500", true)]
    [InlineData("1800", "0600", false)]
    [InlineData("0400", "2300", false)]
    public void A_window_works_only_inside_one_operating_day(string abre, string fecha, bool funciona)
    {
        Assert.True(AgendaDeFuncionamento.TentarHora(abre, out var a));
        Assert.True(AgendaDeFuncionamento.TentarHora(fecha, out var f));
        Assert.Equal(funciona, new JanelaDeFuncionamento(a, f).FuncionaCom(new TimeOnly(5, 0)));
    }
}
