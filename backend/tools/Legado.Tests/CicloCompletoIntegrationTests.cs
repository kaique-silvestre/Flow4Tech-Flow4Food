using System.Net;
using Flow4Tech.Isolation.Tests;

namespace Flow4Tech.Legado.Tests;

/// <summary>The whole cycle: synthetic old database, extractor, the product's own importers through their authenticated routes, reconciliation.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class CicloCompletoIntegrationTests(PostgresFixture postgres)
{
    private static readonly (string Prefixo, string Rota, bool ComId)[] Ordem =
    [
        ("01-cardapio", "/cardapio/importacao", true),
        ("02-estoque", "/estoque/importacao", false),
        ("03-fichas", "/estoque/fichas/importacao", true),
        ("04-comissoes", "/equipe/comissoes/importacao", true),
        ("05-contas-a-pagar", "/financeiro/contas-a-pagar/importacao", true),
        ("06-historico", "/relatorios/historico-legado/importacao", true),
    ];

    /// <summary>What a person does with the extraction: load each sheet in order; the staff step (collaborators with a linked account) comes before the commissions.</summary>
    private static async Task<List<(string Arquivo, HttpStatusCode Status, string Corpo)>> CarregarAsync(NovoSistema novo, PastaTemporaria pasta, bool criarEquipe)
    {
        var respostas = new List<(string, HttpStatusCode, string)>();
        foreach (var (prefixo, rota, comId) in Ordem)
        {
            if (prefixo == "04-comissoes" && criarEquipe)
            {
                foreach (var nome in Nomes(pasta, "04-comissoes-001.csv"))
                {
                    await novo.CriarColaboradorAsync(nome);
                }
            }

            foreach (var arquivo in pasta.Arquivos("extracao").Where(a => Path.GetFileName(a).StartsWith(prefixo + "-", StringComparison.Ordinal)).OrderBy(a => a, StringComparer.Ordinal))
            {
                var (status, corpo) = await novo.ImportarAsync(rota, await File.ReadAllTextAsync(arquivo), comId);
                respostas.Add((Path.GetFileName(arquivo), status, corpo));
            }
        }

        return respostas;
    }

    private static List<string> Nomes(PastaTemporaria pasta, string arquivo) =>
        [.. pasta.Ler("extracao", arquivo).Split('\n').Skip(1).Where(l => l.Length > 0).Select(l => l.Split(';')[0]).Distinct(StringComparer.Ordinal)];

    private async Task<(AntigoSintetico Antigo, NovoSistema Novo, PastaTemporaria Pasta)> PrepararAsync()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var novo = await NovoSistema.CriarAsync(postgres);
        var pasta = new PastaTemporaria();
        var extracao = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), false, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.True(extracao.Codigo == 0, extracao.Erro + extracao.Saida);
        return (antigo, novo, pasta);
    }

    private static Task<Execucao> ConferirAsync(AntigoSintetico antigo, NovoSistema novo, PastaTemporaria pasta, string saida, string extracao = "extracao", params string[] extras) =>
        Execucao.RodarAsync(Execucao.Conferir(pasta.Em(extracao), pasta.Em(saida), NovoSistema.Organizacao, NovoSistema.Unidade, antigo.Banco, extras), Execucao.Ambiente(antigo.DonoUrl, novo.UrlDoApp));

    [Fact]
    public async Task The_sheets_load_through_the_importers_and_the_reconciliation_closes_with_zero_difference_twice()
    {
        var (antigo, novo, pasta) = await PrepararAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;

        var primeira = await CarregarAsync(novo, pasta, true);
        foreach (var (arquivo, status, corpo) in primeira)
        {
            Assert.True(status is HttpStatusCode.Created or HttpStatusCode.OK, $"{arquivo}: {(int)status} {corpo}");
        }

        var conferencia = await ConferirAsync(antigo, novo, pasta, "conferencia-1");
        Assert.True(conferencia.Codigo == 0, conferencia.Saida + conferencia.Erro);
        var divergencias = pasta.Ler("conferencia-1", "divergencias.csv");
        Assert.Single(divergencias.Split((char)10, StringSplitOptions.RemoveEmptyEntries)); // header only
        var contagens = new[] { "categorias", "produtos", "insumos", "fornecedores", "estoque_saldos", "fichas", "comissoes_lancamentos", "contas_pagar", "relatorio_legado_dias" };
        var antes = new List<long>();
        foreach (var tabela in contagens)
        {
            antes.Add(await novo.ContarAsync(tabela));
        }

        Assert.All(antes.Take(5), n => Assert.True(n > 0));

        // The second turn of the whole cycle: nothing is duplicated and everything still closes.
        var segundaExtracao = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), false, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(0, segundaExtracao.Codigo);
        var segunda = await CarregarAsync(novo, pasta, false);
        foreach (var (arquivo, status, corpo) in segunda)
        {
            Assert.True(status is HttpStatusCode.OK or HttpStatusCode.Created, $"{arquivo}: {(int)status} {corpo}");
        }

        var depois = new List<long>();
        foreach (var tabela in contagens)
        {
            depois.Add(await novo.ContarAsync(tabela));
        }

        Assert.Equal(antes, depois);
        var segundaConferencia = await ConferirAsync(antigo, novo, pasta, "conferencia-2");
        Assert.True(segundaConferencia.Codigo == 0, segundaConferencia.Saida + segundaConferencia.Erro);
    }

    [Fact]
    public async Task A_planted_divergence_shows_up_with_its_cause_and_the_exit_code_says_so()
    {
        var (antigo, novo, pasta) = await PrepararAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;
        foreach (var (arquivo, status, corpo) in await CarregarAsync(novo, pasta, true))
        {
            Assert.True(status is HttpStatusCode.Created or HttpStatusCode.OK, $"{arquivo}: {(int)status} {corpo}");
        }

        await novo.AlterarPorForaAsync("UPDATE estoque_saldos SET valor_centavos = valor_centavos + 1 WHERE insumo_id = (SELECT id FROM insumos WHERE nome = 'Açúcar')");
        await novo.AlterarPorForaAsync("UPDATE produtos SET preco_centavos = preco_centavos + 1 WHERE codigo = 'L203'");
        await novo.AlterarPorForaAsync("UPDATE estoque_saldos SET quantidade = quantidade + 1 WHERE insumo_id = (SELECT id FROM insumos WHERE nome = 'Farinha de trigo')");
        await novo.AlterarPorForaAsync("DELETE FROM relatorio_legado_linhas WHERE dia = (SELECT min(dia) FROM relatorio_legado_dias)");
        await novo.AlterarPorForaAsync("DELETE FROM relatorio_legado_dias WHERE dia = (SELECT min(dia) FROM relatorio_legado_dias)");

        var conferencia = await ConferirAsync(antigo, novo, pasta, "conferencia");
        Assert.Equal(1, conferencia.Codigo);
        var divergencias = pasta.Ler("conferencia", "divergencias.csv");
        Assert.Contains("L203", divergencias, StringComparison.Ordinal);
        Assert.Contains("valor-diferente", divergencias, StringComparison.Ordinal);
        Assert.Contains("Farinha de trigo", divergencias, StringComparison.Ordinal);
        Assert.Contains("falta-no-novo", divergencias, StringComparison.Ordinal);
        Assert.Contains("Açúcar", divergencias, StringComparison.Ordinal); // a wrong cent is still a divergence: the declared value is expected exactly
        Assert.Contains("DIVERGÊNCIA", conferencia.Saida, StringComparison.Ordinal);
    }

    private static string InserirProduto(string codigo, string nome, int centavos) =>
        $"INSERT INTO produtos (id, organizacao_id, categoria_id, codigo, nome, preco_centavos, criado_em, atualizado_em) SELECT gen_random_uuid(), organizacao_id, categoria_id, '{codigo}', '{nome}', {centavos}, now(), now() FROM produtos WHERE codigo = 'L203'";

    private async Task<(AntigoSintetico Antigo, NovoSistema Novo, PastaTemporaria Pasta)> CarregadoAsync()
    {
        var (antigo, novo, pasta) = await PrepararAsync();
        foreach (var (arquivo, status, corpo) in await CarregarAsync(novo, pasta, true))
        {
            Assert.True(status is HttpStatusCode.Created or HttpStatusCode.OK, $"{arquivo}: {(int)status} {corpo}");
        }

        return (antigo, novo, pasta);
    }

    [Fact]
    public async Task An_item_typed_by_hand_is_not_closed_until_the_operator_confirms_it_and_a_wrong_value_is_a_divergence()
    {
        var (antigo, novo, pasta) = await CarregadoAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;

        await novo.AlterarPorForaAsync(InserirProduto("MANUAL1", "Suco", 500)); // old: no price, nothing to compare with
        var aberta = await ConferirAsync(antigo, novo, pasta, "conf-a");
        Assert.Equal(3, aberta.Codigo);
        Assert.Contains("A CONFIRMAR", aberta.Saida, StringComparison.Ordinal);
        Assert.Contains("Suco", aberta.Saida, StringComparison.Ordinal);
        Assert.DoesNotContain("fechou com diferença zero", aberta.Saida, StringComparison.OrdinalIgnoreCase);

        var arquivo = pasta.Em("confirmadas.csv");
        await File.WriteAllTextAsync(arquivo, "entidade;item\r\nproduto;Suco\r\n");
        var confirmada = await ConferirAsync(antigo, novo, pasta, "conf-b", "extracao", "--confirmadas", arquivo);
        Assert.True(confirmada.Codigo == 0, confirmada.Saida + confirmada.Erro);

        await novo.AlterarPorForaAsync(InserirProduto("MANUAL2", "Torta Cara", 500)); // old price R$ 1.000.000,01
        var errada = await ConferirAsync(antigo, novo, pasta, "conf-c", "extracao", "--confirmadas", arquivo);
        Assert.Equal(1, errada.Codigo);
        var divergencias = pasta.Ler("conf-c", "divergencias.csv");
        Assert.Contains("digitada-diferente", divergencias, StringComparison.Ordinal);
        Assert.Contains("Torta Cara", divergencias, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_reconciliation_takes_zone_and_rollover_from_its_own_arguments_and_refuses_when_they_differ()
    {
        var (antigo, novo, pasta) = await CarregadoAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;
        var outra = await ConferirAsync(antigo, novo, pasta, "conf-a", "extracao", "--virada", "04:00");
        Assert.Equal(2, outra.Codigo);
        Assert.Contains("virada", outra.Erro, StringComparison.OrdinalIgnoreCase);
        var fuso = await ConferirAsync(antigo, novo, pasta, "conf-b", "extracao", "--fuso", "America/Manaus");
        Assert.Equal(2, fuso.Codigo);
        var igual = await ConferirAsync(antigo, novo, pasta, "conf-c", "extracao", "--fuso", "America/Sao_Paulo", "--virada", "05:00", "--fuso-do-banco", "UTC");
        Assert.True(igual.Codigo == 0, igual.Saida + igual.Erro);
        Assert.Contains("fuso America/Sao_Paulo", igual.Saida, StringComparison.Ordinal);
        Assert.Contains("taxa de serviço", igual.Saida, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_reconciliation_refuses_when_the_old_and_the_new_connections_are_the_same_database()
    {
        var (antigo, novo, pasta) = await CarregadoAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;
        var nome = new Npgsql.NpgsqlConnectionStringBuilder(novo.UrlDoApp).Database!;
        var resultado = await Execucao.RodarAsync(Execucao.Conferir(pasta.Em("extracao"), pasta.Em("conf"), NovoSistema.Organizacao, NovoSistema.Unidade, nome), Execucao.Ambiente(novo.UrlDoApp, novo.UrlDoApp));
        Assert.Equal(2, resultado.Codigo);
        Assert.Contains("mesmo banco", resultado.Erro, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_anonymized_reconciliation_never_writes_the_real_names_of_the_new_system()
    {
        var (antigo, novo, pasta) = await CarregadoAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;
        var anonima = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("anonima"), true, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(0, anonima.Codigo);
        var resultado = await ConferirAsync(antigo, novo, pasta, "conf-anonima", "anonima");
        Assert.Equal(1, resultado.Codigo); // the new system holds the real extraction: everything differs
        var tudo = resultado.Saida + resultado.Erro + string.Concat(pasta.Arquivos("conf-anonima").Select(a => File.ReadAllText(a)));
        foreach (var real in new[] { "Pudim", "Pão de Queijo", "Chopp", "Farinha", "Distribuidora", "Hortifruti", "Maria Souza", "João Pereira" })
        {
            Assert.DoesNotContain(real, tudo, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_hand_typed_balance_with_the_right_value_and_a_wrong_quantity_is_a_divergence()
    {
        var (antigo, novo, pasta) = await CarregadoAsync();
        using var guarda = pasta;
        await using var guardaNovo = novo;
        string Saldo(string quantidade) => $"INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id, quantidade, valor_centavos) SELECT organizacao_id, '{NovoSistema.Unidade:D}', id, {quantidade}, 767 FROM insumos WHERE nome = 'Creme de Leite'";

        await novo.AlterarPorForaAsync(Saldo("2.556")); // old: 2.5555 (4 decimals, left pending), value R$ 7,67
        var errada = await ConferirAsync(antigo, novo, pasta, "conf-a");
        Assert.Equal(1, errada.Codigo);
        Assert.Contains("quantidade diferente", pasta.Ler("conf-a", "divergencias.csv"), StringComparison.Ordinal);

        await novo.AlterarPorForaAsync("DELETE FROM estoque_saldos WHERE insumo_id = (SELECT id FROM insumos WHERE nome = 'Creme de Leite')");
        await novo.AlterarPorForaAsync(Saldo("2.5555"));
        var certa = await ConferirAsync(antigo, novo, pasta, "conf-b");
        Assert.True(certa.Codigo == 0, certa.Saida + certa.Erro);
    }
}
