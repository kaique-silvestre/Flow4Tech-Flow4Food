using System.Net;
using Flow4Tech.Kernel;

namespace Flow4Tech.Tests;

/// <summary>F4-0266: the lock order of ADR-003 in the stock import and in the reversal of a purchase, through the real route and the real consumer.</summary>
public sealed partial class InsumosEndpointsTests
{
    /// <summary>The sheet creates a supply and a supplier (audited) and gives a balance to an item that already existed, whose balance another operation holds.</summary>
    [Fact]
    public async Task The_stock_import_locks_the_balances_before_its_first_audit_record()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var tomate = await CreateAsync(client, tokens.Estoquista, new { nome = "Tomate", categoria = "Hortifruti", unidadeBase = "un", controlaEstoque = true });
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id) VALUES (@o, @u, @i)", ("o", OrgA), ("u", UnitA), ("i", tomate.Id)));
        const string planilha = CabecalhoDoEstoque + "\r\n"
            + "insumo;Farinha de trigo;Mercearia;g;;;;;;;;\r\n"
            + "fornecedor;Boa Safra;;;;11.222.333/0001-81;Rui;;;;;\r\n"
            + "saldo;Farinha de trigo;;;;;;;;10;kg;85,00\r\n"
            + "saldo;Tomate;;;;;;;;40;;32,00\r\n";

        var status = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
            api.Services,
            _appConnection,
            new OrganizationContext(OrgA, UnitA),
            $"SELECT 1 FROM estoque_saldos WHERE insumo_id = '{tomate.Id:D}' FOR UPDATE",
            () => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(planilha))));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal([40m, 10000m], (await ListAsync(client, tokens.Dono)).Select(i => i.Saldo!.Quantidade).Order());
    }

    /// <summary>A purchase with two bills is reversed while a payment holds the second one: the reversal used to cancel and audit the first before asking for the second.</summary>
    [Fact]
    public async Task The_reversal_of_a_purchase_locks_all_its_bills_before_its_first_audit_record()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var (fornecedor, insumo) = await FornecedorEInsumoAsync(client, tokens.Estoquista);
        var compra = await ComprarAsync(client, tokens.Estoquista, Agendada(fornecedor, insumo, 4m, 8000));
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 1m } } });
        await AcaoAsync(client, tokens.Estoquista, Recebimentos(compra.Id), new { chave = Guid.NewGuid(), itens = new[] { new { linha = 1, quantidade = 3m } } });
        await EntregarEventosAsync(api);
        await AcaoAsync(client, tokens.Dono, EstornoDaCompra(compra.Id), new { motivo = "Nota errada" });

        _ = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
            api.Services,
            _appConnection,
            new OrganizationContext(OrgA, UnitA),
            "SELECT 1 FROM contas_pagar WHERE id = (SELECT id FROM contas_pagar ORDER BY criada_em DESC, id DESC LIMIT 1) FOR UPDATE",
            () => EntregarEventosAsync(api));

        Assert.Empty(await QueryAsync("SELECT ultimo_erro FROM outbox_eventos WHERE ultimo_erro IS NOT NULL", r => r.GetString(0)));
        Assert.Equal(["cancelada", "cancelada"], (await ListarContasAsync(client, tokens.Dono)).Contas.Select(c => c.Situacao));
        Assert.Equal(2L, await ContarAsync("auditoria_registros WHERE acao = 'conta-pagar:cancelar-de-compra'"));
    }
}
