using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0271: an id chosen by the device (payment, voucher, settlement, split) that already exists in ANOTHER organization behaves exactly like a new id: same status, same headers, same body shape, and the
/// other organization's row is not touched. Through the real authenticated routes, two organizations, real PostgreSQL with the application credential (RLS on).
/// </summary>
public sealed partial class DoisTenantsEndpointsTests
{
    private sealed record Casa(Tenant Tenant, string Token, Guid Dinheiro, Guid ProdutoId);

    private sealed record Resposta(HttpStatusCode Status, string Cabecalhos, string Corpo);

    private static async Task<Casa> AbrirCasaAsync(HttpClient client, Tenant tenant)
    {
        var token = (await LoginAsync(client, tenant.OwnerEmail, DonoSenha)).AccessToken;
        Assert.Equal(HttpStatusCode.Created, await StatusAsync(client, HttpMethod.Post, "/caixa/turnos", token, new { fundoCentavos = 10_000 }));
        var produtoId = await NovoProdutoAsync(client, token);
        using var metodos = await SendAsync(client, HttpMethod.Get, "/pagamentos/metodos", token);
        var dinheiro = (await metodos.Content.ReadFromJsonAsync<List<JsonElement>>())!.Single(m => m.GetProperty("chave").GetString() == "dinheiro").GetProperty("id").GetGuid();
        return new Casa(tenant, token, dinheiro, produtoId);
    }

    /// <summary>A product of R$ 12,50 with no option group (a round of it needs nothing else).</summary>
    private static async Task<Guid> NovoProdutoAsync(HttpClient client, string token)
    {
        using var categoria = await SendAsync(client, HttpMethod.Post, "/cardapio/categorias", token, new { nome = "Sem opcao" });
        var categoriaId = (await categoria.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var produto = await SendAsync(client, HttpMethod.Post, "/cardapio/produtos", token, new { codigo = "SEMOP", nome = "Agua 500ml", precoCentavos = 1250, categoriaId });
        Assert.Equal(HttpStatusCode.Created, produto.StatusCode);
        return (await produto.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>A new open comanda with 2 x R$ 12,50 (R$ 27,50 with the fee). Returns its id and version.</summary>
    private static async Task<(Guid Id, int Versao)> ComandaAbertaAsync(HttpClient client, Casa casa, string nome)
    {
        using var aberta = await SendAsync(client, HttpMethod.Post, "/comandas", casa.Token, new { identificacao = nome });
        Assert.Equal(HttpStatusCode.Created, aberta.StatusCode);
        var comanda = (await aberta.Content.ReadFromJsonAsync<ComandaCriadaDto>())!;
        using var rodada = await SendAsync(client, HttpMethod.Post, $"/comandas/{comanda.Id}/rodadas", casa.Token, new { rodadaId = Guid.CreateVersion7(), versao = comanda.Versao, itens = new[] { new { produtoId = casa.ProdutoId, quantidade = 2 } } });
        Assert.Equal(HttpStatusCode.Created, rodada.StatusCode);
        return (comanda.Id, (await rodada.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("comandaVersao").GetInt32());
    }

    private static object Receber(int versao, Guid pagamentoId, Guid metodo, long recebido) =>
        new { versao, linhas = new[] { new { pagamentoId, metodoId = metodo, recebidoCentavos = recebido, gorjetaCentavos = (long?)null, divisaoId = (Guid?)null, divisaoParte = (int?)null } } };

    private static Task<HttpResponseMessage> ReceberAsync(HttpClient client, Casa casa, Guid comanda, int versao, Guid pagamentoId, long recebido = 1_000) =>
        SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/recebimentos", casa.Token, Receber(versao, pagamentoId, casa.Dinheiro, recebido));

    private static readonly Regex Guids = new("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.Compiled, TimeSpan.FromSeconds(5));
    private static readonly Regex Instantes = new(@"\d{4}-\d\d-\d\dT[\d:.]+(Z|[+-]\d\d:\d\d)", RegexOptions.Compiled, TimeSpan.FromSeconds(5));

    /// <summary>Everything a caller can see of an answer, with ids replaced by their order of appearance (so "the same id twice" stays visible) and instants by a mark. Only the Date header is dropped and the correlation id (random per request) keeps its name but not its value.</summary>
    private static async Task<Resposta> LerAsync(HttpResponseMessage response)
    {
        using (response)
        {
            var vistos = new List<string>();
            string Normalizar(string texto) => Instantes.Replace(Guids.Replace(texto, m =>
            {
                var i = vistos.FindIndex(v => string.Equals(v, m.Value, StringComparison.OrdinalIgnoreCase));
                if (i < 0)
                {
                    vistos.Add(m.Value);
                    i = vistos.Count - 1;
                }

                return $"<id{i}>";
            }), "<t>");

            var corpo = Normalizar(await response.Content.ReadAsStringAsync());
            var cabecalhos = response.Headers.Concat(response.Content.Headers)
                .Where(h => !string.Equals(h.Key, "Date", StringComparison.OrdinalIgnoreCase))
                .Select(h => string.Equals(h.Key, "X-Correlation-Id", StringComparison.OrdinalIgnoreCase) ? h.Key + ": <correlacao>" : Normalizar(h.Key + ": " + string.Join(", ", h.Value)))
                .Order(StringComparer.Ordinal);
            return new Resposta(response.StatusCode, string.Join('\n', cabecalhos), corpo);
        }
    }

    private async Task<string> FotografiaDoPagamentoAsync(Tenant tenant, Guid pagamento) =>
        (await QueryAsync(
            tenant,
            "SELECT coalesce((SELECT row_to_json(p)::text FROM pagamentos p WHERE p.id = @p), 'ausente') || '|' || (SELECT count(*) FROM pagamentos) || '|' || (SELECT count(*) FROM estornos_pagamento)"
            + " || '|' || (SELECT count(*) FROM auditoria_registros WHERE acao = 'pagamento:registrar') || '|' || (SELECT count(*) FROM outbox_eventos WHERE tipo = 'pagamento.registrado')"
            + " || '|' || (SELECT coalesce(sum(recebido_dinheiro_centavos), 0) FROM turnos_caixa)",
            r => r.GetString(0),
            ("p", pagamento))).Single();

    private async Task<long> ContarAsync(Tenant tenant, string sql, params (string Name, object Value)[] args) =>
        (await QueryAsync(tenant, "SELECT count(*) FROM " + sql, r => r.GetInt64(0), args)).Single();

    [Fact]
    public async Task A_payment_id_that_exists_in_another_organization_is_received_like_a_new_id_and_the_others_payment_stays_unchanged()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var casaA = await AbrirCasaAsync(client, a);
        var casaB = await AbrirCasaAsync(client, b);
        var p = Guid.CreateVersion7();
        var (comandaB, versaoB) = await ComandaAbertaAsync(client, casaB, "B1");
        Assert.Equal(HttpStatusCode.Created, (await LerAsync(await ReceberAsync(client, casaB, comandaB, versaoB, p))).Status);
        var antesB = await FotografiaDoPagamentoAsync(b, p);
        var (comandaColidida, versaoColidida) = await ComandaAbertaAsync(client, casaA, "A1");
        var (comandaNova, versaoNova) = await ComandaAbertaAsync(client, casaA, "A2");

        var colidida = await LerAsync(await ReceberAsync(client, casaA, comandaColidida, versaoColidida, p));
        var nova = await LerAsync(await ReceberAsync(client, casaA, comandaNova, versaoNova, Guid.CreateVersion7()));

        Assert.Equal(HttpStatusCode.Created, nova.Status);
        Assert.Equal(nova.Status, colidida.Status);
        Assert.Equal(nova.Cabecalhos, colidida.Cabecalhos);
        Assert.Equal(nova.Corpo, colidida.Corpo);
        Assert.Equal(antesB, await FotografiaDoPagamentoAsync(b, p));
        Assert.Equal(1L, await ContarAsync(a, "pagamentos WHERE id = @p AND comanda_id = @c AND recebido_centavos = 1000", ("p", p), ("c", comandaColidida)));
        Assert.Equal(1L, await ContarAsync(a, "auditoria_registros WHERE acao = 'pagamento:registrar' AND objeto_id = @p", ("p", p.ToString("D"))));
        Assert.Equal(1L, await ContarAsync(b, "auditoria_registros WHERE acao = 'pagamento:registrar' AND objeto_id = @p", ("p", p.ToString("D"))));
    }

    [Fact]
    public async Task The_same_payment_id_again_in_one_organization_never_charges_twice_even_when_sent_at_once_and_each_organization_keeps_its_own_row()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var casaA = await AbrirCasaAsync(client, a);
        var casaB = await AbrirCasaAsync(client, b);
        var p = Guid.CreateVersion7();
        var (comanda, versao) = await ComandaAbertaAsync(client, casaA, "A1");
        var primeira = await LerAsync(await ReceberAsync(client, casaA, comanda, versao, p));
        Assert.Equal(HttpStatusCode.Created, primeira.Status);
        var caixaDepois = await FotografiaDoPagamentoAsync(a, p);

        // Sent again: the stored answer (200), no second row, no second audit record, the shift untouched.
        var repetida = await LerAsync(await ReceberAsync(client, casaA, comanda, versao, p));
        Assert.Equal(HttpStatusCode.OK, repetida.Status);
        Assert.Contains("\"pagamentos\"", repetida.Corpo, StringComparison.Ordinal);
        Assert.Equal(caixaDepois, await FotografiaDoPagamentoAsync(a, p));

        // Six identical requests at the same moment: one 201, the others 200, one row.
        var (concorrente, versaoConcorrente) = await ComandaAbertaAsync(client, casaA, "A2");
        var r = Guid.CreateVersion7();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ReceberAsync(client, casaA, concorrente, versaoConcorrente, r)));
        var estados = respostas.Select(x => x.StatusCode).Order().ToList();
        foreach (var resposta in respostas)
        {
            resposta.Dispose();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Created], estados);
        Assert.Equal(1L, await ContarAsync(a, "pagamentos WHERE id = @p", ("p", r)));
        Assert.Equal(1L, await ContarAsync(a, "auditoria_registros WHERE acao = 'pagamento:registrar' AND objeto_id = @p", ("p", r.ToString("D"))));
        Assert.Equal(1L, await ContarAsync(a, "outbox_eventos WHERE tipo = 'pagamento.registrado' AND payload->>'PagamentoId' = @p", ("p", r.ToString("D"))));

        // The same id sent to both organizations at the same moment: each one records its own payment.
        var (daA, versaoDaA) = await ComandaAbertaAsync(client, casaA, "A3");
        var (daB, versaoDaB) = await ComandaAbertaAsync(client, casaB, "B1");
        var s = Guid.CreateVersion7();
        var juntas = await Task.WhenAll(ReceberAsync(client, casaA, daA, versaoDaA, s), ReceberAsync(client, casaB, daB, versaoDaB, s));
        Assert.All(juntas, x => Assert.Equal(HttpStatusCode.Created, x.StatusCode));
        foreach (var resposta in juntas)
        {
            resposta.Dispose();
        }

        Assert.Equal((1L, 1L), (await ContarAsync(a, "pagamentos WHERE id = @p AND comanda_id = @c", ("p", s), ("c", daA)), await ContarAsync(b, "pagamentos WHERE id = @p AND comanda_id = @c", ("p", s), ("c", daB))));
    }

    [Fact]
    public async Task A_comanda_id_that_exists_in_another_organization_opens_like_a_new_id_and_the_others_comanda_stays_unchanged()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var c = await NewTenantAsync(api);
        var casaA = await AbrirCasaAsync(client, a);
        var casaB = await AbrirCasaAsync(client, b);
        var casaC = await AbrirCasaAsync(client, c);
        var id = Guid.CreateVersion7();
        using (var emB = await SendAsync(client, HttpMethod.Post, "/comandas", casaB.Token, new { id, identificacao = "Mesa do B" }))
        {
            Assert.Equal(HttpStatusCode.Created, emB.StatusCode);
        }

        var antesB = await FotografiaDaComandaAsync(b, id);

        // Same shape of request for a colliding id (in A) and for a brand-new id (in C, a third organization): the answers must be indistinguishable.
        var colidida = await LerAsync(await SendAsync(client, HttpMethod.Post, "/comandas", casaA.Token, new { id }));
        var nova = await LerAsync(await SendAsync(client, HttpMethod.Post, "/comandas", casaC.Token, new { id = Guid.CreateVersion7() }));

        Assert.Equal(HttpStatusCode.Created, nova.Status);
        Assert.Equal(nova.Status, colidida.Status);
        Assert.Equal(nova.Cabecalhos, colidida.Cabecalhos);
        Assert.Equal(nova.Corpo, colidida.Corpo);
        Assert.Equal(antesB, await FotografiaDaComandaAsync(b, id));
        Assert.Equal(1L, await ContarAsync(a, "comandas WHERE id = @i", ("i", id)));
        Assert.Equal(1L, await ContarAsync(b, "comandas WHERE id = @i AND identificacao = 'Mesa do B'", ("i", id)));
        Assert.Equal(1L, await ContarAsync(a, "auditoria_registros WHERE acao = 'comanda:abrir' AND objeto_id = @i", ("i", id.ToString("D"))));

        // And the same id sent to both organizations at the same moment: each records its own comanda.
        var s = Guid.CreateVersion7();
        var juntas = await Task.WhenAll(SendAsync(client, HttpMethod.Post, "/comandas", casaA.Token, new { id = s }), SendAsync(client, HttpMethod.Post, "/comandas", casaB.Token, new { id = s }));
        Assert.All(juntas, x => Assert.Equal(HttpStatusCode.Created, x.StatusCode));
        foreach (var resposta in juntas)
        {
            resposta.Dispose();
        }

        Assert.Equal((1L, 1L), (await ContarAsync(a, "comandas WHERE id = @i", ("i", s)), await ContarAsync(b, "comandas WHERE id = @i", ("i", s))));
    }

    private async Task<string> FotografiaDaComandaAsync(Tenant tenant, Guid comanda) =>
        (await QueryAsync(
            tenant,
            "SELECT coalesce((SELECT row_to_json(c)::text FROM comandas c WHERE c.id = @i), 'ausente') || '|' || (SELECT count(*) FROM comandas)"
            + " || '|' || (SELECT count(*) FROM auditoria_registros WHERE acao = 'comanda:abrir') || '|' || (SELECT count(*) FROM outbox_eventos WHERE tipo = 'comanda.aberta')",
            r => r.GetString(0),
            ("i", comanda))).Single();

    [Fact]
    public async Task A_refund_of_a_payment_whose_id_exists_in_both_organizations_reaches_only_the_callers_payment()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var casaA = await AbrirCasaAsync(client, a);
        var casaB = await AbrirCasaAsync(client, b);
        var p = Guid.CreateVersion7();
        var (comandaB, versaoB) = await ComandaAbertaAsync(client, casaB, "B1");
        var (comandaA, versaoA) = await ComandaAbertaAsync(client, casaA, "A1");
        Assert.Equal(HttpStatusCode.Created, (await LerAsync(await ReceberAsync(client, casaB, comandaB, versaoB, p, 1_000))).Status);
        Assert.Equal(HttpStatusCode.Created, (await LerAsync(await ReceberAsync(client, casaA, comandaA, versaoA, p, 1_500))).Status);

        using (var estorno = await SendAsync(client, HttpMethod.Post, $"/pagamentos/{p}/estornos", casaA.Token, new { valorCentavos = 300, motivo = "item errado" }))
        {
            Assert.Equal(HttpStatusCode.Created, estorno.StatusCode);
        }

        Assert.Equal((0L, 1_000L, 1_000L), await EstornoDoPagamentoAsync(client, casaB, p));
        Assert.Equal((300L, 1_200L, 1_500L), await EstornoDoPagamentoAsync(client, casaA, p));
        Assert.Equal((0L, 1L), (await ContarAsync(b, "estornos_pagamento"), await ContarAsync(a, "estornos_pagamento WHERE pagamento_id = @p AND comanda_id = @c", ("p", p), ("c", comandaA))));

        using (var estorno = await SendAsync(client, HttpMethod.Post, $"/pagamentos/{p}/estornos", casaB.Token, new { valorCentavos = (long?)null, motivo = "restante" }))
        {
            Assert.Equal(HttpStatusCode.Created, estorno.StatusCode);
        }

        Assert.Equal((1_000L, 0L, 1_000L), await EstornoDoPagamentoAsync(client, casaB, p));
        Assert.Equal((300L, 1_200L, 1_500L), await EstornoDoPagamentoAsync(client, casaA, p));
        Assert.Equal((1L, 1L), (await ContarAsync(b, "estornos_pagamento WHERE pagamento_id = @p AND comanda_id = @c", ("p", p), ("c", comandaB)), await ContarAsync(a, "estornos_pagamento WHERE pagamento_id = @p AND comanda_id = @c", ("p", p), ("c", comandaA))));
    }

    private static async Task<(long Estornado, long Saldo, long Aplicado)> EstornoDoPagamentoAsync(HttpClient client, Casa casa, Guid pagamento)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"/pagamentos/{pagamento}/estornos", casa.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (json.GetProperty("estornadoCentavos").GetInt64(), json.GetProperty("saldoEstornavelCentavos").GetInt64(), json.GetProperty("aplicadoCentavos").GetInt64());
    }

    /// <summary>
    /// The other ids chosen by the device (voucher, settlement of a debt, split of a bill): each organization runs the same flow, B sends the id first and A sends the very same id second; A's answer must be
    /// the one B got for it when it was new, and B's rows must not change.
    /// </summary>
    [Fact]
    public async Task A_voucher_settlement_or_split_id_that_exists_in_another_organization_is_accepted_like_a_new_id_and_the_others_rows_stay_unchanged()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var creditoA = await RunCreditoAsync(client, a);
        var creditoB = await RunCreditoAsync(client, b);
        var casaA = new Casa(a, creditoA.Token, creditoA.Dinheiro, await NovoProdutoAsync(client, creditoA.Token));
        var casaB = new Casa(b, creditoB.Token, creditoB.Dinheiro, await NovoProdutoAsync(client, creditoB.Token));

        var voucher = Guid.CreateVersion7();
        var recebimento = Guid.CreateVersion7();
        var divisao = Guid.CreateVersion7();
        var (comandaA, versaoA) = await ComandaAbertaAsync(client, casaA, "A divide");
        var (comandaB, versaoB) = await ComandaAbertaAsync(client, casaB, "B divide");

        var daB = new[]
        {
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/clientes/{creditoB.ClienteId}/vouchers", creditoB.Token, new { voucherId = voucher, valorCentavos = 100, motivo = "x" })),
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/clientes/{creditoB.ClienteId}/fiado/recebimentos", creditoB.Token, new { recebimentoId = recebimento, metodoId = creditoB.Dinheiro, valorCentavos = 100 })),
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/comandas/{comandaB}/divisao", creditoB.Token, new { divisaoId = divisao, versao = versaoB, pedido = new { modo = "iguais", partes = 2 } })),
        };
        Assert.All(daB, r => Assert.Equal(HttpStatusCode.Created, r.Status));
        var antesB = await TabelasDoClienteAsync(b);

        var daA = new[]
        {
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/clientes/{creditoA.ClienteId}/vouchers", creditoA.Token, new { voucherId = voucher, valorCentavos = 100, motivo = "x" })),
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/clientes/{creditoA.ClienteId}/fiado/recebimentos", creditoA.Token, new { recebimentoId = recebimento, metodoId = creditoA.Dinheiro, valorCentavos = 100 })),
            await LerAsync(await SendAsync(client, HttpMethod.Post, $"/comandas/{comandaA}/divisao", creditoA.Token, new { divisaoId = divisao, versao = versaoA, pedido = new { modo = "iguais", partes = 2 } })),
        };

        for (var i = 0; i < daB.Length; i++)
        {
            Assert.Equal(daB[i].Status, daA[i].Status);
            Assert.Equal(daB[i].Cabecalhos, daA[i].Cabecalhos);
            Assert.Equal(daB[i].Corpo, daA[i].Corpo);
        }

        Assert.Equal(antesB, await TabelasDoClienteAsync(b));
        Assert.Equal((1L, 1L, 1L), (await ContarAsync(a, "vouchers WHERE id = @i", ("i", voucher)), await ContarAsync(a, "lancamentos_fiado WHERE id = @i", ("i", recebimento)), await ContarAsync(a, "divisoes WHERE id = @i", ("i", divisao))));
    }

    private static async Task<(Guid Id, int Versao)> ComandaVaziaAsync(HttpClient client, Casa casa, string nome)
    {
        using var aberta = await SendAsync(client, HttpMethod.Post, "/comandas", casa.Token, new { identificacao = nome });
        Assert.Equal(HttpStatusCode.Created, aberta.StatusCode);
        var comanda = (await aberta.Content.ReadFromJsonAsync<ComandaCriadaDto>())!;
        return (comanda.Id, comanda.Versao);
    }

    private static Task<HttpResponseMessage> LancarAsync(HttpClient client, Casa casa, Guid comanda, int versao, Guid rodadaId) =>
        SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/rodadas", casa.Token, new { rodadaId, versao, itens = new[] { new { produtoId = casa.ProdutoId, quantidade = 2 } } });

    private static readonly string[] TabelasDasRodadas = ["rodadas", "itens_comanda", "item_opcoes", "comandas"];

    private async Task<string> FotografiaDasRodadasAsync(Tenant tenant) =>
        string.Join('#', await Task.WhenAll(TabelasDasRodadas
            .Select(async t => (await QueryAsync(tenant, $"SELECT coalesce(string_agg(row_to_json(x)::text, '|' ORDER BY row_to_json(x)::text), '') FROM {t} x", r => r.GetString(0))).Single())));

    [Fact]
    public async Task A_round_id_that_exists_in_another_organization_is_launched_like_a_new_id_and_a_repeat_in_one_organization_stays_idempotent()
    {
        await using var api = Api();
        using var client = api.CreateClient();
        var a = await NewTenantAsync(api);
        var b = await NewTenantAsync(api);
        var casaA = await AbrirCasaAsync(client, a);
        var casaB = await AbrirCasaAsync(client, b);
        var rodada = Guid.CreateVersion7();
        var (comandaB, versaoB) = await ComandaVaziaAsync(client, casaB, "B1");
        Assert.Equal(HttpStatusCode.Created, (await LerAsync(await LancarAsync(client, casaB, comandaB, versaoB, rodada))).Status);
        var antesB = await FotografiaDasRodadasAsync(b);
        var (colidida, versaoColidida) = await ComandaVaziaAsync(client, casaA, "A1");
        var (nova, versaoNova) = await ComandaVaziaAsync(client, casaA, "A2");

        var daColidida = await LerAsync(await LancarAsync(client, casaA, colidida, versaoColidida, rodada));
        var daNova = await LerAsync(await LancarAsync(client, casaA, nova, versaoNova, Guid.CreateVersion7()));

        Assert.Equal(HttpStatusCode.Created, daNova.Status);
        Assert.Equal(daNova.Status, daColidida.Status);
        Assert.Equal(daNova.Cabecalhos, daColidida.Cabecalhos);
        Assert.Equal(daNova.Corpo, daColidida.Corpo);
        Assert.Equal(antesB, await FotografiaDasRodadasAsync(b));
        Assert.Equal((1L, 1L), (await ContarAsync(a, "rodadas WHERE id = @r AND comanda_id = @c", ("r", rodada), ("c", colidida)), await ContarAsync(b, "rodadas WHERE id = @r AND comanda_id = @c", ("r", rodada), ("c", comandaB))));

        // The same id again in the same organization is a repeat (200, nothing new) and six at once write one round.
        var repetida = await LerAsync(await LancarAsync(client, casaA, colidida, versaoColidida, rodada));
        Assert.Equal(HttpStatusCode.OK, repetida.Status);
        var (concorrente, versaoConcorrente) = await ComandaVaziaAsync(client, casaA, "A3");
        var r = Guid.CreateVersion7();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => LancarAsync(client, casaA, concorrente, versaoConcorrente, r)));
        var estados = respostas.Select(x => x.StatusCode).Order().ToList();
        foreach (var resposta in respostas)
        {
            resposta.Dispose();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.Created], estados);
        Assert.Equal((1L, 1L), (await ContarAsync(a, "rodadas WHERE id = @r", ("r", r)), await ContarAsync(a, "itens_comanda WHERE rodada_id = @r", ("r", r))));

        // "Repeat the last round" takes a round id from the device too: B's id sent by A answers like a new id.
        var (paraRepetirB, versaoRepetirB) = await ComandaVaziaAsync(client, casaB, "B2");
        using var lancadaB = await LancarAsync(client, casaB, paraRepetirB, versaoRepetirB, Guid.CreateVersion7());
        var versaoDepoisB = (await lancadaB.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("comandaVersao").GetInt32();
        var repeticao = Guid.CreateVersion7();
        using var repetidaB = await SendAsync(client, HttpMethod.Post, $"/comandas/{paraRepetirB}/rodadas/repetir", casaB.Token, new { rodadaId = repeticao, versao = versaoDepoisB });
        Assert.Equal(HttpStatusCode.Created, repetidaB.StatusCode);
        var antesRepeticaoB = await FotografiaDasRodadasAsync(b);
        var (a4, v4) = await ComandaVaziaAsync(client, casaA, "A4");
        var (a5, v5) = await ComandaVaziaAsync(client, casaA, "A5");
        using var l4 = await LancarAsync(client, casaA, a4, v4, Guid.CreateVersion7());
        using var l5 = await LancarAsync(client, casaA, a5, v5, Guid.CreateVersion7());
        var colidiu = await LerAsync(await SendAsync(client, HttpMethod.Post, $"/comandas/{a4}/rodadas/repetir", casaA.Token, new { rodadaId = repeticao, versao = (await l4.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("comandaVersao").GetInt32() }));
        var novaRepeticao = await LerAsync(await SendAsync(client, HttpMethod.Post, $"/comandas/{a5}/rodadas/repetir", casaA.Token, new { rodadaId = Guid.CreateVersion7(), versao = (await l5.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("comandaVersao").GetInt32() }));
        Assert.Equal(HttpStatusCode.Created, novaRepeticao.Status);
        Assert.Equal((novaRepeticao.Status, novaRepeticao.Cabecalhos, novaRepeticao.Corpo), (colidiu.Status, colidiu.Cabecalhos, colidiu.Corpo));
        Assert.Equal(antesRepeticaoB, await FotografiaDasRodadasAsync(b));
    }

    private static readonly string[] TabelasDoCliente = ["vouchers", "lancamentos_fiado", "lancamentos_voucher", "contas_fiado", "divisoes", "divisao_partes"];

    private async Task<string> TabelasDoClienteAsync(Tenant tenant) =>
        string.Join('#', await Task.WhenAll(TabelasDoCliente
            .Select(async t => (await QueryAsync(tenant, $"SELECT coalesce(string_agg(row_to_json(x)::text, '|' ORDER BY row_to_json(x)::text), '') FROM {t} x", r => r.GetString(0))).Single())));
}
