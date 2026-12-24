using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Financeiro.Infrastructure;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0223: accounts payable through the real authenticated routes (same fixture as the stock items: real PostgreSQL, application credential with RLS, real sessions, two organizations). The owner is unlimited;
/// <c>SemCusto</c> plays the editor (sees and edits, never pays), <c>Garcom</c> the limited payer and <c>Estoquista</c> a viewer.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string ContasAPagar = "/financeiro/contas-a-pagar";
    private static readonly DateOnly Passado = new(2020, 1, 15);
    private static readonly DateOnly Futuro = new(2090, 1, 15);

    private sealed record CpCategoria(Guid Id, string Nome, bool Ativo);

    private sealed record CpConta(Guid Id, Guid GrupoId, int Parcela, int Parcelas, string Tipo, string Descricao, Guid CategoriaId, string Categoria, long ValorCentavos, long PagoCentavos, long SaldoCentavos, DateOnly VenceEm, string Situacao, int Versao, string? MotivoDoCancelamento, Guid? CompraId = null, string? Pendencia = null);

    private sealed record CpTotais(int Quantidade, long ValorCentavos, long PagoCentavos, long SaldoCentavos, long AtrasadoCentavos);

    private sealed record CpLista(List<CpConta> Contas, CpTotais Totais);

    private sealed record CpCriadas(List<CpConta> Contas);

    private sealed record CpEstorno(string Quem, DateTimeOffset Quando, string Motivo);

    private sealed record CpPagamento(Guid Id, long ValorCentavos, string Metodo, DateOnly PagoEm, string Quem, DateTimeOffset Quando, CpEstorno? Estorno);

    private sealed record CpAnexo(Guid Id, string Nome, string Tipo, int Tamanho, DateTimeOffset Quando);

    private sealed record CpDetalhe(CpConta Conta, List<CpPagamento> Pagamentos, List<CpAnexo> Anexos);

    private sealed record CpPessoas(string Dono, string Editor, string Pagador, string Leitor, string DonoB);

    private static readonly byte[] Pdf = "%PDF-1.7\n1 0 obj\n<<>>\nendobj\n"u8.ToArray();

    private async Task<string> TokenDeAsync(Api api, Guid conta, string nome, params RegraDeAcesso[] regras)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(dono, nome, regras);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, conta, perfil.Id!.Value));
        var versao = (await QueryAsync($"SELECT versao_credencial FROM contas WHERE id = '{conta:D}'", r => r.GetInt32(0))).Single();
        return (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(conta, OrgA, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
    }

    private static RegraDeAcesso Permite(string permissao, long? max = null, long? teto = null) => new(RuleEffect.Allow, permissao, MaxValueCents: max, DailyCapCents: teto);

    /// <summary>The editor holds see, create, edit; the payer holds see plus pay up to R$ 50,00 per payment and R$ 80,00 a day; the viewer only sees.</summary>
    private async Task<CpPessoas> PessoasAsync(Api api)
    {
        var tokens = await SeedAsync(api);
        return new CpPessoas(
            tokens.Dono,
            await TokenDeAsync(api, SemCusto, "Editor de contas", Permite("conta-pagar:ver"), Permite("conta-pagar:criar"), Permite("conta-pagar:editar"), Permite("financeiro:categoria-gerenciar")),
            await TokenDeAsync(api, Garcom, "Pagador limitado", Permite("conta-pagar:ver"), Permite("conta-pagar:pagar", 5_000, 8_000), Permite("conta-pagar:estornar"), Permite("conta-pagar:cancelar")),
            await TokenDeAsync(api, Estoquista, "Leitor de contas", Permite("conta-pagar:ver")),
            tokens.DonoB);
    }

    private static async Task<List<CpCategoria>> CategoriasAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/financeiro/categorias", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CpCategoria>>())!;
    }

    private static async Task<Guid> CategoriaAsync(HttpClient client, string token, string nome = "Aluguel") =>
        (await CategoriasAsync(client, token)).Single(c => c.Nome.StartsWith(nome, StringComparison.Ordinal)).Id;

    private static async Task<List<CpConta>> CriarContaAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, ContasAPagar, token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CpCriadas>())!.Contas;
    }

    private static async Task<CpConta> UmaContaAsync(HttpClient client, string token, long valor = 10_000, DateOnly? vence = null, string descricao = "Aluguel de janeiro")
    {
        var categoria = await CategoriaAsync(client, token);
        return Assert.Single(await CriarContaAsync(client, token, new { descricao, categoriaId = categoria, valorCentavos = valor, venceEm = vence ?? Futuro }));
    }

    private static Task<HttpResponseMessage> PagarAsync(HttpClient client, string token, Guid conta, long valor, string metodo = "pix", DateOnly? pagoEm = null, Guid? contaFinanceira = null) =>
        SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta:D}/pagamentos", token, new { valorCentavos = valor, contaFinanceiraId = contaFinanceira ?? ContaFinanceiraPadrao, metodo, pagoEm });

    private static async Task<CpDetalhe> LerAsync(HttpClient client, string token, Guid conta)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{ContasAPagar}/{conta:D}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CpDetalhe>())!;
    }

    private static async Task<CpLista> ListarContasAsync(HttpClient client, string token, string consulta = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"{ContasAPagar}{consulta}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CpLista>())!;
    }

    private static async Task<(HttpStatusCode Status, string? Codigo)> ResultadoAsync(HttpResponseMessage response)
    {
        using (response)
        {
            var texto = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, texto.Length == 0 ? null : System.Text.Json.JsonSerializer.Deserialize<Erro>(texto, System.Text.Json.JsonSerializerOptions.Web)!.Codigo);
        }
    }

    [Fact]
    public async Task A_bill_is_created_with_a_default_category_listed_with_totals_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);

        var categorias = await CategoriasAsync(client, p.Editor);
        Assert.Equal(15, categorias.Count);
        Assert.Contains("Pessoal", categorias.Select(c => c.Nome));
        var luz = await CategoriaAsync(client, p.Editor, "Energia");
        var criada = Assert.Single(await CriarContaAsync(client, p.Editor, new { descricao = "  Conta de luz ", categoriaId = luz, valorCentavos = 25_050, venceEm = Futuro }));

        Assert.Equal(("Conta de luz", "Energia, água e gás", 25_050L, 0L, 25_050L, "aberta", "avulsa", 1, 1), (criada.Descricao, criada.Categoria, criada.ValorCentavos, criada.PagoCentavos, criada.SaldoCentavos, criada.Situacao, criada.Tipo, criada.Parcela, criada.Parcelas));
        await UmaContaAsync(client, p.Editor, 4_000, Passado, "Imposto atrasado");
        var lista = await ListarContasAsync(client, p.Leitor);
        Assert.Equal(["Imposto atrasado", "Conta de luz"], lista.Contas.Select(c => c.Descricao));
        Assert.Equal(["atrasada", "aberta"], lista.Contas.Select(c => c.Situacao));
        Assert.Equal(new CpTotais(2, 29_050, 0, 29_050, 4_000), lista.Totais);
        Assert.Equal(["conta-pagar:criar", "conta-pagar:criar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Single(await QueryAsync($"SELECT 1 FROM auditoria_registros WHERE objeto_id = '{criada.Id:D}' AND depois->>'valorCentavos' = '25050'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_split_adds_up_to_the_total_on_monthly_dates_and_a_repetition_repeats_the_amount()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var categoria = await CategoriaAsync(client, p.Editor, "Insumos");

        var parcelas = await CriarContaAsync(client, p.Editor, new { descricao = "Fogão", categoriaId = categoria, valorCentavos = 10_000, venceEm = new DateOnly(2090, 1, 31), parcelas = 3 });
        var mensais = await CriarContaAsync(client, p.Editor, new { descricao = "Aluguel", categoriaId = categoria, valorCentavos = 150_000, venceEm = new DateOnly(2090, 1, 5), repetirMensalmente = 4 });

        Assert.Equal([3_334L, 3_333L, 3_333L], parcelas.Select(c => c.ValorCentavos));
        Assert.Equal([new DateOnly(2090, 1, 31), new DateOnly(2090, 2, 28), new DateOnly(2090, 3, 31)], parcelas.Select(c => c.VenceEm));
        Assert.Equal([(1, 3), (2, 3), (3, 3)], parcelas.Select(c => (c.Parcela, c.Parcelas)));
        Assert.Single(parcelas.Select(c => c.GrupoId).Distinct());
        Assert.All(parcelas, c => Assert.Equal("parcelada", c.Tipo));
        Assert.Equal([150_000L, 150_000, 150_000, 150_000], mensais.Select(c => c.ValorCentavos));
        Assert.Equal(["mensal"], mensais.Select(c => c.Tipo).Distinct());
        Assert.Equal(10_000L, (await QueryAsync($"SELECT sum(valor_centavos)::bigint FROM contas_pagar WHERE grupo_id = '{parcelas[0].GrupoId:D}'", r => r.GetInt64(0))).Single());
        Assert.Equal(7, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-pagar:criar'", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task Bad_bills_are_refused_and_write_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var c = await CategoriaAsync(client, p.Editor);

        foreach (var corpo in new object[]
        {
            new { descricao = "x", categoriaId = c, valorCentavos = 100, venceEm = Futuro },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 0, venceEm = Futuro },
            new { descricao = "Aluguel", categoriaId = Guid.NewGuid(), valorCentavos = 100, venceEm = Futuro },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 100, venceEm = Futuro, parcelas = 1 },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 100, venceEm = Futuro, parcelas = 61 },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 2, venceEm = Futuro, parcelas = 3 },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 100, venceEm = Futuro, repetirMensalmente = 25 },
            new { descricao = "Aluguel", categoriaId = c, valorCentavos = 100, venceEm = Futuro, parcelas = 2, repetirMensalmente = 2 },
        })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, ContasAPagar, p.Editor, corpo)));
        }

        Assert.Empty(await QueryAsync("SELECT 1 FROM contas_pagar", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_partial_then_the_full_payment_close_the_bill_and_a_payment_is_never_erased_only_reversed()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000, Passado);

        using var parcial = await PagarAsync(client, p.Pagador, conta.Id, 3_000, "dinheiro", new DateOnly(2026, 1, 2));
        Assert.Equal(HttpStatusCode.OK, parcial.StatusCode);
        var meio = (await parcial.Content.ReadFromJsonAsync<CpDetalhe>())!;
        Assert.Equal(("atrasada", 3_000L, 7_000L), (meio.Conta.Situacao, meio.Conta.PagoCentavos, meio.Conta.SaldoCentavos));
        var primeiro = Assert.Single(meio.Pagamentos);
        Assert.Equal((3_000L, "dinheiro", new DateOnly(2026, 1, 2), "garcom", null), (primeiro.ValorCentavos, primeiro.Metodo, primeiro.PagoEm, primeiro.Quem, primeiro.Estorno));
        Assert.Equal(new CpTotais(1, 10_000, 3_000, 7_000, 7_000), (await ListarContasAsync(client, p.Leitor)).Totais);

        Assert.Equal((HttpStatusCode.Conflict, "acima-do-saldo"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, 7_001)));
        using var resto = await PagarAsync(client, p.Dono, conta.Id, 7_000);
        var fechada = (await resto.Content.ReadFromJsonAsync<CpDetalhe>())!;
        Assert.Equal(("paga", 10_000L, 0L, 2), (fechada.Conta.Situacao, fechada.Conta.PagoCentavos, fechada.Conta.SaldoCentavos, fechada.Pagamentos.Count));
        Assert.Equal((HttpStatusCode.Conflict, "acima-do-saldo"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, 1)));
        Assert.Equal(["paga"], (await ListarContasAsync(client, p.Leitor, "?situacao=paga")).Contas.Select(c => c.Situacao));
        Assert.Empty((await ListarContasAsync(client, p.Leitor, "?situacao=atrasada")).Contas);

        // Reverse the first: it stays, marked, and the bill opens again for what it was.
        var url = $"{ContasAPagar}/{conta.Id:D}/pagamentos/{primeiro.Id:D}/estorno";
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = " " })));
        using var estornado = await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "Pago em duplicidade" });
        var depois = (await estornado.Content.ReadFromJsonAsync<CpDetalhe>())!;
        Assert.Equal(("atrasada", 7_000L, 3_000L), (depois.Conta.Situacao, depois.Conta.PagoCentavos, depois.Conta.SaldoCentavos));
        Assert.Equal(2, depois.Pagamentos.Count);
        Assert.Equal(("Pago em duplicidade", "garcom"), (depois.Pagamentos[0].Estorno!.Motivo, depois.Pagamentos[0].Estorno!.Quem));
        Assert.Equal((HttpStatusCode.Conflict, "ja-estornado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "De novo" })));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/pagamentos/{Guid.NewGuid():D}/estorno", p.Pagador, new { motivo = "Nada" })));
        Assert.Equal(["conta-pagar:criar", "conta-pagar:pagar", "conta-pagar:pagar", "conta-pagar:estornar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%' ORDER BY sequencia", r => r.GetString(0)));

        // Neither the payment nor its reversal can be changed or deleted by the application, whatever the code does.
        await using var source = NpgsqlDataSource.Create(_appConnection);
        foreach (var sql in new[] { "DELETE FROM contas_pagar_pagamentos", "UPDATE contas_pagar_pagamentos SET valor_centavos = 1", "DELETE FROM contas_pagar_estornos", "UPDATE contas_pagar_estornos SET motivo = 'x'", "DELETE FROM contas_pagar" })
        {
            await using var tentativa = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Exec(tentativa, sql))).SqlState);
        }
    }

    [Fact]
    public async Task Bad_payments_are_refused_and_write_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);

        foreach (var (valor, metodo, data) in new (long, string, DateOnly?)[] { (0, "pix", null), (-1, "pix", null), (100, "cheque", null), (100, "pix", Futuro) })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, valor, metodo, data)));
        }

        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await PagarAsync(client, p.Dono, Guid.NewGuid(), 100)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM contas_pagar_pagamentos", r => r.GetInt32(0)));
        Assert.Equal(0L, (await LerAsync(client, p.Dono, conta.Id)).Conta.PagoCentavos);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_and_no_standing_payment_and_a_cancelled_bill_is_never_paid()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);
        var url = $"{ContasAPagar}/{conta.Id:D}/cancelamento";

        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "  " })));
        using var paga = await PagarAsync(client, p.Pagador, conta.Id, 1_000);
        var pagamento = (await paga.Content.ReadFromJsonAsync<CpDetalhe>())!.Pagamentos.Single();
        Assert.Equal((HttpStatusCode.Conflict, "tem-pagamento"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "Lançada por engano" })));
        (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/pagamentos/{pagamento.Id:D}/estorno", p.Pagador, new { motivo = "Voltou" })).Dispose();

        using var cancelada = await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "Lançada por engano" });
        var detalhe = (await cancelada.Content.ReadFromJsonAsync<CpDetalhe>())!;
        Assert.Equal(("cancelada", "Lançada por engano"), (detalhe.Conta.Situacao, detalhe.Conta.MotivoDoCancelamento));
        Assert.Single(detalhe.Pagamentos);
        Assert.Equal((HttpStatusCode.Conflict, "conta-encerrada"), await ResultadoAsync(await PagarAsync(client, p.Dono, conta.Id, 100)));
        Assert.Equal((HttpStatusCode.Conflict, "conta-encerrada"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Pagador, new { motivo = "Outra vez" })));
        var lista = await ListarContasAsync(client, p.Leitor);
        Assert.Equal(new CpTotais(1, 0, 0, 0, 0), lista.Totais);
        Assert.Equal("conta-pagar:cancelar", (await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{conta.Id:D}' AND acao = 'conta-pagar:cancelar'", r => r.GetString(0))).Single());
    }

    [Fact]
    public async Task After_a_reversal_and_a_cancellation_a_further_payment_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);

        using var paga = await PagarAsync(client, p.Pagador, conta.Id, 2_000);
        var pagamento = (await paga.Content.ReadFromJsonAsync<CpDetalhe>())!.Pagamentos.Single();
        (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/pagamentos/{pagamento.Id:D}/estorno", p.Pagador, new { motivo = "Voltou" })).Dispose();
        (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/cancelamento", p.Pagador, new { motivo = "Não vale mais" })).Dispose();

        Assert.Equal((HttpStatusCode.Conflict, "conta-encerrada"), await ResultadoAsync(await PagarAsync(client, p.Pagador, conta.Id, 100)));
        Assert.Single((await LerAsync(client, p.Dono, conta.Id)).Pagamentos);
    }

    [Fact]
    public async Task Who_edits_a_bill_cannot_pay_it_without_the_payment_permission()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);

        using var negado = await PagarAsync(client, p.Editor, conta.Id, 100);

        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        Assert.Empty(await negado.Content.ReadAsStringAsync());
        Assert.Empty(await QueryAsync("SELECT 1 FROM contas_pagar_pagamentos", r => r.GetInt32(0)));
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'acesso:negar' AND depois->>'permissao' = 'conta-pagar:pagar'", r => r.GetInt32(0)));
        // The same person can edit: that is the whole point of the separation.
        using var editada = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{conta.Id:D}", p.Editor, new { descricao = "Aluguel de fevereiro", categoriaId = conta.CategoriaId, valorCentavos = 12_000, venceEm = Futuro.AddDays(10), versao = 1 });
        var depois = (await editada.Content.ReadFromJsonAsync<CpDetalhe>())!.Conta;
        Assert.Equal(("Aluguel de fevereiro", 12_000L, Futuro.AddDays(10), 2), (depois.Descricao, depois.ValorCentavos, depois.VenceEm, depois.Versao));
    }

    [Fact]
    public async Task A_payment_above_the_limit_or_the_daily_cap_is_refused_and_the_cap_is_not_spent()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 50_000);

        // Per payment: R$ 50,00 is the limit, inclusive.
        Assert.Equal(HttpStatusCode.Forbidden, (await PagarAsync(client, p.Pagador, conta.Id, 5_001)).StatusCode);
        Assert.Empty(await QueryAsync("SELECT 1 FROM limites_consumo", r => r.GetInt32(0)));
        Assert.Equal(HttpStatusCode.OK, (await PagarAsync(client, p.Pagador, conta.Id, 5_000)).StatusCode);
        // Daily cap: R$ 80,00. The second R$ 50,00 would reach R$ 100,00: refused, and nothing is reserved for it.
        Assert.Equal(HttpStatusCode.Forbidden, (await PagarAsync(client, p.Pagador, conta.Id, 5_000)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PagarAsync(client, p.Pagador, conta.Id, 3_000)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PagarAsync(client, p.Pagador, conta.Id, 1)).StatusCode);
        Assert.Equal(8_000L, (await QueryAsync("SELECT sum(consumido_centavos)::bigint FROM limites_consumo", r => r.GetInt64(0))).Single());
        Assert.Equal(8_000L, (await LerAsync(client, p.Dono, conta.Id)).Conta.PagoCentavos);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM contas_pagar_pagamentos", r => r.GetInt32(0))).Count);
    }

    [Fact]
    public async Task Two_simultaneous_payments_of_the_same_balance_record_only_one()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 4_000);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PagarAsync(client, p.Dono, conta.Id, 4_000)));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        var detalhe = await LerAsync(client, p.Dono, conta.Id);
        Assert.Equal(("paga", 4_000L), (detalhe.Conta.Situacao, detalhe.Conta.PagoCentavos));
        Assert.Single(detalhe.Pagamentos);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-pagar:pagar'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Editing_respects_the_version_the_amount_once_paid_and_a_closed_bill()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);
        var url = $"{ContasAPagar}/{conta.Id:D}";
        object Corpo(long valor, int versao, string descricao = "Aluguel") => new { descricao, categoriaId = conta.CategoriaId, valorCentavos = valor, venceEm = Futuro, versao };

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, Corpo(10_000, 9))));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, Corpo(0, 1))));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, new { descricao = "Aluguel", categoriaId = Guid.NewGuid(), valorCentavos = 100, venceEm = Futuro, versao = 1 })));
        (await PagarAsync(client, p.Dono, conta.Id, 1_000)).Dispose();
        var depoisDoPagamento = (await LerAsync(client, p.Dono, conta.Id)).Conta;
        Assert.Equal((HttpStatusCode.Conflict, "tem-pagamento"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, Corpo(9_000, depoisDoPagamento.Versao))));
        using var mesmoValor = await SendAsync(client, HttpMethod.Put, url, p.Editor, Corpo(10_000, depoisDoPagamento.Versao, "Aluguel corrigido"));
        Assert.Equal(HttpStatusCode.OK, mesmoValor.StatusCode);
        (await PagarAsync(client, p.Dono, conta.Id, 9_000)).Dispose();
        var paga = (await LerAsync(client, p.Dono, conta.Id)).Conta;
        Assert.Equal((HttpStatusCode.Conflict, "conta-encerrada"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, Corpo(10_000, paga.Versao))));
        Assert.Equal(["conta-pagar:alterar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao = 'conta-pagar:alterar'", r => r.GetString(0)));
    }

    [Fact]
    public async Task The_list_filters_by_status_due_date_and_category_with_totals_of_the_whole_filter()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var luz = await CategoriaAsync(client, p.Editor, "Energia");
        var aluguel = await CategoriaAsync(client, p.Editor);
        var atrasada = Assert.Single(await CriarContaAsync(client, p.Editor, new { descricao = "Luz velha", categoriaId = luz, valorCentavos = 1_000, venceEm = Passado }));
        await CriarContaAsync(client, p.Editor, new { descricao = "Aluguel futuro", categoriaId = aluguel, valorCentavos = 2_000, venceEm = Futuro });
        var paga = Assert.Single(await CriarContaAsync(client, p.Editor, new { descricao = "Aluguel pago", categoriaId = aluguel, valorCentavos = 3_000, venceEm = Passado.AddYears(1) }));
        (await PagarAsync(client, p.Dono, paga.Id, 3_000)).Dispose();
        (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{atrasada.Id:D}/cancelamento", p.Dono, new { motivo = "Duplicada" })).Dispose();
        var viva = Assert.Single(await CriarContaAsync(client, p.Editor, new { descricao = "Luz atrasada", categoriaId = luz, valorCentavos = 500, venceEm = Passado.AddDays(3) }));

        Assert.Equal([viva.Id], (await ListarContasAsync(client, p.Leitor, "?situacao=atrasada")).Contas.Select(c => c.Id));
        Assert.Equal(["Aluguel futuro"], (await ListarContasAsync(client, p.Leitor, "?situacao=aberta")).Contas.Select(c => c.Descricao));
        Assert.Equal(["Luz velha"], (await ListarContasAsync(client, p.Leitor, "?situacao=cancelada")).Contas.Select(c => c.Descricao));
        Assert.Equal(["Luz velha", "Luz atrasada"], (await ListarContasAsync(client, p.Leitor, $"?categoriaId={luz:D}&ate=2020-12-31&situacao=todas")).Contas.Select(c => c.Descricao));
        Assert.Equal(["Aluguel pago"], (await ListarContasAsync(client, p.Leitor, "?de=2021-01-01&ate=2021-12-31")).Contas.Select(c => c.Descricao));
        var todas = await ListarContasAsync(client, p.Leitor);
        Assert.Equal(new CpTotais(4, 5_500, 3_000, 2_500, 500), todas.Totais);
        var umaSo = await ListarContasAsync(client, p.Leitor, "?limite=1");
        Assert.Single(umaSo.Contas);
        Assert.Equal(todas.Totais, umaSo.Totais);
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Get, $"{ContasAPagar}?situacao=vencida", p.Leitor)));
    }

    [Fact]
    public async Task A_file_is_attached_by_its_content_read_back_and_limited_to_five()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor);
        var url = $"{ContasAPagar}/{conta.Id:D}/anexos";

        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = "boleto.pdf", conteudoBase64 = Convert.ToBase64String("<html>"u8.ToArray()) })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = "boleto.pdf", conteudoBase64 = "não é base64!" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = "../x.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) })));
        using var criado = await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = "boleto.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var anexo = (await criado.Content.ReadFromJsonAsync<CpAnexo>())!;
        Assert.Equal(("boleto.pdf", "application/pdf", Pdf.Length), (anexo.Nome, anexo.Tipo, anexo.Tamanho));
        Assert.Equal([anexo.Id], (await LerAsync(client, p.Leitor, conta.Id)).Anexos.Select(a => a.Id));

        using var baixado = await SendAsync(client, HttpMethod.Get, $"{url}/{anexo.Id:D}", p.Leitor);
        Assert.Equal("application/pdf", baixado.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Pdf, await baixado.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{url}/{Guid.NewGuid():D}", p.Leitor)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{url}/{anexo.Id:D}", p.DonoB)).StatusCode);

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = $"extra{i}.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) })).StatusCode);
        }

        Assert.Equal((HttpStatusCode.Conflict, "anexos-demais"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, url, p.Editor, new { nome = "sexto.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) })));
        Assert.Equal("conta-pagar:anexar", (await QueryAsync("SELECT DISTINCT acao FROM auditoria_registros WHERE acao LIKE '%anexar'", r => r.GetString(0))).Single());
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Exec(tx, "DELETE FROM contas_pagar_anexos"))).SqlState);
    }

    [Fact]
    public async Task A_category_is_created_once_by_name_ignoring_case_and_accents()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);

        using var criada = await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", p.Editor, new { nome = "Lavanderia" });
        Assert.Equal(HttpStatusCode.Created, criada.StatusCode);
        Assert.Equal("Lavanderia", (await criada.Content.ReadFromJsonAsync<CpCategoria>())!.Nome);
        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", p.Editor, new { nome = "LAVANDERIA" })));
        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", p.Editor, new { nome = "aluguel e condominio" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", p.Editor, new { nome = "x" })));
        Assert.Equal(16, (await CategoriasAsync(client, p.Leitor)).Count);
        Assert.Equal(15, (await CategoriasAsync(client, p.DonoB)).Count);
        Assert.Equal(["financeiro:categoria-criar"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'financeiro:%'", r => r.GetString(0)));
    }

    [Fact]
    public async Task Bills_without_session_or_permission_are_neither_read_nor_written()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);
        var outraConta = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', 'semcontas', 'semcontas', now())", ("i", outraConta), ("o", OrgA));
            await Exec(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", OrgA), ("u", outraConta), ("n", UnitA));
        });
        var semNada = await TokenDeAsync(api, outraConta, "Sem contas", Permite("produto:ver"));
        var id = $"{ContasAPagar}/{conta.Id:D}";
        var rotas = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, "/financeiro/categorias", null),
            (HttpMethod.Post, "/financeiro/categorias", new { nome = "Nova" }),
            (HttpMethod.Get, ContasAPagar, null),
            (HttpMethod.Post, ContasAPagar, new { categoriaId = conta.CategoriaId, valorCentavos = 100, venceEm = Futuro, descricao = "Teste" }),
            (HttpMethod.Get, id, null),
            (HttpMethod.Put, id, new { categoriaId = conta.CategoriaId, valorCentavos = 100, venceEm = Futuro, versao = 1, descricao = "Teste" }),
            (HttpMethod.Post, $"{id}/pagamentos", new { valorCentavos = 100, contaFinanceiraId = ContaFinanceiraPadrao, metodo = "pix" }),
            (HttpMethod.Post, $"{id}/pagamentos/{Guid.NewGuid():D}/estorno", new { motivo = "Teste" }),
            (HttpMethod.Post, $"{id}/cancelamento", new { motivo = "Teste" }),
            (HttpMethod.Post, $"{id}/anexos", new { nome = "a.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) }),
            (HttpMethod.Get, $"{id}/anexos/{Guid.NewGuid():D}", null),
        };

        foreach (var (method, path, body) in rotas)
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var sem = await SendAsync(client, method, path, semNada, body);
            Assert.Equal(HttpStatusCode.Forbidden, sem.StatusCode);
            Assert.Empty(await sem.Content.ReadAsStringAsync());
        }

        // A viewer reads but changes nothing: every write route is refused.
        foreach (var (method, path, body) in rotas.Where(r => r.Method != HttpMethod.Get && !r.Path.EndsWith("/pagamentos", StringComparison.Ordinal)))
        {
            using var leitor = await SendAsync(client, method, path, p.Leitor, body);
            Assert.Equal(HttpStatusCode.Forbidden, leitor.StatusCode);
        }

        using var leitorPaga = await PagarAsync(client, p.Leitor, conta.Id, 100);
        Assert.Equal(HttpStatusCode.Forbidden, leitorPaga.StatusCode);
        var intacta = await LerAsync(client, p.Leitor, conta.Id);
        Assert.Equal((0L, 1, "aberta"), (intacta.Conta.PagoCentavos, intacta.Conta.Versao, intacta.Conta.Situacao));
        Assert.Empty(intacta.Pagamentos);
        Assert.Empty(intacta.Anexos);
        Assert.Single(await ListarContasAsyncDe(client, p.Leitor));
    }

    private static async Task<List<CpConta>> ListarContasAsyncDe(HttpClient client, string token) => (await ListarContasAsync(client, token)).Contas;

    [Fact]
    public async Task Bills_of_another_organization_are_neither_seen_nor_changed()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);
        var id = $"{ContasAPagar}/{conta.Id:D}";

        Assert.Empty((await ListarContasAsync(client, p.DonoB)).Contas);
        Assert.Equal(new CpTotais(0, 0, 0, 0, 0), (await ListarContasAsync(client, p.DonoB)).Totais);
        foreach (var (method, path, body) in new (HttpMethod, string, object)[]
        {
            (HttpMethod.Get, id, new { }),
            (HttpMethod.Put, id, new { descricao = "Minha", categoriaId = conta.CategoriaId, valorCentavos = 100, venceEm = Futuro, versao = 1 }),
            (HttpMethod.Post, $"{id}/pagamentos", new { valorCentavos = 100, contaFinanceiraId = ContaFinanceiraPadrao, metodo = "pix" }),
            (HttpMethod.Post, $"{id}/cancelamento", new { motivo = "Não é minha" }),
            (HttpMethod.Post, $"{id}/anexos", new { nome = "a.pdf", conteudoBase64 = Convert.ToBase64String(Pdf) }),
        })
        {
            Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, method, path, p.DonoB, method == HttpMethod.Get ? null : body)));
        }

        // The other organization's category is no category of mine.
        var daB = await CategoriaAsync(client, p.DonoB);
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, ContasAPagar, p.Dono, new { descricao = "Aluguel", categoriaId = daB, valorCentavos = 100, venceEm = Futuro })));
        var intacta = (await LerAsync(client, p.Dono, conta.Id)).Conta;
        Assert.Equal((0L, 1, "aberta", "Aluguel de janeiro"), (intacta.PagoCentavos, intacta.Versao, intacta.Situacao, intacta.Descricao));
    }

    [Fact]
    public async Task The_screen_learns_the_payable_permissions_of_the_caller()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);

        using var editor = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", p.Editor);
        using var pagador = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", p.Pagador);

        bool Financeira(string s) => s.StartsWith("conta-pagar:", StringComparison.Ordinal) || s.StartsWith("financeiro:", StringComparison.Ordinal);
        Assert.Equal(["conta-pagar:criar", "conta-pagar:editar", "conta-pagar:ver", "financeiro:categoria-gerenciar"], (await editor.Content.ReadFromJsonAsync<Permitidas>())!.Permissoes.Where(Financeira));
        Assert.Equal(["conta-pagar:cancelar", "conta-pagar:estornar", "conta-pagar:pagar", "conta-pagar:ver"], (await pagador.Content.ReadFromJsonAsync<Permitidas>())!.Permissoes.Where(Financeira));
        Assert.Empty(await QueryAsync("SELECT 1 FROM limites_consumo", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task The_financeiro_model_matches_the_migrated_schema()
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var context = new FinanceiroDbContext(tx);

        Assert.Empty(await SchemaDrift.FindAsync(context));
    }
}
