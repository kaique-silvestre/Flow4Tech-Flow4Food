using Flow4Tech.Isolation.Tests;
using Npgsql;

namespace Flow4Tech.Legado.Tests;

/// <summary>The extractor as a person runs it, against a synthetic old database on real PostgreSQL.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class ExtracaoIntegrationTests(PostgresFixture postgres)
{
    private static async Task<(Execucao Resultado, PastaTemporaria Pasta)> ExtrairAsync(AntigoSintetico antigo, bool anonimizar, params string[] extras)
    {
        var pasta = new PastaTemporaria();
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), anonimizar, antigo.Banco, extras), Execucao.Ambiente(antigo.DonoUrl));
        return (resultado, pasta);
    }

    [Fact]
    public async Task Extracts_the_sheets_the_importers_accept_and_lists_what_a_person_must_resolve()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, false);
        using var guarda = pasta;
        Assert.True(resultado.Codigo == 0, resultado.Erro + resultado.Saida);

        var cardapio = pasta.Ler("extracao", "01-cardapio-001.csv");
        Assert.StartsWith("tipo;codigo;nome;preco;categoria;grupo;minimo;maximo\n", cardapio, StringComparison.Ordinal);
        Assert.True(cardapio.Contains("produto;L203;Pudim;12,00;Sobremesas;", StringComparison.Ordinal), cardapio);
        Assert.DoesNotContain("L201", cardapio, StringComparison.Ordinal); // category "Lanches" exists twice: nothing is guessed
        Assert.Contains("produto;L204;Pão de Queijo;19,00;Café da Manhã;", cardapio, StringComparison.Ordinal);

        var estoque = pasta.Ler("extracao", "02-estoque-001.csv");
        Assert.Contains(";g;", estoque, StringComparison.Ordinal);
        Assert.Contains("Farinha de trigo", estoque, StringComparison.Ordinal);

        var pendencias = pasta.Ler("extracao", "pendencias.csv");
        Assert.Contains("produto;205;", pendencias, StringComparison.Ordinal); // no price
        Assert.Contains("produto;201;", pendencias, StringComparison.Ordinal); // duplicated category
        Assert.Contains("insumo;305;", pendencias, StringComparison.Ordinal); // unit CAIXA
        Assert.Contains("comanda;1009;", pendencias, StringComparison.Ordinal); // open bill
        Assert.Contains("caixa;", pendencias, StringComparison.Ordinal); // open cash session
        Assert.True(File.Exists(pasta.Em("extracao/mapeamento.csv")));
        Assert.True(File.Exists(pasta.Em("extracao/resumo.json")));
        Assert.True(File.Exists(pasta.Em("extracao/lista-equipe.csv")));
        Assert.True(File.Exists(pasta.Em("extracao/lista-metodos-de-pagamento.csv")));
    }

    [Fact]
    public async Task Never_sends_a_row_of_another_tenant_nor_a_password_hash()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres, comRls: true);
        var (resultado, pasta) = await ExtrairAsync(antigo, false);
        using var guarda = pasta;
        Assert.True(resultado.Codigo == 0, resultado.Erro + resultado.Saida);
        foreach (var arquivo in pasta.Arquivos("extracao"))
        {
            var texto = await File.ReadAllTextAsync(arquivo);
            Assert.DoesNotContain("OUTRO-T2", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("7777", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("$2b$", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("HASHSECRETO", texto, StringComparison.Ordinal);
            Assert.DoesNotContain("SEGREDO-PERFIL", texto, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("OUTRO-T2", resultado.Saida + resultado.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_nothing_to_the_old_database_even_with_the_owner_credential()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var antes = await antigo.ImpressaoAsync();
        var (resultado, pasta) = await ExtrairAsync(antigo, false);
        using var guarda = pasta;
        Assert.Equal(0, resultado.Codigo);
        Assert.Equal(antes, await antigo.ImpressaoAsync());

        await using var banco = await BancoAntigo.AbrirAsync(antigo.DonoUrl, AntigoSintetico.Tenant, _ => null, antigo.Banco);
        var falha = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var comando = new NpgsqlCommand("INSERT INTO notificacoes (tenant_id, tipo, mensagem) VALUES (4, 'x', 'y')", banco.Conexao);
            _ = await comando.ExecuteNonQueryAsync();
        });
        Assert.Equal("25006", falha.SqlState);
        Assert.Equal(antes, await antigo.ImpressaoAsync());
    }

    [Fact]
    public async Task Refuses_a_database_that_is_not_local_unless_the_operator_says_so()
    {
        var pasta = new PastaTemporaria();
        using var guarda = pasta;
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("e"), false, "antigo"), Execucao.Ambiente("postgres://usuario:SENHA-SECRETA@banco.exemplo.com:5432/antigo"));
        Assert.Equal(2, resultado.Codigo);
        Assert.DoesNotContain("SENHA-SECRETA", resultado.Erro + resultado.Saida, StringComparison.Ordinal);
        Assert.False(Directory.Exists(pasta.Em("e")) && Directory.EnumerateFileSystemEntries(pasta.Em("e")).Any());
    }

    [Fact]
    public async Task Anonymized_output_has_no_real_name_phone_email_document_or_note_and_keeps_the_pseudonyms_consistent()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, true);
        using var guarda = pasta;
        Assert.True(resultado.Codigo == 0, resultado.Erro + resultado.Saida);
        var tudo = string.Concat(pasta.Arquivos("extracao").Select(a => File.ReadAllText(a))) + resultado.Saida + resultado.Erro;
        var plantados = await antigo.ValoresDeTextoAsync();
        Assert.NotEmpty(plantados);
        foreach (var valor in plantados.Where(v => !v.StartsWith("OUTRO", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain(valor, tudo, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var marcador in new[] { "99999-0000", "boasafra", "11222333000181", "7891234567895", "SEGREDO", "Maria Souza", "Souza", "Pereira" })
        {
            Assert.DoesNotContain(marcador, tudo, StringComparison.OrdinalIgnoreCase);
        }

        // Numbers and relations stay: the same waiter has one pseudonym in the staff list and in the commission sheet.
        var comissoes = pasta.Ler("extracao", "04-comissoes-001.csv");
        var equipe = pasta.Ler("extracao", "lista-equipe.csv");
        var nome = comissoes.Split('\n')[1].Split(';')[0];
        Assert.Contains(nome, equipe, StringComparison.Ordinal);
        Assert.Contains(";10,00;", comissoes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_mapping_file_does_not_undo_the_anonymization_and_the_run_is_repeatable()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (primeira, pasta) = await ExtrairAsync(antigo, true);
        using var guarda = pasta;
        Assert.Equal(0, primeira.Codigo);
        var mapeamento = pasta.Ler("extracao", "mapeamento.csv");
        Assert.DoesNotContain("X-Burger", mapeamento, StringComparison.Ordinal);
        Assert.DoesNotContain("Farinha", mapeamento, StringComparison.Ordinal);
        var antes = pasta.Arquivos("extracao").OrderBy(a => a, StringComparer.Ordinal).ToDictionary(a => Path.GetFileName(a), File.ReadAllText);
        var segunda = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), true, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(0, segunda.Codigo);
        var depois = pasta.Arquivos("extracao").ToDictionary(a => Path.GetFileName(a), File.ReadAllText);
        Assert.Equal(antes, depois);
    }

    [Fact]
    public async Task Splits_a_sheet_by_the_importer_limits_and_never_cuts_a_day_in_two()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, false, "--max-linhas", "9");
        using var guarda = pasta;
        Assert.True(resultado.Codigo == 0, resultado.Erro + resultado.Saida);
        var historico = pasta.Arquivos("extracao").Where(a => Path.GetFileName(a).StartsWith("06-", StringComparison.Ordinal)).OrderBy(a => a, StringComparer.Ordinal).ToList();
        Assert.True(historico.Count > 1, "esperava mais de um arquivo de histórico");
        var dias = new HashSet<string>();
        foreach (var arquivo in historico)
        {
            var linhas = await File.ReadAllLinesAsync(arquivo);
            Assert.True(linhas.Length - 1 <= 9, $"{arquivo} tem {linhas.Length - 1} linhas");
            var dosArquivo = linhas.Skip(1).Select(l => l.Split(';')[0]).ToHashSet();
            Assert.False(dosArquivo.Overlaps(dias), "um dia apareceu em dois arquivos");
            dias.UnionWith(dosArquivo);
        }
    }

    [Fact]
    public async Task Refuses_a_folder_that_holds_something_else()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        using var pasta = new PastaTemporaria();
        _ = Directory.CreateDirectory(pasta.Em("extracao"));
        await File.WriteAllTextAsync(pasta.Em("extracao/minha-planilha.csv"), "dados que não são da extração");
        var resultado = await Execucao.RodarAsync(Execucao.Extrair(pasta.Em("extracao"), false, antigo.Banco), Execucao.Ambiente(antigo.DonoUrl));
        Assert.Equal(2, resultado.Codigo);
        Assert.True(File.Exists(pasta.Em("extracao/minha-planilha.csv")));
    }

    [Fact]
    public async Task Every_awkward_case_goes_to_the_pending_list_with_its_reason_and_nothing_is_adjusted()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, false);
        using var guarda = pasta;
        Assert.Equal(0, resultado.Codigo);
        var pendencias = Csv.Ler(pasta.Ler("extracao", "pendencias.csv")).Skip(1).ToList();
        string Motivo(string entidade, int id) => string.Join(" | ", pendencias.Where(p => p[0] == entidade && p[1] == id.ToString(System.Globalization.CultureInfo.InvariantCulture)).Select(p => p[3]));

        Assert.Contains("preço", Motivo("produto", 205), StringComparison.OrdinalIgnoreCase); // no price
        Assert.NotEmpty(Motivo("produto", 211)); // above the importer's limit
        Assert.NotEmpty(Motivo("produto", 213)); // name starts with "="
        Assert.NotEmpty(Motivo("produto", 208)); // no category
        Assert.NotEmpty(Motivo("produto", 207)); // category deeper than two levels
        Assert.NotEmpty(Motivo("insumo", 305)); // unit the new system lacks
        Assert.NotEmpty(Motivo("insumo", 306)); // empty unit
        Assert.NotEmpty(Motivo("insumo", 307)); // no category
        Assert.NotEmpty(Motivo("insumo", 312)); // duplicate name
        Assert.NotEmpty(Motivo("insumo", 313));
        Assert.Empty(Motivo("saldo", 308)); // 1111 g x 0.0033 = 3.6663: sent rounded and declared in arredondamentos.csv
        Assert.NotEmpty(Motivo("saldo", 310)); // 4 decimals
        Assert.NotEmpty(Motivo("saldo", 314)); // negative stock
        Assert.NotEmpty(Motivo("saldo", 315)); // no average cost
        Assert.NotEmpty(Motivo("ficha", 209)); // recipe with a supply that was not sent
        Assert.NotEmpty(Motivo("fornecedor", 504)); // name too short
        Assert.NotEmpty(Motivo("fornecedor", 505)); // duplicate by name
        Assert.NotEmpty(Motivo("comissao", 5)); // zero value
        Assert.NotEmpty(Motivo("comissao", 4)); // waiter name is ambiguous (two "Ana Lima")
        Assert.NotEmpty(Motivo("conta-a-pagar", 1204)); // no supplier
        Assert.NotEmpty(Motivo("conta-a-pagar", 1207)); // zero value
        Assert.NotEmpty(Motivo("conta-a-pagar", 1208)); // due date out of the window
        Assert.NotEmpty(Motivo("conta-a-pagar", 1209)); // unknown status
        Assert.NotEmpty(Motivo("comanda", 1009)); // open
        Assert.Contains("soma", Motivo("dia", 20251111), StringComparison.OrdinalIgnoreCase);

        var historico = pasta.Ler("extracao", "06-historico-001.csv");
        Assert.Contains("11/11/2025;dia;;3;100,00", historico, StringComparison.Ordinal); // 1003 + 1004 + 1005 by operating day
        Assert.DoesNotContain("11/11/2025;produto;", historico, StringComparison.Ordinal); // the product view does not add up (discount): left out, not adjusted
        Assert.Contains("10/11/2025;produto;", historico, StringComparison.Ordinal); // the one that adds up goes
        Assert.DoesNotContain("18/12/2026", historico, StringComparison.Ordinal); // a day that has not ended
    }

    [Fact]
    public async Task A_balance_that_is_not_whole_cents_is_rounded_by_the_product_rule_and_declared_never_silently()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, false);
        using var guarda = pasta;
        Assert.Equal(0, resultado.Codigo);
        var estoque = pasta.Ler("extracao", "02-estoque-001.csv");
        Assert.Contains(";1111;;3,67\n", estoque, StringComparison.Ordinal);
        Assert.Contains("Meio Centavo", estoque, StringComparison.Ordinal);
        var arredondamentos = pasta.Ler("extracao", "arredondamentos.csv");
        Assert.StartsWith("entidade;legado_id;item;valor_exato;valor_enviado;diferenca\n", arredondamentos, StringComparison.Ordinal);
        Assert.Contains("saldo;308;Açúcar;3,6663;3,67;0,0037\n", arredondamentos, StringComparison.Ordinal);
        Assert.Contains("saldo;320;Meio Centavo;0,005;0,01;0,005\n", arredondamentos, StringComparison.Ordinal); // half away from zero
        Assert.DoesNotContain("saldo;309;", arredondamentos, StringComparison.Ordinal); // whole cents: nothing to declare
        Assert.DoesNotContain("saldo;310;", arredondamentos, StringComparison.Ordinal); // refused (quantity with 4 decimals): not sent, not declared
        Assert.Contains("arredondamentos: ", resultado.Saida, StringComparison.Ordinal);
        Assert.Contains("fuso America/Sao_Paulo", resultado.Saida, StringComparison.Ordinal);
        Assert.Contains("virada 05:00", resultado.Saida, StringComparison.Ordinal);
        // The quantity is never rounded: 2.5555 stays in pending.
        Assert.Contains("saldo;310;", pasta.Ler("extracao", "pendencias.csv"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_anonymized_run_declares_roundings_without_the_real_name()
    {
        var antigo = await AntigoSintetico.CriarAsync(postgres);
        var (resultado, pasta) = await ExtrairAsync(antigo, true);
        using var guarda = pasta;
        Assert.Equal(0, resultado.Codigo);
        var arredondamentos = pasta.Ler("extracao", "arredondamentos.csv");
        Assert.Contains("saldo;308;Insumo 308;3,6663;3,67;0,0037", arredondamentos, StringComparison.Ordinal);
        Assert.DoesNotContain("Açúcar", arredondamentos, StringComparison.Ordinal);
    }
}
