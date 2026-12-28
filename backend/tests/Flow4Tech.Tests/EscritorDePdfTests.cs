using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Flow4Tech.Compras.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel.Exportacao;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>Reads back what a PDF of <see cref="EscritorDePdf"/> says, by the rules of the format and with the Windows-1252 of the platform, not the table of the writer.</summary>
internal static partial class LeitorDePdf
{
    /// <summary>The texts of each page, in the order they were written.</summary>
    public static List<List<string>> Paginas(byte[] arquivo)
    {
        var bruto = Conferir(arquivo);
        var windows = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        return [.. Conteudo().Matches(bruto).Select(p => Escrito().Matches(p.Groups[2].Value).Select(t => windows.GetString(Encoding.Latin1.GetBytes(Escape().Replace(t.Groups[1].Value, "$1")))).ToList())];
    }

    /// <summary>What a strict reader needs: the table points to each object and each content has the length it declares.</summary>
    private static string Conferir(byte[] arquivo)
    {
        var bruto = Encoding.Latin1.GetString(arquivo);
        Assert.StartsWith("%PDF-1.4\n", bruto, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", bruto, StringComparison.Ordinal);
        var tabela = int.Parse(Inicio().Match(bruto).Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.Equal("xref", bruto[tabela..(tabela + 4)]);
        var posicoes = Posicao().Matches(bruto[tabela..]).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        for (var i = 0; i < posicoes.Count; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj\n", bruto[posicoes[i]..], StringComparison.Ordinal);
        }

        Assert.All(Conteudo().Matches(bruto), p => Assert.Equal(int.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture), p.Groups[2].Length));
        return bruto;
    }

    [GeneratedRegex(@"/Length (\d+) >>\nstream\n(.*?)endstream\nendobj", RegexOptions.Singleline)]
    private static partial Regex Conteudo();

    [GeneratedRegex(@"\(((?:\\.|[^\\()])*)\) Tj")]
    private static partial Regex Escrito();

    [GeneratedRegex(@"\\(.)")]
    private static partial Regex Escape();

    [GeneratedRegex(@"startxref\n(\d+)\n")]
    private static partial Regex Inicio();

    [GeneratedRegex(@"(\d{10}) 00000 n ")]
    private static partial Regex Posicao();
}

/// <summary>F4-0369: the PDF writer and the order to the supplier made with it.</summary>
public sealed class EscritorDePdfTests
{
    private static string Escrever(string texto)
    {
        var pdf = new EscritorDePdf("Teste");
        pdf.Texto(10, 10, texto, 11);
        return Assert.Single(Assert.Single(LeitorDePdf.Paginas(pdf.Gerar())));
    }

    [Theory]
    [InlineData("Açúcar, limão e pão: 3 × R$ 1,50 (à vista) \\ € “ok” – ÇÃÕ", "Açúcar, limão e pão: 3 × R$ 1,50 (à vista) \\ € “ok” – ÇÃÕ")]
    [InlineData("Acu\u0301car", "Acúcar")] // the accent typed apart
    [InlineData("Dvořák 🍋 日", "Dvorák ? ?")] // outside the font
    [InlineData("a\tb\0c", "a b c")]
    public void The_text_comes_back_as_it_was_written_with_accents(string texto, string esperado) =>
        Assert.Equal(esperado, Escrever(texto));

    [Property(MaxTest = 500)]
    public bool Any_text_makes_a_file_that_opens(string? texto) => Escrever(texto ?? "").Length <= (texto ?? "").Length;

    [Property(MaxTest = 500)]
    public bool Broken_lines_fit_and_lose_nothing_but_spaces(FsCheck.NonNull<string> texto, byte largura)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var cabe = 20.0 + largura;
        var linhas = EscritorDePdf.Quebrar(texto.Get, cabe, 11);
        return linhas.All(l => EscritorDePdf.Medir(l, 11) <= cabe)
            && SemEspacos(string.Concat(linhas)) == SemEspacos(string.Concat(texto.Get.ReplaceLineEndings("\n").Split('\n').Select(Escrever)));

        static string SemEspacos(string t) => t.Replace(" ", "", StringComparison.Ordinal);
    }

    [Fact]
    public void Lines_break_between_words_and_where_the_text_does() =>
        Assert.Equal(["Entregar pela", "porta dos fundos", "", "Obrigado"], EscritorDePdf.Quebrar("Entregar pela porta dos fundos\r\n\nObrigado", 90, 11));

    private static readonly Guid Fornecedor = Guid.NewGuid();

    private static ComprasComNomes Pedido(int itens, bool vePrecos, string? observacao = null)
    {
        var insumos = Enumerable.Range(1, itens).Select(n => new InsumoDoCatalogo(Guid.NewGuid(), $"Insumo {n:000} de açaí com nome comprido o bastante para ocupar duas linhas", "un", true, true, [])).ToList();
        var linhas = insumos.Select((i, n) => new LinhaDaCompra(n + 1, i.Id, 2, "Fardo", 24, n == 0 ? 0 : 1000, null)).ToList();
        var compra = new CompraRegistrada(Guid.NewGuid(), 131, Guid.NewGuid(), Fornecedor, Compra.Agendada, Compra.Rascunho, Guid.NewGuid(), Guid.NewGuid(), default, linhas) { Pedido = EstadoDoPedido.Rascunho, Observacao = observacao };
        return new ComprasComNomes([compra], new Dictionary<Guid, string> { [Fornecedor] = "Alvorada" }, insumos.ToDictionary(i => i.Id), vePrecos);
    }

    [Fact]
    public void A_long_order_goes_on_in_other_pages_with_the_heading_repeated_and_no_item_lost()
    {
        var arquivo = PdfDoPedido.Gerar(Pedido(100, vePrecos: true, "Obrigado"), "Bar", "Centro", TimeZoneInfo.Utc);
        var paginas = LeitorDePdf.Paginas(arquivo);

        Assert.True(paginas.Count > 2);
        Assert.All(paginas, (p, n) =>
        {
            Assert.Contains("Quantidade", p);
            Assert.Equal(["Pedido #131", $"Página {n + 1} de {paginas.Count}"], p[^2..]);
        });
        var tudo = paginas.SelectMany(p => p).ToList();
        Assert.Equal(Enumerable.Range(1, 100).Select(n => $"Insumo {n:000}"), tudo.Where(t => t.StartsWith("Insumo", StringComparison.Ordinal)).Select(t => t[..10]));
        Assert.Equal(100, tudo.Count(t => t == "2 × Fardo (24 un)"));
        Assert.Contains("Total: R$\u00A0990,00, fora os itens a combinar", tudo);
        Assert.Contains("Obrigado", paginas[^1]);
    }

    [Fact]
    public void Without_prices_no_value_is_written_anywhere()
    {
        var arquivo = PdfDoPedido.Gerar(Pedido(3, vePrecos: false), "Bar", "Bar", TimeZoneInfo.Utc);
        var tudo = Assert.Single(LeitorDePdf.Paginas(arquivo));

        Assert.Equal(["Bar", "Pedido #131", "Fornecedor: Alvorada", "Entrega prevista: a combinar", "Item", "Quantidade"], tudo[..6]);
        Assert.DoesNotContain(tudo, t => t.Contains("R$", StringComparison.Ordinal) || t is "Valor" or "a combinar" || t.StartsWith("Total", StringComparison.Ordinal));
    }
}
