using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Estoque.Application;

namespace Flow4Tech.Tests;

/// <summary>F4-0207: transfer of an item between units through the real routes (same fixture as the items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Destinos = "/estoque/transferencias/destinos";
    private static readonly Guid Filial = Guid.Parse("0197f000-0000-7000-8000-0000000000a2");
    private static readonly Guid SemVinculo = Guid.Parse("0197f000-0000-7000-8000-0000000000a3");

    [Fact]
    public async Task A_transfer_takes_from_this_unit_and_gives_the_other_the_same_cost_once_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await OutrasUnidadesAsync();
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);
        Assert.Equal([new Destino(Filial, "Filial")], await DestinosAsync(client, tokens.Estoquista));

        var pedido = Transferencia(Filial, 4m, observacao: "Faltou lá");
        await TransferirAsync(client, tokens.Estoquista, limao, pedido);
        await TransferirAsync(client, tokens.Estoquista, limao, pedido);

        Assert.Equal([(UnitA, 6m, 600L), (Filial, 4m, 400L)], await SaldosDasUnidadesAsync(limao));
        var movimentos = await QueryAsync(
            $"SELECT tipo, quantidade, valor_centavos, motivo, origem_id FROM estoque_movimentos WHERE origem_tipo = 'transferencia' AND insumo_id = '{limao:D}' ORDER BY quantidade",
            r => (Tipo: r.GetString(0), Quantidade: r.GetDecimal(1), Valor: r.GetInt64(2), Motivo: r.GetString(3), OrigemId: r.GetGuid(4)));
        Assert.Equal(
            [("transferencia-saida", -4m, -400L, "Transferência para Filial: Faltou lá"), ("transferencia-entrada", 4m, 400L, "Transferência de Centro: Faltou lá")],
            movimentos.Select(m => (m.Tipo, m.Quantidade, m.Valor, m.Motivo)));
        Assert.Equal(movimentos[0].OrigemId, movimentos[1].OrigemId);
        Assert.Single(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'estoque:transferir' AND resultado = 'sucesso'", r => r.GetInt32(0)));

        // The same key for something else.
        await AssertErrorAsync(client, HttpMethod.Post, Transferencias(limao), tokens.Estoquista, pedido with { Quantidade = 1m }, HttpStatusCode.Conflict, "chave-reutilizada");
    }

    [Fact]
    public async Task A_transfer_refuses_what_makes_no_sense_and_follows_the_negative_stock_rule_of_this_unit()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await OutrasUnidadesAsync();
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);

        foreach (var corpo in new[]
        {
            Transferencia(UnitA, 1m),
            Transferencia(Filial, 0m),
            Transferencia(Filial, 1m, medida: "kg"),
            Transferencia(Filial, 1m, observacao: new string('x', 121)),
            Transferencia(Filial, 1m) with { Chave = Guid.Empty },
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Transferencias(limao), tokens.Estoquista, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            "INSERT INTO configuracoes_versoes (id, organizacao_id, unidade_id, chave, versao, valor, travado, vigente_a_partir_de, criado_em, criado_por) VALUES (gen_random_uuid(), @o, @u, @c, 1, 'true', false, now() - interval '1 day', now() - interval '1 day', @d)",
            ("o", OrgA),
            ("u", UnitA),
            ("c", ReservaSettings.BloquearSemEstoque.Key),
            ("d", DonoA)));
        await AssertErrorAsync(client, HttpMethod.Post, Transferencias(limao), tokens.Estoquista, Transferencia(Filial, 11m), HttpStatusCode.Conflict, "saldo-insuficiente");
        // Nothing moved; locking the pair left the destination an empty balance.
        Assert.Equal([(UnitA, 10m, 1000L), (Filial, 0m, 0L)], await SaldosDasUnidadesAsync(limao));
        await TransferirAsync(client, tokens.Estoquista, limao, Transferencia(Filial, 10m));
        Assert.Equal([(UnitA, 0m, 0L), (Filial, 10m, 1000L)], await SaldosDasUnidadesAsync(limao));
    }

    [Fact]
    public async Task Transfers_need_session_permission_and_a_unit_of_the_caller_in_the_same_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        await OutrasUnidadesAsync();
        var limao = await ComSaldoAsync(client, tokens, "Limão", 10m, 1000);

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[] { (HttpMethod.Get, Destinos, null), (HttpMethod.Post, Transferencias(limao), Transferencia(Filial, 1m)) })
        {
            using var anonimo = await SendAsync(client, method, path, null, body);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, method, path, tokens.Garcom, body);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
        }

        // Another organization's unit, and a unit of this one the caller is not linked to.
        foreach (var destino in new[] { UnitB, SemVinculo })
        {
            using var response = await SendAsync(client, HttpMethod.Post, Transferencias(limao), tokens.Estoquista, Transferencia(destino, 1m));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // Another organization does not see the item.
        using var outra = await SendAsync(client, HttpMethod.Post, Transferencias(limao), tokens.DonoB, Transferencia(Filial, 1m));
        Assert.Equal(HttpStatusCode.Forbidden, outra.StatusCode);
        Assert.Empty(await DestinosAsync(client, tokens.DonoB));
        Assert.Equal([(UnitA, 10m, 1000L)], await SaldosDasUnidadesAsync(limao));
        Assert.Equal(2, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE resultado = 'negado' AND objeto_tipo = 'unidade'", r => r.GetInt32(0))).Count);
    }

    private sealed record PedidoDeEnvio(Guid UnidadeDestinoId, decimal Quantidade, Guid Chave, string? Medida = null, string? Observacao = null);

    private sealed record Destino(Guid Id, string Nome);

    private static PedidoDeEnvio Transferencia(Guid destino, decimal quantidade, string? medida = null, string? observacao = null) => new(destino, quantidade, Guid.NewGuid(), medida, observacao);

    private static string Transferencias(Guid insumo) => string.Create(CultureInfo.InvariantCulture, $"{Rota}/{insumo}/transferencias");

    private async Task OutrasUnidadesAsync() => await AsOwnerAsync(OrgA, UnitA, async tx =>
    {
        await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial'), (@s, @o, 'Depósito')", ("u", Filial), ("s", SemVinculo), ("o", OrgA));
        await Exec(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @d, @n), (@o, @e, @n)", ("o", OrgA), ("d", DonoA), ("e", Estoquista), ("n", Filial));
    });

    private Task<List<(Guid, decimal, long)>> SaldosDasUnidadesAsync(Guid insumo) =>
        QueryAsync($"SELECT unidade_id, quantidade, valor_centavos FROM estoque_saldos WHERE insumo_id = '{insumo:D}' ORDER BY unidade_id", r => (r.GetGuid(0), r.GetDecimal(1), r.GetInt64(2)));

    private static async Task TransferirAsync(HttpClient client, string token, Guid insumo, PedidoDeEnvio pedido)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Transferencias(insumo), token, pedido);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<List<Destino>> DestinosAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Destinos, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<Destino>>())!;
    }
}
