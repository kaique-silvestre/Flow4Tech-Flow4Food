using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0299: financial accounts, ledger, transfers and the payment of a bill out of an account, through the real authenticated routes over PostgreSQL (application credential with RLS). The owner is unlimited; <c>SemCusto</c>
/// manages accounts, <c>Garcom</c> is the limited transferer (R$ 50,00 per transfer, R$ 80,00 a day), <c>Estoquista</c> only sees.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Contas = "/financeiro/contas-financeiras";

    private sealed record CfConta(Guid Id, string Nome, string Tipo, bool Ativa, bool DaOrganizacao, long SaldoInicialCentavos, DateOnly SaldoInicialEm, long SaldoCentavos);

    private sealed record CfLancamento(Guid Id, long ValorCentavos, DateOnly Competencia, DateOnly CaixaEm, Guid? CategoriaId, string Origem, Guid? OrigemId, Guid? GrupoId, string? Motivo, string Quem, DateTimeOffset Quando);

    private sealed record CfLinha(CfLancamento Lancamento, long SaldoAposCentavos);

    private sealed record CfExtrato(CfConta Conta, DateOnly De, DateOnly Ate, long SaldoAnteriorCentavos, List<CfLinha> Linhas);

    private sealed record CfFeito(CfConta Conta, CfLancamento Lancamento);

    private sealed record CfTransferencia(Guid GrupoId, CfConta Origem, CfConta Destino);

    private sealed record CfPessoas(string Dono, string Gerente, string Transferidor, string Leitor, string DonoB);

    private const string ContaFinanceiraDivergente = "SELECT c.id FROM contas_financeiras c WHERE c.saldo_centavos <> c.saldo_inicial_centavos + COALESCE((SELECT sum(l.valor_centavos) FROM lancamentos_financeiros l WHERE l.conta_id = c.id), 0)";

    private async Task<CfPessoas> PessoasFinanceirasAsync(Api api)
    {
        var tokens = await SeedAsync(api);
        return new CfPessoas(
            tokens.Dono,
            await TokenDeAsync(api, SemCusto, "Gerente de contas", Permite("conta-financeira:ver"), Permite("conta-financeira:gerenciar"), Permite("conta-financeira:lancar"), Permite("financeiro:categoria-gerenciar")),
            await TokenDeAsync(api, Garcom, "Transferidor limitado", Permite("conta-financeira:ver"), Permite("conta-financeira:transferir", 5_000, 8_000), Permite("conta-financeira:lancar")),
            await TokenDeAsync(api, Estoquista, "Leitor de contas financeiras", Permite("conta-financeira:ver")),
            tokens.DonoB);
    }

    private static async Task<CfConta> NovaContaFinanceiraAsync(HttpClient client, string token, string nome, long saldoInicial = 0, string tipo = "banco", bool daOrganizacao = true)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Contas, token, new { nome, tipo, saldoInicialCentavos = saldoInicial, daOrganizacao });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CfConta>())!;
    }

    private static async Task<List<CfConta>> ContasFinanceirasAsync(HttpClient client, string token, string consulta = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, Contas + consulta, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CfConta>>())!;
    }

    private static Task<HttpResponseMessage> TransferirAsync(HttpClient client, string token, Guid origem, Guid destino, long valor, string motivo = "Depósito da sangria") =>
        SendAsync(client, HttpMethod.Post, "/financeiro/transferencias", token, new { contaDeOrigemId = origem, contaDeDestinoId = destino, valorCentavos = valor, motivo });

    private static async Task<CfExtrato> ExtratoFinanceiroAsync(HttpClient client, string token, Guid conta, string consulta = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{Contas}/{conta:D}/extrato{consulta}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CfExtrato>())!;
    }

    /// <summary>Waits for all the requests; a deadlock would hold them past the minute and fail the test instead of hanging it.</summary>
    private static async Task<HttpResponseMessage[]> TodasAsync(IReadOnlyList<Task<HttpResponseMessage>> tarefas)
    {
        var todas = Task.WhenAll(tarefas);
        Assert.Same(todas, await Task.WhenAny(todas, Task.Delay(TimeSpan.FromSeconds(60))));
        return await todas;
    }

    private async Task AssertSaldosConferemAsync() => Assert.Empty(await QueryAsync(ContaFinanceiraDivergente, r => r.GetGuid(0)));

    [Fact]
    public async Task An_account_is_created_listed_with_its_balance_renamed_deactivated_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);

        var banco = await NovaContaFinanceiraAsync(client, p.Gerente, "Banco Itaú", 250_000);
        var caixa = await NovaContaFinanceiraAsync(client, p.Gerente, "Caixa do Centro", 10_000, "caixa", daOrganizacao: false);
        Assert.Equal((250_000L, 250_000L, true, "banco"), (banco.SaldoInicialCentavos, banco.SaldoCentavos, banco.DaOrganizacao, banco.Tipo));
        Assert.False(caixa.DaOrganizacao);
        Assert.Equal(["Banco Itaú", "Caixa de testes", "Caixa do Centro"], (await ContasFinanceirasAsync(client, p.Leitor)).Select(c => c.Nome).Order(StringComparer.Ordinal));

        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, Contas, p.Gerente, new { nome = "BANCO itau", tipo = "banco" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, Contas, p.Gerente, new { nome = "Poupança", tipo = "poupanca" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, Contas, p.Gerente, new { nome = "x", tipo = "banco" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Contas}/{banco.Id:D}", p.Gerente, new { })));
        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Contas}/{banco.Id:D}", p.Gerente, new { nome = "caixa do centro" })));

        var renomeada = (await (await SendAsync(client, HttpMethod.Patch, $"{Contas}/{banco.Id:D}", p.Gerente, new { nome = "Banco Itaú PJ" })).Content.ReadFromJsonAsync<CfConta>())!;
        Assert.Equal(("Banco Itaú PJ", 250_000L), (renomeada.Nome, renomeada.SaldoCentavos));
        var desativada = (await (await SendAsync(client, HttpMethod.Patch, $"{Contas}/{banco.Id:D}", p.Gerente, new { ativa = false })).Content.ReadFromJsonAsync<CfConta>())!;
        Assert.False(desativada.Ativa);
        Assert.DoesNotContain(await ContasFinanceirasAsync(client, p.Leitor), c => c.Id == banco.Id);
        Assert.Contains(await ContasFinanceirasAsync(client, p.Leitor, "?incluirInativas=true"), c => c.Id == banco.Id && !c.Ativa);

        // A deactivated account takes nothing new, in any door; its history stays readable.
        Assert.Equal((HttpStatusCode.Conflict, "conta-inativa"), await ResultadoAsync(await TransferirAsync(client, p.Dono, caixa.Id, banco.Id, 100)));
        Assert.Equal((HttpStatusCode.Conflict, "conta-inativa"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, $"{Contas}/{banco.Id:D}/lancamentos", p.Dono, new { sentido = "entrada", valorCentavos = 100, categoriaId = await CategoriaDaReceitaAsync(client, p.Dono), motivo = "Rendimento" })));
        var conta = await UmaContaAsync(client, p.Dono, 5_000);
        Assert.Equal((HttpStatusCode.BadRequest, "conta-financeira-invalida"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, 100, contaFinanceira: banco.Id)));
        Assert.Equal(250_000L, (await ExtratoFinanceiroAsync(client, p.Leitor, banco.Id)).Conta.SaldoCentavos);

        Assert.Equal(
            ["conta-financeira:criar", "conta-financeira:criar", "conta-financeira:alterar", "conta-financeira:alterar"],
            await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-financeira:%' ORDER BY sequencia", r => r.GetString(0)));
        await AssertSaldosConferemAsync();
    }

    private static async Task<Guid> CategoriaDaReceitaAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/financeiro/categorias?tipo=receita", token);
        return (await response.Content.ReadFromJsonAsync<List<CpCategoria>>())![0].Id;
    }

    [Fact]
    public async Task Paying_a_bill_posts_the_money_out_of_the_account_and_a_reversal_posts_the_inverse_and_nothing_is_ever_changed_or_deleted()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var banco = await NovaContaFinanceiraAsync(client, p.Gerente, "Banco", 100_000);
        var conta = await UmaContaAsync(client, p.Dono, 30_000);

        var paga = await (await PagarAsync(client, p.Dono, conta.Id, 12_000, contaFinanceira: banco.Id)).Content.ReadFromJsonAsync<CpDetalhe>();
        (await PagarAsync(client, p.Dono, conta.Id, 8_000, contaFinanceira: banco.Id)).Dispose();
        Assert.Equal(80_000L, (await ContasFinanceirasAsync(client, p.Leitor)).Single(c => c.Id == banco.Id).SaldoCentavos);

        // The statement: each line with the balance after it; the ledger line points at the payment and keeps the category and the cost center of the bill.
        var extrato = await ExtratoFinanceiroAsync(client, p.Leitor, banco.Id);
        Assert.Equal((100_000L, 80_000L), (extrato.SaldoAnteriorCentavos, extrato.Conta.SaldoCentavos));
        Assert.Equal([-12_000L, -8_000L], extrato.Linhas.Select(l => l.Lancamento.ValorCentavos));
        Assert.Equal([88_000L, 80_000L], extrato.Linhas.Select(l => l.SaldoAposCentavos));
        Assert.All(extrato.Linhas, l => Assert.Equal(("conta-pagar", conta.CategoriaId), (l.Lancamento.Origem, l.Lancamento.CategoriaId)));
        Assert.Equal(paga!.Pagamentos.Single().Id, extrato.Linhas[0].Lancamento.OrigemId);
        Assert.Equal(UnitA, (await QueryAsync("SELECT unidade_id FROM lancamentos_financeiros WHERE conta_id = '" + banco.Id.ToString("D") + "' LIMIT 1", r => r.GetGuid(0))).Single());

        // Reversal: an inverse posting beside the original, same account; the balance is back.
        var pagamento = paga.Pagamentos.Single();
        using var estorno = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/pagamentos/{pagamento.Id:D}/estorno", p.Dono, new { motivo = "Pagou errado" });
        Assert.Equal(HttpStatusCode.OK, estorno.StatusCode);
        var depois = await ExtratoFinanceiroAsync(client, p.Leitor, banco.Id);
        Assert.Equal(92_000L, depois.Conta.SaldoCentavos);
        Assert.Equal([-12_000L, -8_000L, 12_000L], depois.Linhas.Select(l => l.Lancamento.ValorCentavos));
        Assert.Equal("conta-pagar-estorno", depois.Linhas.Single(l => l.Lancamento.Origem == "conta-pagar-estorno").Lancamento.Origem);
        Assert.Equal(3, depois.Linhas.Count);
        Assert.Equal(depois.Conta.SaldoCentavos, depois.Linhas[^1].SaldoAposCentavos);

        // Nothing is rewritten: the application credential cannot update or delete a posting.
        await using var source = NpgsqlDataSource.Create(_appConnection);
        foreach (var sql in new[] { "UPDATE lancamentos_financeiros SET valor_centavos = 1", "DELETE FROM lancamentos_financeiros", "DELETE FROM contas_financeiras" })
        {
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Exec(tx, sql))).SqlState);
        }

        Assert.Equal(["conta-pagar:pagar", "conta-pagar:pagar"], (await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao = 'conta-pagar:pagar'", r => r.GetString(0))));
        Assert.Equal(banco.Id.ToString("D"), (await QueryAsync("SELECT depois->>'contaFinanceiraId' FROM auditoria_registros WHERE acao = 'conta-pagar:pagar' ORDER BY sequencia LIMIT 1", r => r.GetString(0))).Single());
        await AssertSaldosConferemAsync();
    }

    [Fact]
    public async Task Paying_needs_a_usable_account_of_the_callers_scope_and_a_refused_payment_posts_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var conta = await UmaContaAsync(client, p.Dono, 5_000);
        var filial = Guid.CreateVersion7();
        var deFilial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA));
            await Exec(tx, "INSERT INTO contas_financeiras (id, organizacao_id, unidade_id, tipo, nome, saldo_inicial_centavos, saldo_inicial_em, saldo_centavos, criada_por, criada_em, atualizada_em) VALUES (@i, @o, @u, 'caixa', 'Caixa da Filial', 777, '2020-01-01', 777, @d, now(), now())", ("i", deFilial), ("o", OrgA), ("u", filial), ("d", DonoA));
        });
        var deOutraOrganizacao = (await NovaContaFinanceiraAsync(client, p.DonoB, "Banco da B")).Id;

        // The account is part of the request: without it, unknown, of another unit or of another organization, nothing is paid.
        using var semConta = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/pagamentos", p.Dono, new { valorCentavos = 100, metodo = "pix" });
        Assert.Equal(HttpStatusCode.BadRequest, semConta.StatusCode);
        foreach (var alvo in new[] { Guid.NewGuid(), deFilial, deOutraOrganizacao })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "conta-financeira-invalida"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, 100, contaFinanceira: alvo)));
        }

        // The unit sees its accounts and the organization's, not the Filial's; the Filial's account is "not found" on every route.
        Assert.DoesNotContain(await ContasFinanceirasAsync(client, p.Leitor, "?incluirInativas=true"), c => c.Id == deFilial);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Contas}/{deFilial:D}/extrato", p.Dono)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Patch, $"{Contas}/{deFilial:D}", p.Dono, new { ativa = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TransferirAsync(client, p.Dono, ContaFinanceiraPadrao, deFilial, 100)).StatusCode);
        Assert.Equal(777L, (await QueryAsync($"SELECT saldo_centavos FROM contas_financeiras WHERE id = '{deFilial:D}'", r => r.GetInt64(0))).Single());

        // Another organization's account is invisible to this one, and the other way round.
        Assert.DoesNotContain(await ContasFinanceirasAsync(client, p.Dono), c => c.Id == deOutraOrganizacao);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Contas}/{deOutraOrganizacao:D}/extrato", p.Dono)).StatusCode);
        Assert.DoesNotContain(await ContasFinanceirasAsync(client, p.DonoB), c => c.Id == ContaFinanceiraPadrao);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Contas}/{ContaFinanceiraPadrao:D}/extrato", p.DonoB)).StatusCode);

        Assert.Empty(await QueryAsync("SELECT 1 FROM contas_pagar_pagamentos", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM lancamentos_financeiros", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_free_posting_needs_category_and_reason_moves_the_balance_and_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var banco = await NovaContaFinanceiraAsync(client, p.Gerente, "Banco", 10_000);
        var receita = await CategoriaDaReceitaAsync(client, p.Dono);
        var url = $"{Contas}/{banco.Id:D}/lancamentos";

        using var entrada = await SendAsync(client, HttpMethod.Post, url, p.Gerente, new { sentido = "entrada", valorCentavos = 2_500, categoriaId = receita, motivo = "Rendimento do mês" });
        Assert.Equal(HttpStatusCode.Created, entrada.StatusCode);
        var feito = (await entrada.Content.ReadFromJsonAsync<CfFeito>())!;
        Assert.Equal((12_500L, 2_500L, "avulso", "Rendimento do mês"), (feito.Conta.SaldoCentavos, feito.Lancamento.ValorCentavos, feito.Lancamento.Origem, feito.Lancamento.Motivo));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(client, HttpMethod.Post, url, p.Gerente, new { sentido = "saida", valorCentavos = 990, categoriaId = receita, motivo = "Tarifa bancária" })).StatusCode);

        foreach (var invalido in new object[]
        {
            new { sentido = "entrada", valorCentavos = 0, categoriaId = receita, motivo = "Zero" },
            new { sentido = "entrada", valorCentavos = -5, categoriaId = receita, motivo = "Negativo" },
            new { sentido = "lado", valorCentavos = 5, categoriaId = receita, motivo = "Sentido" },
            new { sentido = "entrada", valorCentavos = 5, categoriaId = receita, motivo = "ab" },
            new { sentido = "entrada", valorCentavos = 5, categoriaId = Guid.NewGuid(), motivo = "Sem categoria" },
            new { sentido = "entrada", valorCentavos = 5, categoriaId = receita, motivo = "Futuro", caixaEm = "2090-01-01" },
        })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Gerente, invalido)));
        }

        Assert.Equal(11_510L, (await ExtratoFinanceiroAsync(client, p.Leitor, banco.Id)).Conta.SaldoCentavos);
        Assert.Equal(["conta-financeira:lancar", "conta-financeira:lancar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao = 'conta-financeira:lancar'", r => r.GetString(0)));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, url, p.Leitor, new { sentido = "entrada", valorCentavos = 5, categoriaId = receita, motivo = "Sem direito" })).StatusCode);
        await AssertSaldosConferemAsync();
    }

    [Fact]
    public async Task A_transfer_is_a_pair_of_postings_refused_above_the_limit_with_the_cap_respected_and_the_refusal_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var origem = await NovaContaFinanceiraAsync(client, p.Gerente, "Caixa grande", 100_000, "caixa");
        var destino = await NovaContaFinanceiraAsync(client, p.Gerente, "Banco", 0);

        using var ok = await TransferirAsync(client, p.Transferidor, origem.Id, destino.Id, 5_000);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var feita = (await ok.Content.ReadFromJsonAsync<CfTransferencia>())!;
        Assert.Equal((95_000L, 5_000L), (feita.Origem.SaldoCentavos, feita.Destino.SaldoCentavos));
        var par = await QueryAsync("SELECT conta_id, valor_centavos, grupo_id FROM lancamentos_financeiros WHERE origem = 'transferencia' ORDER BY valor_centavos", r => (r.GetGuid(0), r.GetInt64(1), r.GetGuid(2)));
        Assert.Equal([(origem.Id, -5_000L, feita.GrupoId), (destino.Id, 5_000L, feita.GrupoId)], par);

        // Above the limit of one transfer: refused on the server, 403 empty, audited, nothing posted and no cap spent.
        using var acima = await TransferirAsync(client, p.Transferidor, origem.Id, destino.Id, 5_001);
        Assert.Equal(HttpStatusCode.Forbidden, acima.StatusCode);
        Assert.Empty(await acima.Content.ReadAsStringAsync());
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM lancamentos_financeiros WHERE origem = 'transferencia'", r => r.GetInt32(0))).Count);
        Assert.Equal(5_000L, (await QueryAsync("SELECT sum(consumido_centavos)::bigint FROM limites_consumo", r => r.GetInt64(0))).Single());
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'acesso:negar' AND depois->>'permissao' = 'conta-financeira:transferir'", r => r.GetInt32(0)));

        // Daily cap R$ 80,00: 3.000 more fits (8.000), one more cent does not.
        Assert.Equal(HttpStatusCode.Created, (await TransferirAsync(client, p.Transferidor, origem.Id, destino.Id, 3_000)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TransferirAsync(client, p.Transferidor, origem.Id, destino.Id, 1)).StatusCode);

        // Who only sees, and the same account twice, or a bad amount or reason, are refused; the owner is unlimited.
        Assert.Equal(HttpStatusCode.Forbidden, (await TransferirAsync(client, p.Leitor, origem.Id, destino.Id, 100)).StatusCode);
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await TransferirAsync(client, p.Dono, origem.Id, origem.Id, 100)));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await TransferirAsync(client, p.Dono, origem.Id, destino.Id, 0)));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await TransferirAsync(client, p.Dono, origem.Id, destino.Id, 100, "ab")));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await TransferirAsync(client, p.Dono, origem.Id, Guid.NewGuid(), 100)));
        Assert.Equal(HttpStatusCode.Created, (await TransferirAsync(client, p.Dono, origem.Id, destino.Id, 50_000)).StatusCode);
        Assert.Equal((42_000L, 58_000L), ((await ExtratoFinanceiroAsync(client, p.Dono, origem.Id)).Conta.SaldoCentavos, (await ExtratoFinanceiroAsync(client, p.Dono, destino.Id)).Conta.SaldoCentavos));
        Assert.Equal(3, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-financeira:transferir'", r => r.GetInt32(0))).Count);
        await AssertSaldosConferemAsync();
    }

    [Fact]
    public async Task Simultaneous_payments_on_one_account_and_crossed_transfers_finish_without_a_deadlock_and_with_the_right_balance()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var a = await NovaContaFinanceiraAsync(client, p.Gerente, "Conta A", 1_000_000);
        var b = await NovaContaFinanceiraAsync(client, p.Gerente, "Conta B", 1_000_000);
        var contas = new List<CpConta>();
        for (var i = 0; i < 6; i++)
        {
            contas.Add(await UmaContaAsync(client, p.Dono, 4_000, descricao: $"Conta {i}"));
        }

        // Six payments of six different bills out of the same account at once, mixed with crossed transfers A->B and B->A.
        var respostas = await TodasAsync([
            .. contas.Select(c => PagarAsync(client, p.Dono, c.Id, 4_000, contaFinanceira: a.Id)),
            .. Enumerable.Range(0, 10).Select(i => TransferirAsync(client, p.Dono, i % 2 == 0 ? a.Id : b.Id, i % 2 == 0 ? b.Id : a.Id, 1_000 + (i % 2 == 0 ? 0 : 500))),
        ]);
        Assert.All(respostas, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Created }));

        // A: -24.000 (payments) -5 x 1.000 (out) +5 x 1.500 (in); B the mirror of the transfers.
        var saldos = (await ContasFinanceirasAsync(client, p.Dono)).Where(c => c.Id == a.Id || c.Id == b.Id).ToDictionary(c => c.Id, c => c.SaldoCentavos);
        Assert.Equal((1_000_000L - 24_000 - 5_000 + 7_500, 1_000_000L + 5_000 - 7_500), (saldos[a.Id], saldos[b.Id]));
        Assert.Equal(6, (await QueryAsync("SELECT 1 FROM lancamentos_financeiros WHERE origem = 'conta-pagar'", r => r.GetInt32(0))).Count);
        await AssertSaldosConferemAsync();

        // The same bill paid twice at once takes turns on the bill lock: one wins, the other sees nothing left.
        var unica = await UmaContaAsync(client, p.Dono, 4_000, descricao: "Conta única");
        var duas = await TodasAsync([.. new[] { a.Id, b.Id }.Select(conta => PagarAsync(client, p.Dono, unica.Id, 4_000, contaFinanceira: conta))]);
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], duas.Select(r => r.StatusCode).Order());
        await AssertSaldosConferemAsync();
    }

    [Fact]
    public async Task The_cumulative_transfer_cap_holds_under_concurrency_and_a_refusal_leaves_no_trace()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var a = await NovaContaFinanceiraAsync(client, p.Gerente, "Origem", 1_000_000);
        var b = await NovaContaFinanceiraAsync(client, p.Gerente, "Destino", 0);

        // R$ 80,00 a day, R$ 30,00 each, eight at once and in both directions: exactly two fit.
        var respostas = await TodasAsync([.. Enumerable.Range(0, 8).Select(i => TransferirAsync(client, p.Transferidor, i % 2 == 0 ? a.Id : b.Id, i % 2 == 0 ? b.Id : a.Id, 3_000))]);
        Assert.Equal(2, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(6, respostas.Count(r => r.StatusCode == HttpStatusCode.Forbidden));
        Assert.Equal(6_000L, (await QueryAsync("SELECT sum(consumido_centavos)::bigint FROM limites_consumo", r => r.GetInt64(0))).Single());
        Assert.Equal(4, (await QueryAsync("SELECT 1 FROM lancamentos_financeiros WHERE origem = 'transferencia'", r => r.GetInt32(0))).Count);
        Assert.Equal(6, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'acesso:negar' AND depois->>'permissao' = 'conta-financeira:transferir'", r => r.GetInt32(0))).Count);
        await AssertSaldosConferemAsync();
    }

    [Fact]
    public async Task The_account_routes_are_denied_without_session_or_permission_and_never_cross_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasFinanceirasAsync(api);
        var id = $"{Contas}/{ContaFinanceiraPadrao:D}";
        var rotas = new (HttpMethod Method, string Path, object? Body, bool Escrita)[]
        {
            (HttpMethod.Get, Contas, null, false),
            (HttpMethod.Post, Contas, new { nome = "Nova", tipo = "banco" }, true),
            (HttpMethod.Patch, id, new { ativa = false }, true),
            (HttpMethod.Get, $"{id}/extrato", null, false),
            (HttpMethod.Post, $"{id}/lancamentos", new { sentido = "entrada", valorCentavos = 100, categoriaId = Guid.NewGuid(), motivo = "Teste" }, true),
        };

        foreach (var (method, path, body, escrita) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            if (escrita)
            {
                using var leitor = await SendAsync(client, method, path, p.Leitor, body);
                Assert.Equal(HttpStatusCode.Forbidden, leitor.StatusCode);
                Assert.Empty(await leitor.Content.ReadAsStringAsync());
            }
        }

        // The viewer reads the account; the other organization's owner neither reads nor changes it.
        Assert.Contains(await ContasFinanceirasAsync(client, p.Leitor), c => c.Id == ContaFinanceiraPadrao);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{id}/extrato", p.DonoB)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Patch, id, p.DonoB, new { ativa = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Post, $"{id}/lancamentos", p.DonoB, new { sentido = "entrada", valorCentavos = 100, categoriaId = await CategoriaDaReceitaAsync(client, p.DonoB), motivo = "Invasão" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TransferirAsync(client, p.DonoB, ContaFinanceiraPadrao, Guid.NewGuid(), 100)).StatusCode);
        Assert.True((await ContasFinanceirasAsync(client, p.Leitor)).Single(c => c.Id == ContaFinanceiraPadrao).Ativa);
        Assert.Empty(await QueryAsync("SELECT 1 FROM lancamentos_financeiros", r => r.GetInt32(0)));
    }
}
