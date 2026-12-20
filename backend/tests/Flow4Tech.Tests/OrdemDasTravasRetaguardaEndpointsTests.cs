using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>F4-0268: another unit of work created the same supply, or the same supplier, and then audits. The import used to wait on the UNIQUE key holding the audit lock of its first creation.</summary>
    [Theory]
    [InlineData("INSERT INTO insumos (id, organizacao_id, nome, categoria, unidade_base, controla_estoque, criado_em, atualizado_em) VALUES (gen_random_uuid(), app_organizacao_id(), 'FARINHA DE TRIGO', 'X', 'g', true, now(), now()) RETURNING 1")]
    [InlineData("INSERT INTO fornecedores (id, organizacao_id, nome, criado_em, atualizado_em) VALUES (gen_random_uuid(), app_organizacao_id(), 'BOA SAFRA', now(), now()) RETURNING 1")]
    public async Task A_supply_or_supplier_created_meanwhile_makes_the_stock_import_stale_without_a_deadlock(string rival)
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        const string planilha = CabecalhoDoEstoque + "\r\n"
            + "insumo;Arroz;Mercearia;g;;;;;;;;\r\n"
            + "insumo;Farinha de trigo;Mercearia;g;;;;;;;;\r\n"
            + "fornecedor;Boa Safra;;;;11.222.333/0001-81;Rui;;;;;\r\n";

        var resposta = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
            api.Services,
            _appConnection,
            new OrganizationContext(OrgA, UnitA),
            rival,
            () => ImportarAsync(client, tokens.Dono, planilha));

        Assert.Equal((HttpStatusCode.Conflict, "estoque-desatualizado"), resposta);
        Assert.Equal(0L, await ContarAsync("insumos WHERE nome = 'Arroz'"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'estoque:importar'"));
    }

    /// <summary>
    /// F4-0268: the supply whose balance the sheet opens is renamed (then audited) or deactivated meanwhile. The rename used to deadlock: the import audited its first creation and then waited, in the foreign
    /// key of the movement, for the renamed row. Either way the sheet no longer says what the catalogue says, so it is refused.
    /// </summary>
    [Theory]
    [InlineData("UPDATE insumos SET nome = 'Tomate italiano', versao = versao + 1 WHERE nome = 'Tomate' RETURNING 1")]
    [InlineData("WITH s AS (SELECT insumo_id FROM estoque_saldos FOR UPDATE) UPDATE insumos SET ativo = false, versao = versao + 1 FROM s WHERE id = s.insumo_id RETURNING 1")]
    public async Task A_supply_renamed_or_deactivated_meanwhile_makes_the_stock_import_stale_without_a_deadlock(string rival)
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await TomateComSaldoZeradoAsync(client, tokens);
        const string planilha = CabecalhoDoEstoque + "\r\n"
            + "insumo;Farinha de trigo;Mercearia;g;;;;;;;;\r\n"
            + "saldo;Tomate;;;;;;;;40;;32,00\r\n";

        var resposta = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
            api.Services,
            _appConnection,
            new OrganizationContext(OrgA, UnitA),
            rival,
            () => ImportarAsync(client, tokens.Dono, planilha));

        Assert.Equal((HttpStatusCode.Conflict, "estoque-desatualizado"), resposta);
        Assert.Equal(0L, await ContarAsync("estoque_movimentos"));
        Assert.Equal(1L, await ContarAsync("insumos"));
    }

    /// <summary>F4-0268: a manual entry of 7 is written after the import read the stock and before it got the balance. The opening balance of 40 used to be added to it (47).</summary>
    [Fact]
    public async Task An_entry_written_after_the_plan_refuses_the_opening_balance_instead_of_adding_to_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var tomate = await TomateComSaldoZeradoAsync(client, tokens);
        Task<HttpStatusCode>? entrada = null;
        Task<(HttpStatusCode Status, string? Codigo)>? importacao = null;
        await api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(new OrganizationContext(OrgA, UnitA), async ct =>
        {
            Assert.Equal(1, await IntercalacaoDeTravas.ExecutarAsync(TenantUnitOfWork.Require(OrgA), "SELECT 1 FROM estoque_saldos FOR UPDATE"));
            using (ExecutionContext.SuppressFlow())
            {
                entrada = Task.Run(() => IntercalacaoDeTravas.StatusAsync(SendAsync(client, HttpMethod.Post, $"{Rota}/{tomate}/entradas", tokens.Estoquista, new { quantidade = 7m, motivo = "Feira", chave = Guid.NewGuid() })), ct);
            }

            // The entry is first in the queue of the balance; the import has read the stock when it blocks behind it.
            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 1);
            using (ExecutionContext.SuppressFlow())
            {
                importacao = Task.Run(() => ImportarAsync(client, tokens.Dono, CabecalhoDoEstoque + "\r\nsaldo;Tomate;;;;;;;;40;;32,00\r\n"), ct);
            }

            await IntercalacaoDeTravas.EsperarBloqueadosAsync(_appConnection, 2);
        });

        Assert.Equal(HttpStatusCode.Created, await entrada!);
        Assert.Equal((HttpStatusCode.Conflict, "estoque-desatualizado"), await importacao!);
        Assert.Equal(7m, Assert.Single(await ListAsync(client, tokens.Dono)).Saldo!.Quantidade);
        Assert.Equal(1L, await ContarAsync("estoque_movimentos"));
    }

    private async Task<Guid> TomateComSaldoZeradoAsync(HttpClient client, Tokens tokens)
    {
        var tomate = await CreateAsync(client, tokens.Estoquista, new { nome = "Tomate", categoria = "Hortifruti", unidadeBase = "un", controlaEstoque = true });
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO estoque_saldos (organizacao_id, unidade_id, insumo_id) VALUES (@o, @u, @i)", ("o", OrgA), ("u", UnitA), ("i", tomate.Id)));
        return tomate.Id;
    }

    private static async Task<(HttpStatusCode Status, string? Codigo)> ImportarAsync(HttpClient client, string token, string planilha)
    {
        using var resposta = await SendAsync(client, HttpMethod.Post, ImportacaoRota, token, Arquivo(planilha));
        return (resposta.StatusCode, resposta.StatusCode == HttpStatusCode.Conflict ? (await resposta.Content.ReadFromJsonAsync<Erro>())!.Codigo : null);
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
