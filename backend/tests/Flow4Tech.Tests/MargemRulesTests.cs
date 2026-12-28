using Flow4Tech.Estoque.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0356: the pure rules of the target margin (whose target it is, what counts as below it, which item weighs most).</summary>
public sealed class MargemRulesTests
{
    private static readonly Guid Bebidas = Guid.Parse("0197c000-0000-7000-8000-000000000001");
    private static readonly Guid Drinques = Guid.Parse("0197c000-0000-7000-8000-000000000002");
    private static readonly Guid Limao = Guid.Parse("0197c000-0000-7000-8000-000000000011");
    private static readonly Guid Cachaca = Guid.Parse("0197c000-0000-7000-8000-000000000012");
    private static readonly Dictionary<Guid, Guid?> Pais = new() { [Bebidas] = null, [Drinques] = Bebidas };

    /// <summary>Whatever is set, the target is the closest one, and the origin says whose number it is.</summary>
    [Property]
    public bool The_closest_target_wins_and_says_where_it_came_from(byte produto, byte sub, byte pai, byte casa)
    {
        var (doProduto, daSub, doPai, daCasa) = (Alvo(produto), Alvo(sub), Alvo(pai), casa % 100);
        var categorias = new Dictionary<Guid, int>();
        if (daSub is { } s)
        {
            categorias[Drinques] = s;
        }

        if (doPai is { } p)
        {
            categorias[Bebidas] = p;
        }

        var alvo = RegrasDeMargem.Resolver(doProduto, Drinques, categorias, Pais, daCasa);

        return alvo.Percentual == (doProduto ?? daSub ?? doPai ?? daCasa) && alvo switch
        {
            { Origem: OrigemDoAlvo.Produto } => doProduto is not null && alvo.CategoriaId is null,
            { Origem: OrigemDoAlvo.Categoria } => doProduto is null && alvo.CategoriaId == (daSub is null ? Bebidas : Drinques),
            _ => (doProduto ?? daSub ?? doPai) is null && alvo.CategoriaId is null,
        };
    }

    /// <summary>An incomplete cost never becomes a margin; with a complete one, "below" is exactly the margin on the screen under the target.</summary>
    [Property]
    public bool A_margin_exists_only_with_a_complete_cost_and_a_price(uint preco, uint valorDoLimao, bool temCachaca, byte alvo)
    {
        var consumos = new Dictionary<Guid, decimal> { [Limao] = 2, [Cachaca] = 50 };
        var estoque = new Dictionary<Guid, EstoqueDoInsumo>
        {
            [Limao] = new(true, 10, valorDoLimao % 100_000, 0),
            [Cachaca] = new(true, temCachaca ? 1000 : 0, temCachaca ? 4000 : 0, 0),
        };
        var centavos = preco % 100_000L;

        var a = RegrasDeMargem.Avaliar(centavos, consumos, estoque, alvo % 100);

        return a.Situacao switch
        {
            SituacaoDaMargem.CustoIncompleto => !temCachaca && a.Margem is null && a.MaisPesa is null,
            SituacaoDaMargem.SemPreco => centavos == 0 && a.Margem is null,
            SituacaoDaMargem.Abaixo => temCachaca && a.Margem < alvo % 100,
            SituacaoDaMargem.NoAlvo => temCachaca && a.Margem >= alvo % 100,
            _ => false,
        };
    }

    [Fact]
    public void A_product_shown_at_its_target_is_not_below_it()
    {
        var consumos = new Dictionary<Guid, decimal> { [Limao] = 1 };
        AvaliacaoDaMargem Com(long custo) => RegrasDeMargem.Avaliar(1000, consumos, new Dictionary<Guid, EstoqueDoInsumo> { [Limao] = new(true, 1, custo, 0) }, 30);

        Assert.Equal((SituacaoDaMargem.NoAlvo, 30.0m), (Com(700).Situacao, Com(700).Margem!.Value));
        Assert.Equal((SituacaoDaMargem.Abaixo, 29.9m), (Com(701).Situacao, Com(701).Margem!.Value));
        // Sold below cost: the margin is negative, not hidden.
        Assert.Equal((SituacaoDaMargem.Abaixo, -20.0m), (Com(1200).Situacao, Com(1200).Margem!.Value));
    }

    [Fact]
    public void The_item_that_weighs_most_is_the_dearest_in_the_portion_and_a_tie_does_not_flicker()
    {
        var consumos = new Dictionary<Guid, decimal> { [Cachaca] = 50, [Limao] = 1 };
        InsumoQueMaisPesa? Pesa(long doLimao, bool controla = true) =>
            RegrasDeMargem.Avaliar(1000, consumos, new Dictionary<Guid, EstoqueDoInsumo> { [Cachaca] = new(controla, 1000, 4000, 0), [Limao] = new(controla, 1, doLimao, 0) }, 30).MaisPesa;

        Assert.Equal(new InsumoQueMaisPesa(Cachaca, 200), Pesa(80));
        Assert.Equal(new InsumoQueMaisPesa(Limao, 300), Pesa(300));
        Assert.Equal(new InsumoQueMaisPesa(Limao, 200), Pesa(200));
        // Items without stock control cost nothing: none weighs.
        Assert.Null(Pesa(300, controla: false));
    }

    [Fact]
    public void No_recipe_is_said_as_such()
    {
        var vazio = new Dictionary<Guid, EstoqueDoInsumo>();
        Assert.Equal(new AvaliacaoDaMargem(SituacaoDaMargem.SemFicha, null, null, null), RegrasDeMargem.Avaliar(1000, null, vazio, 30));
        Assert.Equal(SituacaoDaMargem.CustoIncompleto, RegrasDeMargem.Avaliar(1000, new Dictionary<Guid, decimal> { [Limao] = 1 }, vazio, 30).Situacao);
    }

    [Theory]
    [InlineData(1030, 3, false)] // exactly the limit is still small
    [InlineData(1031, 3, true)]
    [InlineData(970, 3, false)]
    [InlineData(969, 3, true)]
    [InlineData(1002, 0, true)]
    [InlineData(1000, 0, false)]
    public void The_cost_of_an_item_moved_only_beyond_the_limit_up_or_down(long valor, int limite, bool mudou) =>
        Assert.Equal(mudou, RegrasDeMargem.CustoMudou(10m, new EstoqueDoInsumo(true, 100, valor, 0), limite));

    [Fact]
    public void Rounding_to_the_cent_is_not_a_price_and_an_unknown_cost_says_nothing()
    {
        // 3 g at 0.5 cent are worth 1.5 cents, kept as 2: a third dearer on paper only.
        Assert.False(RegrasDeMargem.CustoMudou(0.5m, new EstoqueDoInsumo(true, 3, 2, 0), 3));
        Assert.True(RegrasDeMargem.CustoMudou(0.5m, new EstoqueDoInsumo(true, 3, 3, 0), 3));
        Assert.False(RegrasDeMargem.CustoMudou(0.5m, new EstoqueDoInsumo(true, 0, 0, 0), 3));
        Assert.False(RegrasDeMargem.CustoMudou(null, new EstoqueDoInsumo(true, 0, 0, 0), 3));
        Assert.True(RegrasDeMargem.CustoMudou(null, new EstoqueDoInsumo(true, 1, 1, 0), 3));
        // An item that stopped being counted costs nothing; one that costs nothing already did not move.
        Assert.True(RegrasDeMargem.CustoMudou(5m, new EstoqueDoInsumo(false, 0, 0, 0), 3));
        Assert.False(RegrasDeMargem.CustoMudou(0m, new EstoqueDoInsumo(false, 0, 0, 0), 3));
        Assert.True(RegrasDeMargem.CustoMudou(0m, new EstoqueDoInsumo(true, 10, 50, 0), 3));
    }

    [Theory]
    [InlineData(SituacaoDaMargem.Abaixo, true, true)]
    [InlineData(SituacaoDaMargem.NoAlvo, false, false)]
    [InlineData(SituacaoDaMargem.SemFicha, false, false)]
    [InlineData(SituacaoDaMargem.SemPreco, false, false)]
    [InlineData(SituacaoDaMargem.CustoIncompleto, true, false)]
    public void An_unknown_cost_neither_opens_nor_closes_a_fall(SituacaoDaMargem agora, bool seEstava, bool seNaoEstava) =>
        Assert.Equal((seEstava, seNaoEstava), (RegrasDeMargem.EmQueda(true, agora), RegrasDeMargem.EmQueda(false, agora)));

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(99, true)]
    [InlineData(100, false)]
    public void A_target_goes_from_zero_to_ninety_nine(int percentual, bool valido) => Assert.Equal(valido, RegrasDeMargem.AlvoValido(percentual));

    /// <summary>A third of the time there is no target at that level.</summary>
    private static int? Alvo(byte n) => n % 3 == 0 ? null : n % 100;
}
