using Flow4Tech.Cozinha.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0331: the paper of the kitchen, in fixed-width lines (32 columns at 58 mm, 48 at 80 mm).</summary>
public sealed class ImpressaoRulesTests
{
    private static readonly DateTime As = new(2026, 12, 26, 19, 42, 0, DateTimeKind.Unspecified);

    private static Papel Papel(params ItemDoPapel[] itens) => new(TipoDePapel.Pedido, 12, "Aniversario da Bia", "7", "Rafael", As, "Cozinha", itens);

    private static string Compacto(string texto) => new([.. texto.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c))]);

    [Fact]
    public void The_paper_says_who_where_when_and_each_item_with_its_options_and_note()
    {
        var linhas = RegrasDeImpressao.Linhas(Papel(new("Picanha", 2, ["Ao ponto"], "sem sal", 3), new("Farofa", 1, [], null, null)), 80);

        Assert.Equal(
            ["!COZINHA", "!Comanda #12", "!Mesa 7", "!Aniversario da Bia", " Garçom: Rafael", " Enviado às 19:42 de 26/12", " " + new string('-', 48), "!2x Picanha", "!+ Ao ponto", "!* sem sal", " Assento 3", " " + new string('-', 48), "!1x Farofa", " " + new string('-', 48)],
            RegrasDeImpressao.Guardar(linhas).Split('\n'));
    }

    [Fact]
    public void A_name_that_only_repeats_the_table_or_the_number_is_not_printed_twice()
    {
        var item = new ItemDoPapel("Farofa", 1, [], null, null);
        Assert.Single(RegrasDeImpressao.Linhas(Papel(item) with { ComandaIdentificacao = "7" }, 58), l => l.Texto.Contains('7', StringComparison.Ordinal));
        Assert.Single(RegrasDeImpressao.Linhas(Papel(item) with { ComandaIdentificacao = "Comanda 12", Mesa = null }, 58), l => l.Texto.StartsWith("Comanda", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(TipoDePapel.Cancelamento, "CANCELADO")]
    [InlineData(TipoDePapel.Reenvio, "REENVIO")]
    [InlineData(TipoDePapel.Pedido, "COZINHA")]
    public void What_is_not_a_plain_order_says_so_on_top(TipoDePapel tipo, string primeira) =>
        Assert.Equal(new LinhaDoPapel(primeira, true), RegrasDeImpressao.Linhas(Papel(new ItemDoPapel("Farofa", 1, [], null, null)) with { Tipo = tipo }, 58)[0]);

    [Fact]
    public void A_long_text_goes_on_in_the_next_line_at_a_space()
    {
        var linhas = RegrasDeImpressao.Linhas(Papel(new ItemDoPapel("File a parmegiana da casa", 1, [], null, null)), 58);

        Assert.Equal(["1x File a", "  parmegiana da", "  casa"], linhas.Where(l => l.Grande).Skip(4 + 1).Select(l => l.Texto));
    }

    /// <summary>No line passes the paper (a large one takes two columns per letter), and every letter of every item is there, in order.</summary>
    [Property(MaxTest = 300)]
    public bool No_line_passes_the_paper_and_nothing_of_an_item_is_left_out(bool largo, string?[] nomes, string?[] opcoes, string? observacao, byte quantidade)
    {
        var itens = nomes.Select(n => new ItemDoPapel(n ?? string.Empty, 1 + quantidade, [.. opcoes.Select(o => o ?? string.Empty)], observacao, null)).ToArray();
        var milimetros = largo ? 80 : 58;
        var linhas = RegrasDeImpressao.Linhas(Papel(itens), milimetros);

        var esperado = string.Concat(itens.Select(i => $"{i.Quantidade}x{i.Nome}" + string.Concat(i.Opcoes.Select(o => "+" + o)) + (string.IsNullOrWhiteSpace(i.Observacao) ? string.Empty : "*" + i.Observacao)));
        var escrito = string.Concat(linhas.SkipWhile(l => l.Texto[0] != '-').Where(l => l.Grande).Select(l => l.Texto));
        return linhas.All(l => l.Texto.Length * (l.Grande ? 2 : 1) <= RegrasDeImpressao.Colunas(milimetros))
            && Compacto(escrito) == Compacto(esperado)
            && RegrasDeImpressao.Ler(RegrasDeImpressao.Guardar(linhas), 1).SequenceEqual(linhas)
            && RegrasDeImpressao.Ler(RegrasDeImpressao.Guardar(linhas), 2)[0].Texto == RegrasDeImpressao.SegundaVia;
    }

    [Fact]
    public void A_printer_with_no_station_serves_all_of_them_and_one_switched_off_serves_none()
    {
        var (bar, copa) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var todas = new Impressora(Guid.CreateVersion7(), "Balcao", 80, true, new HashSet<Guid>());
        var soBar = todas with { Pracas = new HashSet<Guid> { bar } };

        Assert.True(todas.Atende(bar) && todas.Atende(null) && soBar.Atende(bar));
        Assert.False(soBar.Atende(copa) || soBar.Atende(null) || (soBar with { Ativa = false }).Atende(bar));
    }
}
