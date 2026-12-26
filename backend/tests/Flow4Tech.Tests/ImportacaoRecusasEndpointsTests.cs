using System.Net;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0348: what the bulk imports (F4-0235, F4-0313) refuse, row by row and as a whole (nothing is written), and an undo that gives back only what the import wrote: a value the staff changed since stays.
/// Same fixture and real authenticated routes as the other import tests.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string IrFornecedores = "nome;cnpj;contato;telefone;email\r\n";

    /// <summary>The preview of a sheet with problems: (line, column) of each error, in order. It is never valid and plans nothing.</summary>
    private static async Task<List<(int Linha, string Coluna)>> IrErrosAsync(HttpClient client, string token, string rota, string csv)
    {
        var previa = await BodyAsync<IcPrevia>(await SendAsync(client, HttpMethod.Post, rota + "/previa", token, IcArquivo(csv)), HttpStatusCode.OK);
        Assert.False(previa.Valida);
        Assert.Empty(previa.Itens);
        return [.. previa.Erros.Select(e => (e.Linha, e.Coluna))];
    }

    private static async Task<IcResumo> IrAplicarAsync(HttpClient client, string token, string tipo, string csv, Guid? id = null, string? modo = null, HttpStatusCode esperado = HttpStatusCode.Created) =>
        (await BodyAsync<IcAplicada>(await SendAsync(client, HttpMethod.Post, "/importacao/" + tipo, token, IcmCorpo(id ?? Guid.NewGuid(), csv, modo)), esperado)).Resumo;

    private static async Task<int> IrDesfazerAsync(HttpClient client, string token, Guid id) =>
        (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", token), HttpStatusCode.OK)).Revertidos;

    [Fact]
    public async Task Suppliers_with_wrong_or_repeated_rows_are_refused_whole_and_a_name_with_another_cnpj_is_never_overwritten()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        const string rota = "/importacao/fornecedores";

        Assert.Equal(
            [(2, "nome"), (3, "cnpj"), (4, "contato"), (4, "telefone"), (4, "email")],
            await IrErrosAsync(client, t.Dono, rota, IrFornecedores
                + "X;;;;\r\n"
                + "Padaria Central;11.222.333/0001-82;;;\r\n"
                + $"Casa das Carnes;;{new string('c', 81)};{new string('9', 31)};{new string('e', 121)}\r\n"));
        Assert.Equal(
            [(3, "nome"), (4, "cnpj")],
            await IrErrosAsync(client, t.Dono, rota, IrFornecedores
                + "Padaria São José;11.222.333/0001-81;;;\r\n"
                + "PADARIA SAO JOSE;;;;\r\n"
                + "Outra Padaria;11222333000181;;;\r\n"));

        Assert.Equal(new IcResumo(1, 0, 0, 0), await IrAplicarAsync(client, t.Dono, "fornecedores", IrFornecedores + "Padaria Central;11.222.333/0001-81;;;\r\n"));
        Assert.Equal([(2, "cnpj")], await IrErrosAsync(client, t.Dono, rota, IrFornecedores + "Padaria Central;11.444.777/0001-61;;;\r\n"));
        Assert.Equal(1L, await CountAsync("fornecedores WHERE cnpj = '11222333000181'"));
        Assert.Equal(1L, await CountAsync("fornecedores"));
    }

    [Fact]
    public async Task Undoing_a_supplier_import_clears_what_it_filled_keeps_what_the_staff_changed_and_retires_who_it_reactivated()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        Assert.Equal(new IcResumo(2, 0, 0, 0), await IrAplicarAsync(client, t.Dono, "fornecedores", IrFornecedores + "Padaria Central;;;;\r\nHortifruti do Zé;;;;\r\n"));
        await RunAsync("UPDATE fornecedores SET ativo = false WHERE nome LIKE 'Hortifruti%'");

        // Fills the four blank fields of one and reactivates the other.
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 2, 0, 0), await IrAplicarAsync(client, t.Dono, "fornecedores", IrFornecedores + "Padaria Central;11.222.333/0001-81;Ana;1133334444;ana@exemplo.com\r\nHortifruti do Ze;;;;\r\n", id));
        Assert.Equal(1L, await CountAsync("fornecedores WHERE cnpj = '11222333000181' AND contato = 'Ana' AND telefone = '1133334444' AND email = 'ana@exemplo.com'"));
        Assert.Equal(2L, await CountAsync("fornecedores WHERE ativo"));

        await RunAsync("UPDATE fornecedores SET contato = 'Bruno' WHERE contato = 'Ana'");
        Assert.Equal(2, await IrDesfazerAsync(client, t.Dono, id));
        Assert.Equal(1L, await CountAsync("fornecedores WHERE nome = 'Padaria Central' AND ativo AND contato = 'Bruno' AND cnpj IS NULL AND telefone IS NULL AND email IS NULL"));
        Assert.Equal(1L, await CountAsync("fornecedores WHERE nome LIKE 'Hortifruti%' AND NOT ativo"));
    }

    [Fact]
    public async Task Payment_methods_and_tables_refuse_wrong_and_repeated_rows_and_their_undo_puts_back_the_previous_situation()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        Assert.Equal([(2, "nome"), (3, "ativo")], await IrErrosAsync(client, t.Dono, "/importacao/metodos-de-pagamento", $"nome;ativo\r\n{new string('n', 200)};sim\r\nCheque;talvez\r\n"));
        Assert.Equal([(3, "nome")], await IrErrosAsync(client, t.Dono, "/importacao/metodos-de-pagamento", "nome;ativo\r\nCheque;sim\r\nCHEQUE;nao\r\n"));
        Assert.Equal(new IcResumo(2, 0, 0, 0), await IrAplicarAsync(client, t.Dono, "metodos-de-pagamento", "nome;ativo\r\nCheque;\r\nPermuta;sim\r\n"));

        // "so-atualizar" leaves out what does not exist. Undo: Cheque goes back on; Permuta, turned on again by the staff meanwhile, is not touched.
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 2, 1, 0), await IrAplicarAsync(client, t.Dono, "metodos-de-pagamento", "nome;ativo\r\nCheque;nao\r\nPermuta;nao\r\nConvênio;sim\r\n", id, "so-atualizar"));
        Assert.Equal(2L, await CountAsync("metodos_pagamento WHERE nome IN ('Cheque', 'Permuta') AND NOT ativo"));
        await RunAsync("UPDATE metodos_pagamento SET ativo = true WHERE nome = 'Permuta'");
        Assert.Equal(1, await IrDesfazerAsync(client, t.Dono, id));
        Assert.Equal(2L, await CountAsync("metodos_pagamento WHERE nome IN ('Cheque', 'Permuta') AND ativo"));
        Assert.Equal(0L, await CountAsync("metodos_pagamento WHERE nome = 'Convênio'"));

        Assert.Equal([(2, "identificacao"), (3, "capacidade"), (4, "capacidade")], await IrErrosAsync(client, t.Dono, "/importacao/mesas", $"identificacao;capacidade\r\n{new string('m', 41)};2\r\nA1;quatro\r\nA2;0\r\n"));
        Assert.Equal([(3, "identificacao")], await IrErrosAsync(client, t.Dono, "/importacao/mesas", "identificacao;capacidade\r\nvaranda;2\r\nVARANDA;4\r\n"));
        Assert.Equal(new IcResumo(1, 0, 0, 0), await IrAplicarAsync(client, t.Dono, "mesas", "identificacao;capacidade\r\nVaranda;2\r\n"));
        await RunAsync("UPDATE mesas SET ativa = false WHERE identificacao = 'Varanda'");
        var mesas = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 0, 0), await IrAplicarAsync(client, t.Dono, "mesas", "identificacao;capacidade\r\nVaranda;6\r\n", mesas));
        Assert.Equal(1L, await CountAsync("mesas WHERE identificacao = 'Varanda' AND ativa AND capacidade = 6"));
        Assert.Equal(1, await IrDesfazerAsync(client, t.Dono, mesas));
        Assert.Equal(1L, await CountAsync("mesas WHERE identificacao = 'Varanda' AND NOT ativa AND capacidade = 2"));
    }

    [Fact]
    public async Task Opening_balances_refuse_what_the_stock_book_could_not_hold_and_an_undo_after_a_movement_is_blocked()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        const string rota = "/importacao/saldos-iniciais";
        const string cabecalho = "insumo;quantidade;medida;valor-total\r\n";
        foreach (var (nome, controla) in new[] { ("Farinha", true), ("Arroz", true), ("Sal", false) })
        {
            using var criado = await SendAsync(client, HttpMethod.Post, "/estoque/insumos", t.Dono, new { nome, categoria = "secos", unidadeBase = "g", controlaEstoque = controla });
            Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        }

        // "1.500" is ambiguous (one and a half, or fifteen hundred), so it is refused like the ones that are not a quantity.
        Assert.Equal(
            [(2, "insumo"), (3, "quantidade"), (4, "quantidade"), (5, "quantidade"), (6, "quantidade"), (7, "valor-total")],
            await IrErrosAsync(client, t.Dono, rota, cabecalho + ";1;;\r\nA;0;;\r\nB;1.500;;\r\nC;2,;;\r\nD;-1;;\r\nE;1;;abc\r\n"));
        Assert.Equal([(3, "insumo")], await IrErrosAsync(client, t.Dono, rota, cabecalho + "Farinha;1;;\r\nFARINHA;2;;\r\n"));
        Assert.Equal([(2, "medida"), (3, "insumo")], await IrErrosAsync(client, t.Dono, rota, cabecalho + "Farinha;1;L;\r\nSal;1;;\r\n"));
        Assert.Equal(0L, await CountAsync("estoque_movimentos"));

        Assert.Equal(new IcResumo(0, 0, 1, 0), await IrAplicarAsync(client, t.Dono, "saldos-iniciais", cabecalho + "Arroz;1;;\r\n", modo: "so-atualizar", esperado: HttpStatusCode.OK));
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(1, 0, 0, 0), await IrAplicarAsync(client, t.Dono, "saldos-iniciais", cabecalho + "Arroz;2,5;kg;\r\n", id));
        Assert.Equal(1L, await CountAsync("estoque_movimentos WHERE tipo = 'saldo-inicial' AND quantidade = 2500"));

        var arroz = (await QueryAsync(OrgA, UnitA, "SELECT id FROM insumos WHERE nome = 'Arroz'", r => r.GetGuid(0))).Single();
        await RunAsync($"UPDATE estoque_saldos SET quantidade = quantidade - 100 WHERE insumo_id = '{arroz:D}'");
        await IcExpectCodeAsync(await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", t.Dono), HttpStatusCode.Conflict, "saldo-ja-movimentado");
        Assert.Equal(1L, await CountAsync("estoque_movimentos"));
    }

    [Fact]
    public async Task Open_bills_name_every_wrong_cell_and_undoing_a_corrected_amount_puts_the_old_one_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        const string cabecalho = "fornecedor;documento;vencimento;valor;categoria;descricao\r\n";
        Assert.Equal(
            [(2, "fornecedor"), (3, "documento"), (4, "vencimento"), (5, "valor"), (6, "categoria"), (7, "descricao")],
            await IrErrosAsync(client, t.Dono, ImpContas, cabecalho
                + "X;d;01/10/2026;1,00;;\r\n"
                + $"Boa Safra;{new string('d', 41)};01/10/2026;1,00;;\r\n"
                + "Boa Safra;d;01/10/1990;1,00;;\r\n"
                + "Boa Safra;d;01/10/2026;0;;\r\n"
                + $"Boa Safra;d;01/10/2026;1,00;{new string('c', 41)};\r\n"
                + $"Boa Safra;d;01/10/2026;1,00;;{new string('t', 121)}\r\n"));
        Assert.Equal([(3, "documento")], await IrErrosAsync(client, t.Dono, ImpContas, cabecalho + "Boa Safra;NF 1;01/10/2026;1,00;;\r\nBOA SAFRA;nf 1;01/10/2026;2,00;;\r\n"));

        // No document, category or description: the supplier is the description and "Outras despesas" the category.
        Assert.Equal(new IcResumo(1, 0, 0, 5_000), await IcApplyAsync(client, t.Dono, ImpContas, cabecalho + "Boa Safra;;01/10/2026;50,00;;\r\n"));
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 0, 7_000), await IcApplyAsync(client, t.Dono, ImpContas, cabecalho + "Boa Safra;;01/10/2026;70,00;;\r\n", id: id));
        Assert.Equal(1L, await CountAsync("contas_pagar WHERE valor_centavos = 7000 AND descricao = 'Boa Safra'"));
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpContas}/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(1L, await CountAsync("contas_pagar WHERE valor_centavos = 5000 AND situacao = 'aberta'"));
    }

    [Fact]
    public async Task Customers_name_every_wrong_contact_and_undoing_clears_the_email_and_document_the_import_filled()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        Assert.Equal(
            [(2, "nome"), (3, "email"), (4, "documento"), (6, "documento")],
            await IrErrosAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes
                + $"{new string('n', 300)};11 98888-0001;;;sim\r\n"
                + "Ana Lima;11 98888-0002;sem-arroba;;sim\r\n"
                + "Bia Costa;11 98888-0003;;123;sim\r\n"
                + "Caio Dias;;;12345678909;sim\r\n"
                + "Duda Reis;;;123.456.789-09;sim\r\n"));

        Assert.Equal(new IcResumo(1, 0, 0, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Ana Lima;11 98888-0002;;;sim\r\n"));
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 0, 0), await IcApplyAsync(client, t.Dono, ImpClientes, IcCabecalhoDeClientes + "Ana Lima;11 98888-0002;ana@exemplo.com;12345678909;sim\r\n", id: id));
        Assert.Equal(1L, await CountAsync("clientes WHERE email = 'ana@exemplo.com' AND documento = '12345678909'"));
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpClientes}/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(1L, await CountAsync("clientes WHERE nome = 'Ana Lima' AND telefone = '11988880002' AND email IS NULL AND documento IS NULL"));
    }

    [Fact]
    public async Task Commissions_need_a_single_linked_waiter_and_undoing_a_corrected_value_puts_the_old_one_back()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await CmTeamAsync(client, t.Dono);
        _ = await ColaboradorAsync(client, t.Dono, new { nome = "Sem Usuario", funcao = "garcom", unidadeIds = new[] { UnitA } });
        const string cabecalho = "garcom;origem;valor;data\r\n";
        Assert.Equal([(2, "garcom"), (3, "origem"), (4, "origem")], await IrErrosAsync(client, t.Dono, ImpComissoes, cabecalho + $"M;c1;1,00;\r\nMaria Souza;;1,00;\r\nMaria Souza;{new string('o', 61)};1,00;\r\n"));
        Assert.Equal([(2, "garcom"), (4, "origem")], await IrErrosAsync(client, t.Dono, ImpComissoes, cabecalho + "Sem Usuario;c1;1,00;\r\nMaria Souza;Comanda 7;1,00;\r\nMARIA SOUZA;comanda  7;2,00;\r\n"));

        Assert.Equal(new IcResumo(1, 0, 0, 500), await IcApplyAsync(client, t.Dono, ImpComissoes, cabecalho + "Maria Souza;Comanda 7;5,00;\r\n"));
        var id = Guid.NewGuid();
        Assert.Equal(new IcResumo(0, 1, 0, 800), await IcApplyAsync(client, t.Dono, ImpComissoes, cabecalho + "Maria Souza;comanda 7;8,00;\r\n", id: id));
        Assert.Equal(1, (await BodyAsync<IcDesfeita>(await SendAsync(client, HttpMethod.Post, $"{ImpComissoes}/{id}/desfazer", t.Dono), HttpStatusCode.OK)).Revertidos);
        Assert.Equal(1L, await CountAsync("comissoes_lancamentos WHERE situacao = 'aberta' AND valor_centavos = 500"));
    }
}
