using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0254: the pure rules of the imported history (no I/O, no database).</summary>
public sealed class HistoricoLegadoRulesTests
{
    [Fact]
    public void A_breakdown_agrees_with_the_day_only_when_it_adds_up_to_the_cent()
    {
        Assert.True(RegrasDoHistoricoLegado.Fecha(345_000, [210_000, 135_000]));
        Assert.False(RegrasDoHistoricoLegado.Fecha(345_000, [210_000, 134_999]));
        Assert.False(RegrasDoHistoricoLegado.Fecha(345_000, [210_000, 135_001]));
        Assert.True(RegrasDoHistoricoLegado.Fecha(0, []));
    }

    [Theory]
    [InlineData(0L, "R$ 0,00")]
    [InlineData(5L, "R$ 0,05")]
    [InlineData(344_999L, "R$ 3.449,99")]
    public void Money_in_a_message_is_written_as_the_owner_reads_it(long centavos, string esperado) => Assert.Equal(esperado, RegrasDoHistoricoLegado.Reais(centavos));

    [Fact]
    public void Only_a_day_that_is_over_can_be_imported()
    {
        var hoje = new DateOnly(2026, 11, 5);
        Assert.True(RegrasDoHistoricoLegado.DiaEncerrado(hoje.AddDays(-1), hoje));
        Assert.False(RegrasDoHistoricoLegado.DiaEncerrado(hoje, hoje));
        Assert.False(RegrasDoHistoricoLegado.DiaEncerrado(hoje.AddDays(1), hoje));
    }

    [Theory]
    [InlineData("dia", "DIA")]
    [InlineData("Produto", "produto")]
    [InlineData("método", "metodo")]
    [InlineData("Forma de Pagamento", "metodo")]
    [InlineData("GARÇOM", "garcom")]
    [InlineData("mesa", null)]
    [InlineData("", null)]
    public void The_type_of_a_row_ignores_case_and_accents_and_knows_the_names_the_old_system_used(string texto, string? esperado) => Assert.Equal(esperado, ModeloDoHistoricoLegado.TipoDaLinha(texto));

    [Theory]
    [InlineData(false, false, "novo")]
    [InlineData(true, false, "novo")]
    [InlineData(false, true, "legado")]
    [InlineData(true, true, "misto")]
    public void The_origin_of_a_figure_is_new_legacy_or_both(bool novo, bool legado, string esperado) => Assert.Equal(esperado, OrigensDeRelatorio.De(novo, legado));

    private static DiaLegadoDoPeriodo Dia(int dia, bool conflito = false, bool produtos = true, bool comandas = true) =>
        new(new DateOnly(2025, 11, dia), 1000, comandas ? 2 : null, conflito, produtos, true, true, false);

    private static (string Origem, int Dias, bool Inclui, bool Completo, string? Motivo) Resumido(OrigemDoPeriodo o) => (o.Origem, o.DiasImportados, o.IncluiLegado, o.Completo, o.Motivo);

    [Fact]
    public void A_report_that_cannot_carry_imported_days_is_incomplete_only_when_the_period_has_some()
    {
        Assert.Same(OrigemDoPeriodo.Sem, OrigemDoPeriodo.NaoCobre([], MotivosDeLegado.SemDados));
        Assert.Equal(("novo", 2, false, false, "legado-sem-dados"), Resumido(OrigemDoPeriodo.NaoCobre([Dia(1), Dia(2)], MotivosDeLegado.SemDados)));
        Assert.Equal(("legado", 2, true, true, (string?)null), Resumido(OrigemDoPeriodo.Incluido([Dia(1), Dia(2)], temNovo: false)));
        Assert.Equal("misto", OrigemDoPeriodo.Incluido([Dia(1), Dia(2)], temNovo: true).Origem);
        Assert.Same(OrigemDoPeriodo.Sem, OrigemDoPeriodo.Incluido([], temNovo: true));
    }

    [Fact]
    public void A_day_in_conflict_stays_out_and_is_listed_and_the_reasons_come_most_serious_first()
    {
        var origem = OrigemDoPeriodo.Incluido([Dia(1), Dia(2, conflito: true)], temNovo: true, [MotivosDeLegado.SemAbertura, MotivosDeLegado.SemComandas]);
        Assert.Equal(("misto", 2, true, false, "dia-em-conflito"), Resumido(origem));
        Assert.Equal("dia-em-conflito,sem-comandas,sem-abertura", string.Join(',', origem.Motivos));
        Assert.Equal("2025-11-02", string.Join(',', origem.DiasEmConflito.Select(d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))));

        // Only conflicting days: nothing of the old system is inside the figures.
        var soConflito = OrigemDoPeriodo.Incluido([Dia(2, conflito: true)], temNovo: true);
        Assert.Equal(("novo", false, "dia-em-conflito"), (soConflito.Origem, soConflito.IncluiLegado, soConflito.Motivo));
    }
}
