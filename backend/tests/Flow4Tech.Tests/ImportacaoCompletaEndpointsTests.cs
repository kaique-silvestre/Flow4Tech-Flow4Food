using System.Net;
using System.Net.Http.Json;
using System.Text;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0313: the bulk import of suppliers, tables, payment methods and opening balances through the real authenticated routes (same fixture as the comandas): preview, apply under a mode, undo, the saved column
/// mapping, the background run above 500 rows with its error report, hostile files and the separation between organizations.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record IcmModelo(string Tipo, List<string> Colunas, List<string> Modos, int LinhasEmSegundoPlano);

    private sealed record IcmExecucao(Guid Id, string Estado, int Progresso, int TotalLinhas, IcResumo? Resumo, int Erros, string? Motivo);

    private sealed record IcmHistorico(List<IcmItemDoHistorico> Importacoes);

    private sealed record IcmItemDoHistorico(Guid Id, bool Desfeita);

    private sealed record IcmMapeamento(Dictionary<string, string> Colunas);

    private static object IcmCorpo(Guid id, string csv, string? modo = null, Dictionary<string, string>? mapeamento = null, bool salvar = false) =>
        new { importacaoId = id, formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)), modo, mapeamento, salvarMapeamento = salvar };

    private static object IcmPrevia(string csv, string? modo = null, Dictionary<string, string>? mapeamento = null) =>
        new { formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)), modo, mapeamento };

    private static async Task<IcmExecucao> IcmEsperarAsync(HttpClient client, string token, Guid id)
    {
        for (var i = 0; i < 120; i++)
        {
            var e = await BodyAsync<IcmExecucao>(await SendAsync(client, HttpMethod.Get, $"/importacao/execucoes/{id}", token), HttpStatusCode.OK);
            if (e.Estado is "concluida" or "falhou")
            {
                return e;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException("The background import did not end.");
    }

    [Fact]
    public async Task Suppliers_preview_writes_nothing_apply_audits_once_modes_apply_and_undo_deactivates_what_was_created()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        const string cabecalho = "nome;cnpj;contato;telefone;email\r\n";
        var csv = cabecalho + "Distribuidora Boa Mesa;11.222.333/0001-81;Carlos;1133334444;vendas@exemplo.com\r\nHortifruti do Zé;;;;\r\n";

        var modelo = await BodyAsync<IcmModelo>(await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/modelo", t.Dono), HttpStatusCode.OK);
        Assert.Equal(["nome", "cnpj", "contato", "telefone", "email"], modelo.Colunas);
        Assert.Equal(500, modelo.LinhasEmSegundoPlano);

        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores/previa", t.Dono, IcmPrevia(csv)), HttpStatusCode.OK);
        Assert.Equal(new IcResumo(2, 0, 0, 0), previa.Resumo);
        Assert.Equal(0L, await CountAsync("fornecedores"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'fornecedor:importar'"));

        // "so-atualizar" never creates; "criar" creates.
        var soAtualizar = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), csv, "so-atualizar")), HttpStatusCode.OK);
        Assert.Equal(new IcResumo(0, 0, 2, 0), soAtualizar.Resumo);
        Assert.Equal(0L, await CountAsync("fornecedores"));

        var id = Guid.NewGuid();
        var aplicada = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(id, csv, "criar")), HttpStatusCode.Created);
        Assert.Equal(new IcResumo(2, 0, 0, 0), aplicada.Resumo);
        Assert.Equal(2L, await CountAsync("fornecedores WHERE ativo"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'fornecedor:importar' AND depois::text LIKE '%modo\": \"criar%' AND depois::text NOT LIKE '%Boa Mesa%' AND depois::text NOT LIKE '%vendas@%'"));

        // Same file again: nothing changes. "criar" does not fill what is missing; "criar-e-atualizar" fills the blank contact of the second one.
        Assert.Equal(new IcResumo(0, 0, 2, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), csv)), HttpStatusCode.OK)).Resumo);
        var completo = cabecalho + "Hortifruti do Ze;;Ana;11988887766;\r\n";
        Assert.Equal(new IcResumo(0, 0, 1, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), completo, "criar")), HttpStatusCode.OK)).Resumo);
        var segunda = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 0, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(segunda, completo)), HttpStatusCode.Created)).Resumo);
        Assert.Equal(1L, await CountAsync("fornecedores WHERE contato = 'Ana' AND telefone = '11988887766'"));

        // Only the newest can be undone: the first is refused, the newest clears what it filled.
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-nao-recente");
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"/importacao/{segunda}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(0L, await CountAsync("fornecedores WHERE contato IS NOT NULL AND nome LIKE 'Hortifruti%'"));
        Assert.Equal(2, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(0L, await CountAsync("fornecedores WHERE ativo"));
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-ja-desfeita");
        var historico = await BodyAsync<IcmHistorico>(await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/historico", t.Dono), HttpStatusCode.OK);
        Assert.Equal(2, historico.Importacoes.Count);
        Assert.All(historico.Importacoes, i => Assert.True(i.Desfeita));
    }

    [Fact]
    public async Task Whoever_holds_only_the_import_permission_is_refused_for_a_kind_whose_module_permission_it_lacks()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(request, "So importa", [new RegraDeAcesso(RuleEffect.Allow, "importacao:executar"), new RegraDeAcesso(RuleEffect.Allow, "importacao:desfazer")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(request, Garcom2, perfil.Id!.Value));
        var versao = (await QueryAsync(OrgA, UnitA, $"SELECT versao_credencial FROM contas WHERE id = '{Garcom2:D}'", r => r.GetInt32(0))).Single();
        var token = (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(Garcom2, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
        var csv = "nome;cnpj;contato;telefone;email\r\nFornecedor Z;;;;\r\n";

        using (var previa = await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores/previa", token, IcmPrevia(csv)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, previa.StatusCode);
        }

        using (var aplicar = await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", token, IcmCorpo(Guid.NewGuid(), csv)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, aplicar.StatusCode);
        }

        Assert.Equal(0L, await CountAsync("fornecedores"));
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(id, csv))).StatusCode);
        using var desfazer = await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", token);
        Assert.Equal(HttpStatusCode.Forbidden, desfazer.StatusCode);
        Assert.Equal(1L, await CountAsync("fornecedores WHERE ativo"));
    }

    [Fact]
    public async Task The_new_routes_need_their_permission_refuse_hostile_files_and_keep_organizations_apart()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var csv = "nome;cnpj;contato;telefone;email\r\nFornecedor A;;;;\r\n";

        using (var negada = await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Garcom, IcmCorpo(Guid.NewGuid(), csv)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negada.StatusCode);
        }

        using (var semSessao = await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/modelo", null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, semSessao.StatusCode);
        }

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Get, "/importacao/clientes/modelo", t.Dono), HttpStatusCode.NotFound, "tipo-invalido");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), "nome;cnpj\r\n=HYPERLINK(\"http://x\");\r\n")), HttpStatusCode.BadRequest, "arquivo-com-formula");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, new { importacaoId = Guid.NewGuid(), formato = "xlsx", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("isto nao e uma planilha")) }), HttpStatusCode.BadRequest, "arquivo-invalido");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), csv, "inventado")), HttpStatusCode.BadRequest, "invalido");

        var linhas = new StringBuilder("nome;cnpj;contato;telefone;email\r\n");
        for (var i = 0; i < 2001; i++)
        {
            linhas.Append(CultureInfo_Invariante(i)).Append(";;;;\r\n");
        }

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores/previa", t.Dono, IcmPrevia(linhas.ToString())), HttpStatusCode.BadRequest, "linhas-demais");

        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(1, 0, 0, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(id, csv)), HttpStatusCode.Created)).Resumo);

        // Another organization sees none of it (not even to undo it by its real id), and the same id and file there is a new import of its own.
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.DonoB), HttpStatusCode.NotFound, "importacao-nao-encontrada");
        var daB = await BodyAsync<IcmHistorico>(await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/historico", t.DonoB), HttpStatusCode.OK);
        Assert.Empty(daB.Importacoes);
        Assert.Equal(new IcResumo(1, 0, 0, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.DonoB, IcmCorpo(id, csv)), HttpStatusCode.Created)).Resumo);
        Assert.Equal(1L, (await QueryAsync(OrgB, UnitB, "SELECT count(*) FROM fornecedores", r => r.GetInt64(0))).Single());
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"/importacao/{Guid.NewGuid()}/desfazer", t.DonoB), HttpStatusCode.NotFound, "importacao-nao-encontrada");
    }

    private static string CultureInfo_Invariante(int i) => $"Fornecedor {i.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    [Fact]
    public async Task Tables_and_payment_methods_follow_the_modes_and_their_undo_retires_what_was_created()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await CreateTableAsync(client, t.Dono, "5");

        var mesas = "identificacao;capacidade\r\n5;8\r\n6;4\r\nVaranda 1;\r\n";
        Assert.Equal(new IcResumo(0, 1, 2, 0), (await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, "/importacao/mesas/previa", t.Dono, IcmPrevia(mesas, "so-atualizar")), HttpStatusCode.OK)).Resumo);
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 1, 0, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/mesas", t.Dono, IcmCorpo(id, mesas)), HttpStatusCode.Created)).Resumo);
        Assert.Equal(3L, await CountAsync("mesas WHERE ativa"));
        Assert.Equal(1L, await CountAsync("mesas WHERE identificacao = '5' AND capacidade = 8"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'mesa:importar'"));
        Assert.Equal(3, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(0L, await CountAsync("mesas WHERE ativa AND identificacao <> '5'"));
        Assert.Equal(1L, await CountAsync("mesas WHERE identificacao = '5' AND ativa AND capacidade IS NULL"));

        var metodos = "nome;ativo\r\nVale Alimentação;sim\r\nCheque;nao\r\nPix;nao\r\n";
        var idMetodos = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 0, 1, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/metodos-de-pagamento", t.Dono, IcmCorpo(idMetodos, metodos)), HttpStatusCode.Created)).Resumo);
        Assert.Equal(1L, await CountAsync("metodos_pagamento WHERE nome = 'Pix' AND ativo"));
        Assert.Equal(1L, await CountAsync("metodos_pagamento WHERE nome = 'Cheque' AND NOT ativo"));
        Assert.Equal(new IcResumo(0, 1, 1, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/metodos-de-pagamento", t.Dono, IcmCorpo(Guid.NewGuid(), "nome;ativo\r\nCheque;sim\r\nVale Alimentação;sim\r\n")), HttpStatusCode.Created)).Resumo);
        Assert.Equal(1L, await CountAsync("metodos_pagamento WHERE nome = 'Cheque' AND ativo"));
    }

    [Fact]
    public async Task Opening_balances_go_through_the_stock_book_once_and_undo_reverses_them_until_the_item_moves_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        using (var farinha = await SendAsync(client, HttpMethod.Post, "/estoque/insumos", t.Dono, new { nome = "Farinha", categoria = "secos", unidadeBase = "g", controlaEstoque = true }))
        {
            Assert.Equal(HttpStatusCode.Created, farinha.StatusCode);
        }

        var csv = "insumo;quantidade;medida;valor-total\r\nFarinha;25;kg;112,50\r\n";
        var id = Guid.NewGuid();
        var aplicada = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/saldos-iniciais", t.Dono, IcmCorpo(id, csv)), HttpStatusCode.Created);
        Assert.Equal(new IcResumo(1, 0, 0, 11250), aplicada.Resumo);
        Assert.Equal(1L, await CountAsync("estoque_movimentos WHERE tipo = 'saldo-inicial' AND quantidade = 25000"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'saldo-inicial:importar'"));

        // The same sheet again writes nothing; another value for the same item is refused with the line.
        Assert.Equal(new IcResumo(0, 0, 1, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/saldos-iniciais", t.Dono, IcmCorpo(Guid.NewGuid(), csv)), HttpStatusCode.OK)).Resumo);
        var recusada = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, "/importacao/saldos-iniciais", t.Dono, IcmCorpo(Guid.NewGuid(), "insumo;quantidade\r\nFarinha;3\r\nNaoExiste;1\r\n")), HttpStatusCode.UnprocessableEntity);
        Assert.Equal([(2, "quantidade"), (3, "insumo")], recusada.Erros.Select(e => (e.Linha, e.Coluna)));

        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(1L, await CountAsync("estoque_movimentos WHERE tipo = 'estorno'"));
        Assert.Equal(0m, (await QueryAsync(OrgA, UnitA, "SELECT COALESCE(sum(quantidade), 0) FROM estoque_saldos", r => r.GetDecimal(0))).Single());
    }

    [Fact]
    public async Task The_saved_mapping_comes_back_on_the_next_import_and_the_preview_uses_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var arquivo = "Razão social;CNPJ da empresa\r\nMercado Central;\r\n";

        var semMapa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores/previa", t.Dono, IcmPrevia("Empresa;Telefone fixo\r\nMercado Central;\r\n")), HttpStatusCode.OK);
        Assert.False(semMapa.Valida);

        using (var ruim = await SendAsync(client, HttpMethod.Put, "/importacao/fornecedores/mapeamento", t.Dono, new { colunas = new Dictionary<string, string> { ["Empresa"] = "inexistente" } }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, ruim.StatusCode);
        }

        var mapa = new Dictionary<string, string> { ["Empresa"] = "nome", ["Telefone fixo"] = "telefone" };
        var salvo = await BodyAsync<IcmMapeamento>(await SendAsync(client, HttpMethod.Put, "/importacao/fornecedores/mapeamento", t.Dono, new { colunas = mapa }), HttpStatusCode.OK);
        Assert.Equal(mapa, salvo.Colunas);
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'importacao:mapeamento-salvar'"));

        // A new import, no mapping sent: the saved one is used. A mapping sent with the apply and "salvar" replaces it.
        var comMapa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores/previa", t.Dono, IcmPrevia("Empresa;Telefone fixo\r\nMercado Central;1133334444\r\n")), HttpStatusCode.OK);
        Assert.True(comMapa.Valida);
        Assert.Equal(new IcResumo(1, 0, 0, 0), comMapa.Resumo);
        var outro = new Dictionary<string, string> { ["Razão social"] = "nome", ["CNPJ da empresa"] = "cnpj" };
        Assert.Equal(new IcResumo(1, 0, 0, 0), (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", t.Dono, IcmCorpo(Guid.NewGuid(), arquivo, null, outro, true)), HttpStatusCode.Created)).Resumo);
        Assert.Equal(outro, (await BodyAsync<IcmMapeamento>(await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/mapeamento", t.Dono), HttpStatusCode.OK)).Colunas);
        Assert.Empty((await BodyAsync<IcmMapeamento>(await SendAsync(client, HttpMethod.Get, "/importacao/fornecedores/mapeamento", t.DonoB), HttpStatusCode.OK)).Colunas);
    }

    [Fact]
    public async Task A_large_import_runs_in_the_background_with_state_a_notice_and_an_error_report_and_applies_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var bom = new StringBuilder("identificacao;capacidade\r\n");
        for (var i = 1; i <= 501; i++)
        {
            bom.Append('M').Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(";4\r\n");
        }

        var id = Guid.NewGuid();
        using (var aceita = await SendAsync(client, HttpMethod.Post, "/importacao/mesas", t.Dono, IcmCorpo(id, bom.ToString())))
        {
            Assert.Equal(HttpStatusCode.Accepted, aceita.StatusCode);
        }

        var fim = await IcmEsperarAsync(client, t.Dono, id);
        Assert.Equal(("concluida", 100, 501), (fim.Estado, fim.Progresso, fim.TotalLinhas));
        Assert.Equal(new IcResumo(501, 0, 0, 0), fim.Resumo);
        Assert.Equal(501L, await CountAsync("mesas WHERE identificacao LIKE 'M%'"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'mesa:importar'"));
        Assert.Equal(1L, await CountAsync("avisos WHERE tipo = 'importacao-concluida' AND chave LIKE 'importacao:%'"));
        Assert.Equal(1L, await CountAsync("importacao_execucoes WHERE conteudo IS NULL AND estado = 'concluida'"));

        // Sending the same id again answers the finished import and never applies twice; the state is readable from the other organization as "not found".
        using (var repetida = await SendAsync(client, HttpMethod.Post, "/importacao/mesas", t.Dono, IcmCorpo(id, bom.ToString())))
        {
            Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        }

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Get, $"/importacao/execucoes/{id}", t.DonoB), HttpStatusCode.NotFound, "importacao-nao-encontrada");

        // A bad row in a large sheet ends as "falhou", nothing is written, and the CSV report names the line and the column (never the cell).
        var ruim = new StringBuilder("identificacao;capacidade\r\n");
        for (var i = 1; i <= 500; i++)
        {
            ruim.Append('N').Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(";4\r\n");
        }

        ruim.Append("N501;muitas\r\n");
        var idRuim = Guid.NewGuid();
        using (var aceita = await SendAsync(client, HttpMethod.Post, "/importacao/mesas", t.Dono, IcmCorpo(idRuim, ruim.ToString())))
        {
            Assert.Equal(HttpStatusCode.Accepted, aceita.StatusCode);
        }

        var falhou = await IcmEsperarAsync(client, t.Dono, idRuim);
        Assert.Equal(("falhou", 1), (falhou.Estado, falhou.Erros));
        Assert.Equal(0L, await CountAsync("mesas WHERE identificacao LIKE 'N%'"));
        using var relatorio = await SendAsync(client, HttpMethod.Get, $"/importacao/execucoes/{idRuim}/erros", t.Dono);
        Assert.Equal(HttpStatusCode.OK, relatorio.StatusCode);
        var csv = await relatorio.Content.ReadAsStringAsync();
        Assert.Contains("502;capacidade;", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("muitas", csv, StringComparison.Ordinal);
    }
}
