using Flow4Tech.Compras.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0209: the pure rules of the stock sheet (supplies, suppliers, opening balances). Every problem is reported with its line and column.</summary>
public sealed class ImportacaoDeEstoqueRulesTests
{
    private const string Cab = "tipo;nome;categoria;unidade;codigo_de_barras;cnpj;contato;telefone;email;quantidade;medida;valor_total";

    private static IReadOnlyList<LinhaDeTexto> Linhas(params string[] csv) =>
        [.. csv.Select((l, i) => new LinhaDeTexto(i + 1, l.Split(';')))];

    [Fact]
    public void The_template_example_is_a_valid_sheet()
    {
        var linhas = ModeloDaImportacaoDeEstoque.ExemploCsv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var leitura = RegrasDaImportacaoDeEstoque.Ler(Linhas(linhas));

        Assert.Empty(leitura.Erros);
        Assert.NotEmpty(leitura.Insumos);
        Assert.NotEmpty(leitura.Fornecedores);
        Assert.NotEmpty(leitura.Saldos);
    }

    [Fact]
    public void Rows_of_the_three_kinds_are_read_with_exact_amounts()
    {
        var leitura = RegrasDaImportacaoDeEstoque.Ler(Linhas(
            Cab,
            "insumo;Farinha de trigo;Mercearia;g;;;;;;;;",
            "fornecedor;Alvorada;;;;11.222.333/0001-81;Rui;;;;;",
            "saldo;Farinha de trigo;;;;;;;;2,5;kg;12,90"));

        Assert.Empty(leitura.Erros);
        Assert.Equal(new InsumoDaPlanilha(2, "Farinha de trigo", "Mercearia", "g", null), Assert.Single(leitura.Insumos));
        Assert.Equal(("Alvorada", "11222333000181", "Rui"), (leitura.Fornecedores[0].Nome, leitura.Fornecedores[0].Cnpj, leitura.Fornecedores[0].Contato));
        Assert.Equal(new SaldoDaPlanilha(4, "Farinha de trigo", 2.5m, "kg", 1290), Assert.Single(leitura.Saldos));
    }

    [Theory]
    [InlineData("12,90", 1290)]
    [InlineData("12.9", 1290)]
    [InlineData("R$ 10", 1000)]
    [InlineData("0", 0)]
    public void Money_is_integer_cents_never_a_float(string texto, long centavos) => Assert.Equal(centavos, RegrasDaImportacaoDeEstoque.Reais(texto));

    [Theory]
    [InlineData("1,234")]
    [InlineData("-1")]
    [InlineData("1,")]
    [InlineData("abc")]
    [InlineData("99999999999999")]
    public void Bad_money_is_refused(string texto) => Assert.Null(RegrasDaImportacaoDeEstoque.Reais(texto));

    [Theory]
    [InlineData("2,5", 2.5)]
    [InlineData("2.5", 2.5)]
    [InlineData("1500", 1500)]
    [InlineData("0,001", 0.001)]
    public void A_quantity_has_up_to_three_decimals(string texto, double esperado) => Assert.Equal((decimal)esperado, RegrasDaImportacaoDeEstoque.Quantidade(texto));

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    [InlineData("1,2345")]
    [InlineData("1.500")] // a dot with three digits could be a thousand separator: ambiguous, refused
    [InlineData("1.500,5")]
    [InlineData("1000001")]
    [InlineData("")]
    public void A_bad_or_ambiguous_quantity_is_refused(string texto) => Assert.Null(RegrasDaImportacaoDeEstoque.Quantidade(texto));

    [Fact]
    public void Every_wrong_row_is_reported_with_line_and_column_and_the_sheet_is_refused()
    {
        var leitura = RegrasDaImportacaoDeEstoque.Ler(Linhas(
            Cab,
            "insumo;A;Mercearia;g;;;;;;;;",
            "insumo;Sal;;kg;;;;;;;;",
            "insumo;Gelo;Gelados;un;123;;;;;;;",
            "fornecedor;Alvorada;;;;11222333000182;;;;;;",
            "saldo;Sal;;;;;;;;0;;",
            "saldo;Pimenta;;;;;;;;1;;x",
            "extra;X;;;;;;;;;;"));

        Assert.Equal(
            [(2, "nome"), (3, "categoria"), (3, "unidade"), (4, "codigo_de_barras"), (5, "cnpj"), (6, "quantidade"), (7, "valor_total"), (8, "tipo")],
            leitura.Erros.Select(e => (e.Linha, e.Coluna)).Order());
        Assert.All(leitura.Erros, e => Assert.False(string.IsNullOrWhiteSpace(e.Mensagem)));
    }

    [Fact]
    public void A_name_twice_in_the_sheet_is_refused_ignoring_case_and_accents()
    {
        var leitura = RegrasDaImportacaoDeEstoque.Ler(Linhas(
            Cab,
            "insumo;Limão;Hortifruti;un;;;;;;;;",
            "insumo;LIMAO;Hortifruti;un;;;;;;;;",
            "saldo;limao;;;;;;;;1;;",
            "saldo;Limão;;;;;;;;2;;"));

        Assert.Equal([(3, "nome"), (5, "nome")], leitura.Erros.Select(e => (e.Linha, e.Coluna)));
    }

    [Fact]
    public void Header_problems_are_reported_on_the_header_line()
    {
        var desconhecida = RegrasDaImportacaoDeEstoque.Ler(Linhas("tipo;nome;preco", "insumo;Sal;1"));
        var faltando = RegrasDaImportacaoDeEstoque.Ler(Linhas("tipo;categoria"));
        var vazia = RegrasDaImportacaoDeEstoque.Ler([]);

        Assert.Equal([(1, "preco")], desconhecida.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.Equal([(1, "nome")], faltando.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.Equal(1, Assert.Single(vazia.Erros).Linha);
    }

    [Fact]
    public void Column_titles_ignore_case_accents_and_a_missing_optional_column_is_fine()
    {
        var leitura = RegrasDaImportacaoDeEstoque.Ler(Linhas("TIPO;Nome;Categoria;Unidade", "Insumo;Limão;Hortifruti;UN"));

        Assert.Empty(leitura.Erros);
        Assert.Equal(("Limão", "un"), (leitura.Insumos[0].Nome, leitura.Insumos[0].Unidade));
    }
}
