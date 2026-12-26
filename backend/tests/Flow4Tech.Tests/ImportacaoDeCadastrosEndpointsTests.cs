using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0235: the imports of customers, open commissions and open bills through the real authenticated routes (same fixture as the comandas). The preview writes nothing; the apply is all or nothing, idempotent,
/// audited once with counts and undone as a whole; a hostile or oversized file is refused; permissions and organizations are separated.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string ImpClientes = "/clientes/importacao";

    private const string ImpComissoes = "/equipe/comissoes/importacao";

    private const string ImpContas = "/financeiro/contas-a-pagar/importacao";

    private sealed record IcErro(int Linha, string Coluna, string Mensagem);

    private sealed record IcItem(int Linha, string Chave, string Acao);

    private sealed record IcResumo(int Criados, int Atualizados, int SemMudanca, long TotalCentavos);

    private sealed record IcPrevia(bool Valida, List<IcErro> Erros, List<IcItem> Itens, IcResumo Resumo);

    private sealed record IcAplicada(Guid ImportacaoId, bool JaAplicada, IcResumo Resumo);

    private sealed record IcDesfeita(Guid ImportacaoId, int Revertidos);

    private sealed record IcCodigo(string Codigo, int? Linha);

    private sealed record IcConta(Guid Id, string Descricao, string Categoria, long ValorCentavos, DateOnly VenceEm, string Situacao);

    private sealed record IcContas(List<IcConta> Contas);

    private static object IcArquivo(string csv, string formato = "csv") => new { formato, conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)) };

    private static object IcAplicar(Guid id, string csv) => new { importacaoId = id, formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)) };

    private static async Task<IcResumo> IcApplyAsync(HttpClient client, string token, string rota, string csv, HttpStatusCode esperado = HttpStatusCode.Created, Guid? id = null)
    {
        var r = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, rota, token, IcAplicar(id ?? Guid.NewGuid(), csv)), esperado);
        return r.Resumo;
    }

    private static async Task IcExpectCodeAsync(HttpResponseMessage response, HttpStatusCode status, string codigo)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal(codigo, (await response.Content.ReadFromJsonAsync<IcCodigo>())!.Codigo);
        }
    }

    private const string IcCabecalhoDeClientes = "nome;telefone;email;documento;consentimento\r\n";

    private const string IcDoisClientes = IcCabecalhoDeClientes
        + "Maria Souza;(11) 98888-7766;maria@exemplo.com;123.456.789-09;sim\r\n"
        + "João Pereira;11 3333-4455;;;sim\r\n";

    [Fact]
    public async Task Customers_preview_writes_nothing_apply_is_idempotent_and_audits_once_without_personal_data()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var modelo = await BodyAsync<Dictionary<string, System.Text.Json.JsonElement>>(await SendAsync(client, HttpMethod.Get, ImpClientes + "/modelo", t.Dono), HttpStatusCode.OK);
        Assert.Equal(2000, modelo["linhasMaximas"].GetInt32());

        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, IcArquivo(IcDoisClientes)), HttpStatusCode.OK);
        Assert.True(previa.Valida);
        Assert.Equal(new IcResumo(2, 0, 0, 0), previa.Resumo);
        Assert.Equal(["Maria Souza", "João Pereira"], previa.Itens.Select(i => i.Chave));
        Assert.Equal(0L, await CountAsync("clientes"));
        Assert.Equal(0L, await CountAsync("importacoes_cadastros"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao LIKE 'cliente:%importa%'"));

        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 0, 0, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcDoisClientes, id: id));
        Assert.Equal(2L, await CountAsync("clientes"));
        Assert.Equal(2L, await CountAsync("clientes WHERE consentimento_concedido AND consentimento_finalidade = 'importacao-legado' AND consentimento_por IS NOT NULL"));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'cliente:importar' AND resultado = 'sucesso'"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE (depois::text LIKE '%98888%' OR depois::text LIKE '%Maria%' OR depois::text LIKE '%123456789%')"));

        // The same id with the same file answers the first result; with another file it is refused; a new id with the same file changes nothing.
        var repetida = await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, ImpClientes, t.Dono, IcAplicar(id, IcDoisClientes)), HttpStatusCode.OK);
        Assert.True(repetida.JaAplicada);
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes, t.Dono, IcAplicar(id, IcCabecalhoDeClientes + "Outra Pessoa;11 97777-1111;;;sim\r\n")), HttpStatusCode.Conflict, "importacao-id-reutilizado");
        Assert.Equal(new IcResumo(0, 0, 2, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcDoisClientes, HttpStatusCode.OK));
        Assert.Equal(2L, await CountAsync("clientes"));
        Assert.Equal(1L, await CountAsync("importacoes_cadastros"));
    }

    [Fact]
    public async Task Customers_with_a_wrong_row_are_refused_whole_with_the_line_the_column_and_the_reason()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var csv = IcCabecalhoDeClientes
            + "Ana Lima;11 98888-7766;;;sim\r\n"
            + "Bia Costa;123;;;sim\r\n"
            + "Caio Dias;;;;sim\r\n"
            + "Duda Reis;11 97777-6655;;;talvez\r\n"
            + "Edu Melo;11 98888-7766;;;sim\r\n";

        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, IcArquivo(csv)), HttpStatusCode.OK);
        Assert.False(previa.Valida);
        Assert.Equal([(3, "telefone"), (4, "documento"), (5, "consentimento"), (6, "telefone")], previa.Erros.Select(e => (e.Linha, e.Coluna)));
        Assert.All(previa.Erros, e => Assert.False(string.IsNullOrWhiteSpace(e.Mensagem)));

        var recusada = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpClientes, t.Dono, IcAplicar(Guid.NewGuid(), csv)), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(4, recusada.Erros.Count);
        Assert.Equal(0L, await CountAsync("clientes"));
        Assert.Equal(0L, await CountAsync("importacoes_cadastros"));
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao = 'cliente:importar'"));
    }

    [Fact]
    public async Task Customers_found_by_document_only_get_the_missing_contacts_and_undoing_reverts_created_and_updated_but_only_the_newest_import()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var antiga = await RegisterCustomerAsync(client, t.Dono, NovoCliente("Maria Souza", documento: "123.456.789-09", email: "maria@casa.com"));

        var primeira = Guid.NewGuid();
        Assert.Equal(new IcResumo(1, 1, 0, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Maria de Souza;11 98888-7766;outro@x.com;12345678909;sim\r\nJoão Pereira;11 3333-4455;;;sim\r\n", id: primeira));
        var depois = await BodyAsync<ClienteBody>(await SendAsync(client, HttpMethod.Get, $"/clientes/{antiga.Id}", t.Dono), HttpStatusCode.OK);
        Assert.Equal(("Maria Souza", "11988887766", "maria@casa.com"), (depois.Nome, depois.Telefone, depois.Email));

        var segunda = Guid.NewGuid();
        Assert.Equal(new IcResumo(1, 0, 1, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Nova Pessoa;11 95555-4444;;;sim\r\nJoão Pereira;11 3333-4455;;;sim\r\n", id: segunda));

        // Staff edits the e-mail the import did not touch and the phone it filled: undoing leaves the edited phone alone.
        var editado = await BodyAsync<ClienteBody>(await SendAsync(client, HttpMethod.Put, $"/clientes/{antiga.Id}", t.Dono, new { nome = "Maria Souza", telefone = "11911112222", email = "maria@casa.com", documento = "12345678909" }), HttpStatusCode.OK);
        Assert.Equal("11911112222", editado.Telefone);

        // Only the newest import can be undone.
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{primeira}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-nao-recente");
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{segunda}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{segunda}/desfazer", t.Dono), HttpStatusCode.Conflict, "importacao-ja-desfeita");

        var desfeita = await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK);
        Assert.Equal(1, desfeita.Revertidos);
        var revertida = await BodyAsync<ClienteBody>(await SendAsync(client, HttpMethod.Get, $"/clientes/{antiga.Id}", t.Dono), HttpStatusCode.OK);
        Assert.Equal(("11911112222", "maria@casa.com", "Maria Souza"), (revertida.Telefone, revertida.Email, revertida.Nome));
        Assert.Equal(2L, await CountAsync("clientes WHERE estado = 'anonimizado'"));
        Assert.Equal(1L, await CountAsync("clientes WHERE estado = 'ativo'"));
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'cliente:desfazer-importacao'"));
    }

    [Fact]
    public async Task A_formula_a_fake_workbook_an_oversized_file_and_garbage_are_refused_before_anything_is_planned()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var formula = await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, IcArquivo(IcCabecalhoDeClientes + "=HYPERLINK(\"http://x\");11 98888-7766;;;sim\r\n"));
        Assert.Equal(HttpStatusCode.BadRequest, formula.StatusCode);
        var corpo = (await formula.Content.ReadFromJsonAsync<IcCodigo>())!;
        Assert.Equal(("arquivo-com-formula", 2), (corpo.Codigo, corpo.Linha));
        formula.Dispose();

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes, t.Dono, IcAplicar(Guid.NewGuid(), "=1+1")), HttpStatusCode.BadRequest, "arquivo-com-formula");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, IcArquivo(IcDoisClientes, "xlsx")), HttpStatusCode.BadRequest, "arquivo-invalido");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, new { formato = "csv", conteudoBase64 = "%%%" }), HttpStatusCode.BadRequest, "formato-invalido");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes + "/previa", t.Dono, IcArquivo(IcCabecalhoDeClientes + new string('A', 1_100_000))), HttpStatusCode.BadRequest, "arquivo-grande");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, ImpClientes, t.Dono, IcAplicar(Guid.Empty, IcDoisClientes)), HttpStatusCode.BadRequest, "invalido");
        Assert.Equal(0L, await CountAsync("clientes"));
    }

    [Fact]
    public async Task Every_import_route_asks_for_the_session_and_its_own_permission_and_one_organization_never_sees_the_import_of_another()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var id = Guid.NewGuid();
        _ = await IcApplyAsync(client, t.Dono, ImpClientes, IcDoisClientes, id: id);

        foreach (var rota in new[] { ImpClientes, ImpComissoes, ImpContas })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, rota + "/modelo", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, rota + "/modelo", t.Garcom)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, rota + "/previa", t.Garcom, IcArquivo(IcDoisClientes))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, rota, t.Garcom, IcAplicar(Guid.NewGuid(), IcDoisClientes))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, $"{rota}/{id}/desfazer", t.Garcom)).StatusCode);
        }

        // "Mudo" registers and edits customers but was not given the import permission.
        var mudo = await GiveMaskedCustomerProfileAsync(api);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, ImpClientes, mudo, IcAplicar(Guid.NewGuid(), IcDoisClientes))).StatusCode);

        // The other organization: its own import of the same file is independent and the first one's id is unknown to it.
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{id}/desfazer", t.DonoB), HttpStatusCode.NotFound, "importacao-nao-encontrada");
        Assert.Equal(new IcResumo(2, 0, 0, 0), await IcApplyAsync(client, t.DonoB, ImpClientes, IcDoisClientes));
        Assert.Equal(2L, (await QueryAsync(OrgB, UnitB, "SELECT count(*) FROM clientes", r => r.GetInt64(0))).Single());
        Assert.Equal(2L, await CountAsync("clientes"));
    }

    [Fact]
    public async Task Open_commissions_become_owed_entries_per_waiter_idempotent_by_waiter_and_origin_then_undo_deletes_them_unless_one_was_paid()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await CmTeamAsync(client, t.Dono);
        var cab = "garcom;origem;valor;data\r\n";
        var csv = cab + "Maria Souza;comanda 1020;12,50;15/11/2026\r\nAna Lima;comanda 7;5,00;\r\n";

        // Unknown waiter, bad value, bad date: refused with the line and the reason, nothing written.
        var ruim = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpComissoes, t.Dono, IcAplicar(Guid.NewGuid(), cab + "Maria Souza;c2;0;\r\nMaria Souza;c3;1,00;31/02/2026\r\n")), HttpStatusCode.UnprocessableEntity);
        Assert.Equal([(2, "valor"), (3, "data")], ruim.Erros.Select(e => (e.Linha, e.Coluna)));
        var desconhecida = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpComissoes, t.Dono, IcAplicar(Guid.NewGuid(), cab + "Ze Ninguem;c1;1,00;\r\n")), HttpStatusCode.UnprocessableEntity);
        Assert.Equal((2, "garcom"), (desconhecida.Erros.Single().Linha, desconhecida.Erros.Single().Coluna));
        Assert.Equal(0L, await CountAsync("comissoes_lancamentos"));

        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpComissoes + "/previa", t.Dono, IcArquivo(csv)), HttpStatusCode.OK);
        Assert.Equal(new IcResumo(2, 0, 0, 1750), previa.Resumo);
        Assert.Equal(0L, await CountAsync("comissoes_lancamentos"));

        var primeira = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 0, 0, 1750), await IcApplyAsync(client, t.Dono, ImpComissoes, csv, id: primeira));
        var lista = await CmListAsync(client, t.Dono);
        Assert.Equal(2, lista.Lancamentos.Count);
        Assert.All(lista.Lancamentos, l => Assert.Equal(("legado", "aberta", UnitA), (l.Tipo, l.Situacao, l.UnidadeId)));
        Assert.Equal((1250L, 500L), (lista.Resumo.Single(r => r.GarcomId == Garcom).AbertaCentavos, lista.Resumo.Single(r => r.GarcomId == Garcom2).AbertaCentavos));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'comissao:importar'"));

        // Same rows again: nothing. Undo of the newest import deletes both entries (kept as "excluida"), and importing again recreates them.
        Assert.Equal(new IcResumo(0, 0, 2, 0), await IcApplyAsync(client, t.Dono, ImpComissoes, csv, HttpStatusCode.OK));
        Assert.Equal(2, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpComissoes}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(2L, await CountAsync("comissoes_lancamentos WHERE situacao = 'excluida' AND valor_centavos = 0"));
        Assert.Empty((await CmListAsync(client, t.Dono, query: "?situacao=aberta")).Lancamentos);
        Assert.Equal(new IcResumo(2, 0, 0, 1750), await IcApplyAsync(client, t.Dono, ImpComissoes, csv));

        // A new value for the same waiter and origin updates it while open; once Maria's open entries were sent to pay, undoing is blocked and a different value is refused.
        var corrigida = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 1, 1300), await IcApplyAsync(client, t.Dono, ImpComissoes, cab + "Maria Souza;comanda 1020;13,00;15/11/2026\r\nAna Lima;comanda 7;5,00;\r\n", id: corrigida));
        var paga = await BodyAsync<CmPaga>(await SendAsync(client, HttpMethod.Post, Comissoes + "/pagar", t.Dono, new { garcomId = Garcom, venceEm = Vencimento }), HttpStatusCode.Created);
        Assert.Equal(1300L, paga.ValorCentavos);
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpComissoes}/{corrigida}/desfazer", t.Dono), HttpStatusCode.Conflict, "comissao-ja-paga");
        Assert.Equal((1L, 1L), (await CountAsync("comissoes_lancamentos WHERE situacao = 'paga' AND valor_centavos = 1300"), await CountAsync("comissoes_lancamentos WHERE situacao = 'aberta' AND valor_centavos = 500")));
        var recusada = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpComissoes, t.Dono, IcAplicar(Guid.NewGuid(), cab + "Maria Souza;comanda 1020;99,00;\r\n")), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("pagamento", recusada.Erros.Single().Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_bills_keep_their_past_due_dates_idempotent_by_supplier_document_and_due_date_and_undo_cancels_them_unless_one_received_a_payment()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var cab = "fornecedor;documento;vencimento;valor;categoria;descricao\r\n";
        var csv = cab + "Distribuidora Boa Safra;NF 4521;01/10/2026;1250,00;Insumos e mercadorias (CMV);\r\nImobiliária Centro;ALUGUEL-12;05/01/2027;4800,00;Aluguel e condomínio;Aluguel de janeiro\r\n";

        var ruim = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpContas + "/previa", t.Dono, IcArquivo(cab + "Xis Ltda;d;99/99/2026;1,00;;\r\n")), HttpStatusCode.OK);
        Assert.Equal([(2, "vencimento")], ruim.Erros.Select(e => (e.Linha, e.Coluna)));
        var semCategoria = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpContas + "/previa", t.Dono, IcArquivo(cab + "Boa Safra;d;01/10/2026;1,00;Inexistente;\r\n")), HttpStatusCode.OK);
        Assert.Equal([(2, "categoria")], semCategoria.Erros.Select(e => (e.Linha, e.Coluna)));
        var padrao = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpContas + "/previa", t.Dono, IcArquivo(csv)), HttpStatusCode.OK);
        Assert.True(padrao.Valida);
        Assert.Equal(0L, await CountAsync("plano_contas"));
        Assert.Equal(0L, await CountAsync("contas_pagar"));

        var primeira = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 0, 0, 605_000), await IcApplyAsync(client, t.Dono, ImpContas, csv, id: primeira));
        var contas = await BodyAsync<IcContas>(await SendAsync(client, HttpMethod.Get, "/financeiro/contas-a-pagar", t.Dono), HttpStatusCode.OK);
        Assert.Equal(["Aluguel de janeiro", "Distribuidora Boa Safra - NF 4521"], contas.Contas.Select(c => c.Descricao).Order());
        var boaSafra = contas.Contas.Single(c => c.Descricao.StartsWith("Distribuidora", StringComparison.Ordinal));
        Assert.Equal((125_000L, new DateOnly(2026, 10, 1)), (boaSafra.ValorCentavos, boaSafra.VenceEm));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'conta-pagar:importar'"));

        Assert.Equal(new IcResumo(0, 0, 2, 0), await IcApplyAsync(client, t.Dono, ImpContas, csv, HttpStatusCode.OK));
        Assert.Equal(2L, await CountAsync("contas_pagar"));

        // Undo cancels the bills; importing the same sheet again creates new ones.
        Assert.Equal(2, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpContas}/{primeira}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(2L, await CountAsync("contas_pagar WHERE situacao = 'cancelada'"));
        var segunda = Guid.NewGuid();
        Assert.Equal(new IcResumo(2, 0, 0, 605_000), await IcApplyAsync(client, t.Dono, ImpContas, csv, id: segunda));

        // The amount changes while nothing was paid; after a payment, a different amount is refused and undoing is blocked as a whole.
        var corrigida = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 1, 100_000), await IcApplyAsync(client, t.Dono, ImpContas, cab + "Distribuidora Boa Safra;NF 4521;01/10/2026;1000,00;Insumos e mercadorias (CMV);\r\nImobiliária Centro;ALUGUEL-12;05/01/2027;4800,00;Aluguel e condomínio;Aluguel de janeiro\r\n", id: corrigida));
        var abertas = (await BodyAsync<IcContas>(await SendAsync(client, HttpMethod.Get, "/financeiro/contas-a-pagar", t.Dono), HttpStatusCode.OK)).Contas.Where(c => c.Situacao is "aberta" or "atrasada").ToList();
        var paga = abertas.Single(c => c.Descricao.StartsWith("Distribuidora", StringComparison.Ordinal));
        using (var pagamento = await SendAsync(client, HttpMethod.Post, $"/financeiro/contas-a-pagar/{paga.Id:D}/pagamentos", t.Dono, new { valorCentavos = 100_000, contaFinanceiraId = await ContaCaixaDaUnidadeAsync(client, t.Dono), metodo = "pix", pagoEm = new DateOnly(2026, 12, 1) }))
        {
            Assert.Equal(HttpStatusCode.OK, pagamento.StatusCode);
        }

        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"{ImpContas}/{corrigida}/desfazer", t.Dono), HttpStatusCode.Conflict, "conta-com-pagamento");
        Assert.Equal(2L, await CountAsync("contas_pagar WHERE situacao <> 'cancelada'"));
        var recusada = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, ImpContas, t.Dono, IcAplicar(Guid.NewGuid(), cab + "Distribuidora Boa Safra;NF 4521;01/10/2026;900,00;Insumos e mercadorias (CMV);\r\n")), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("pagamento", recusada.Erros.Single().Mensagem, StringComparison.Ordinal);
    }
}
