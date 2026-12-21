using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0288: the pure rule of who may impersonate how (decision 3 of the spec: super admin free, support read only, 30 minutes, reason mandatory).</summary>
public sealed class ImpersonacaoRulesTests
{
    private static readonly PoliticaDeImpersonacao Padrao = PoliticaDeImpersonacao.Padrao;

    [Fact]
    public void R9_Impersonacao_The_default_policy_is_read_only_thirty_minutes_with_a_mandatory_reason()
    {
        Assert.False(Padrao.PermiteEscrita);
        Assert.Equal(30, Padrao.MinutosMaximos);
        Assert.True(Padrao.MotivoObrigatorio);
        Assert.Equal(RecusaDeImpersonacao.Nenhuma, RegrasDeImpersonacao.Avaliar(false, Padrao, false, "leitura", 30, "Ver o caixa"));
    }

    [Theory]
    [InlineData("escrita", 10, "Ajustar", RecusaDeImpersonacao.ModoNaoPermitido)]
    [InlineData("leitura", 31, "Ver", RecusaDeImpersonacao.TempoExcedido)]
    [InlineData("leitura", null, "Ver", RecusaDeImpersonacao.TempoExcedido)]
    [InlineData("leitura", 10, null, RecusaDeImpersonacao.MotivoObrigatorio)]
    [InlineData("leitura", 10, "   ", RecusaDeImpersonacao.MotivoObrigatorio)]
    [InlineData("root", 10, "Ver", RecusaDeImpersonacao.Invalido)]
    [InlineData(null, 10, "Ver", RecusaDeImpersonacao.Invalido)]
    [InlineData("leitura", 0, "Ver", RecusaDeImpersonacao.Invalido)]
    [InlineData("leitura", -5, "Ver", RecusaDeImpersonacao.Invalido)]
    [InlineData("leitura", 1441, "Ver", RecusaDeImpersonacao.Invalido)]
    public void A_delegated_administrator_is_bound_by_the_policy(string? modo, int? minutos, string? motivo, RecusaDeImpersonacao esperada) =>
        Assert.Equal(esperada, RegrasDeImpersonacao.Avaliar(false, Padrao, false, modo, minutos, motivo));

    [Fact]
    public void A_reason_longer_than_the_limit_is_malformed_even_for_the_free_administrator()
    {
        var longo = new string('x', RegrasDeImpersonacao.MaximoMotivo + 1);

        Assert.Equal(RecusaDeImpersonacao.Invalido, RegrasDeImpersonacao.Avaliar(false, Padrao, false, "leitura", 10, longo));
        Assert.Equal(RecusaDeImpersonacao.Invalido, RegrasDeImpersonacao.Avaliar(true, Padrao, false, "leitura", 10, longo));
    }

    [Theory]
    [InlineData("leitura", null, null)]
    [InlineData("escrita", null, null)]
    [InlineData("escrita", 1440, null)]
    [InlineData("leitura", 600, "qualquer")]
    public void The_free_administrator_needs_no_reason_no_time_limit_and_may_write(string modo, int? minutos, string? motivo) =>
        Assert.Equal(RecusaDeImpersonacao.Nenhuma, RegrasDeImpersonacao.Avaliar(true, Padrao, false, modo, minutos, motivo));

    [Fact]
    public void A_wider_policy_lets_the_individual_grant_through_and_still_caps_the_time()
    {
        var concedida = new PoliticaDeImpersonacao(true, 90, false);

        Assert.Equal(RecusaDeImpersonacao.Nenhuma, RegrasDeImpersonacao.Avaliar(false, concedida, false, "escrita", 90, null));
        Assert.Equal(RecusaDeImpersonacao.TempoExcedido, RegrasDeImpersonacao.Avaliar(false, concedida, false, "escrita", 91, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_global_switch_binds_everyone_before_any_other_rule(bool livre) =>
        Assert.Equal(RecusaDeImpersonacao.Desligada, RegrasDeImpersonacao.Avaliar(livre, new PoliticaDeImpersonacao(true, 1440, false), true, "leitura", 5, "Ver"));

    [Fact]
    public void The_ceiling_shown_to_the_screen_is_none_for_the_free_administrator_and_the_policy_otherwise()
    {
        Assert.Null(RegrasDeImpersonacao.TetoDeMinutos(true, Padrao));
        Assert.Equal(30, RegrasDeImpersonacao.TetoDeMinutos(false, Padrao));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public void A_policy_is_valid_only_inside_the_ceiling(int minutos, bool valida) =>
        Assert.Equal(valida, new PoliticaDeImpersonacao(false, minutos, true).Valida);
}
