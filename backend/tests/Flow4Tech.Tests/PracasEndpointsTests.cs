using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0324: stations, the ones a unit works with, and where each product is prepared, through the real routes (same fixture as the comandas: real PostgreSQL, application credential with RLS).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record PracaBody(Guid Id, string Nome, int Ordem, bool Ativa, bool NaUnidade, bool Padrao);

    private sealed record DestinoBody(string Modo, Guid? PracaId, string HerdadoModo, Guid? HerdadoPracaId);

    private static async Task<PracaBody> CriarPracaAsync(HttpClient client, string token, string nome) =>
        await BodyAsync<PracaBody>(await SendAsync(client, HttpMethod.Post, "/cozinha/pracas", token, new { nome }), HttpStatusCode.Created);

    private static async Task<List<PracaBody>> PracasAsync(HttpClient client, string token) =>
        await BodyAsync<List<PracaBody>>(await SendAsync(client, HttpMethod.Get, "/cozinha/pracas", token), HttpStatusCode.OK);

    private static async Task<DestinoBody> DestinoAsync(HttpClient client, string token, string alvo, object? definir = null) =>
        await BodyAsync<DestinoBody>(await SendAsync(client, definir is null ? HttpMethod.Get : HttpMethod.Put, $"/cozinha/destinos/{alvo}", token, definir), HttpStatusCode.OK);

    private static async Task RecusadoAsync(HttpClient client, string token, HttpMethod metodo, string rota, object? corpo, HttpStatusCode status, string codigo)
    {
        using var r = await SendAsync(client, metodo, rota, token, corpo);
        Assert.Equal((status, codigo), (r.StatusCode, (await r.Content.ReadFromJsonAsync<Erro>())!.Codigo));
    }

    [Fact]
    public async Task The_first_station_of_a_unit_is_its_default_and_the_default_changes_hands_before_it_can_be_retired()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var cozinha = await CriarPracaAsync(client, t.Dono, " Cozinha ");
        var bar = await CriarPracaAsync(client, t.Dono, "Bar");

        Assert.Equal((("Cozinha", 1, true, true, true), ("Bar", 2, true, true, false)), ((cozinha.Nome, cozinha.Ordem, cozinha.Ativa, cozinha.NaUnidade, cozinha.Padrao), (bar.Nome, bar.Ordem, bar.Ativa, bar.NaUnidade, bar.Padrao)));
        await RecusadoAsync(client, t.Dono, HttpMethod.Post, "/cozinha/pracas", new { nome = "BAR" }, HttpStatusCode.Conflict, "em-uso");
        await RecusadoAsync(client, t.Dono, HttpMethod.Post, "/cozinha/pracas", new { nome = " " }, HttpStatusCode.BadRequest, "invalido");
        await RecusadoAsync(client, t.Dono, HttpMethod.Put, $"/cozinha/pracas/{cozinha.Id:D}", new { nome = "Cozinha", ordem = 1, ativa = false }, HttpStatusCode.Conflict, "praca-padrao");
        await RecusadoAsync(client, t.Dono, HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = new[] { bar.Id }, pracaPadraoId = cozinha.Id }, HttpStatusCode.BadRequest, "invalido");
        await RecusadoAsync(client, t.Dono, HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = new[] { bar.Id }, pracaPadraoId = (Guid?)null }, HttpStatusCode.BadRequest, "invalido");

        using var trocar = await SendAsync(client, HttpMethod.Put, "/cozinha/pracas-da-unidade", t.Dono, new { pracaIds = new[] { cozinha.Id, bar.Id }, pracaPadraoId = bar.Id });
        Assert.Equal(HttpStatusCode.NoContent, trocar.StatusCode);
        using var aposentar = await SendAsync(client, HttpMethod.Put, $"/cozinha/pracas/{cozinha.Id:D}", t.Dono, new { nome = "Cozinha quente", ordem = 5, ativa = false });
        Assert.Equal(HttpStatusCode.OK, aposentar.StatusCode);

        Assert.Equal(
            [("Bar", 2, true, true, true), ("Cozinha quente", 5, false, false, false)],
            (await PracasAsync(client, t.Dono)).Select(p => (p.Nome, p.Ordem, p.Ativa, p.NaUnidade, p.Padrao)).ToArray());
        await RecusadoAsync(client, t.Dono, HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = new[] { cozinha.Id, bar.Id }, pracaPadraoId = bar.Id }, HttpStatusCode.NotFound, "nao-encontrada");
        Assert.Equal(
            ["praca:criar", "praca:criar", "praca:unidade-definir", "praca:alterar"],
            await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao LIKE 'praca:%' AND resultado = 'sucesso' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Equal(
            ("Cozinha", "Bar", "Bar, Cozinha"),
            (await QueryAsync(OrgA, UnitA, "SELECT antes->>'padrao', depois->>'padrao', depois->>'pracas' FROM auditoria_registros WHERE acao = 'praca:unidade-definir'", r => (r.GetString(0), r.GetString(1), r.GetString(2)))).Single());
    }

    [Fact]
    public async Task A_product_follows_its_category_until_it_has_a_destination_of_its_own_and_can_inherit_again()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = await CreateProductAsync(client, t.Dono, "CHOPP", "Chopp", 1000);
        var categoria = (await QueryAsync(OrgA, UnitA, $"SELECT categoria_id FROM produtos WHERE id = '{produto.Id:D}'", r => r.GetGuid(0))).Single();
        var (doProduto, daCategoria) = ($"produtos/{produto.Id:D}", $"categorias/{categoria:D}");

        Assert.Equal(new DestinoBody("herdar", null, "sem-praca", null), await DestinoAsync(client, t.Dono, doProduto));
        var cozinha = await CriarPracaAsync(client, t.Dono, "Cozinha");
        var bar = await CriarPracaAsync(client, t.Dono, "Bar");
        Assert.Equal(new DestinoBody("herdar", null, "praca", cozinha.Id), await DestinoAsync(client, t.Dono, doProduto));

        Assert.Equal(new DestinoBody("praca", bar.Id, "praca", cozinha.Id), await DestinoAsync(client, t.Dono, daCategoria, new { modo = "praca", pracaId = bar.Id }));
        Assert.Equal(new DestinoBody("herdar", null, "praca", bar.Id), await DestinoAsync(client, t.Dono, doProduto));
        Assert.Equal(new DestinoBody("nao-passa", null, "praca", bar.Id), await DestinoAsync(client, t.Dono, doProduto, new { modo = "nao-passa" }));
        Assert.Equal(new DestinoBody("herdar", null, "praca", bar.Id), await DestinoAsync(client, t.Dono, doProduto, new { modo = "herdar" }));
        // The same answer again changes nothing and is not audited twice.
        await DestinoAsync(client, t.Dono, doProduto, new { modo = "herdar" });
        Assert.Equal(
            [("categoria", "herdar", "Bar"), ("produto", "herdar", "nao-passa"), ("produto", "nao-passa", "herdar")],
            await QueryAsync(OrgA, UnitA, "SELECT objeto_tipo, antes->>'destino', depois->>'destino' FROM auditoria_registros WHERE acao = 'praca:destino-definir' ORDER BY sequencia", r => (r.GetString(0), r.GetString(1), r.GetString(2))));

        foreach (var corpo in new object[] { new { modo = "praca" }, new { modo = "herdar", pracaId = bar.Id }, new { modo = "outro" }, new { } })
        {
            await RecusadoAsync(client, t.Dono, HttpMethod.Put, $"/cozinha/destinos/{doProduto}", corpo, HttpStatusCode.BadRequest, "invalido");
        }

        await RecusadoAsync(client, t.Dono, HttpMethod.Put, $"/cozinha/destinos/{doProduto}", new { modo = "praca", pracaId = Guid.CreateVersion7() }, HttpStatusCode.NotFound, "nao-encontrada");
        await RecusadoAsync(client, t.Dono, HttpMethod.Get, $"/cozinha/destinos/produtos/{Guid.CreateVersion7():D}", null, HttpStatusCode.NotFound, "nao-encontrada");
    }

    [Fact]
    public async Task Stations_need_their_permission_and_another_organization_neither_sees_nor_uses_them()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var produto = await CreateProductAsync(client, t.Dono, "CHOPP", "Chopp", 1000);
        var produtoB = await CreateProductAsync(client, t.DonoB, "CHOPP", "Chopp", 1000);
        var cozinha = await CriarPracaAsync(client, t.Dono, "Cozinha");
        var corpoDaPraca = new { nome = "Tomada", ordem = 1, ativa = true };

        foreach (var (metodo, rota, corpo) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, "/cozinha/pracas", null),
            (HttpMethod.Post, "/cozinha/pracas", new { nome = "Bar" }),
            (HttpMethod.Put, $"/cozinha/pracas/{cozinha.Id:D}", corpoDaPraca),
            (HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = Array.Empty<Guid>(), pracaPadraoId = (Guid?)null }),
            (HttpMethod.Get, $"/cozinha/destinos/produtos/{produto.Id:D}", null),
            (HttpMethod.Put, $"/cozinha/destinos/produtos/{produto.Id:D}", new { modo = "nao-passa" }),
        })
        {
            using var semPermissao = await SendAsync(client, metodo, rota, t.Garcom, corpo);
            using var semSessao = await SendAsync(client, metodo, rota, null, corpo);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), (semPermissao.StatusCode, semSessao.StatusCode));
        }

        Assert.Empty(await PracasAsync(client, t.DonoB));
        await RecusadoAsync(client, t.DonoB, HttpMethod.Put, $"/cozinha/pracas/{cozinha.Id:D}", corpoDaPraca, HttpStatusCode.NotFound, "nao-encontrada");
        await RecusadoAsync(client, t.DonoB, HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = new[] { cozinha.Id }, pracaPadraoId = cozinha.Id }, HttpStatusCode.NotFound, "nao-encontrada");
        await RecusadoAsync(client, t.DonoB, HttpMethod.Put, $"/cozinha/destinos/produtos/{produtoB.Id:D}", new { modo = "praca", pracaId = cozinha.Id }, HttpStatusCode.NotFound, "nao-encontrada");
        await RecusadoAsync(client, t.DonoB, HttpMethod.Get, $"/cozinha/destinos/produtos/{produto.Id:D}", null, HttpStatusCode.NotFound, "nao-encontrada");
        // Same name in another organization is another station.
        Assert.True((await CriarPracaAsync(client, t.DonoB, "Cozinha")).Padrao);
        Assert.Equal(["Cozinha"], (await PracasAsync(client, t.Dono)).Select(p => p.Nome));
    }
}
