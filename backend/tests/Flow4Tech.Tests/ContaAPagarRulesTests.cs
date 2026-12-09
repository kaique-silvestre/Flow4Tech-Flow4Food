using Flow4Tech.Financeiro.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0223: the pure rules of an account payable (installments, monthly repetition, status, attachment sniffing).</summary>
public sealed class ContaAPagarRulesTests
{
    [Fact]
    public void The_remainder_of_an_installment_goes_to_the_first_parcels()
    {
        Assert.Equal([3_334L, 3_333L, 3_333L], RegrasDeContaAPagar.Parcelar(10_000, 3));
        Assert.Equal([100L], RegrasDeContaAPagar.Parcelar(100, 1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(100, 0)]
    [InlineData(100, 61)]
    [InlineData(2, 3)]
    public void An_impossible_split_is_refused(long total, int parcelas) => Assert.Null(RegrasDeContaAPagar.Parcelar(total, parcelas));

    [Fact]
    public void Due_dates_step_by_month_from_the_first_and_keep_the_day_where_the_month_has_it()
    {
        Assert.Equal(
            [new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 30)],
            RegrasDeContaAPagar.Vencimentos(new DateOnly(2027, 1, 31), 4));
    }

    [Fact]
    public void The_status_shown_is_late_only_for_an_open_bill_past_its_due_date()
    {
        var hoje = new DateOnly(2027, 5, 10);
        Assert.Equal("atrasada", RegrasDeContaAPagar.SituacaoExibida(ContaAPagar.Aberta, new DateOnly(2027, 5, 9), hoje));
        Assert.Equal("aberta", RegrasDeContaAPagar.SituacaoExibida(ContaAPagar.Aberta, hoje, hoje));
        Assert.Equal("paga", RegrasDeContaAPagar.SituacaoExibida(ContaAPagar.Paga, new DateOnly(2027, 1, 1), hoje));
        Assert.Equal("cancelada", RegrasDeContaAPagar.SituacaoExibida(ContaAPagar.Cancelada, new DateOnly(2027, 1, 1), hoje));
    }

    [Fact]
    public void Today_is_the_civil_date_of_the_unit_not_of_utc()
    {
        Assert.Equal(new DateOnly(2027, 5, 9), RegrasDeContaAPagar.Hoje(new DateTimeOffset(2027, 5, 10, 1, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2027, 5, 10), RegrasDeContaAPagar.Hoje(new DateTimeOffset(2027, 5, 10, 12, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("dinheiro", true)]
    [InlineData("pix", true)]
    [InlineData("boleto", true)]
    [InlineData("cheque", false)]
    [InlineData("", false)]
    public void Only_known_methods_pay(string metodo, bool esperado) => Assert.Equal(esperado, RegrasDeContaAPagar.MetodoValido(metodo));

    [Fact]
    public void An_attachment_is_known_by_its_content_not_by_its_name()
    {
        Assert.Equal("application/pdf", RegrasDeContaAPagar.TipoDoAnexo("%PDF-1.7 ..."u8.ToArray()));
        Assert.Equal("image/png", RegrasDeContaAPagar.TipoDoAnexo([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Equal("image/jpeg", RegrasDeContaAPagar.TipoDoAnexo([0xFF, 0xD8, 0xFF, 0xE0, 0]));
        Assert.Null(RegrasDeContaAPagar.TipoDoAnexo("<html></html>"u8.ToArray()));
        Assert.Null(RegrasDeContaAPagar.TipoDoAnexo([]));
    }
}

public static class ParcelasGeradores
{
    public static Arbitrary<(long Total, int Parcelas)> Divisoes() =>
        (from n in Gen.Choose(1, RegrasDeContaAPagar.MaximoDeParcelas)
         from total in Gen.Choose(n, 2_000_000_000)
         select ((long)total, n)).ToArbitrary();
}

public sealed class ContaAPagarPropertyTests
{
    [Property(Arbitrary = [typeof(ParcelasGeradores)], MaxTest = 1000)]
    public bool The_installments_always_add_up_to_the_total_and_differ_by_at_most_one_cent((long Total, int Parcelas) d)
    {
        var partes = RegrasDeContaAPagar.Parcelar(d.Total, d.Parcelas)!;

        return partes.Count == d.Parcelas && partes.Sum() == d.Total && partes.All(p => p >= 1) && partes.Max() - partes.Min() <= 1;
    }

    [Fact]
    public void A_credit_purchase_is_due_on_its_date_and_any_other_the_day_it_came_in()
    {
        var hoje = new DateOnly(2026, 12, 9);
        var data = new DateOnly(2027, 1, 5);
        Assert.Equal(data, RegrasDeContaAPagar.VencimentoDaCompra(true, data, hoje));
        Assert.Equal(hoje, RegrasDeContaAPagar.VencimentoDaCompra(true, null, hoje));
        Assert.Equal(hoje, RegrasDeContaAPagar.VencimentoDaCompra(false, data, hoje));
    }

    [Theory]
    [InlineData("aberta", 0L, false, DestinoDaContaNoEstorno.Cancelar)]
    [InlineData("aberta", 1L, false, DestinoDaContaNoEstorno.Pendenciar)]
    [InlineData("paga", 500L, false, DestinoDaContaNoEstorno.Pendenciar)]
    [InlineData("aberta", 1L, true, DestinoDaContaNoEstorno.Nada)]
    [InlineData("cancelada", 0L, false, DestinoDaContaNoEstorno.Nada)]
    public void A_reversed_purchase_cancels_what_is_unpaid_and_flags_what_has_a_payment(string situacao, long pago, bool jaPendente, DestinoDaContaNoEstorno esperado) =>
        Assert.Equal(esperado, RegrasDeContaAPagar.DestinoNoEstorno(situacao, pago, jaPendente));
}
