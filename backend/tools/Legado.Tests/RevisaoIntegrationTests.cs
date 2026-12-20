using System.Globalization;
using Flow4Tech.Isolation.Tests;
using Npgsql;

namespace Flow4Tech.Legado.Tests;

/// <summary>What the independent review asked for: every old row ends somewhere, nothing is dropped silently, and the guards around the old connection.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class RevisaoIntegrationTests(PostgresFixture postgres)
{
    private static List<string[]> Linhas(PastaTemporaria pasta, string arquivo, string pastaDeSaida = "extracao") => Csv.Ler(pasta.Ler(pastaDeSaida, arquivo)).Skip(1).ToList();

    private static string Motivo(List<string[]> pendencias, string entidade, long id) =>
        string.Join(" | ", pendencias.Where(p => p[0] == entidade && p[1] == id.ToString(CultureInfo.InvariantCulture)).Select(p => p[3]));

    private async Task<(AntigoSintetico Antigo, PastaTemporaria Pasta, Execucao Resultado)> ExtrairAsync(bool anonimizar = false, params string[] extras)
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var pasta = new PastaTemporaria();
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), anonimizar, antigo.Banco, extras), Execucao.Ambiente(antigo.DonoUrl));
        Assert.True(resultado.Codigo == 0, resultado.Erro + resultado.Saida);
        return (antigo, pasta, resultado);
    }

    [Fact]
    public async Task A_commission_goes_only_when_its_comanda_is_closed_and_a_reclosed_comanda_stays_pending()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        var pendencias = Linhas(pasta, "pendencias.csv");
        Assert.Contains("cancelada", Motivo(pendencias, "comissao", 7), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("reaberta", Motivo(pendencias, "comissao", 8), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mais de uma", Motivo(pendencias, "comissao", 9), StringComparison.OrdinalIgnoreCase); // closed again after a reopen: two rows for one comanda
        var folha = pasta.Ler("extracao", "04-comissoes-001.csv");
        Assert.Contains("comanda legado 1013", folha, StringComparison.Ordinal);
        Assert.DoesNotContain("comanda legado 1010", folha, StringComparison.Ordinal);
        Assert.DoesNotContain("comanda legado 1012", folha, StringComparison.Ordinal);
        Assert.DoesNotContain("comanda legado 1014", folha, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelled_comandas_are_declared_by_count_and_sum_and_an_unknown_status_is_pending()
    {
        var (_, pasta, resultado) = await ExtrairAsync();
        using var guarda = pasta;
        Assert.Contains("status desconhecido", Motivo(Linhas(pasta, "pendencias.csv"), "comanda", 1015), StringComparison.OrdinalIgnoreCase);
        var naoMigrado = Linhas(pasta, "nao-migrado.csv");
        var canceladas = Assert.Single(naoMigrado, l => l[0] == "comandas" && l[2].Contains("cancelada", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("1", canceladas[3]);
        Assert.Contains("12,00", canceladas[2], StringComparison.Ordinal);
        Assert.Contains("canceladas: 1", resultado.Saida, StringComparison.Ordinal);
        var resumo = pasta.Ler("extracao", "resumo.json");
        Assert.Contains("\"comandasPorStatus\"", resumo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_table_of_the_old_schema_is_declared_and_every_row_of_the_tenant_ends_somewhere()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        Assert.Equal(TabelasDoAntigoNaMain.Todas.Order(StringComparer.Ordinal), TabelasConhecidas.Nomes.Order(StringComparer.Ordinal));
        var linhas = Linhas(pasta, "nao-migrado.csv");
        foreach (var tabela in TabelasDoAntigoNaMain.Todas)
        {
            Assert.Contains(linhas, l => l[0] == tabela);
        }

        Assert.Equal("1", Assert.Single(linhas, l => l[0] == "promocoes")[3]);
        Assert.Equal("1", Assert.Single(linhas, l => l[0] == "promocao_produtos")[3]);
        Assert.Equal("2", Assert.Single(linhas, l => l[0] == "eventos_comanda")[3]);
        Assert.Equal("1", Assert.Single(linhas, l => l[0] == "refresh_tokens")[3]);
        Assert.Contains(linhas, l => l[0] == "comissoes_garcom" && l[1] == "nao-migrado" && l[3] == "2"); // paid (3, 10) 
        Assert.Contains(linhas, l => l[0] == "caixa_sessoes" && l[1] == "nao-migrado" && l[3] == "1");
        Assert.DoesNotContain("OUTRO-T2", pasta.Ler("extracao", "nao-migrado.csv"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_table_the_tool_does_not_know_is_listed_as_unclassified()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        await antigo.ExecutarAsync("CREATE TABLE tabela_nova_esquecida (id serial PRIMARY KEY, tenant_id bigint NOT NULL); INSERT INTO tabela_nova_esquecida (tenant_id) VALUES (4), (4), (4), (2);");
        using var pasta = new PastaTemporaria();
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), false, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(0, resultado.Codigo);
        var linha = Assert.Single(Linhas(pasta, "nao-migrado.csv"), l => l[0] == "tabela_nova_esquecida");
        Assert.Equal("nao-classificada", linha[1]);
        Assert.Equal("3", linha[3]);
        Assert.Contains("tabela_nova_esquecida", resultado.Saida, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_view_dropped_from_a_day_names_the_cause_and_the_comandas_and_nothing_is_adjusted()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        var pendencias = Linhas(pasta, "pendencias.csv");
        var dia21 = Motivo(pendencias, "dia", 20251121);
        Assert.Contains("1013", dia21, StringComparison.Ordinal);
        Assert.Contains("taxa de serviço", dia21, StringComparison.OrdinalIgnoreCase); // 110 paid on 100
        Assert.Contains("1019", dia21, StringComparison.Ordinal);
        Assert.Contains("acima do total", dia21, StringComparison.OrdinalIgnoreCase); // 130 paid on 100
        Assert.Contains("repetido", Motivo(pendencias, "dia", 20251122), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("parcial", Motivo(pendencias, "dia", 20251123), StringComparison.OrdinalIgnoreCase);
        var dia24 = Motivo(pendencias, "dia", 20251124);
        Assert.Contains("desconto", dia24, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("1017", dia24, StringComparison.Ordinal);
        var historico = pasta.Ler("extracao", "06-historico-001.csv");
        Assert.DoesNotContain("21/11/2025;metodo;", historico, StringComparison.Ordinal);
        Assert.Contains("21/11/2025;dia;;2;200,00", historico, StringComparison.Ordinal);
        Assert.Contains("21/11/2025;produto;", historico, StringComparison.Ordinal); // 10 x 10 + 10 x 10 = 200: closes
        Assert.Contains("19/11/2025;metodo;", historico, StringComparison.Ordinal); // 1018 closed at 01:00 local: previous operating day, views close
    }

    [Fact]
    public async Task The_service_charge_difference_is_written_per_day()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        var linhas = Linhas(pasta, "historico-pagamentos-por-dia.csv");
        Assert.Contains(linhas, l => l[0] == "21/11/2025" && l[1] == "200,00" && l[2] == "240,00" && l[3] == "40,00");
        Assert.Contains(linhas, l => l[0] == "24/11/2025" && l[1] == "90,00" && l[2] == "90,00" && l[3] == "0,00");
    }

    [Fact]
    public async Task Reserved_stock_is_warned_about()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        Assert.Contains("reservado", Motivo(Linhas(pasta, "pendencias.csv"), "insumo", 303), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Free_text_in_the_type_columns_never_leaves_it_becomes_outro()
    {
        var (_, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        foreach (var arquivo in pasta.Arquivos("extracao"))
        {
            var texto = await File.ReadAllTextAsync(arquivo);
            Assert.DoesNotContain("SEGREDO-TIPO", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("SEGREDO-STATUS", texto, StringComparison.Ordinal);
        }

        Assert.Contains(Csv.Ler(pasta.Ler("extracao", "lista-metodos-de-pagamento.csv")), l => l[0] == "Cartao Ze" && l[1] == "outro");
        var compras = Csv.Ler(pasta.Ler("extracao", "lista-compras-em-aberto.csv"));
        Assert.Contains(compras, l => l[0] == "1104" && l[3] == "outro");
        Assert.Contains(compras, l => l[0] == "1105" && l[4] == "outro");
    }

    [Fact]
    public async Task The_copy_must_be_named_and_equal_to_the_connected_database()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        using var pasta = new PastaTemporaria();
        string[] semNome = ["extrair", "--saida", pasta.Em("a"), "--tenant", "4"];
        var sem = await Execucao.RodarAsync(semNome, Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(2, sem.Codigo);
        Assert.Contains("--copia-restaurada", sem.Erro, StringComparison.Ordinal);
        var errado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("b"), false, "outro_banco"), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(2, errado.Codigo);
        Assert.False(Directory.Exists(pasta.Em("b")) && Directory.EnumerateFileSystemEntries(pasta.Em("b")).Any());
    }

    [Fact]
    public async Task A_database_failure_prints_the_sqlstate_and_the_step_never_the_raw_text()
    {
        var banco = await postgres.CreateEmptyDatabaseAsync();
        var nome = new NpgsqlConnectionStringBuilder(banco.OwnerConnectionString).Database!;
        using var pasta = new PastaTemporaria();
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("e"), false, nome), Execucao.Ambiente(banco.OwnerConnectionString));
        Assert.Equal(2, resultado.Codigo);
        Assert.Contains("SQLSTATE 42P01", resultado.Erro, StringComparison.Ordinal);
        Assert.Contains("etapa", resultado.Erro, StringComparison.Ordinal);
        Assert.DoesNotContain("relation", resultado.Erro, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("categorias", resultado.Erro, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task For_every_old_table_the_lines_of_the_file_add_up_to_the_raw_count_of_the_tenant()
    {
        var (antigo, pasta, _) = await ExtrairAsync();
        using var guarda = pasta;
        var linhas = Linhas(pasta, "nao-migrado.csv");
        await using var conexao = new NpgsqlConnection(antigo.DonoUrl);
        await conexao.OpenAsync();
        await using (var ajuste = Sql.Comando(conexao, "SELECT set_config('app.tenant_id', '4', false)"))
        {
            _ = await ajuste.ExecuteScalarAsync();
        }

        var comTenant = new List<string>();
        await using (var listar = Sql.Comando(conexao, "SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'tenant_id' ORDER BY 1"))
        await using (var leitor = await listar.ExecuteReaderAsync())
        {
            while (await leitor.ReadAsync())
            {
                comTenant.Add(leitor.GetString(0));
            }
        }

        Assert.NotEmpty(comTenant);
        foreach (var tabela in comTenant.Where(t => t != "tenants"))
        {
            await using var contagem = Sql.Comando(conexao, $"SELECT count(*) FROM {tabela} WHERE tenant_id = 4");
            var bruto = Convert.ToInt64(await contagem.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            var soma = linhas.Where(l => l[0] == tabela && l[3].Length > 0).Sum(l => long.Parse(l[3], CultureInfo.InvariantCulture));
            Assert.True(bruto == soma, $"{tabela}: bruto {bruto}, arquivo {soma}");
        }

        foreach (var filha in new[] { "ficha_tecnica", "itens_comanda", "pagamentos", "comissoes_garcom", "itens_compra" })
        {
            var orfas = Assert.Single(linhas, l => l[0] == filha && l[1] == "nao-lido");
            Assert.Equal("1", orfas[3]);
            Assert.Contains("outro cliente", orfas[2], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_usage_text_lists_the_options_the_commands_need()
    {
        var resultado = await Execucao.RodarAsync(["ajuda"], Execucao.Ambiente("x"));
        Assert.Equal(2, resultado.Codigo);
        foreach (var opcao in new[] { "--copia-restaurada", "--confirmadas", "--fuso", "--virada", "--fuso-do-banco" })
        {
            Assert.Contains(opcao, resultado.Erro, StringComparison.Ordinal);
        }
    }
}
