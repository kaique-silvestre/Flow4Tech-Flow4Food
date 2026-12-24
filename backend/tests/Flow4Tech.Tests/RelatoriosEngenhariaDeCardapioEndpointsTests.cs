using System.Net;

namespace Flow4Tech.Tests;

/// <summary>F4-0308: the menu engineering route through the real authenticated stack (real PostgreSQL, RLS, real sessions, outbox worker). The reader holds the sales permission but not <c>relatorio:ver-custos</c>.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string RcmEngenharia = "/relatorios/engenharia-de-cardapio";

    private sealed record EngProduto(string ProdutoNome, long Quantidade, long MargemCentavos, long ParticipacaoPontosBase, string Quadrante);

    private sealed record EngSemFicha(string ProdutoNome, long Quantidade, long ReceitaCentavos);

    private sealed record EngLido(long? MargemMediaUnitariaCentavos, List<EngProduto> Produtos, List<EngSemFicha> SemFicha);

    [Fact]
    public async Task Menu_engineering_puts_the_costed_product_in_the_matrix_and_the_recipeless_one_apart_and_needs_the_cost_permission()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        var (comanda, _, cortesia) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/itens/{cortesia}/cortesia", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda), motivo = "aniversario" });
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 7150, versao = await VersaoAsync(client, t.Dono, comanda) });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        await AguardarAsync(async () => (await RcmAsync<RcmCmvLido>(client, t.Dono, RcmCmv)).Produtos.Count == 2);

        // Pizza: 2 sold for 6000 with the frozen cost 1000 -> in the matrix alone (popular, on the average). Water has no recipe -> apart, no margin.
        var eng = await RcmAsync<EngLido>(client, t.Dono, RcmEngenharia);
        var pizzaNaMatriz = Assert.Single(eng.Produtos);
        Assert.Equal(("Pizza", 2L, 5000L, 10_000L, "estrela"), (pizzaNaMatriz.ProdutoNome, pizzaNaMatriz.Quantidade, pizzaNaMatriz.MargemCentavos, pizzaNaMatriz.ParticipacaoPontosBase, pizzaNaMatriz.Quadrante));
        Assert.Equal(2500L, eng.MargemMediaUnitariaCentavos);
        var semFicha = Assert.Single(eng.SemFicha);
        Assert.Equal(("Água", 1L, 500L), (semFicha.ProdutoNome, semFicha.Quantidade, semFicha.ReceitaCentavos));
        Assert.DoesNotContain("margem", await TextoDoSemFichaAsync(client, t.Dono), StringComparison.OrdinalIgnoreCase);

        // Without the cost permission: 403 with no body, 401 without session; another organization sees nothing.
        var leitor = await LeitorDeRelatoriosAsync(api);
        foreach (var token in (string[])[leitor, t.Garcom, t.Estoquista])
        {
            using var negado = await SendAsync(client, HttpMethod.Get, RcmEngenharia, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Get, RcmEngenharia, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        var outra = await RcmAsync<EngLido>(client, t.DonoB, RcmEngenharia);
        Assert.Empty(outra.Produtos);
        Assert.Empty(outra.SemFicha);

        using var invalida = await SendAsync(client, HttpMethod.Get, RcmEngenharia + "?de=2026-03-10&ate=2026-03-09", t.Dono);
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
    }

    private static async Task<string> TextoDoSemFichaAsync(HttpClient client, string token)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(await TextoAsync(client, token, RcmEngenharia));
        return doc.RootElement.GetProperty("semFicha").GetRawText();
    }
}
