using Flow4Tech.Estoque.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>One operation of a sequence: an entry (with or without price), an exit, or the reversal of an earlier movement.</summary>
public sealed record Operacao(int Tipo, decimal Quantidade, long? Valor, int Alvo);

public static class SaldoGeradores
{
    private static Gen<Operacao> Uma() =>
        from tipo in Gen.Choose(0, 2)
        from q in Gen.Choose(1, 5_000_000)
        from comPreco in Gen.Elements(true, false)
        from valor in Gen.Choose(0, 1_000_000)
        from alvo in Gen.Choose(0, 1000)
        select new Operacao(tipo, q / 1000m, comPreco ? valor : null, alvo);

    public static Arbitrary<Operacao[]> Sequencias() => Gen.ArrayOf(Uma()).ToArbitrary();
}

/// <summary>F4-0198: after any sequence, the balance is the sum of the movements, value only exists with quantity, and undoing the last movement restores the balance exactly.</summary>
public sealed class SaldoPropertyTests
{
    [Property(Arbitrary = [typeof(SaldoGeradores)], MaxTest = 500)]
    public bool Balance_is_the_sum_of_the_movements_and_stays_coherent(Operacao[] operacoes)
    {
        ArgumentNullException.ThrowIfNull(operacoes);
        var saldo = new Posicao(0, 0);
        var livro = new List<(decimal Quantidade, long Valor)>();
        foreach (var op in operacoes)
        {
            var depois = Aplicar(saldo, op, livro);
            livro.Add((depois.Quantidade - saldo.Quantidade, depois.ValorCentavos - saldo.ValorCentavos));
            saldo = depois;
            if (saldo.ValorCentavos < 0 || (saldo.Quantidade <= 0 && saldo.ValorCentavos != 0))
            {
                return false;
            }
        }

        return saldo == new Posicao(livro.Sum(m => m.Quantidade), livro.Sum(m => m.Valor));
    }

    [Property(Arbitrary = [typeof(SaldoGeradores)], MaxTest = 500)]
    public bool Reversing_the_last_entry_or_exit_restores_the_balance(Operacao[] operacoes)
    {
        ArgumentNullException.ThrowIfNull(operacoes);
        var saldo = new Posicao(0, 0);
        foreach (var op in operacoes.Where(o => o.Tipo != 2))
        {
            var depois = Aplicar(saldo, op, []);
            if (RegrasDeSaldo.Estornar(depois, depois.Quantidade - saldo.Quantidade, depois.ValorCentavos - saldo.ValorCentavos) != saldo)
            {
                return false;
            }

            saldo = depois;
        }

        return true;
    }

    /// <summary>The average after a priced entry onto stock lies between the old average and the price paid.</summary>
    [Property(Arbitrary = [typeof(SaldoGeradores)])]
    public bool Average_after_an_entry_lies_between_old_and_paid(ushort a, ushort v, ushort b, ushort pago)
    {
        var (q, entrada) = (a + 1, b + 1);
        var depois = RegrasDeSaldo.Entrar(new Posicao(q, v), entrada, pago);
        var media = depois.ValorCentavos / depois.Quantidade;
        var antes = v / (decimal)q;
        var novo = pago / (decimal)entrada;
        return media >= Math.Min(antes, novo) && media <= Math.Max(antes, novo);
    }

    private static Posicao Aplicar(Posicao saldo, Operacao op, List<(decimal Quantidade, long Valor)> livro)
    {
        if (op.Tipo == 2 && livro.Count > 0)
        {
            var alvo = livro[op.Alvo % livro.Count];
            return RegrasDeSaldo.Estornar(saldo, alvo.Quantidade, alvo.Valor);
        }

        return op.Tipo == 1 ? RegrasDeSaldo.Sair(saldo, op.Quantidade) : RegrasDeSaldo.Entrar(saldo, op.Quantidade, op.Valor);
    }
}
