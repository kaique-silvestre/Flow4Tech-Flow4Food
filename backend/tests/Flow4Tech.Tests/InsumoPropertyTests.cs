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

    /// <summary>A bottle of up to 1000 L with three decimals, the closed ones and the level of the open one.</summary>
    public static Arbitrary<(decimal Garrafa, int Fechadas, int Quartos)> Garrafas() =>
        (from g in Gen.Choose(1, 1_000_000_000)
         from f in Gen.Choose(0, 1_000_000)
         from q in Gen.Choose(1, ContagemDeGarrafas.Cheia)
         select (g / 1000m, f, q)).ToArbitrary();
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

    /// <summary>F4-0360: four times the total is a whole number of quarters, nothing is rounded, and it fits numeric(18,6).</summary>
    [Property(Arbitrary = [typeof(ConversaoGeradores)], MaxTest = 1000)]
    public bool Closed_bottles_plus_the_level_of_the_open_one_are_exact((decimal Garrafa, int Fechadas, int Quartos) c)
    {
        var total = ContagemDeGarrafas.Total("ml", c.Garrafa, c.Fechadas, new GarrafaAberta(c.Quartos, null))!.Value;

        return total * 4 == c.Garrafa * ((c.Fechadas * 4m) + c.Quartos) && decimal.Round(total, 6) == total;
    }

    [Property(Arbitrary = [typeof(ConversaoGeradores)], MaxTest = 1000)]
    public bool The_level_and_the_same_amount_in_millilitres_give_the_same_total((decimal Garrafa, int Fechadas, int Quartos) c)
    {
        var ml = c.Garrafa * c.Quartos / 4;
        var total = ContagemDeGarrafas.Total("ml", c.Garrafa, c.Fechadas, new GarrafaAberta(null, ml));

        return decimal.Round(ml, 3) == ml
            ? total == ContagemDeGarrafas.Total("ml", c.Garrafa, c.Fechadas, new GarrafaAberta(c.Quartos, null))
            : total is null;
    }

    [Property(Arbitrary = [typeof(ConversaoGeradores)])]
    public bool Kilos_and_litres_go_and_come_back((decimal Quantidade, decimal Fator) par) =>
        new[] { ("g", "kg"), ("ml", "L") }.All(u =>
        {
            var fator = Conversoes.Fator(u.Item1, u.Item2)!.Value;
            return Conversoes.DaBase(Conversoes.ParaBase(par.Quantidade, fator), fator) == par.Quantidade;
        });
}
