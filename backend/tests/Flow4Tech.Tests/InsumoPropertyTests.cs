using Flow4Tech.Estoque.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

public static class ConversaoGeradores
{
    /// <summary>Every quantity and factor the rules accept: positive, three decimals, up to a million.</summary>
    public static Arbitrary<(decimal Quantidade, decimal Fator)> Pares() =>
        (from q in Gen.Choose(1, 1_000_000_000)
         from f in Gen.Choose(1, 1_000_000_000)
         select (q / 1000m, f / 1000m)).ToArbitrary();
}

/// <summary>Conversions go and come back without loss (F4-0197): exact decimal, never floating point.</summary>
public sealed class InsumoPropertyTests
{
    [Property(Arbitrary = [typeof(ConversaoGeradores)], MaxTest = 1000)]
    public bool Packaging_to_base_and_back_is_exact((decimal Quantidade, decimal Fator) par)
    {
        var naBase = Conversoes.ParaBase(par.Quantidade, par.Fator);

        return Conversoes.DaBase(naBase, par.Fator) == par.Quantidade && decimal.Round(naBase, 6) == naBase;
    }

    [Property(Arbitrary = [typeof(ConversaoGeradores)])]
    public bool Kilos_and_litres_go_and_come_back((decimal Quantidade, decimal Fator) par) =>
        new[] { ("g", "kg"), ("ml", "L") }.All(u =>
        {
            var fator = Conversoes.Fator(u.Item1, u.Item2)!.Value;
            return Conversoes.DaBase(Conversoes.ParaBase(par.Quantidade, fator), fator) == par.Quantidade;
        });
}
