using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Financeiro.Application;

namespace Flow4Tech.Tests;

/// <summary>F4-0235: the pure rules shared by the imports of customers, open commissions and open bills (header with the old system's names, money in cents, dates, keys).</summary>
public sealed class ImportacaoDeCadastrosRulesTests
{
    private static readonly string[] CabecalhoDeNome = ["nome"];

    private static IReadOnlyList<LinhaDeCadastro> Linhas(params string[] csv) => [.. csv.Select((l, i) => new LinhaDeCadastro(i + 1, l.Split(';')))];

    private static (IReadOnlyList<CelulasDaLinha> Linhas, IReadOnlyList<ErroDeImportacao> Erros) Ler(params string[] csv) =>
        PlanilhaDeCadastro.Ler(Linhas(csv), ModeloDaImportacaoDeClientes.Colunas, ["nome"], ModeloDaImportacaoDeClientes.Apelidos);

    [Theory]
    [InlineData("12,90", 1290L)]
    [InlineData("12.9", 1290L)]
    [InlineData("R$ 10", 1000L)]
    [InlineData("0,05", 5L)]
    [InlineData("1000000,00", 100_000_000L)]
    public void Money_is_read_as_exact_cents(string texto, long centavos) => Assert.Equal(centavos, PlanilhaDeCadastro.Reais(texto));

    [Theory]
    [InlineData("")]
    [InlineData("1.250,00")]
    [InlineData("12,345")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("1000000,01")]
    [InlineData("12,")]
    public void Anything_that_is_not_money_is_refused(string texto) => Assert.Null(PlanilhaDeCadastro.Reais(texto));

    [Fact]
    public void Dates_are_day_month_year_or_iso_and_nothing_else()
    {
        Assert.Equal(new DateOnly(2026, 11, 15), PlanilhaDeCadastro.Data("15/11/2026"));
        Assert.Equal(new DateOnly(2026, 11, 15), PlanilhaDeCadastro.Data("2026-11-15"));
        Assert.Null(PlanilhaDeCadastro.Data("11/15/2026"));
        Assert.Null(PlanilhaDeCadastro.Data("amanhã"));
    }

    [Fact]
    public void Keys_ignore_case_accents_and_spacing()
    {
        Assert.Equal(PlanilhaDeCadastro.Chave("  João   da Silva "), PlanilhaDeCadastro.Chave("JOAO DA SILVA"));
        Assert.True(PlanilhaDeCadastro.Afirmativo(" Sim "));
        Assert.False(PlanilhaDeCadastro.Afirmativo("não"));
    }

    [Fact]
    public void The_header_accepts_the_names_the_old_system_uses_in_any_order_and_rejects_unknown_ones()
    {
        var (linhas, erros) = Ler("CPF;Cliente;Celular;LGPD", "123;Ana;456;sim");
        Assert.Empty(erros);
        Assert.Equal(("Ana", "456", "123", "sim"), (linhas[0].Valor("nome"), linhas[0].Valor("telefone"), linhas[0].Valor("documento"), linhas[0].Valor("consentimento")));

        var (_, desconhecida) = Ler("nome;apelido", "Ana;x");
        Assert.Contains(desconhecida, e => e.Linha == 1 && e.Coluna == "apelido");
        var (_, semObrigatoria) = Ler("telefone", "1");
        Assert.Contains(semObrigatoria, e => e.Coluna == "nome");
        var (_, repetida) = Ler("nome;Nome", "a;b");
        Assert.Contains(repetida, e => e.Mensagem == "Coluna repetida.");
    }

    [Fact]
    public void An_echoed_header_cell_has_no_control_characters_and_is_short()
    {
        var (_, erros) = Ler("nome;" + new string('x', 100) + "\u0007");
        var eco = Assert.Single(erros).Coluna;
        Assert.Equal(40, eco.Length);
        Assert.DoesNotContain(eco, char.IsControl);
    }

    [Fact]
    public void An_empty_sheet_and_one_over_the_row_limit_are_refused()
    {
        Assert.Equal("A planilha está vazia.", Assert.Single(Ler(";;", string.Empty).Erros).Mensagem);
        var muitas = CabecalhoDeNome.Concat(Enumerable.Repeat("Ana", PlanilhaDeCadastro.LinhasMaximas + 1)).ToArray();
        Assert.Contains("limite", Assert.Single(Ler(muitas).Erros).Mensagem, StringComparison.Ordinal);
        Assert.Empty(Ler(muitas[..^1]).Erros);
    }

    [Fact]
    public void The_templates_of_the_three_kinds_start_with_their_own_columns()
    {
        Assert.StartsWith(string.Join(';', ModeloDaImportacaoDeClientes.Colunas), ModeloDaImportacaoDeClientes.ExemploCsv, StringComparison.Ordinal);
        Assert.StartsWith(string.Join(';', ModeloDaImportacaoDeComissoes.Colunas), ModeloDaImportacaoDeComissoes.ExemploCsv, StringComparison.Ordinal);
        Assert.StartsWith(string.Join(';', ModeloDaImportacaoDeContas.Colunas), ModeloDaImportacaoDeContas.ExemploCsv, StringComparison.Ordinal);
    }
}
