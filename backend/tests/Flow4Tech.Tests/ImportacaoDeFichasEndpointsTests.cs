using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0253: the import of recipes by spreadsheet through the real authenticated routes (same fixture as the stock items). The preview writes nothing; the apply goes through the recipe rules, is all or nothing,
/// idempotent and audited; a sale after the import takes the stock and freezes the cost from the imported recipe; undo is refused when it would falsify a sale; permissions and organizations are separated.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string FichasImp = "/estoque/fichas/importacao";

    private const string FichasCabecalho = "produto;insumo;quantidade;unidade\r\n";

    private sealed record FiErro(int Linha, string Coluna, string Mensagem);

    private sealed record FiItem(int Linha, string Chave, string Acao);

    private sealed record FiResumo(int Criados, int Atualizados, int SemMudanca, long TotalCentavos);

    private sealed record FiPrevia(bool Valida, List<FiErro> Erros, List<FiItem> Itens, FiResumo Resumo);

    private sealed record FiAplicada(Guid ImportacaoId, bool JaAplicada, FiResumo Resumo);

    private sealed record FiDesfeita(Guid ImportacaoId, int Revertidos);

    private static object FiArquivo(string csv) => new { formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)) };

    private static object FiAplicar(Guid id, string csv) => new { importacaoId = id, formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)) };

    private static async Task<T> FiBodyAsync<T>(HttpResponseMessage response, HttpStatusCode esperado)
    {
        using (response)
        {
            Assert.Equal(esperado, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }

    private static async Task<FiResumo> FiApplyAsync(HttpClient client, string token, string csv, HttpStatusCode esperado = HttpStatusCode.Created, Guid? id = null) =>
        (await FiBodyAsync<FiAplicada>(await SendAsync(client, HttpMethod.Post, FichasImp, token, FiAplicar(id ?? Guid.NewGuid(), csv)), esperado)).Resumo;

    private static async Task<FiPrevia> FiPreviaAsync(HttpClient client, string token, string csv) =>
        await FiBodyAsync<FiPrevia>(await SendAsync(client, HttpMethod.Post, FichasImp + "/previa", token, FiArquivo(csv)), HttpStatusCode.OK);

    private Task<List<(Guid, decimal)>> FiItensAsync(Guid produto) =>
        QueryAsync($"SELECT insumo_id, quantidade FROM ficha_itens WHERE ficha_id = '{produto:D}' ORDER BY posicao", r => (r.GetGuid(0), r.GetDecimal(1)));

    [Fact]
    public async Task The_preview_writes_nothing_the_apply_writes_through_the_recipe_rules_in_the_base_unit_and_a_repeat_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo Muçarela", 1000m, 5000);
        var massa = (await CreateAsync(client, tokens.Dono, new { nome = "Massa", categoria = "X", unidadeBase = "un" })).Id;
        var csv = FichasCabecalho + "Pizza;queijo mucarela;0,2500;kg\r\nPizza;Massa;1;un\r\nÁgua;Massa;0,5;\r\n";

        var previa = await FiPreviaAsync(client, tokens.Dono, csv);
        Assert.True(previa.Valida);
        Assert.Equal(new FiResumo(2, 0, 0, 0), previa.Resumo);
        Assert.Equal([(2, "criar"), (4, "criar")], previa.Itens.Select(i => (i.Linha, i.Acao)));
        Assert.Contains("Pizza", previa.Itens[0].Chave, StringComparison.Ordinal);
        Assert.Equal(0L, await ContarAsync("fichas"));
        Assert.Equal(0L, await ContarAsync("importacoes_cadastros"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao LIKE 'ficha:%'"));

        var id = Guid.NewGuid();
        Assert.Equal(new FiResumo(2, 0, 0, 0), await FiApplyAsync(client, tokens.Dono, csv, id: id));
        // 0,2500 kg is 250 g: trailing zeros are not precision, and the unit is converted to the item's base unit on the way in.
        Assert.Equal([(queijo, 250m), (massa, 1m)], await FiItensAsync(pizza));
        Assert.Equal([(massa, 0.5m)], await FiItensAsync(agua));
        Assert.Equal(1L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:importar' AND resultado = 'sucesso'"));
        // One record for the whole import; the recipes are traced through the stored import data (what each was before and what the import made it), not through one record per recipe.
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:alterar'"));
        var guardado = (await QueryAsync("SELECT desfazer::text FROM importacoes_cadastros", r => r.GetString(0))).Single();
        Assert.Contains(queijo.ToString("D"), guardado, StringComparison.Ordinal);
        // The per-recipe detail sits outside the audit chain, so the chained record carries its SHA-256, recomputable from the database alone.
        var impressao = (await QueryAsync("SELECT depois->>'desfazerSha256' FROM auditoria_registros WHERE acao = 'ficha:importar'", r => r.GetString(0))).Single();
        Assert.Equal(impressao, (await QueryAsync("SELECT encode(sha256(convert_to(desfazer::text, 'UTF8')), 'hex') FROM importacoes_cadastros", r => r.GetString(0))).Single());
        Assert.Equal(64, impressao.Length);
        using var json = System.Text.Json.JsonDocument.Parse(guardado);
        var daPizza = json.RootElement.GetProperty("fichas").EnumerateArray().Single(f => f.GetProperty("produtoId").GetString() == pizza.ToString("D"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, daPizza.GetProperty("antes").ValueKind);
        Assert.Equal([(queijo.ToString("D"), 250m), (massa.ToString("D"), 1m)], daPizza.GetProperty("depois").GetProperty("itens").EnumerateArray().Select(i => (i.GetProperty("insumoId").GetString()!, i.GetProperty("quantidade").GetDecimal())));

        var repetida = await FiBodyAsync<FiAplicada>(await SendAsync(client, HttpMethod.Post, FichasImp, tokens.Dono, FiAplicar(id, csv)), HttpStatusCode.OK);
        Assert.True(repetida.JaAplicada);
        Assert.Equal(new FiResumo(0, 0, 2, 0), await FiApplyAsync(client, tokens.Dono, csv, HttpStatusCode.OK));
        Assert.Equal(1L, await ContarAsync("importacoes_cadastros"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:alterar'"));
        Assert.Equal(2L, await ContarAsync("fichas WHERE versao = 1"));
    }

    [Fact]
    public async Task A_wrong_row_refuses_the_whole_sheet_with_line_column_and_reason_and_nothing_is_rounded()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        _ = await CardapioAsync(client, tokens.Dono);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        _ = await CreateAsync(client, tokens.Dono, new { nome = "Massa", categoria = "X", unidadeBase = "un" });
        var csv = FichasCabecalho
            + "Pizza;Queijo;100;g\r\n"
            + "Lasanha;Queijo;100;g\r\n"
            + "Pizza;Tomate;100;g\r\n"
            + "Pizza;Massa;2;kg\r\n"
            + "Pizza;Massa;0,0125;un\r\n"
            + "Pizza;Queijo;0,0005;g\r\n"
            + "Pizza;Queijo;abc;g\r\n"
            + "Pizza;Queijo;10;xícara\r\n"
            + "Pizza;Queijo;0;g\r\n"
            + "Pizza;Queijo;1,5;kg\r\n";

        var previa = await FiPreviaAsync(client, tokens.Dono, csv);

        Assert.False(previa.Valida);
        Assert.Equal(
            [(3, "produto"), (4, "insumo"), (5, "unidade"), (6, "quantidade"), (7, "quantidade"), (8, "quantidade"), (9, "unidade"), (10, "quantidade"), (11, "insumo")],
            previa.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.All(previa.Erros, e => Assert.False(string.IsNullOrWhiteSpace(e.Mensagem)));
        Assert.Contains("nada é arredondado", previa.Erros.Single(e => e.Linha == 6).Mensagem, StringComparison.Ordinal);
        Assert.Contains("incompatível", previa.Erros.Single(e => e.Linha == 5).Mensagem, StringComparison.Ordinal);

        var recusada = await FiBodyAsync<FiPrevia>(await SendAsync(client, HttpMethod.Post, FichasImp, tokens.Dono, FiAplicar(Guid.NewGuid(), csv)), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(9, recusada.Erros.Count);
        Assert.Equal(0L, await ContarAsync("fichas"));
        Assert.Equal(0L, await ContarAsync("importacoes_cadastros"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:importar'"));

        // A value that fits only once converted is accepted: 0,0125 kg of an item kept in grams is 12,5 g.
        var cabe = await FiPreviaAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;0,0125;kg\r\n");
        Assert.True(cabe.Valida);
    }

    [Fact]
    public async Task A_product_with_a_recipe_has_it_replaced_as_a_whole_shown_in_the_preview_and_undo_puts_it_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var sal = await InsumoComSaldoAsync(client, tokens.Dono, "Sal", 1000m, 100);
        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{agua}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = sal, quantidade = 5m } } });

        var csv = FichasCabecalho + "Pizza;Queijo;200;g\r\nÁgua;Queijo;10;g\r\nÁgua;Sal;1;g\r\n";
        var previa = await FiPreviaAsync(client, tokens.Dono, csv);
        Assert.Equal(new FiResumo(1, 1, 0, 0), previa.Resumo);
        Assert.Equal(["criar", "atualizar"], previa.Itens.Select(i => i.Acao));
        Assert.Contains("substitui a ficha de 1 insumos por 2", previa.Itens[1].Chave, StringComparison.Ordinal);
        Assert.Contains("mudam: Sal 5 → 1 g", previa.Itens[1].Chave, StringComparison.Ordinal);

        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, csv, id: id);
        Assert.Equal([(queijo, 10m), (sal, 1m)], await FiItensAsync(agua));
        Assert.Equal(1L, await ContarAsync($"fichas WHERE id = '{agua:D}' AND versao = 2"));
        Assert.Equal(1L, await ContarAsync($"fichas WHERE id = '{pizza:D}' AND versao = 1"));

        var guardado = (await QueryAsync("SELECT desfazer::text FROM importacoes_cadastros", r => r.GetString(0))).Single();
        using (var json = System.Text.Json.JsonDocument.Parse(guardado))
        {
            var daAgua = json.RootElement.GetProperty("fichas").EnumerateArray().Single(f => f.GetProperty("produtoId").GetString() == agua.ToString("D"));
            Assert.Equal([(sal.ToString("D"), 5m)], daAgua.GetProperty("antes").GetProperty("itens").EnumerateArray().Select(i => (i.GetProperty("insumoId").GetString()!, i.GetProperty("quantidade").GetDecimal())));
            Assert.Equal([(queijo.ToString("D"), 10m), (sal.ToString("D"), 1m)], daAgua.GetProperty("depois").GetProperty("itens").EnumerateArray().Select(i => (i.GetProperty("insumoId").GetString()!, i.GetProperty("quantidade").GetDecimal())));
        }

        Assert.Equal(2, (await FiBodyAsync<FiDesfeita>(await SendAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal([(sal, 5m)], await FiItensAsync(agua));
        Assert.Empty(await FiItensAsync(pizza));
        Assert.Equal(0L, await ContarAsync($"fichas WHERE id = '{pizza:D}'"));
        Assert.Equal(1L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:desfazer-importacao'"));
        await AssertErrorAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono, new { }, HttpStatusCode.Conflict, "importacao-ja-desfeita");
    }

    [Fact]
    public async Task A_recipe_with_a_sub_recipe_is_refused_instead_of_being_erased()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var tomate = await InsumoComSaldoAsync(client, tokens.Dono, "Tomate", 1000m, 1000);
        var molho = await GravarFichaAsync(client, HttpMethod.Post, $"{Fichas}/receitas", tokens.Dono, new { nome = "Molho", medida = "ml", rendimento = 1000m, itens = new[] { new { insumoId = tomate, quantidade = 800m } } });
        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { receitaId = molho, quantidade = 200m } } });

        var previa = await FiPreviaAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Tomate;10;g\r\n");

        Assert.False(previa.Valida);
        var erro = Assert.Single(previa.Erros);
        Assert.Equal((2, "produto"), (erro.Linha, erro.Coluna));
        Assert.Contains("sub-receita", erro.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sale_after_the_import_takes_the_stock_and_freezes_the_cost_from_the_recipe_and_undoing_it_is_then_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;0,2;kg\r\n", id: id);
        await OkAsync(client, "/caixa/turnos", tokens.Dono, new { fundoCentavos = 0 });

        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var rodada = await LancadaAsync(client, tokens.Dono, comanda, new { produtoId = pizza, quantidade = 2 });
        Assert.Equal((1000m, 400m, 600m), await SaldoAsync(client, tokens.Dono, queijo));
        // 200 g at 5 cents the gram, twice: the cost comes from the imported recipe, frozen on the line.
        Assert.Equal([(2000L, true, 2)], await CustoCongeladoAsync(rodada.Itens[0].Id));

        var conta = await ContaAsync(client, tokens.Dono, comanda);
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", tokens.Dono, new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = conta.SaldoCentavos, versao = conta.Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", tokens.Dono, new { versao = await VersaoAsync(client, tokens.Dono, comanda) });
        Assert.Equal((600m, 0m, 600m), await SaldoAsync(client, tokens.Dono, queijo));
        Assert.Equal([("saida-venda", -400m)], await QueryAsync("SELECT tipo, quantidade FROM estoque_movimentos WHERE tipo LIKE 'saida-%'", r => (r.GetString(0), r.GetDecimal(1))));

        await AssertErrorAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono, new { }, HttpStatusCode.Conflict, "ficha-ja-usada-em-venda");
        Assert.Equal([(queijo, 200m)], await FiItensAsync(pizza));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:desfazer-importacao'"));
    }

    [Fact]
    public async Task Undoing_is_refused_when_the_recipe_was_edited_after_the_import()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;200;g\r\n", id: id);
        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = queijo, quantidade = 150m } } });

        await AssertErrorAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono, new { }, HttpStatusCode.Conflict, "ficha-alterada-depois");
        Assert.Equal([(queijo, 150m)], await FiItensAsync(pizza));
    }

    [Fact]
    public async Task Every_route_asks_for_the_session_and_the_permission_and_one_organization_never_sees_the_data_of_another()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var csv = FichasCabecalho + "Pizza;Queijo;200;g\r\n";
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, csv, id: id);

        var modelo = await FiBodyAsync<Dictionary<string, System.Text.Json.JsonElement>>(await SendAsync(client, HttpMethod.Get, FichasImp + "/modelo", tokens.Dono), HttpStatusCode.OK);
        Assert.Equal(["produto", "insumo", "quantidade", "unidade"], modelo["colunas"].EnumerateArray().Select(c => c.GetString()));

        // The stock keeper edits recipes but was not given the import; the waiter holds neither.
        foreach (var token in new[] { tokens.Estoquista, tokens.Garcom, tokens.SemCusto })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, FichasImp + "/modelo", token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, FichasImp + "/previa", token, FiArquivo(csv))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, FichasImp, token, FiAplicar(Guid.NewGuid(), csv))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", token)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, FichasImp + "/modelo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Post, FichasImp, "token-invalido", FiAplicar(Guid.NewGuid(), csv))).StatusCode);

        // The other organization sees neither the products nor the items of this one, and does not know the import.
        var deB = await FiPreviaAsync(client, tokens.DonoB, csv);
        Assert.False(deB.Valida);
        Assert.Equal([(2, "produto"), (2, "insumo")], deB.Erros.Select(e => (e.Linha, e.Coluna)));
        await AssertErrorAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.DonoB, new { }, HttpStatusCode.NotFound, "importacao-nao-encontrada");
        Assert.Equal([(pizza, 1)], await QueryAsync("SELECT id, versao FROM fichas", r => (r.GetGuid(0), r.GetInt32(1))));
    }

    [Fact]
    public async Task An_ambiguous_number_is_refused_with_line_column_and_reason()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        _ = await CardapioAsync(client, tokens.Dono);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);

        var previa = await FiPreviaAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;1.500;g\r\n");

        Assert.False(previa.Valida);
        var erro = Assert.Single(previa.Erros);
        Assert.Equal((2, "quantidade"), (erro.Linha, erro.Coluna));
        Assert.Contains("ambígua", erro.Mensagem, StringComparison.Ordinal);
        Assert.True((await FiPreviaAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;1,500;g\r\n")).Valida);
    }

    [Fact]
    public async Task A_profile_that_imports_but_cannot_edit_recipes_is_refused_and_nothing_is_written()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        _ = await CardapioAsync(client, tokens.Dono);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, "So importa fichas", [new(RuleEffect.Allow, "cardapio:ficha-importar")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{Garcom:D}'", r => r.GetInt32(0))).Single();
        var token = (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(Garcom, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
        var csv = FichasCabecalho + "Pizza;Queijo;200;g\r\n";

        var previa = await FiPreviaAsync(client, token, csv);
        Assert.False(previa.Valida);
        Assert.Equal((1, string.Empty), (previa.Erros.Single().Linha, previa.Erros.Single().Coluna));
        _ = await FiBodyAsync<FiPrevia>(await SendAsync(client, HttpMethod.Post, FichasImp, token, FiAplicar(Guid.NewGuid(), csv)), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(0L, await ContarAsync("fichas"));
        Assert.Equal(0L, await ContarAsync("importacoes_cadastros"));
    }

    /// <summary>
    /// Holds the advisory lock in a transaction, starts the requests half a second apart (so they queue in this order), says whether all of them finished within 2 s although the lock was held, then
    /// releases the lock and returns the answers.
    /// </summary>
    private async Task<(bool TerminouAntes, List<HttpResponseMessage> Respostas)> ComTravaAsync(string funcao, params Func<Task<HttpResponseMessage>>[] iniciar)
    {
        await using var conexao = new NpgsqlConnection(_appConnection);
        await conexao.OpenAsync();
        await using var transacao = await conexao.BeginTransactionAsync();
        await using (var comando = new NpgsqlCommand($"SELECT {funcao}(hashtextextended('fichas:{OrgA:D}', 0))", conexao, transacao))
        {
            _ = await comando.ExecuteScalarAsync();
        }

        var tarefas = new List<Task<HttpResponseMessage>>();
        foreach (var inicia in iniciar)
        {
            tarefas.Add(inicia());
            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }

        var terminouAntes = false;
        try
        {
            _ = await Task.WhenAll(tarefas).WaitAsync(TimeSpan.FromSeconds(2));
            terminouAntes = true;
        }
        catch (TimeoutException)
        {
        }

        await transacao.CommitAsync();
        return (terminouAntes, [.. await Task.WhenAll(tarefas)]);
    }

    [Fact]
    public async Task A_sale_launching_while_an_import_or_undo_holds_the_recipes_lock_waits_for_it_and_then_goes_through()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var versao = await VersaoAsync(client, tokens.Dono, comanda);

        var (terminouAntes, respostas) = await ComTravaAsync("pg_advisory_xact_lock", () => RodadaAsync(client, tokens.Dono, comanda, versao, new { produtoId = pizza, quantidade = 1 }));
        using (var resposta = respostas.Single())
        {
            Assert.False(terminouAntes, "the sale must wait while the recipes lock is held");
            Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        }

        Assert.Equal((1000m, 0m, 1000m), await SaldoAsync(client, tokens.Dono, queijo));
    }

    [Fact]
    public async Task An_undo_and_a_sale_in_flight_never_leave_a_sale_frozen_with_a_recipe_the_undo_removed()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, tokens.Dono);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;200;g\r\n", id: id);
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var versao = await VersaoAsync(client, tokens.Dono, comanda);

        // A sale already holds the recipes lock (shared); the undo arrives first and queues, then a new sale queues behind the undo.
        var (terminouAntes, respostas) = await ComTravaAsync(
            "pg_advisory_xact_lock_shared",
            () => SendAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono),
            () => RodadaAsync(client, tokens.Dono, comanda, versao, new { produtoId = pizza, quantidade = 1 }));

        _ = terminouAntes;
        var (desfeito, venda) = (respostas[0], respostas[1]);
        using (desfeito)
        using (venda)
        {
            Assert.Equal(HttpStatusCode.Created, venda.StatusCode);
            var congeladas = await ContarAsync("itens_comanda WHERE ficha_quantidade IS NOT NULL");
            var fichas = await ContarAsync($"fichas WHERE id = '{pizza:D}'");
            // Either the undo went first (no recipe, nothing frozen) or it was refused (busy or already sold) and the recipe stands: never both removed and frozen.
            Assert.True(
                (desfeito.StatusCode == HttpStatusCode.OK && congeladas == 0 && fichas == 0) || (desfeito.StatusCode == HttpStatusCode.Conflict && congeladas == 1 && fichas == 1),
                $"undo {desfeito.StatusCode}, frozen lines {congeladas}, recipes {fichas}");
        }
    }

    /// <summary>Holds a sale in flight (the recipes lock in shared mode) while <paramref name="durante"/> runs, then lets it commit.</summary>
    private async Task ComVendaEmCursoAsync(Func<Task> durante)
    {
        await using var conexao = new NpgsqlConnection(_appConnection);
        await conexao.OpenAsync();
        await using var transacao = await conexao.BeginTransactionAsync();
        await using (var comando = new NpgsqlCommand($"SELECT pg_advisory_xact_lock_shared(hashtextextended('fichas:{OrgA:D}', 0))", conexao, transacao))
        {
            _ = await comando.ExecuteScalarAsync();
        }

        try
        {
            await durante();
        }
        finally
        {
            await transacao.CommitAsync();
        }
    }

    [Fact]
    public async Task A_writer_meeting_a_sale_in_flight_gives_up_in_about_a_second_with_409_writes_nothing_never_holds_a_new_sale_and_works_when_repeated()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;200;g\r\n", id: id);
        var comanda = await AbrirAsync(client, tokens.Dono, "Mesa 1");
        var versao = await VersaoAsync(client, tokens.Dono, comanda);
        var novaPlanilha = FichasCabecalho + "Pizza;Queijo;150;g\r\nÁgua;Queijo;10;g\r\n";
        var limite = TimeSpan.FromSeconds(3);
        var (edicao, importacao, desfazer) = (default(TimeSpan), default(TimeSpan), default(TimeSpan));
        var (statusEdicao, statusImportacao, statusDesfazer) = (HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK);
        var codigos = new List<string>();
        var vendaDemorou = TimeSpan.Zero;
        var statusVenda = HttpStatusCode.OK;

        await ComVendaEmCursoAsync(async () =>
        {
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            using var e = await SendAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = queijo, quantidade = 150m } } });
            (statusEdicao, edicao) = (e.StatusCode, relogio.Elapsed);
            codigos.Add((await e.Content.ReadFromJsonAsync<Erro>())!.Codigo);

            relogio.Restart();
            using var i = await SendAsync(client, HttpMethod.Post, FichasImp, tokens.Dono, FiAplicar(Guid.NewGuid(), novaPlanilha));
            (statusImportacao, importacao) = (i.StatusCode, relogio.Elapsed);
            codigos.Add((await i.Content.ReadFromJsonAsync<Erro>())!.Codigo);

            relogio.Restart();
            using var d = await SendAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono);
            (statusDesfazer, desfazer) = (d.StatusCode, relogio.Elapsed);
            codigos.Add((await d.Content.ReadFromJsonAsync<Erro>())!.Codigo);

            // A launch meanwhile is not held: the writers never queue behind the sale.
            relogio.Restart();
            using var venda = await RodadaAsync(client, tokens.Dono, comanda, versao, new { produtoId = agua, quantidade = 1 });
            (statusVenda, vendaDemorou) = (venda.StatusCode, relogio.Elapsed);
        });

        Assert.Equal([HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict], [statusEdicao, statusImportacao, statusDesfazer]);
        Assert.Equal(["fichas-ocupadas", "fichas-ocupadas", "fichas-ocupadas"], codigos);
        Assert.All(new[] { edicao, importacao, desfazer }, t => Assert.InRange(t, TimeSpan.FromMilliseconds(500), limite));
        Assert.Equal(HttpStatusCode.Created, statusVenda);
        Assert.True(vendaDemorou < TimeSpan.FromSeconds(2), $"the launch took {vendaDemorou}");
        Assert.Equal(1L, await ContarAsync("importacoes_cadastros"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:desfazer-importacao'"));
        Assert.Equal([(queijo, 200m)], await FiItensAsync(pizza));

        // Nothing was written, so repeating after the sale committed works.
        using var depois = await SendAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = new[] { new { insumoId = queijo, quantidade = 150m } } });
        Assert.Equal(HttpStatusCode.OK, depois.StatusCode);
        Assert.Equal(new FiResumo(1, 0, 1, 0), await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;150;g\r\nÁgua;Queijo;10;g\r\n", HttpStatusCode.Created));
    }

    [Fact]
    public async Task The_recipes_importer_is_resolved_by_the_real_host()
    {
        await using var api = new Api(_appConnection);
        Assert.NotNull(api.Services.GetRequiredService<Flow4Tech.Estoque.Application.ImportadorDeFichas>());
    }

    [Fact]
    public async Task Undoing_never_removes_a_recipe_the_user_cleared_and_typed_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var sal = await InsumoComSaldoAsync(client, tokens.Dono, "Sal", 1000m, 5000);
        var id = Guid.NewGuid();
        _ = await FiApplyAsync(client, tokens.Dono, FichasCabecalho + "Pizza;Queijo;200;g\r\nÁgua;Sal;5;g\r\n", id: id);

        // The user clears the imported recipe (the row goes away) and types their own: its version goes on (F4-0270) instead of repeating the 1 the import made; the stored lines are still compared.
        using (var limpa = await SendAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 1, itens = Array.Empty<object>() }))
        {
            Assert.True(limpa.IsSuccessStatusCode, await limpa.Content.ReadAsStringAsync());
        }

        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = sal, quantidade = 7m } } });
        Assert.Equal(1L, await ContarAsync($"fichas WHERE id = '{pizza:D}' AND versao = 2"));

        await AssertErrorAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", tokens.Dono, new { }, HttpStatusCode.Conflict, "ficha-alterada-depois");
        Assert.Equal([(sal, 7m)], await FiItensAsync(pizza));
        Assert.Equal([(sal, 5m)], await FiItensAsync(agua));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'ficha:desfazer-importacao'"));
        _ = queijo;
    }

    [Fact]
    public async Task A_batch_naming_the_same_product_twice_is_invalid_not_a_database_error()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        var gestao = api.Services.GetRequiredService<Flow4Tech.Estoque.Application.GestaoDeFichas>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        Flow4Tech.Estoque.Domain.Componente[] linha = [new(queijo, null, 5m, 0)];

        var duplicada = await gestao.SalvarProdutosAsync(request, [new(agua, 0, linha), new(pizza, 0, linha), new(agua, 0, linha)]);
        Assert.Equal((Flow4Tech.Estoque.Application.ResultadoDaFicha.Invalido, (int?)2), (duplicada.Resultado, duplicada.Posicao));
        Assert.Equal(0L, await ContarAsync("fichas"));
    }

    [Fact]
    public async Task A_batch_with_one_stale_or_invalid_recipe_writes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, tokens.Dono);
        var queijo = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        _ = await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", tokens.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        var gestao = api.Services.GetRequiredService<Flow4Tech.Estoque.Application.GestaoDeFichas>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        Flow4Tech.Estoque.Domain.Componente[] linha(decimal q) => [new(queijo, null, q, 0)];

        // The first is fine, the second is stale (the pizza is at version 1): the first is not written either.
        var velha = await gestao.SalvarProdutosAsync(request, [new(agua, 0, linha(5m)), new(pizza, 0, linha(7m))]);
        Assert.Equal((Flow4Tech.Estoque.Application.ResultadoDaFicha.VersaoDesatualizada, (int?)1), (velha.Resultado, velha.Posicao));
        // An unknown item in the second: same.
        var invalida = await gestao.SalvarProdutosAsync(request, [new(agua, 0, linha(5m)), new(pizza, 1, [new(Guid.NewGuid(), null, 7m, 0)])]);
        Assert.Equal((Flow4Tech.Estoque.Application.ResultadoDaFicha.Invalido, (int?)1), (invalida.Resultado, invalida.Posicao));

        Assert.Equal(1L, await ContarAsync("fichas"));
        Assert.Equal([(queijo, 100m)], await FiItensAsync(pizza));
        Assert.Empty(await FiItensAsync(agua));

        var boa = await gestao.SalvarProdutosAsync(request, [new(agua, 0, linha(5m)), new(pizza, 1, linha(7m))]);
        Assert.Equal(Flow4Tech.Estoque.Application.ResultadoDaFicha.Ok, boa.Resultado);
        Assert.Equal([1, 2], boa.Versoes);
        Assert.Equal([(queijo, 7m)], await FiItensAsync(pizza));
    }

    [Fact]
    public async Task The_number_of_database_commands_of_an_import_and_of_its_undo_does_not_grow_with_the_number_of_recipes()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var categoria = Guid.NewGuid();
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "INSERT INTO categorias (id, organizacao_id, nome, criada_em, atualizada_em) VALUES (@c, @o, 'Pratos', now(), now())", ("c", categoria), ("o", OrgA));
            await Exec(tx, "INSERT INTO produtos (id, organizacao_id, categoria_id, codigo, nome, preco_centavos, criado_em, atualizado_em) SELECT gen_random_uuid(), @o, @c, 'P' || i, 'Produto ' || lpad(i::text, 3, '0'), 1000, now(), now() FROM generate_series(0, 59) i", ("o", OrgA), ("c", categoria));
        });
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Queijo", 1000m, 5000);
        _ = await InsumoComSaldoAsync(client, tokens.Dono, "Tomate", 1000m, 5000);
        static string Planilha(int de, int ate) => FichasCabecalho + string.Concat(Enumerable.Range(de, ate - de).SelectMany(i => new[] { $"Produto {i:000};Queijo;{(i % 90) + 1};g\r\n", $"Produto {i:000};Tomate;2;g\r\n" }));

        async Task<(int Aplicar, int Desfazer)> ContarAsync2(int de, int ate)
        {
            var id = Guid.NewGuid();
            var aplicar = await ComandosDoPedidoAsync(client, tokens.Dono, FichasImp, FiAplicar(id, Planilha(de, ate)), HttpStatusCode.Created);
            return (aplicar, await ComandosDoPedidoAsync(client, tokens.Dono, $"{FichasImp}/{id}/desfazer", null, HttpStatusCode.OK));
        }

        var pouco = await ContarAsync2(0, 4);
        var muito = await ContarAsync2(4, 60);
        Assert.True(muito.Aplicar - pouco.Aplicar <= 3, $"apply: {pouco.Aplicar} commands for 4 recipes, {muito.Aplicar} for 56");
        Assert.True(muito.Desfazer - pouco.Desfazer <= 3, $"undo: {pouco.Desfazer} commands for 4 recipes, {muito.Desfazer} for 56");
    }

    /// <summary>
    /// Sends a POST and returns how many database commands it ran. They are told apart by the trace id of the request: the other test classes run in parallel in this process and every test container
    /// uses the same database name, so counting by database also counted theirs (F4-0273).
    /// </summary>
    private static async Task<int> ComandosDoPedidoAsync(HttpClient client, string token, string rota, object? corpo, HttpStatusCode esperado)
    {
        var trace = ActivityTraceId.CreateRandom();
        var comandos = 0;
        using var ouvinte = new ActivityListener
        {
            ShouldListenTo = fonte => fonte.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = a =>
            {
                if (a.TraceId == trace)
                {
                    _ = Interlocked.Increment(ref comandos);
                }
            },
        };
        ActivitySource.AddActivityListener(ouvinte);
        using var pedido = new HttpRequestMessage(HttpMethod.Post, new Uri(rota, UriKind.Relative)) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        pedido.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");
        using var resposta = await client.SendAsync(pedido);
        Assert.Equal(esperado, resposta.StatusCode);
        Assert.True(Volatile.Read(ref comandos) > 0, "no command was seen: the trace id did not reach the request");
        return Volatile.Read(ref comandos);
    }
}
