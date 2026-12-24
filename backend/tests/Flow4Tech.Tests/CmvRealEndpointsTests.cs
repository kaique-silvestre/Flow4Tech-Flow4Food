using System.Net;

namespace Flow4Tech.Tests;

/// <summary>F4-0309: the CMV theoretical x real through the real authenticated route (real PostgreSQL, real outbox, real approved counts).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string CmvRealRota = "/relatorios/cmv-teorico-x-real";

    private sealed record CmvRealInsumo(Guid InsumoId, string Nome, string Categoria, bool SemContagem, decimal? SaldoInicialQuantidade, decimal? TeoricoQuantidade, long? TeoricoCentavos, decimal? RealQuantidade, long? RealCentavos, decimal? PerdasQuantidade, long? PerdasCentavos, decimal? NaoExplicadaQuantidade, long? NaoExplicadaCentavos);

    private sealed record CmvRealCategoria(string Categoria, int Insumos, long TeoricoCentavos, long RealCentavos, long PerdasCentavos, long NaoExplicadaCentavos);

    private sealed record CmvRealLido(long TeoricoCentavos, long RealCentavos, long PerdasCentavos, long NaoExplicadaCentavos, List<CmvRealCategoria> Categorias, List<CmvRealInsumo> Insumos);

    private static async Task<Guid> ContagemAprovadaAsync(HttpClient client, Tokens t, params (Guid Insumo, decimal Quantidade)[] linhas)
    {
        var id = await AbrirAsync(client, t.Estoquista);
        foreach (var (insumo, quantidade) in linhas)
        {
            await ContarAsync(client, t.Estoquista, id, insumo, quantidade);
        }

        await FazerAsync(client, t.Estoquista, $"{Contagens}/{id}/enviar", new { });
        await FazerAsync(client, t.Dono, $"{Contagens}/{id}/aprovar", new { motivo = "Conferido" });
        return id;
    }

    [Fact]
    public async Task The_cmv_between_two_counts_gives_the_exact_difference_and_a_registered_loss_is_not_unexplained()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        var sal = await InsumoComSaldoAsync(client, t.Dono, "Sal", 10m, 100);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });

        // Initial count: cheese 1000 g (5 cents the gram); the salt is counted only here.
        var inicial = await ContagemAprovadaAsync(client, t, (queijo, 1000m), (sal, 10m));
        await Task.Delay(50);

        // 500 g bought, 2 pizzas sold plus 1 courtesy (300 g), 200 g lost.
        await EntrarAsync(client, t.Estoquista, queijo, new { quantidade = 500m, valorTotalCentavos = 2500, motivo = "Compra", chave = Guid.NewGuid() });
        var (comanda, _, cortesia) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/itens/{cortesia}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = await VersaoAsync(client, t.Dono, comanda) });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        _ = await BaixarAsync(client, t.Estoquista, Perdas, new { insumoId = queijo, quantidade = 200m, motivo = "Vencimento", chave = Guid.NewGuid() });
        await Task.Delay(50);

        // Final count: 700 g of cheese (the ledger says 1000).
        var final = await ContagemAprovadaAsync(client, t, (queijo, 700m));

        var lido = await RcmAsync<CmvRealLido>(client, t.Dono, $"{CmvRealRota}?contagemInicialId={inicial}&contagemFinalId={final}");
        var q = lido.Insumos.Single(i => i.InsumoId == queijo);
        Assert.Equal((false, 300m, 1500L, 800m, 4000L, 200m, 1000L, 300m, 1500L), (q.SemContagem, q.TeoricoQuantidade, q.TeoricoCentavos, q.RealQuantidade, q.RealCentavos, q.PerdasQuantidade, q.PerdasCentavos, q.NaoExplicadaQuantidade, q.NaoExplicadaCentavos));

        // The salt has no count at the end: shown as "sem contagem", with no number.
        var s = lido.Insumos.Single(i => i.InsumoId == sal);
        Assert.Equal((true, null, null), (s.SemContagem, s.RealQuantidade, s.NaoExplicadaCentavos));
        var categoria = Assert.Single(lido.Categorias);
        Assert.Equal(("X", 1, 1500L, 4000L, 1000L, 1500L), (categoria.Categoria, categoria.Insumos, categoria.TeoricoCentavos, categoria.RealCentavos, categoria.PerdasCentavos, categoria.NaoExplicadaCentavos));
        Assert.Equal((1500L, 4000L, 1000L, 1500L), (lido.TeoricoCentavos, lido.RealCentavos, lido.PerdasCentavos, lido.NaoExplicadaCentavos));

        // Without the final count the end is today's balance (700 after the adjustment), so the figures are the same.
        var hoje = await RcmAsync<CmvRealLido>(client, t.Dono, $"{CmvRealRota}?contagemInicialId={inicial}");
        Assert.Equal(1500L, hoje.Insumos.Single(i => i.InsumoId == queijo).NaoExplicadaCentavos);

        // Denied without the cost permission, 401 without a session, 400 for a missing or foreign or backwards count; another organization cannot read the counts.
        using (var negado = await SendAsync(client, HttpMethod.Get, $"{CmvRealRota}?contagemInicialId={inicial}", await LeitorDeRelatoriosAsync(api)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Get, $"{CmvRealRota}?contagemInicialId={inicial}", null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        foreach (var query in (string[])["", $"?contagemInicialId={Guid.NewGuid()}", $"?contagemInicialId={final}&contagemFinalId={inicial}"])
        {
            using var invalida = await SendAsync(client, HttpMethod.Get, CmvRealRota + query, t.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        using var outra = await SendAsync(client, HttpMethod.Get, $"{CmvRealRota}?contagemInicialId={inicial}", t.DonoB);
        Assert.Equal(HttpStatusCode.BadRequest, outra.StatusCode);
    }
}
