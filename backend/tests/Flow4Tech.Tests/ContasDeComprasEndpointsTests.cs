using System.Net;
using System.Text.Json;
using Flow4Tech.Compras.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0224: a received purchase becomes a bill to pay through the real routes and the outbox (same fixture as the stock items); a reversed purchase cancels the bill or, when it was paid, flags it.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string VencimentoDaCompra = "2027-01-05";

    private static Task<int> EntregarEventosAsync(Api api) =>
        api.Services.GetRequiredService<OutboxDispatcher>().DispatchAsync(new OrganizationContext(OrgA, UnitA));

    private static async Task<(Guid Fornecedor, Guid Insumo)> FornecedorEInsumoAsync(HttpClient client, string token)
    {
        var insumo = await CreateAsync(client, token, new { nome = "Tomate", categoria = "Hortifruti", unidadeBase = "un" });
        var fornecedor = await FornecedorAsync(client, token, new { nome = "Horta Sul" });
        return (fornecedor.Id, insumo.Id);
    }

    private static object CompraAPrazo(Guid fornecedor, Guid insumo, long valor) =>
        new { fornecedorId = fornecedor, chave = Guid.NewGuid(), tipo = "prazo", venceEm = VencimentoDaCompra, itens = new[] { new { insumoId = insumo, quantidade = 1m, valorTotalCentavos = valor } } };

    [Fact]
    public async Task A_received_purchase_generates_one_bill_with_its_due_date_and_a_redelivery_does_not_duplicate_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);

        var compra = await ComprarAsync(client, tokens.Estoquista, CompraAPrazo(fornecedor, insumo, 12_345));
        var vista = await ComprarAsync(client, tokens.Estoquista, Pedido(fornecedor, insumo));
        Assert.Empty((await ListarContasAsync(client, tokens.Dono)).Contas);

        await EntregarEventosAsync(api);

        var lista = (await ListarContasAsync(client, tokens.Dono)).Contas;
        var conta = Assert.Single(lista, c => c.CompraId == compra.Id);
        Assert.Equal(($"Compra #{compra.Numero}", "Insumos e mercadorias (CMV)", 12_345L, DateOnly.Parse(VencimentoDaCompra, System.Globalization.CultureInfo.InvariantCulture), "aberta", 1, 1), (conta.Descricao, conta.Categoria, conta.ValorCentavos, conta.VenceEm, conta.Situacao, conta.Parcela, conta.Parcelas));
        Assert.Null(conta.Pendencia);
        var daVista = Assert.Single(lista, c => c.CompraId == vista.Id);
        Assert.Equal((100L, "aberta"), (daVista.ValorCentavos, daVista.Situacao));
        Assert.Equal(["conta-pagar:gerar-de-compra", "conta-pagar:gerar-de-compra"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%' ORDER BY sequencia", r => r.GetString(0)));

        // The same event delivered again (the consumer's own idempotency, beyond the outbox mark).
        var payload = (await QueryAsync($"SELECT payload::text FROM outbox_eventos WHERE tipo = 'compra.recebida' AND payload->>'CompraId' = '{compra.Id:D}'", r => r.GetString(0))).Single();
        await api.Services.GetRequiredService<ContasDeCompras>().GerarAsync(new OrganizationContext(OrgA, UnitA), JsonSerializer.Deserialize<CompraRecebida>(payload)!);
        await EntregarEventosAsync(api);

        Assert.Equal(2, (await ListarContasAsync(client, tokens.Dono)).Contas.Count);
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-pagar:gerar-de-compra'", r => r.GetInt32(0))).Count);
        Assert.Empty((await ListarContasAsync(client, tokens.DonoB)).Contas);
    }

    [Fact]
    public async Task Each_partial_receipt_generates_its_own_bill_with_the_value_that_came_in()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var compra = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor, insumo, 4m, 8000));

        await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } });
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 3m, valorTotalCentavos = 6600 } } });
        await EntregarEventosAsync(api);

        var contas = (await ListarContasAsync(client, tokens.Dono)).Contas;
        Assert.Equal([2000L, 6600L], contas.Select(c => c.ValorCentavos).Order());
        Assert.All(contas, c => Assert.Equal(compra.Id, c.CompraId));
    }

    [Fact]
    public async Task A_reversed_purchase_cancels_the_unpaid_bill_and_keeps_its_history()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var compra = await ComprarAsync(client, tokens.Estoquista, CompraAPrazo(fornecedor, insumo, 5_000));
        await EntregarEventosAsync(api);

        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(compra.Id), new { motivo = "Nota errada" });
        await EntregarEventosAsync(api);
        await EntregarEventosAsync(api);

        var conta = Assert.Single((await ListarContasAsync(client, tokens.Dono)).Contas);
        Assert.Equal(("cancelada", "Compra estornada", 5_000L), (conta.Situacao, conta.MotivoDoCancelamento, conta.ValorCentavos));
        Assert.Null(conta.Pendencia);
        Assert.Equal(["conta-pagar:gerar-de-compra", "conta-pagar:cancelar-de-compra"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%' ORDER BY sequencia", r => r.GetString(0)));

        // A redelivery of the reversal finds it cancelled and changes nothing.
        var payload = (await QueryAsync($"SELECT payload::text FROM outbox_eventos WHERE tipo = 'compra.estornada' AND payload->>'CompraId' = '{compra.Id:D}'", r => r.GetString(0))).Single();
        await api.Services.GetRequiredService<ContasDeCompras>().EstornarAsync(new OrganizationContext(OrgA, UnitA), JsonSerializer.Deserialize<CompraEstornada>(payload)!);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-pagar:cancelar-de-compra'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_reversed_purchase_that_was_already_paid_flags_the_bill_and_never_erases_the_payment()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var compra = await ComprarAsync(client, tokens.Estoquista, CompraAPrazo(fornecedor, insumo, 5_000));
        await EntregarEventosAsync(api);
        var gerada = Assert.Single((await ListarContasAsync(client, tokens.Dono)).Contas);
        using var pago = await PagarAsync(client, tokens.Dono, gerada.Id, 2_000);
        Assert.Equal(HttpStatusCode.OK, pago.StatusCode);

        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(compra.Id), new { motivo = "Nota errada" });
        await EntregarEventosAsync(api);

        var detalhe = await LerAsync(client, tokens.Dono, gerada.Id);
        Assert.Equal(("aberta", 2_000L, 3_000L), (detalhe.Conta.Situacao, detalhe.Conta.PagoCentavos, detalhe.Conta.SaldoCentavos));
        Assert.NotNull(detalhe.Conta.Pendencia);
        var pagamento = Assert.Single(detalhe.Pagamentos);
        Assert.Equal((2_000L, null), (pagamento.ValorCentavos, pagamento.Estorno));
        Assert.Equal(["conta-pagar:gerar-de-compra", "conta-pagar:pagar", "conta-pagar:pendenciar-de-compra"], await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'conta-pagar:%' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Equal(1, Assert.Single(await QueryAsync($"SELECT count(*)::int FROM contas_pagar_pagamentos WHERE conta_id = '{gerada.Id:D}'", r => r.GetInt32(0))));

        // The flag does not block settling the rest by hand: the bill is cancelled only after the payment is reversed.
        using var cancelar = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{gerada.Id:D}/cancelamento", tokens.Dono, new { motivo = "Acertado" });
        Assert.Equal(HttpStatusCode.Conflict, cancelar.StatusCode);
    }

    [Fact]
    public async Task A_reversal_delivered_before_its_receipt_leaves_no_bill_and_parallel_deliveries_make_one()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var contas = api.Services.GetRequiredService<ContasDeCompras>();
        var org = new OrganizationContext(OrgA, UnitA);

        var invertida = Guid.NewGuid();
        await contas.EstornarAsync(org, new CompraEstornada(Guid.NewGuid(), invertida, UnitA, fornecedor, "prazo", 700));
        await contas.GerarAsync(org, new CompraRecebida(Guid.NewGuid(), invertida, UnitA, fornecedor, "prazo", 700, new DateOnly(2027, 1, 5), 9));
        Assert.Empty((await ListarContasAsync(client, tokens.Dono)).Contas);

        var paralela = Guid.NewGuid();
        var evento = new CompraRecebida(Guid.NewGuid(), paralela, UnitA, fornecedor, "prazo", 900, new DateOnly(2027, 1, 5), 10);
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => contas.GerarAsync(org, evento)));
        Assert.Equal(paralela, Assert.Single((await ListarContasAsync(client, tokens.Dono)).Contas).CompraId);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'conta-pagar:gerar-de-compra'", r => r.GetInt32(0)));
        _ = insumo;
    }
}
