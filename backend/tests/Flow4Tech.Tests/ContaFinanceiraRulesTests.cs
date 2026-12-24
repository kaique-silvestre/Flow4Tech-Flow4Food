using Flow4Tech.Financeiro.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0299: the pure rules of the financial accounts: balance = initial balance + sum of the postings, and the statement carries the balance after each line.</summary>
public sealed class ContaFinanceiraRulesTests
{
    private static LancamentoFinanceiro Lanc(long valor) =>
        new(Guid.NewGuid(), Guid.Empty, valor, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), null, Guid.Empty, "avulso", null, null, Guid.NewGuid().ToString("N"), null, Guid.Empty, DateTimeOffset.UnixEpoch);

    [Fact]
    public void The_balance_is_the_initial_balance_plus_the_signed_postings()
    {
        Assert.Equal(1_500L, RegrasDeContaFinanceira.Saldo(1_000, [700, -200]));
        Assert.Equal(-300L, RegrasDeContaFinanceira.Saldo(0, [-300]));
        Assert.Equal(42L, RegrasDeContaFinanceira.Saldo(42, []));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    [InlineData(RegrasDeContaFinanceira.ValorMaximo, true)]
    [InlineData(RegrasDeContaFinanceira.ValorMaximo + 1, false)]
    public void An_amount_is_positive_and_bounded(long valor, bool esperado) => Assert.Equal(esperado, RegrasDeContaFinanceira.ValorValido(valor));

    [Fact]
    public void Names_types_and_reasons_are_trimmed_and_bounded()
    {
        Assert.Equal("Banco X", RegrasDeContaFinanceira.Nome("  Banco X "));
        Assert.Null(RegrasDeContaFinanceira.Nome("x"));
        Assert.Null(RegrasDeContaFinanceira.Nome(new string('a', 61)));
        Assert.True(RegrasDeContaFinanceira.TipoValido("operadora"));
        Assert.False(RegrasDeContaFinanceira.TipoValido("poupanca"));
        Assert.Null(RegrasDeContaFinanceira.Motivo("ab"));
        Assert.Equal("Tarifa", RegrasDeContaFinanceira.Motivo(" Tarifa "));
    }

    [Property(MaxTest = 500)]
    public bool The_statement_balance_after_each_line_is_the_initial_balance_plus_the_postings_so_far(int inicial, int[] valores)
    {
        var lancamentos = valores.Select(v => Lanc(v == 0 ? 1 : v)).ToList();
        var linhas = RegrasDeContaFinanceira.Extrato(inicial, lancamentos);
        var corrente = (long)inicial;
        for (var i = 0; i < linhas.Count; i++)
        {
            corrente += lancamentos[i].ValorCentavos;
            if (linhas[i].SaldoAposCentavos != corrente || linhas[i].Lancamento != lancamentos[i])
            {
                return false;
            }
        }

        return linhas.Count == lancamentos.Count
            && (linhas.Count == 0 ? inicial : linhas[^1].SaldoAposCentavos) == RegrasDeContaFinanceira.Saldo(inicial, lancamentos.Select(l => l.ValorCentavos));
    }

    [Property(MaxTest = 500)]
    public bool A_transfer_pair_leaves_the_sum_of_the_balances_unchanged(int origem, int destino, uint valor)
    {
        long v = (valor % 1_000_000) + 1;
        return RegrasDeContaFinanceira.Saldo(origem, [-v]) + RegrasDeContaFinanceira.Saldo(destino, [v]) == (long)origem + destino;
    }
}
