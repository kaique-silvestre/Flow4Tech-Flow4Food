using Flow4Tech.Pagamentos.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0302: the pure rules of the due date of store credit and of which sale is still owed.</summary>
public sealed class FiadoVencimentoRulesTests
{
    [Fact]
    public void The_due_date_is_the_purchase_day_plus_the_term() =>
        Assert.Equal(new DateOnly(2027, 2, 10), RegrasDeVencimentoDoFiado.Vencimento(new DateOnly(2027, 1, 11), 30));

    [Fact]
    public void A_purchase_late_at_night_belongs_to_the_local_day() =>
        Assert.Equal(new DateOnly(2027, 1, 10), RegrasDeVencimentoDoFiado.DiaDaCompra(new DateTimeOffset(2027, 1, 11, 1, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Payments_cover_the_oldest_sales_first() =>
        Assert.Equal([0L, 500L, 800L], RegrasDeVencimentoDoFiado.EmAberto([1000, 1000, 800], 1300));

    [Theory]
    [InlineData(0, true)]
    [InlineData(365, true)]
    [InlineData(366, false)]
    [InlineData(-1, false)]
    public void The_term_of_a_customer_goes_from_zero_to_a_year(int dias, bool valido) =>
        Assert.Equal(valido, ContaDeFiado.SemLimite(Guid.Empty).ComPrazo(dias) is not null);

    [Property]
    public bool What_is_still_owed_adds_up_to_the_debt_and_never_passes_a_sale(uint[] vendas, uint pago)
    {
        ArgumentNullException.ThrowIfNull(vendas);
        var valores = vendas.Select(v => (long)(v % 10_000) + 1).ToList();
        var total = valores.Sum();
        var divida = Math.Max(0, total - (pago % (total + 1)));
        var aberto = RegrasDeVencimentoDoFiado.EmAberto(valores, divida);
        return aberto.Sum() == divida && aberto.Zip(valores).All(p => p.First >= 0 && p.First <= p.Second);
    }
}
