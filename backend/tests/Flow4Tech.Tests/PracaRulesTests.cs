using Flow4Tech.Cozinha.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0324: the pure rules of the stations (where an item is prepared, names).</summary>
public sealed class PracaRulesTests
{
    private static readonly Guid[] Pracas = [.. Enumerable.Range(1, 4).Select(i => Guid.Parse($"0197b000-0000-7000-8000-00000000000{i}"))];

    private static readonly PracasDaUnidade CozinhaEBar = new(new HashSet<Guid> { Pracas[0], Pracas[1] }, Pracas[0]);

    /// <summary>Whatever is set, and whatever the unit works with, an item ends in an active station of the unit or in "does not pass"; "no station" only when the unit has none.</summary>
    [Property]
    public bool Every_item_ends_in_an_active_station_of_the_unit_or_does_not_pass(byte produto, byte categoria, byte pai, byte ativas, byte padrao)
    {
        var daUnidade = Pracas.Where((_, i) => (ativas >> i & 1) == 1).ToList();
        var unidade = new PracasDaUnidade(daUnidade.ToHashSet(), daUnidade.Count == 0 ? null : daUnidade[padrao % daUnidade.Count]);

        var r = RegrasDePraca.Resolver(Definido(produto), Definido(categoria), Definido(pai), unidade);

        return r.Tipo switch
        {
            TipoDeDestino.Praca => unidade.Ativas.Contains(r.PracaId!.Value),
            TipoDeDestino.NaoPassa => r.PracaId is null && (Definido(produto) ?? Definido(categoria) ?? Definido(pai)) is { PracaId: null },
            _ => r.PracaId is null && daUnidade.Count == 0,
        };
    }

    [Fact]
    public void The_closest_setting_wins_and_with_none_the_default_of_the_unit_takes_it()
    {
        var bar = new DestinoDefinido(Pracas[1]);
        var naoPassa = new DestinoDefinido(null);

        Assert.Equal(Em(Pracas[1]), RegrasDePraca.Resolver(bar, naoPassa, naoPassa, CozinhaEBar));
        Assert.Equal(DestinoResolvido.NaoPassa, RegrasDePraca.Resolver(naoPassa, bar, bar, CozinhaEBar));
        Assert.Equal(Em(Pracas[1]), RegrasDePraca.Resolver(null, bar, naoPassa, CozinhaEBar));
        Assert.Equal(DestinoResolvido.NaoPassa, RegrasDePraca.Resolver(null, null, naoPassa, CozinhaEBar));
        Assert.Equal(Em(Pracas[0]), RegrasDePraca.Resolver(null, null, null, CozinhaEBar));
    }

    [Fact]
    public void A_station_the_unit_does_not_work_with_falls_back_to_its_default_and_a_unit_without_stations_says_so()
    {
        var copa = new DestinoDefinido(Pracas[2]);

        Assert.Equal(Em(Pracas[0]), RegrasDePraca.Resolver(copa, null, null, CozinhaEBar));
        Assert.Equal(DestinoResolvido.SemPraca, RegrasDePraca.Resolver(copa, null, null, new PracasDaUnidade(new HashSet<Guid>(), null)));
    }

    [Theory]
    [InlineData("  Bar ", "Bar")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("Bar\nda frente", null)]
    [InlineData("12345678901234567890123456789012345678901", null)]
    public void The_name_is_trimmed_short_and_printable(string? bruto, string? esperado) => Assert.Equal(esperado, RegrasDePraca.Nome(bruto));

    private static DestinoResolvido Em(Guid praca) => new(TipoDeDestino.Praca, praca);

    private static DestinoDefinido? Definido(byte n) => (n % 6) switch
    {
        0 => null,
        1 => new DestinoDefinido(null),
        var i => new DestinoDefinido(Pracas[i - 2]),
    };
}
