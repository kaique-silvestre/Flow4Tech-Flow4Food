using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Pagamentos.Infrastructure;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0149: store credit (fiado) and vouchers through the real authenticated routes (real PostgreSQL, application credential with RLS, real sessions): the per-customer limit that starts at zero, selling on
/// credit as a payment line, settling the debt, issuing and spending vouchers, refunds that give the balance back, permissions, two organizations and concurrency. The owner holds every permission.
/// Comanda of the tests: R$ 10,00 x 2 and a 10% fee, so the bill is R$ 22,00.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record LancamentoDeFiadoBody(Guid Id, string Tipo, long ValorCentavos, long DividaAposCentavos, Guid? ComandaId, Guid? PagamentoId, Guid? TurnoId, string? MetodoNome, Guid OperadorId);

    private sealed record ContaDeFiadoBody(Guid ClienteId, long LimiteCentavos, long DividaCentavos, long DisponivelCentavos, List<LancamentoDeFiadoBody> Lancamentos);

    private static async Task<List<MetodoBody>> EnableCreditMethodsAsync(HttpClient client, string token)
    {
        var metodos = await MethodsAsync(client, token);
        foreach (var metodo in metodos.Where(m => m.Chave is "conta-credito" or "vale"))
        {
            _ = await BodyAsync<MetodoBody>(await SendAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{metodo.Id:D}", token, new { nome = metodo.Nome, ativo = true }), HttpStatusCode.OK);
        }

        return await MethodsAsync(client, token);
    }

    private static object CreditLine(List<MetodoBody> metodos, Guid cliente, long valor, Guid? id = null) =>
        new { pagamentoId = id ?? Guid.CreateVersion7(), metodoId = MetodoId(metodos, "conta-credito"), recebidoCentavos = valor, clienteId = cliente };

    private static Task<HttpResponseMessage> SetLimitAsync(HttpClient client, string? token, Guid cliente, long limite) =>
        SendAsync(client, HttpMethod.Put, $"/clientes/{cliente:D}/fiado/limite", token, new { limiteCentavos = limite });

    private static async Task<ContaDeFiadoBody> CreditAccountAsync(HttpClient client, string token, Guid cliente) =>
        await BodyAsync<ContaDeFiadoBody>(await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/fiado", token), HttpStatusCode.OK);

    private static async Task<Guid> CustomerWithLimitAsync(HttpClient client, string token, long limite, string nome = "Seu Ze")
    {
        var cliente = await RegisterCustomerAsync(client, token, NovoCliente(nome));
        using var response = await SetLimitAsync(client, token, cliente.Id, limite);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return cliente.Id;
    }

    [Fact]
    public async Task The_receipt_line_of_a_credit_sale_names_the_customer_and_shows_no_other_personal_data()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 1000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FIN1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Maria Souza", "(11) 98765-4321", "Maria@Exemplo.com", "123.456.789-01"))).Id;
        _ = await BodyAsync<ContaDeFiadoBody>(await SetLimitAsync(client, t.Dono, cliente, 5000), HttpStatusCode.OK);
        var recebida = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1200), Linha(MetodoId(m, "dinheiro"), 1000));
        using (var fechada = await CloseAsync(client, t.Dono, comanda, recebida.Conta.Versao))
        {
            Assert.Equal(HttpStatusCode.OK, fechada.StatusCode);
        }

        using var resposta = await ReceiptAsync(client, t.Dono, comanda);
        var bruto = await resposta.Content.ReadAsStringAsync();
        var recibo = System.Text.Json.JsonSerializer.Deserialize<ComprovanteBody>(bruto, System.Text.Json.JsonSerializerOptions.Web)!;
        Assert.Equal([("Conta crédito", "Maria Souza"), ("Dinheiro", null)], recibo.Pagamentos.Select(p => (p.MetodoNome, p.ClienteNome)));
        foreach (var dado in new[] { "98765", "4321", "maria@", "exemplo", "12345678901", "123.456" })
        {
            Assert.DoesNotContain(dado, bruto, StringComparison.OrdinalIgnoreCase);
        }

        using var texto = await ReceiptAsync(client, t.Dono, comanda, texto: true);
        var corpo = await texto.Content.ReadAsStringAsync();
        Assert.Contains("Maria Souza", corpo, StringComparison.Ordinal);
        Assert.DoesNotContain("98765", corpo, StringComparison.Ordinal);

        // Once the debt is settled and the customer anonymized, the line no longer carries the old name.
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "dinheiro"), 1200), HttpStatusCode.Created);
        using (var anonimizado = await SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/anonimizar", t.Dono))
        {
            Assert.Equal(HttpStatusCode.OK, anonimizado.StatusCode);
        }

        var depois = await BodyAsync<ComprovanteBody>(await ReceiptAsync(client, t.Dono, comanda), HttpStatusCode.OK);
        Assert.Equal(["Cliente anonimizado", null], depois.Pagamentos.Select(p => p.ClienteNome));
        using var textoDepois = await ReceiptAsync(client, t.Dono, comanda, texto: true);
        Assert.DoesNotContain("Maria", await textoDepois.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Another organization cannot read this receipt.
        await AssertErrorAsync(await ReceiptAsync(client, t.DonoB, comanda), HttpStatusCode.NotFound, "nao-encontrada");
    }

    [Fact]
    public async Task A_customer_buys_on_credit_only_inside_the_limit_which_starts_at_zero()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 1000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FIA1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Seu Ze"))).Id;

        // No limit defined: nothing is sold on credit, and the account reads as zero.
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1)), HttpStatusCode.Conflict, "limite-excedido");
        var zero = await CreditAccountAsync(client, t.Dono, cliente);
        Assert.Equal((0L, 0L, 0L, 0), (zero.LimiteCentavos, zero.DividaCentavos, zero.DisponivelCentavos, zero.Lancamentos.Count));

        var conta = await BodyAsync<ContaDeFiadoBody>(await SetLimitAsync(client, t.Dono, cliente, 1500), HttpStatusCode.OK);
        Assert.Equal((cliente, 1500L, 0L, 1500L), (conta.ClienteId, conta.LimiteCentavos, conta.DividaCentavos, conta.DisponivelCentavos));

        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1501)), HttpStatusCode.Conflict, "limite-excedido");
        Assert.Equal((0L, versao), (await CountAsync("pagamentos"), await VersionOfAsync(comanda)));

        var primeira = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1000));
        Assert.Equal(("conta-credito", 1000L, 0L, 1200L), (primeira.Pagamentos[0].Metodo, primeira.Pagamentos[0].AplicadoCentavos, primeira.Pagamentos[0].TrocoCentavos, primeira.Conta.SaldoCentavos));
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, CreditLine(m, cliente, 501)), HttpStatusCode.Conflict, "limite-excedido");

        // Two credit lines of one receipt count together against what is left (500): 300 + 201 is refused as a whole.
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, CreditLine(m, cliente, 300), CreditLine(m, cliente, 201)), HttpStatusCode.Conflict, "limite-excedido");
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao + 1, CreditLine(m, cliente, 500));

        var depois = await CreditAccountAsync(client, t.Dono, cliente);
        Assert.Equal((1500L, 1500L, 0L), (depois.LimiteCentavos, depois.DividaCentavos, depois.DisponivelCentavos));
        Assert.Equal([("venda", 500L, 1500L), ("venda", 1000L, 1000L)], depois.Lancamentos.Select(l => (l.Tipo, l.ValorCentavos, l.DividaAposCentavos)));
        Assert.All(depois.Lancamentos, l => Assert.Equal((comanda, DonoA, true), (l.ComandaId, l.OperadorId, l.PagamentoId is not null)));
        Assert.Equal(2L, await CountAsync("pagamentos"));

        // The audit of the payment carries the customer and the debt it left; the limit change has its own record with before and after.
        var venda = (await QueryAsync(OrgA, UnitA, "SELECT depois->>'clienteId', depois->>'dividaAposCentavos' FROM auditoria_registros WHERE acao = 'pagamento:registrar' ORDER BY sequencia", r => (r.GetString(0), r.GetString(1)))).First();
        Assert.Equal((cliente.ToString("D"), "1000"), venda);
        var limite = Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT usuario_id, objeto_tipo, objeto_id, antes->>'limiteCentavos', depois->>'limiteCentavos' FROM auditoria_registros WHERE acao = 'fiado:definir-limite'", r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4))));
        Assert.Equal((DonoA, "cliente", cliente.ToString("D"), "0", "1500"), limite);

        // No money entered the drawer: the shift expects the float only.
        using var fechamento = await SendAsync(client, HttpMethod.Post, "/caixa/turnos/atual/fechar", t.Dono, new { contadoCentavos = 1000 });
        var turno = (await fechamento.Content.ReadFromJsonAsync<TurnoBody>())!;
        Assert.Equal((1000L, 0L), (turno.EsperadoCentavos, turno.DiferencaCentavos));

        // Lowering the limit below the debt is accepted and keeps the debt; nothing more is sold.
        var baixado = await BodyAsync<ContaDeFiadoBody>(await SetLimitAsync(client, t.Dono, cliente, 0), HttpStatusCode.OK);
        Assert.Equal((0L, 1500L, 0L), (baixado.LimiteCentavos, baixado.DividaCentavos, baixado.DisponivelCentavos));
    }

    private async Task<string> GivePermissionsAsync(Api api, Guid user, string nome, params RegraDeAcesso[] regras)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var request = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var perfil = await perfis.CriarAsync(request, nome, regras);
        Assert.Equal(ResultadoGestao.Ok, perfil.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(request, user, perfil.Id!.Value));
        return await FreshTokenAsync(api, user);
    }

    private static RegraDeAcesso[] Allow(params string[] permissoes) => [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))];

    private static readonly string[] Recebe = ["comanda:ver", "comanda:ver-comandas-de-outros", "comanda:receber-pagamento", "pagamento:registrar", "pagamento:dividir"];

    private static async Task ReceiveWithoutShiftAsync(Api api) =>
        Assert.Equal(ResultadoConfiguracao.Ok, await api.Services.GetRequiredService<Configuracoes>().AlterarAsync(new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA)), new AlterarConfiguracao(CaixaSettings.ExigirCaixaAberto.Key, CamadaDeEscrita.Organizacao, "false", null, null, null)));

    private static async Task AssertForbiddenAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Selling_on_credit_needs_fiado_vender_decided_by_the_engine_with_the_value_and_a_refusal_writes_nothing_and_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FIA2");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 100_000);

        // Receives payments but holds no sale-on-credit rule: 403 empty, whether the customer exists or not.
        var semFiado = await GivePermissionsAsync(api, Mudo, "Recebe sem fiado", Allow(Recebe));
        await AssertForbiddenAsync(await ReceiveAsync(client, semFiado, comanda, versao, CreditLine(m, cliente, 500)));
        await AssertForbiddenAsync(await ReceiveAsync(client, semFiado, comanda, versao, CreditLine(m, Guid.CreateVersion7(), 500)));
        await AssertForbiddenAsync(await ReceiveAsync(client, semFiado, comanda, versao, CreditLine(m, cliente, 100), Linha(MetodoId(m, "pix"), 100)));
        Assert.Equal((0L, versao, 0L, 0L), (await CountAsync("pagamentos"), await VersionOfAsync(comanda), await CountAsync("lancamentos_fiado"), (await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos));
        Assert.Equal(3L, await CountAsync($"auditoria_registros WHERE acao = 'acesso:negar' AND resultado = 'negado' AND usuario_id = '{Mudo:D}' AND objeto_id = '{comanda:D}' AND depois->>'permissao' = 'fiado:vender'"));

        // Any profile holding the permission sells (no profile name matters); here limited to R$ 5,00 per sale, so the engine receives the value.
        var limitado = await GivePermissionsAsync(api, Garcom2, "Qualquer nome", [.. Allow(Recebe), new RegraDeAcesso(RuleEffect.Allow, "fiado:vender", MaxValueCents: 500)]);
        await AssertForbiddenAsync(await ReceiveAsync(client, limitado, comanda, versao, CreditLine(m, cliente, 501)));
        await AssertForbiddenAsync(await ReceiveAsync(client, limitado, comanda, versao, CreditLine(m, cliente, 300), CreditLine(m, cliente, 201)));
        var vendido = await ReceiveOkAsync(client, limitado, comanda, versao, CreditLine(m, cliente, 500));
        Assert.Equal(500L, vendido.Pagamentos.Single().AplicadoCentavos);

        // The routes of the limit and of the account: 401 without a session, 403 empty without the permission, and a denied limit change is audited.
        var leitor = await GivePermissionsAsync(api, Supervisor, "Le fiado", Allow("fiado:ver"));
        Assert.Equal(500L, (await CreditAccountAsync(client, leitor, cliente)).DividaCentavos);
        await AssertForbiddenAsync(await SetLimitAsync(client, leitor, cliente, 999_999));
        await AssertForbiddenAsync(await SetLimitAsync(client, limitado, cliente, 999_999));
        await AssertForbiddenAsync(await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/fiado", limitado));
        using (var anonima = await SetLimitAsync(client, null, cliente, 1))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        using (var anonima = await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/fiado", null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        Assert.Equal(100_000L, (await CreditAccountAsync(client, t.Dono, cliente)).LimiteCentavos);
        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'acesso:negar' AND objeto_id = 'fiado:definir-limite'"));
    }

    [Fact]
    public async Task A_credit_sale_needs_an_available_customer_and_a_well_formed_line_and_nothing_crosses_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 0);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "FIA3");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var revogado = await CustomerWithLimitAsync(client, t.Dono, 10_000, "Revogado");
        var apagado = await CustomerWithLimitAsync(client, t.Dono, 10_000, "Apagado");
        var ativo = await CustomerWithLimitAsync(client, t.Dono, 10_000, "Ativo");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{revogado:D}/revogar-consentimento", t.Dono, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{apagado:D}/anonimizar", t.Dono, new { })).StatusCode);

        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, Guid.CreateVersion7(), 500)), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        foreach (var indisponivel in new[] { revogado, apagado })
        {
            await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, indisponivel, 500)), HttpStatusCode.Conflict, "cliente-indisponivel");
            await AssertErrorAsync(await SetLimitAsync(client, t.Dono, indisponivel, 20_000), HttpStatusCode.Conflict, "cliente-indisponivel");
            Assert.Equal(0L, (await BodyAsync<ContaDeFiadoBody>(await SetLimitAsync(client, t.Dono, indisponivel, 0), HttpStatusCode.OK)).LimiteCentavos);
        }

        // A credit line names the customer and takes no tip; no other line names one.
        var semCliente = new { pagamentoId = Guid.CreateVersion7(), metodoId = MetodoId(m, "conta-credito"), recebidoCentavos = 500 };
        var comGorjeta = new { pagamentoId = Guid.CreateVersion7(), metodoId = MetodoId(m, "conta-credito"), recebidoCentavos = 500, clienteId = ativo, gorjetaCentavos = 100 };
        var pixComCliente = new { pagamentoId = Guid.CreateVersion7(), metodoId = MetodoId(m, "pix"), recebidoCentavos = 500, clienteId = ativo };
        foreach (var linha in new object[] { semCliente, comGorjeta, pixComCliente })
        {
            await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, linha), HttpStatusCode.BadRequest, "invalido");
        }

        // A sale never passes the bill (only cash gives change).
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, ativo, 2201)), HttpStatusCode.Conflict, "excede-saldo");

        await AssertErrorAsync(await SetLimitAsync(client, t.Dono, ativo, -1), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await SetLimitAsync(client, t.Dono, ativo, 100_000_001), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await SetLimitAsync(client, t.Dono, Guid.CreateVersion7(), 100), HttpStatusCode.NotFound, "cliente-nao-encontrado");

        // The other organization: the customer of A does not exist for B, neither to read, to set, nor to sell to, even on B's own comanda.
        await OpenShiftAsync(client, t.DonoB, 0);
        var metodosB = await EnableCreditMethodsAsync(client, t.DonoB);
        var produtoB = await CreateProductAsync(client, t.DonoB, "FIAB", "Produto B", 1000);
        var comandaB = await OpenAsync(client, t.DonoB);
        var rodadaB = await LaunchOkAsync(client, t.DonoB, comandaB.Id, comandaB.Versao, produtoB.Id, 1);
        await AssertErrorAsync(await SendAsync(client, HttpMethod.Get, $"/clientes/{ativo:D}/fiado", t.DonoB), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        await AssertErrorAsync(await SetLimitAsync(client, t.DonoB, ativo, 1), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        await AssertErrorAsync(await ReceiveAsync(client, t.DonoB, comandaB.Id, rodadaB.ComandaVersao, CreditLine(metodosB, ativo, 100)), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        Assert.Equal(0L, (await QueryAsync(OrgB, UnitB, "SELECT (SELECT count(*) FROM contas_fiado) + (SELECT count(*) FROM lancamentos_fiado)", r => r.GetInt64(0))).Single());
        Assert.Equal((10_000L, 0L), (await QueryAsync(OrgA, UnitA, $"SELECT limite_centavos, divida_centavos FROM contas_fiado WHERE cliente_id = '{ativo:D}'", r => (r.GetInt64(0), r.GetInt64(1)))).Single());
        Assert.Equal(0L, await CountAsync("pagamentos"));

        // The history is immutable and the debt cannot be made negative, even by hand with the application credential.
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, ativo, 100));
        foreach (var proibido in new[] { "UPDATE lancamentos_fiado SET valor_centavos = 1", "DELETE FROM lancamentos_fiado", "DELETE FROM contas_fiado" })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => RunSqlAsync(OrgA, UnitA, proibido))).SqlState);
        }

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => RunSqlAsync(OrgA, UnitA, "UPDATE contas_fiado SET divida_centavos = -1"))).SqlState);
    }

    /// <summary>Comandas of R$ 22,00 each, ready to receive: a sale on each one cannot collide on the comanda version, only on the customer balance.</summary>
    private static async Task<List<(Guid Id, int Versao)>> OpenComandasAsync(HttpClient client, Tokens t, int quantas, string codigo)
    {
        var produto = await CreateProductAsync(client, t.Dono, codigo, "Produto " + codigo, 1000);
        var comandas = new List<(Guid Id, int Versao)>();
        for (var i = 0; i < quantas; i++)
        {
            var comanda = await OpenAsync(client, t.Garcom);
            var rodada = await LaunchOkAsync(client, t.Garcom, comanda.Id, comanda.Versao, produto.Id, 2);
            comandas.Add((comanda.Id, rodada.ComandaVersao));
        }

        return comandas;
    }

    private static async Task<(HttpStatusCode Status, string? Codigo)> OutcomeAsync(Task<HttpResponseMessage> pedido)
    {
        using var response = await pedido;
        return (response.StatusCode, response.StatusCode == HttpStatusCode.Created ? null : (await response.Content.ReadFromJsonAsync<Erro>())!.Codigo);
    }

    [Fact]
    public async Task Simultaneous_sales_on_credit_never_pass_the_limit_of_the_customer()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        // No shift is required here, so no shift row serializes the sales: only the customer balance does.
        await ReceiveWithoutShiftAsync(api);
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var comandas = await OpenComandasAsync(client, t, 30, "FIAC");

        // Three rounds, ten sales of R$ 3,00 at once against a limit of R$ 10,00: exactly three fit, every time.
        for (var rodada = 0; rodada < 3; rodada++)
        {
            var cliente = await CustomerWithLimitAsync(client, t.Dono, 1000, "Corrida " + rodada);

            var resultados = await Task.WhenAll(comandas.Skip(rodada * 10).Take(10).Select(c => OutcomeAsync(ReceiveAsync(client, t.Dono, c.Id, c.Versao, CreditLine(m, cliente, 300)))));

            Assert.Equal(3, resultados.Count(r => r.Status == HttpStatusCode.Created));
            Assert.All(resultados.Where(r => r.Status != HttpStatusCode.Created), r => Assert.Equal((HttpStatusCode.Conflict, "limite-excedido"), (r.Status, r.Codigo)));
            var conta = await CreditAccountAsync(client, t.Dono, cliente);
            Assert.Equal((900L, 100L, 900L), (conta.DividaCentavos, conta.DisponivelCentavos, conta.Lancamentos.Sum(l => l.ValorCentavos)));
            Assert.Equal([300L, 600L, 900L], conta.Lancamentos.Select(l => l.DividaAposCentavos).Order());
        }

        Assert.Equal((9L, 9L), (await CountAsync("pagamentos"), await CountAsync("auditoria_registros WHERE acao = 'pagamento:registrar'")));
    }

    private sealed record VoucherBody(Guid Id, Guid ClienteId, Guid UnidadeId, long EmitidoCentavos, long SaldoCentavos, DateOnly? Validade, bool Vencido, string Motivo, Guid EmitidoPor, DateTimeOffset EmitidoEm);

    private static Task<HttpResponseMessage> IssueAsync(HttpClient client, string? token, Guid cliente, long valor, string? validade = null, Guid? id = null, string? motivo = "fidelidade") =>
        SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/vouchers", token, new { voucherId = id ?? Guid.CreateVersion7(), valorCentavos = valor, validade, motivo });

    private static async Task<VoucherBody> IssueOkAsync(HttpClient client, string token, Guid cliente, long valor, string? validade = null) =>
        await BodyAsync<VoucherBody>(await IssueAsync(client, token, cliente, valor, validade), HttpStatusCode.Created);

    private static async Task<List<VoucherBody>> VouchersAsync(HttpClient client, string token, Guid cliente) =>
        await BodyAsync<List<VoucherBody>>(await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/vouchers", token), HttpStatusCode.OK);

    private static object VoucherLine(List<MetodoBody> metodos, Guid voucher, long valor, Guid? id = null) =>
        new { pagamentoId = id ?? Guid.CreateVersion7(), metodoId = MetodoId(metodos, "vale"), recebidoCentavos = valor, voucherId = voucher };

    [Fact]
    public async Task A_voucher_is_issued_with_an_optional_expiry_spent_in_part_and_never_past_its_balance_or_its_last_day()
    {
        var days = new DayClock(); // operating day 2026-11-05
        await using var api = new Api(_appConnection, days);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "VCH1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Dona Maria"))).Id;

        var id = Guid.CreateVersion7();
        var emitido = await BodyAsync<VoucherBody>(await IssueAsync(client, t.Dono, cliente, 1000, "2026-11-05", id, "  aniversario  "), HttpStatusCode.Created);
        Assert.Equal((id, cliente, UnitA, 1000L, 1000L, new DateOnly(2026, 11, 5), false, "aniversario", DonoA), (emitido.Id, emitido.ClienteId, emitido.UnidadeId, emitido.EmitidoCentavos, emitido.SaldoCentavos, emitido.Validade!.Value, emitido.Vencido, emitido.Motivo, emitido.EmitidoPor));

        // The same id again is the same voucher; the same id for something else is refused.
        Assert.Equal(id, (await BodyAsync<VoucherBody>(await IssueAsync(client, t.Dono, cliente, 1000, "2026-11-05", id, "aniversario"), HttpStatusCode.OK)).Id);
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 2000, "2026-11-05", id, "aniversario"), HttpStatusCode.Conflict, "id-em-uso");

        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 1000, "2026-11-04"), HttpStatusCode.BadRequest, "validade-passada");
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 0), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 100_000_001), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 100, motivo: "  "), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 100, id: Guid.Empty), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await IssueAsync(client, t.Dono, Guid.CreateVersion7(), 100), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        var semValidade = await IssueOkAsync(client, t.Dono, cliente, 300);
        Assert.Null(semValidade.Validade);
        Assert.Equal(2L, await CountAsync("vouchers"));
        var emissao = (await QueryAsync(OrgA, UnitA, $"SELECT usuario_id, objeto_tipo, depois->>'clienteId', depois->>'valorCentavos', depois->>'validade' FROM auditoria_registros WHERE acao = 'voucher:emitir' AND objeto_id = '{id:D}'", r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)))).Single();
        Assert.Equal((DonoA, "voucher", cliente.ToString("D"), "1000", "2026-11-05"), emissao);

        // Partial use on its last day.
        var parcial = await ReceiveOkAsync(client, t.Dono, comanda, versao, VoucherLine(m, id, 600));
        Assert.Equal(("vale", 600L, 1600L), (parcial.Pagamentos.Single().Metodo, parcial.Pagamentos.Single().AplicadoCentavos, parcial.Conta.SaldoCentavos));
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, id, 401)), HttpStatusCode.Conflict, "voucher-saldo-insuficiente");
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, id, 300), VoucherLine(m, id, 101)), HttpStatusCode.Conflict, "voucher-saldo-insuficiente");
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, Guid.CreateVersion7(), 100)), HttpStatusCode.NotFound, "voucher-nao-encontrado");
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, new { pagamentoId = Guid.CreateVersion7(), metodoId = MetodoId(m, "vale"), recebidoCentavos = 100 }), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, new { pagamentoId = Guid.CreateVersion7(), metodoId = MetodoId(m, "vale"), recebidoCentavos = 100, voucherId = id, clienteId = cliente }), HttpStatusCode.BadRequest, "invalido");
        Assert.Equal((1L, versao + 1), (await CountAsync("pagamentos"), await VersionOfAsync(comanda)));
        var uso = (await QueryAsync(OrgA, UnitA, "SELECT depois->>'voucherId', depois->>'clienteId', depois->>'saldoDoVoucherAposCentavos' FROM auditoria_registros WHERE acao = 'pagamento:registrar'", r => (r.GetString(0), r.GetString(1), r.GetString(2)))).Single();
        Assert.Equal((id.ToString("D"), cliente.ToString("D"), "400"), uso);

        // The next operating day: expired (the balance stays on file); the voucher without expiry still works, here together with the rest in another method.
        days.UtcNow = new DateTimeOffset(2026, 11, 6, 15, 0, 0, TimeSpan.Zero);
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, id, 100)), HttpStatusCode.Conflict, "voucher-vencido");
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, semValidade.Id, 300), Linha(MetodoId(m, "pix"), 100));

        var lista = await VouchersAsync(client, t.Dono, cliente);
        Assert.Equal([(id, 400L, true), (semValidade.Id, 0L, false)], lista.Select(v => (v.Id, v.SaldoCentavos, v.Vencido)));
        Assert.Equal([("emissao", 1000L, 1000L), ("uso", -600L, 400L)], await QueryAsync(OrgA, UnitA, $"SELECT tipo, valor_centavos, saldo_apos_centavos FROM lancamentos_voucher WHERE voucher_id = '{id:D}' ORDER BY registrado_em", r => (r.GetString(0), r.GetInt64(1), r.GetInt64(2))));

        // The application credential changes nothing but the balance, and the balance stays between zero and what was issued.
        foreach (var proibido in new[] { "UPDATE vouchers SET emitido_centavos = 999999", "UPDATE vouchers SET validade = NULL", "DELETE FROM vouchers", "UPDATE lancamentos_voucher SET valor_centavos = 1" })
        {
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => RunSqlAsync(OrgA, UnitA, proibido))).SqlState);
        }

        foreach (var fora in new[] { "UPDATE vouchers SET saldo_centavos = -1", "UPDATE vouchers SET saldo_centavos = emitido_centavos + 1" })
        {
            Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => RunSqlAsync(OrgA, UnitA, fora))).SqlState);
        }
    }

    [Fact]
    public async Task Vouchers_need_their_own_permissions_an_available_customer_and_never_cross_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "VCH2");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Bruno"))).Id;
        var voucher = await IssueOkAsync(client, t.Dono, cliente, 1000);

        var semEmitir = await GivePermissionsAsync(api, Mudo, "Ve vouchers", Allow([.. Recebe, "voucher:ver", "fiado:ver", "fiado:vender"]));
        await AssertForbiddenAsync(await IssueAsync(client, semEmitir, cliente, 100));
        Assert.Single(await VouchersAsync(client, semEmitir, cliente));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'acesso:negar' AND objeto_id = 'voucher:emitir'"));
        await AssertForbiddenAsync(await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/vouchers", t.Garcom));
        using (var anonima = await IssueAsync(client, null, cliente, 100))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        using (var anonima = await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/vouchers", null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        // Any profile that emits may (here a made-up one), and spending a voucher needs only the receiving permissions.
        var emissor = await GivePermissionsAsync(api, Supervisor, "Emissor", Allow("voucher:emitir"));
        _ = await IssueOkAsync(client, emissor, cliente, 100);
        var soRecebe = await GivePermissionsAsync(api, Garcom2, "So recebe", Allow(Recebe));
        _ = await ReceiveOkAsync(client, soRecebe, comanda, versao, VoucherLine(m, voucher.Id, 100));

        // The other organization sees nothing and spends nothing, even knowing the ids; reusing an id of A there says only that it is taken.
        await OpenShiftAsync(client, t.DonoB, 0);
        var metodosB = await EnableCreditMethodsAsync(client, t.DonoB);
        var produtoB = await CreateProductAsync(client, t.DonoB, "VCHB", "Produto B", 1000);
        var comandaB = await OpenAsync(client, t.DonoB);
        var rodadaB = await LaunchOkAsync(client, t.DonoB, comandaB.Id, comandaB.Versao, produtoB.Id, 1);
        await AssertErrorAsync(await SendAsync(client, HttpMethod.Get, $"/clientes/{cliente:D}/vouchers", t.DonoB), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        await AssertErrorAsync(await IssueAsync(client, t.DonoB, cliente, 100), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        await AssertErrorAsync(await ReceiveAsync(client, t.DonoB, comandaB.Id, rodadaB.ComandaVersao, VoucherLine(metodosB, voucher.Id, 100)), HttpStatusCode.NotFound, "voucher-nao-encontrado");
        var clienteB = (await RegisterCustomerAsync(client, t.DonoB, NovoCliente("Cliente B"))).Id;
        // F4-0271: an id that exists only in ANOTHER organization is a new id here (no 409 that would reveal it); B gets its own voucher and A's keeps its balance (asserted at the end).
        using (var emitido = await IssueAsync(client, t.DonoB, clienteB, 1000, id: voucher.Id))
        {
            Assert.Equal(HttpStatusCode.Created, emitido.StatusCode);
        }

        Assert.Equal(2L, (await QueryAsync(OrgB, UnitB, "SELECT (SELECT count(*) FROM vouchers) + (SELECT count(*) FROM lancamentos_voucher)", r => r.GetInt64(0))).Single());

        // An anonymized or revoked customer receives no voucher and spends none.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/revogar-consentimento", t.Dono, new { })).StatusCode);
        await AssertErrorAsync(await IssueAsync(client, t.Dono, cliente, 100), HttpStatusCode.Conflict, "cliente-indisponivel");
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, voucher.Id, 100)), HttpStatusCode.Conflict, "cliente-indisponivel");
        Assert.Equal(900L, (await VouchersAsync(client, t.Dono, cliente)).Single(v => v.Id == voucher.Id).SaldoCentavos);
    }

    [Fact]
    public async Task Simultaneous_uses_never_overspend_a_voucher()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Corrida"))).Id;
        var comandas = await OpenComandasAsync(client, t, 30, "VCHC");

        for (var rodada = 0; rodada < 3; rodada++)
        {
            var voucher = await IssueOkAsync(client, t.Dono, cliente, 1000);

            var resultados = await Task.WhenAll(comandas.Skip(rodada * 10).Take(10).Select(c => OutcomeAsync(ReceiveAsync(client, t.Dono, c.Id, c.Versao, VoucherLine(m, voucher.Id, 300)))));

            Assert.Equal(3, resultados.Count(r => r.Status == HttpStatusCode.Created));
            Assert.All(resultados.Where(r => r.Status != HttpStatusCode.Created), r => Assert.Equal((HttpStatusCode.Conflict, "voucher-saldo-insuficiente"), (r.Status, r.Codigo)));
            Assert.Equal(100L, (await VouchersAsync(client, t.Dono, cliente)).Single(v => v.Id == voucher.Id).SaldoCentavos);
            Assert.Equal(100L, (await QueryAsync(OrgA, UnitA, $"SELECT SUM(valor_centavos)::bigint FROM lancamentos_voucher WHERE voucher_id = '{voucher.Id:D}'", r => r.GetInt64(0))).Single());
        }

        Assert.Equal(9L, await CountAsync("pagamentos"));
    }

    private sealed record RecebimentoDeFiadoBody(LancamentoDeFiadoBody Lancamento, ContaDeFiadoBody Conta);

    private static Task<HttpResponseMessage> SettleAsync(HttpClient client, string? token, Guid cliente, Guid metodo, long valor, Guid? id = null) =>
        SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/fiado/recebimentos", token, new { recebimentoId = id ?? Guid.CreateVersion7(), metodoId = metodo, valorCentavos = valor });

    private sealed record AvisoDeFiadoBody(string Tipo, string Natureza, string Texto, bool Resolvida);

    private sealed record AvisosDeFiadoBody(List<AvisoDeFiadoBody> Itens);

    private sealed class RelogioAdiante(int dias) : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow.AddDays(dias);
    }

    private static async Task<List<AvisoDeFiadoBody>> FiadoVencidoAsync(HttpClient client, string token) =>
        [.. (await BodyAsync<AvisosDeFiadoBody>(await SendAsync(client, HttpMethod.Get, "/avisos", token), HttpStatusCode.OK)).Itens.Where(a => a.Tipo == "fiado-vencido")];

    [Fact]
    public async Task An_overdue_credit_sale_raises_one_action_for_who_may_receive_it_and_settling_it_resolves_it_through_the_outbox()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 1000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "AVF1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 1000);
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1000));
        var leitor = await GivePermissionsAsync(api, Supervisor, "Le fiado", Allow("fiado:ver"));
        var unidade = new OrganizationContext(OrgA, UnitA);

        // Not due yet: today's round says nothing. The same round a year later (only its clock moves) finds the sale overdue, and running it again adds nothing.
        await api.Services.GetRequiredService<AvisosDeVencimento>().RodarAsync(unidade, CancellationToken.None);
        Assert.Empty(await FiadoVencidoAsync(client, t.Dono));
        var depois = ActivatorUtilities.CreateInstance<AvisosDeVencimento>(api.Services, new RelogioAdiante(365));
        await depois.RodarAsync(unidade, CancellationToken.None);
        await depois.RodarAsync(unidade, CancellationToken.None);

        var acao = Assert.Single(await FiadoVencidoAsync(client, t.Dono));
        Assert.Equal(("acao", false), (acao.Natureza, acao.Resolvida));
        Assert.Contains("Seu Ze", acao.Texto, StringComparison.Ordinal);
        Assert.Empty(await FiadoVencidoAsync(client, leitor));
        Assert.Equal(1L, await CountAsync("avisos a JOIN lancamentos_fiado l ON a.chave = 'fiado:' || l.id || '|fiado-vencido' AND a.data_marcador = l.vencimento_em"));
        Assert.Equal(1L, await CountAsync("avisos WHERE tipo = 'fiado-vencido'"));

        // The settlement goes through the real route; only the outbox worker of the host (no round) resolves the Action.
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "dinheiro"), 1000), HttpStatusCode.Created);
        for (var i = 0; i < 60 && !(await FiadoVencidoAsync(client, t.Dono))[0].Resolvida; i++)
        {
            await Task.Delay(500);
        }

        Assert.True(Assert.Single(await FiadoVencidoAsync(client, t.Dono)).Resolvida);
        await depois.RodarAsync(unidade, CancellationToken.None);
        Assert.Equal(1L, await CountAsync("avisos WHERE tipo = 'fiado-vencido'"));
    }

    [Fact]
    public async Task Settling_the_debt_writes_an_immutable_entry_moves_the_drawer_and_counts_in_the_shift()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var turno = await OpenShiftAsync(client, t.Dono, 1000);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "QUIT1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var (dinheiro, pix) = (MetodoId(m, "dinheiro"), MetodoId(m, "pix"));
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 1000);
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1000));

        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, dinheiro, 1001), HttpStatusCode.Conflict, "excede-divida");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, dinheiro, 0), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, dinheiro, 100, Guid.Empty), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, Guid.CreateVersion7(), 100), HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "conta-credito"), 100), HttpStatusCode.Conflict, "metodo-invalido");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "vale"), 100), HttpStatusCode.Conflict, "metodo-invalido");
        _ = await BodyAsync<MetodoBody>(await SendAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{MetodoId(m, "debito"):D}", t.Dono, new { nome = "Débito", ativo = false }), HttpStatusCode.OK);
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, MetodoId(m, "debito"), 100), HttpStatusCode.Conflict, "metodo-inativo");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, Guid.CreateVersion7(), dinheiro, 100), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        var semDivida = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Sem divida"))).Id;
        await AssertErrorAsync(await SettleAsync(client, t.Dono, semDivida, dinheiro, 1), HttpStatusCode.Conflict, "excede-divida");
        Assert.Equal(1L, await CountAsync("lancamentos_fiado"));

        var id = Guid.CreateVersion7();
        var pago = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, dinheiro, 400, id), HttpStatusCode.Created);
        Assert.Equal((id, "recebimento", -400L, 600L, (Guid?)turno.Id, "Dinheiro", DonoA, (Guid?)null), (pago.Lancamento.Id, pago.Lancamento.Tipo, pago.Lancamento.ValorCentavos, pago.Lancamento.DividaAposCentavos, pago.Lancamento.TurnoId, pago.Lancamento.MetodoNome, pago.Lancamento.OperadorId, pago.Lancamento.PagamentoId));
        Assert.Equal((600L, 400L), (pago.Conta.DividaCentavos, pago.Conta.DisponivelCentavos));

        // The same id again is the same settlement; the same id for something else is refused. Nothing moves twice.
        Assert.Equal(id, (await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, dinheiro, 400, id), HttpStatusCode.OK)).Lancamento.Id);
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, dinheiro, 401, id), HttpStatusCode.Conflict, "id-em-uso");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, pix, 400, id), HttpStatusCode.Conflict, "id-em-uso");
        await AssertErrorAsync(await SettleAsync(client, t.Dono, semDivida, dinheiro, 400, id), HttpStatusCode.Conflict, "id-em-uso");
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, pix, 100), HttpStatusCode.Created);

        Assert.Equal(2L, await CountAsync("auditoria_registros WHERE acao = 'fiado:receber'"));
        var audit = (await QueryAsync(OrgA, UnitA, $"SELECT usuario_id, objeto_tipo, objeto_id, depois->>'valorCentavos', depois->>'metodo', depois->>'dividaAposCentavos', depois->>'turnoId' FROM auditoria_registros WHERE acao = 'fiado:receber' ORDER BY sequencia", r => (r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6)))).First();
        Assert.Equal((DonoA, "cliente", cliente.ToString("D"), "400", "dinheiro", "600", turno.Id.ToString("D")), audit);

        // A refund of the sale passes what is still owed (500): refused, alone or with the cancellation, and nothing is written. Up to what is owed it goes.
        var pagamento = (await LinesOfAsync(client, t.Dono, comanda)).Single().Id;
        await AssertRefundErrorAsync(await RefundAsync(client, t.Dono, pagamento, 501), HttpStatusCode.Conflict, "divida-menor-que-estorno");
        using (var cancelamento = await CancelPaidAsync(client, t.Dono, comanda, versao + 1, "erro"))
        {
            await AssertErrorAsync(cancelamento, HttpStatusCode.Conflict, "divida-menor-que-estorno");
        }

        Assert.Equal((0L, versao + 1, 500L), (await RefundRowsAsync(), await VersionOfAsync(comanda), (await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos));
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, pagamento, 200), HttpStatusCode.Created);
        Assert.Equal(300L, (await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos);

        // The shift: cash settled is in the drawer; Pix settled is expected under Pix; the credit sale (less its refund) under its own method.
        var resumo = await BodyAsync<ResumoBody>(await SendAsync(client, HttpMethod.Get, "/caixa/turnos/atual/resumo", t.Dono), HttpStatusCode.OK);
        Assert.Equal(1400L, resumo.EsperadoCentavos);
        Assert.Equal([(MetodoId(m, "conta-credito"), (long?)800L), (pix, 100L)], resumo.PorMetodo.Select(p => (p.MetodoId, p.EsperadoCentavos)));
        using var fechamento = await SendAsync(client, HttpMethod.Post, "/caixa/turnos/atual/fechar", t.Dono, new { contadoCentavos = 1400, contagens = new[] { new { metodoId = pix, contadoCentavos = 100 } } });
        var fechado = (await fechamento.Content.ReadFromJsonAsync<TurnoBody>())!;
        Assert.Equal((1400L, 0L, 400L), (fechado.EsperadoCentavos, fechado.DiferencaCentavos, fechado.RecebidoDinheiroCentavos));
        Assert.Equal(0L, await CountAsync("contagens_turno WHERE contado_centavos <> esperado_centavos"));

        // Without an open shift nothing is received (the unit requires one); a customer who revoked the consent can still pay what is owed.
        await AssertErrorAsync(await SettleAsync(client, t.Dono, cliente, dinheiro, 100), HttpStatusCode.Conflict, "caixa-fechado");
        Assert.Equal(300L, (await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/revogar-consentimento", t.Dono, new { })).StatusCode);
        await ReceiveWithoutShiftAsync(api);
        var quitado = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, dinheiro, 300), HttpStatusCode.Created);
        Assert.Equal((0L, (Guid?)null), (quitado.Conta.DividaCentavos, quitado.Lancamento.TurnoId));
        Assert.Equal(0L, (await QueryAsync(OrgA, UnitA, $"SELECT SUM(valor_centavos)::bigint FROM lancamentos_fiado WHERE cliente_id = '{cliente:D}'", r => r.GetInt64(0))).Single());
    }

    [Fact]
    public async Task Settling_needs_fiado_receber_and_the_list_of_debtors_needs_fiado_ver_and_neither_crosses_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "QUIT2");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var dinheiro = MetodoId(m, "dinheiro");
        var devedor = await CustomerWithLimitAsync(client, t.Dono, 5000, "Zulmira");
        var outro = await CustomerWithLimitAsync(client, t.Dono, 100, "Ana");
        _ = await RegisterCustomerAsync(client, t.Dono, NovoCliente("Sem fiado"));
        _ = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, devedor, 700));

        var leitor = await GivePermissionsAsync(api, Supervisor, "Le fiado", Allow("fiado:ver"));
        await AssertForbiddenAsync(await SettleAsync(client, leitor, devedor, dinheiro, 100));
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'acesso:negar' AND objeto_id = 'fiado:receber'"));
        var lista = await BodyAsync<List<DevedorBody>>(await SendAsync(client, HttpMethod.Get, "/clientes/fiado", leitor), HttpStatusCode.OK);
        Assert.Equal([(devedor, "Zulmira", 5000L, 700L, 4300L), (outro, "Ana", 100L, 0L, 100L)], lista.Select(c => (c.ClienteId, c.Nome, c.LimiteCentavos, c.DividaCentavos, c.DisponivelCentavos)));
        await AssertForbiddenAsync(await SendAsync(client, HttpMethod.Get, "/clientes/fiado", t.Garcom));
        using (var anonima = await SendAsync(client, HttpMethod.Get, "/clientes/fiado", null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        using (var anonima = await SettleAsync(client, null, devedor, dinheiro, 100))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonima.StatusCode);
        }

        // Any profile holding fiado:receber settles.
        var recebedor = await GivePermissionsAsync(api, Mudo, "Recebe fiado", Allow("fiado:receber"));
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, recebedor, devedor, dinheiro, 100), HttpStatusCode.Created);

        await OpenShiftAsync(client, t.DonoB, 0);
        var metodosB = await MethodsAsync(client, t.DonoB);
        Assert.Empty(await BodyAsync<List<DevedorBody>>(await SendAsync(client, HttpMethod.Get, "/clientes/fiado", t.DonoB), HttpStatusCode.OK));
        await AssertErrorAsync(await SettleAsync(client, t.DonoB, devedor, MetodoId(metodosB, "dinheiro"), 100), HttpStatusCode.NotFound, "cliente-nao-encontrado");
        Assert.Equal(600L, (await CreditAccountAsync(client, t.Dono, devedor)).DividaCentavos);
    }

    private sealed record DevedorBody(Guid ClienteId, string Nome, long LimiteCentavos, long DividaCentavos, long DisponivelCentavos);

    [Fact]
    public async Task Sales_settlements_and_refunds_racing_on_one_customer_and_one_shift_keep_the_debt_equal_to_its_history_without_a_deadlock()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 100_000);
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var dinheiro = MetodoId(m, "dinheiro");
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 5000);
        var comandas = await OpenComandasAsync(client, t, 24, "MIST");
        var vendidas = new List<Guid>();
        foreach (var c in comandas.Take(8))
        {
            vendidas.Add((await ReceiveOkAsync(client, t.Dono, c.Id, c.Versao, CreditLine(m, cliente, 300))).Pagamentos.Single().Id);
        }

        // Debt 2400. At once: 16 sales of 400 (only some fit), 8 refunds of 100, 8 settlements of 250 and the same settlement sent twice more.
        var repetido = Guid.CreateVersion7();
        var pedidos = comandas.Skip(8).Select(c => ReceiveAsync(client, t.Dono, c.Id, c.Versao, CreditLine(m, cliente, 400), Linha(dinheiro, 100)))
            .Concat(vendidas.Select(p => RefundAsync(client, t.Dono, p, 100)))
            .Concat(Enumerable.Range(0, 8).Select(_ => SettleAsync(client, t.Dono, cliente, dinheiro, 250)))
            .Concat(Enumerable.Range(0, 3).Select(_ => SettleAsync(client, t.Dono, cliente, dinheiro, 250, repetido)))
            .ToList();
        var respostas = await Task.WhenAll(pedidos);

        // Every answer is a success or a business refusal: never a 500 (a deadlock would be one).
        Assert.All(respostas, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.Conflict }));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        var conta = await CreditAccountAsync(client, t.Dono, cliente);
        Assert.InRange(conta.DividaCentavos, 0, 5000);
        Assert.Equal(conta.DividaCentavos, (await QueryAsync(OrgA, UnitA, "SELECT SUM(valor_centavos)::bigint FROM lancamentos_fiado", r => r.GetInt64(0))).Single());
        Assert.Equal(1L, await CountAsync($"lancamentos_fiado WHERE id = '{repetido:D}'"));
        // The drawer: float + the cash of the accepted receipts and settlements.
        var recebido = (await QueryAsync(OrgA, UnitA, "SELECT (SELECT COALESCE(SUM(aplicado_centavos), 0) FROM pagamentos WHERE metodo = 'dinheiro')::bigint - (SELECT COALESCE(SUM(valor_centavos), 0) FROM lancamentos_fiado WHERE tipo = 'recebimento')::bigint", r => r.GetInt64(0))).Single();
        Assert.Equal(recebido, (await QueryAsync(OrgA, UnitA, "SELECT recebido_dinheiro_centavos FROM turnos_caixa", r => r.GetInt64(0))).Single());
        Assert.Equal(0L, await CountAsync("lancamentos_fiado WHERE divida_apos_centavos > 5000"));
    }

    private sealed record RecusaDeAnonimizacaoBody(string Codigo, string? Mensagem);

    private static Task<HttpResponseMessage> AnonymizeAsync(HttpClient client, string? token, Guid cliente) =>
        SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/anonimizar", token);

    private static async Task<(HttpStatusCode Status, string? Codigo)> AnonymizeOutcomeAsync(HttpClient client, string token, Guid cliente)
    {
        using var response = await AnonymizeAsync(client, token, cliente);
        return (response.StatusCode, response.StatusCode == HttpStatusCode.OK ? null : (await response.Content.ReadFromJsonAsync<RecusaDeAnonimizacaoBody>())!.Codigo);
    }

    private static async Task AssertOwesAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Equal(new RecusaDeAnonimizacaoBody("fiado-em-aberto", "Quite o fiado antes de anonimizar."), await response.Content.ReadFromJsonAsync<RecusaDeAnonimizacaoBody>());
        }
    }

    [Fact]
    public async Task Anonymizing_a_customer_who_owes_is_refused_until_the_debt_is_settled()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "ANON1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var dinheiro = MetodoId(m, "dinheiro");
        var cliente = (await RegisterCustomerAsync(client, t.Dono, NovoCliente("Devedor Silva", "11987654321"))).Id;
        Assert.Equal(HttpStatusCode.OK, (await SetLimitAsync(client, t.Dono, cliente, 1000)).StatusCode);
        var voucher = await IssueOkAsync(client, t.Dono, cliente, 300);
        var pagamento = (await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 500))).Pagamentos.Single().Id;
        Task<List<(string Nome, string Estado, string? Telefone, bool Revogado)>> LinhaAsync() =>
            QueryAsync(OrgA, UnitA, $"SELECT nome, estado, telefone, consentimento_revogado_em IS NOT NULL FROM clientes WHERE id = '{cliente:D}'", r => (r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetBoolean(3)));

        // The other organization learns nothing about the debt: the customer does not exist for it.
        await AssertCustomerErrorAsync(await AnonymizeAsync(client, t.DonoB, cliente), HttpStatusCode.NotFound, "nao-encontrado");

        await AssertOwesAsync(await AnonymizeAsync(client, t.Dono, cliente));
        Assert.Equal(("Devedor Silva", "ativo", "11987654321", false), (await LinhaAsync()).Single());
        var conta = await CreditAccountAsync(client, t.Dono, cliente);
        Assert.Equal((1000L, 500L, 1), (conta.LimiteCentavos, conta.DividaCentavos, conta.Lancamentos.Count));

        // A business refusal, like the other 409s: no record, neither of the action nor of a denial.
        Assert.Equal(0L, await CountAsync("auditoria_registros WHERE acao IN ('cliente:anonimizar', 'acesso:negar')"));

        // A revoked consent changes nothing: what is owed still holds the identification. Part of the debt paid is still a debt.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/revogar-consentimento", t.Dono, new { })).StatusCode);
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, dinheiro, 499), HttpStatusCode.Created);
        await AssertOwesAsync(await AnonymizeAsync(client, t.Dono, cliente));
        Assert.Equal(("Devedor Silva", "ativo", "11987654321", true), (await LinhaAsync()).Single());

        // Settled: anonymized, even holding a voucher with balance (it stays on file and cannot be spent).
        _ = await BodyAsync<RecebimentoDeFiadoBody>(await SettleAsync(client, t.Dono, cliente, dinheiro, 1), HttpStatusCode.Created);
        using (var anonimizado = await AnonymizeAsync(client, t.Dono, cliente))
        {
            Assert.Equal(HttpStatusCode.OK, anonimizado.StatusCode);
        }

        Assert.Equal(("Cliente anonimizado", "anonimizado", null, true), (await LinhaAsync()).Single());
        Assert.Equal(1L, await CountAsync("auditoria_registros WHERE acao = 'cliente:anonimizar'"));
        await AssertCustomerErrorAsync(await AnonymizeAsync(client, t.Dono, cliente), HttpStatusCode.Conflict, "anonimizado");
        Assert.Equal(300L, (await VouchersAsync(client, t.Dono, cliente)).Single().SaldoCentavos);
        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, VoucherLine(m, voucher.Id, 100)), HttpStatusCode.Conflict, "cliente-indisponivel");

        // Nothing raises the debt again: a refund or a cancellation only lowers it, and with nothing owed both are refused.
        await AssertRefundErrorAsync(await RefundAsync(client, t.Dono, pagamento, 1), HttpStatusCode.Conflict, "divida-menor-que-estorno");
        using (var cancelamento = await CancelPaidAsync(client, t.Dono, comanda, versao + 1, "erro"))
        {
            await AssertErrorAsync(cancelamento, HttpStatusCode.Conflict, "divida-menor-que-estorno");
        }

        await AssertErrorAsync(await ReceiveAsync(client, t.Dono, comanda, versao + 1, CreditLine(m, cliente, 100)), HttpStatusCode.Conflict, "cliente-indisponivel");
        Assert.Equal((0L, 0L), ((await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos, await RefundRowsAsync()));

        // A sale refunded whole leaves nothing owed: that customer is anonymized too.
        var outro = await CustomerWithLimitAsync(client, t.Dono, 1000, "Outro Devedor");
        var venda = (await ReceiveOkAsync(client, t.Dono, comanda, versao + 1, CreditLine(m, outro, 200))).Pagamentos.Single().Id;
        await AssertOwesAsync(await AnonymizeAsync(client, t.Dono, outro));
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, venda, null), HttpStatusCode.Created);
        using var depoisDoEstorno = await AnonymizeAsync(client, t.Dono, outro);
        Assert.Equal(HttpStatusCode.OK, depoisDoEstorno.StatusCode);
    }

    /// <summary>Waits until <paramref name="quantos"/> requests are really stopped on a database lock, so what the test commits next happens while they wait.</summary>
    private async Task WaitForBlockedAsync(long quantos)
    {
        for (var tentativa = 0; tentativa < 200; tentativa++)
        {
            if ((await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'", r => r.GetInt64(0))).Single() >= quantos)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"Fewer than {quantos} requests stopped on a lock.");
    }

    [Fact]
    public async Task Whoever_waits_for_the_customer_balance_sees_what_was_committed_a_sale_the_anonymization_and_an_anonymization_the_debt()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "ANON2");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var apagado = await CustomerWithLimitAsync(client, t.Dono, 1000, "Vai ser apagado");
        var devedor = await CustomerWithLimitAsync(client, t.Dono, 1000, "Vai dever");
        await using var source = NpgsqlDataSource.Create(_appConnection);

        // An anonymization holds the balance and commits while a sale and a limit raise wait for it: both must see the customer erased.
        await using (var anonimizacao = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            await Exec(anonimizacao, "SELECT 1 FROM contas_fiado WHERE cliente_id = @c FOR UPDATE", ("c", apagado));
            await Exec(anonimizacao, "UPDATE clientes SET nome = 'Cliente anonimizado', estado = 'anonimizado', anonimizado_em = consentimento_em, consentimento_revogado_em = consentimento_em WHERE id = @c", ("c", apagado));
            var venda = Task.Run(async () => await OutcomeAsync(ReceiveAsync(client, t.Dono, comanda, versao, CreditLine(m, apagado, 500))));
            var aumento = Task.Run(async () => await OutcomeAsync(SetLimitAsync(client, t.Dono, apagado, 5000)));
            await WaitForBlockedAsync(2);
            await anonimizacao.CommitAsync();

            Assert.Equal((HttpStatusCode.Conflict, "cliente-indisponivel"), await venda);
            Assert.Equal((HttpStatusCode.Conflict, "cliente-indisponivel"), await aumento);
        }

        var conta = await CreditAccountAsync(client, t.Dono, apagado);
        Assert.Equal((1000L, 0L, 0L), (conta.LimiteCentavos, conta.DividaCentavos, await CountAsync("pagamentos")));

        // A sale holds the balance and commits while the anonymization waits for it: it must see the debt.
        await using (var venda = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA)))
        {
            await Exec(venda, "UPDATE contas_fiado SET divida_centavos = 500 WHERE cliente_id = @c", ("c", devedor));
            var anonimizacao = Task.Run(async () => await AnonymizeOutcomeAsync(client, t.Dono, devedor));
            await WaitForBlockedAsync(1);
            await venda.CommitAsync();

            Assert.Equal((HttpStatusCode.Conflict, "fiado-em-aberto"), await anonimizacao);
        }

        Assert.Equal("ativo", (await QueryAsync(OrgA, UnitA, $"SELECT estado FROM clientes WHERE id = '{devedor:D}'", r => r.GetString(0))).Single());
    }

    [Fact]
    public async Task Sales_on_credit_racing_anonymizations_never_leave_an_anonymized_customer_who_owes()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await ReceiveWithoutShiftAsync(api);
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var comandas = await OpenComandasAsync(client, t, 30, "ANONC");
        var clientes = new List<Guid>();
        for (var i = 0; i < comandas.Count; i++)
        {
            clientes.Add(await CustomerWithLimitAsync(client, t.Dono, 1000, "Corrida " + i));
        }

        // Three rounds of ten pairs at once: for each customer, exactly one of the two wins.
        for (var rodada = 0; rodada < 3; rodada++)
        {
            var indices = Enumerable.Range(rodada * 10, 10).ToList();
            var vendas = indices.Select(i => Task.Run(async () => await OutcomeAsync(ReceiveAsync(client, t.Dono, comandas[i].Id, comandas[i].Versao, CreditLine(m, clientes[i], 300))))).ToList();
            var anonimizacoes = indices.Select(i => Task.Run(async () => await AnonymizeOutcomeAsync(client, t.Dono, clientes[i]))).ToList();

            var respostas = (await Task.WhenAll(vendas)).Zip(await Task.WhenAll(anonimizacoes));

            Assert.All(respostas, par =>
            {
                var (venda, anonimizacao) = par;
                if (venda.Status == HttpStatusCode.Created)
                {
                    Assert.Equal((HttpStatusCode.Conflict, "fiado-em-aberto"), anonimizacao);
                }
                else
                {
                    Assert.Equal(((HttpStatusCode.Conflict, "cliente-indisponivel"), (HttpStatusCode.OK, (string?)null)), ((venda.Status, venda.Codigo), anonimizacao));
                }
            });
        }

        Assert.Equal(0L, await CountAsync("clientes c JOIN contas_fiado f ON f.cliente_id = c.id WHERE c.estado = 'anonimizado' AND f.divida_centavos > 0"));
        Assert.Equal(30L, await CountAsync("pagamentos") + await CountAsync("clientes WHERE estado = 'anonimizado'"));
    }

    [Fact]
    public async Task The_EF_model_of_the_customer_balances_matches_the_database()
    {
        await using var source = NpgsqlDataSource.Create(_appConnection);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await using var context = new CreditoDbContext(tx);

        Assert.Empty(await SchemaDrift.FindAsync(context));
    }

    [Fact]
    public async Task A_refund_of_a_credit_or_voucher_payment_gives_the_balance_back_in_the_same_unit_of_work()
    {
        var days = new DayClock(); // operating day 2026-11-05
        await using var api = new Api(_appConnection, days);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 0);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 2, "EFIA1");
        var m = await EnableCreditMethodsAsync(client, t.Dono);
        var cliente = await CustomerWithLimitAsync(client, t.Dono, 1000);
        var voucher = await IssueOkAsync(client, t.Dono, cliente, 800, "2026-11-05");
        var recebido = await ReceiveOkAsync(client, t.Dono, comanda, versao, CreditLine(m, cliente, 1000), VoucherLine(m, voucher.Id, 600));
        var (fiado, vale) = (recebido.Pagamentos[0].Id, recebido.Pagamentos[1].Id);
        async Task<(long Divida, long Saldo)> SaldosAsync() => ((await CreditAccountAsync(client, t.Dono, cliente)).DividaCentavos, (await VouchersAsync(client, t.Dono, cliente)).Single().SaldoCentavos);

        // Above the caller's refund limit: 403 and the balance is not given back.
        var limitado = await GiveRefundProfileAsync(api, Mudo, "Estorno pequeno", new RegraDeAcesso(RuleEffect.Allow, "pagamento:estornar", MaxValueCents: 100));
        await AssertRefundErrorAsync(await RefundAsync(client, limitado, fiado, 400), HttpStatusCode.Forbidden, "negado");
        await AssertRefundErrorAsync(await RefundAsync(client, limitado, vale, 400), HttpStatusCode.Forbidden, "negado");
        Assert.Equal((1000L, 200L), await SaldosAsync());
        Assert.Equal(0L, await RefundRowsAsync());

        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, fiado, 400), HttpStatusCode.Created);
        _ = await BodyAsync<EstornoFeitoBody>(await RefundAsync(client, t.Dono, vale, 250), HttpStatusCode.Created);
        Assert.Equal((600L, 450L), await SaldosAsync());

        // The refunded part is available again: the bill went up and the same balances pay it.
        Assert.Equal(1250L, (await BillAsync(client, t.Dono, comanda)).SaldoCentavos);
        var ultimo = (await CreditAccountAsync(client, t.Dono, cliente)).Lancamentos[0];
        Assert.Equal(("estorno", -400L, 600L, (Guid?)fiado, (Guid?)comanda), (ultimo.Tipo, ultimo.ValorCentavos, ultimo.DividaAposCentavos, ultimo.PagamentoId, ultimo.ComandaId));
        Assert.Equal(1L, await CountAsync($"lancamentos_voucher WHERE tipo = 'estorno' AND valor_centavos = 250 AND saldo_apos_centavos = 450 AND pagamento_id = '{vale:D}' AND estorno_id IS NOT NULL"));
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'pagamento:estornar' AND objeto_id = '{fiado:D}' AND depois->>'clienteId' = '{cliente:D}' AND depois->>'dividaAposCentavos' = '600'"));
        Assert.Equal(1L, await CountAsync($"auditoria_registros WHERE acao = 'pagamento:estornar' AND objeto_id = '{vale:D}' AND depois->>'voucherId' = '{voucher.Id:D}' AND depois->>'saldoDoVoucherAposCentavos' = '450'"));

        // Cancelling the paid comanda refunds what is left of both, even with the consent already revoked and the voucher expired: the balance goes back, and the voucher stays unusable.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"/clientes/{cliente:D}/revogar-consentimento", t.Dono, new { })).StatusCode);
        days.UtcNow = new DateTimeOffset(2026, 11, 6, 15, 0, 0, TimeSpan.Zero);
        using var cancelada = await CancelPaidAsync(client, t.Dono, comanda, await VersionOfAsync(comanda), "cliente desistiu");
        Assert.Equal(HttpStatusCode.OK, cancelada.StatusCode);
        Assert.Equal((0L, 800L), await SaldosAsync());
        Assert.True((await VouchersAsync(client, t.Dono, cliente)).Single().Vencido);
        Assert.Equal((0L, 800L), (
            (await QueryAsync(OrgA, UnitA, "SELECT SUM(valor_centavos)::bigint FROM lancamentos_fiado", r => r.GetInt64(0))).Single(),
            (await QueryAsync(OrgA, UnitA, "SELECT SUM(valor_centavos)::bigint FROM lancamentos_voucher", r => r.GetInt64(0))).Single()));
    }
}
