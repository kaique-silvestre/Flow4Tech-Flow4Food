using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0362: a cost of an event becomes a bill to pay through the real authenticated routes over PostgreSQL: one bill per cost and date however many touches, both permissions, the situation of Financeiro on the
/// screen, a cancelled bill that frees the cost, the amount once in the DRE, and the bill that follows its date when the series changes.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private static readonly DateOnly CecVence = new(2030, 1, 10);

    private sealed record CecConta(Guid Id, string Situacao, long ValorCentavos, long PagoCentavos, DateOnly VenceEm);

    private sealed record CecCusto(Guid Id, string Descricao, bool ContaGerada, CecConta? Conta);

    private sealed record CecBody(string Origem, List<CecCusto> Custos, int Versao);

    private sealed record CecCategoria(Guid Id, string Nome);

    private sealed record CecDaLista(Guid Id, string Descricao, Guid CategoriaId, long ValorCentavos, DateOnly VenceEm, string Situacao);

    private sealed record CecLista(List<CecDaLista> Contas);

    private sealed record CecPlano(long DespesasCentavos);

    private sealed record CecPeriodo(CecPlano Plano);

    private sealed record CecDre(CecPeriodo Atual);

    private static async Task<T> CecLerAsync<T>(HttpClient client, string token, string rota)
    {
        using var response = await SendAsync(client, HttpMethod.Get, rota, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CecCategoriaAsync(HttpClient client, string token) =>
        (await CecLerAsync<List<CecCategoria>>(client, token, "/financeiro/categorias")).Single(c => c.Nome == "Terceiros").Id;

    private static Task<CecBody> CecVerAsync(HttpClient client, string token, Guid id, DateOnly? data = null) => CecLerAsync<CecBody>(client, token, FinRota(id, data));

    private static async Task<CecBody> CecGerarAsync(HttpClient client, string token, Guid id, object corpo)
    {
        using var response = await SendAsync(client, HttpMethod.Post, FinRota(id) + "/contas", token, corpo);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CecBody>())!;
    }

    private static async Task<List<CecDaLista>> CecContasAsync(HttpClient client, string token) => (await CecLerAsync<CecLista>(client, token, "/financeiro/contas-a-pagar")).Contas;

    private static Task CecCancelarAsync(HttpClient client, string token, Guid conta) =>
        ExpectAsync(client, HttpMethod.Post, $"/financeiro/contas-a-pagar/{conta:D}/cancelamento", token, new { motivo = "Show cancelado" }, HttpStatusCode.OK);

    [Fact]
    public async Task Many_touches_make_one_bill_that_enters_the_dre_once_and_a_cancelled_one_frees_the_cost()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var categoria = await CecCategoriaAsync(client, t.Dono);
        var show = await CalItemAsync(client, t.Dono, CalEvento("Pagode", CalSegunda));
        var cache = (await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(80_000, 90_000) })).Custos[0].Id;
        var corpo = new { custoId = cache, valorCentavos = 90_000, venceEm = CecVence, categoriaId = categoria };

        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => CecGerarAsync(client, t.Dono, show.Id, corpo)));
        var conta = Assert.Single(respostas.Select(r => Assert.Single(r.Custos).Conta!.Id).Distinct());
        var criada = Assert.Single(await CecContasAsync(client, t.Dono));
        Assert.Equal((conta, "Cachê: Pagode (07/01/2030)", categoria, 90_000L, CecVence, "aberta"), (criada.Id, criada.Descricao, criada.CategoriaId, criada.ValorCentavos, criada.VenceEm, criada.Situacao));
        Assert.Equal(1, await CountAsync($"auditoria_registros WHERE acao = 'evento:gerar-conta' AND objeto_id = '{show.Id:D}'"));
        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao = 'conta-pagar:criar'"));
        const string Janeiro = "/relatorios/dre?de=2030-01-01&ate=2030-01-31&regime=competencia";
        Assert.Equal(90_000L, (await CecLerAsync<CecDre>(client, t.Dono, Janeiro)).Atual.Plano.DespesasCentavos);

        // The bill keeps its amount when the event changes, and its cost cannot leave while it stands.
        await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(80_000, 95_000, cache), versao = 1 });
        var depois = Assert.Single((await CecGerarAsync(client, t.Dono, show.Id, corpo)).Custos);
        Assert.Equal((true, conta, 90_000L), (depois.ContaGerada, depois.Conta!.Id, depois.Conta.ValorCentavos));
        await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), t.Dono, new { versao = 2 }, HttpStatusCode.Conflict, "custo-com-conta");

        // Cancelled in Financeiro: the screen says so, the cost is free again and only the new bill counts.
        await CecCancelarAsync(client, t.Dono, conta);
        var cancelada = Assert.Single((await CecVerAsync(client, t.Dono, show.Id)).Custos);
        Assert.Equal((false, "cancelada"), (cancelada.ContaGerada, cancelada.Conta!.Situacao));
        await ExpectAsync(client, HttpMethod.Post, FinRota(show.Id) + "/contas", t.Dono, corpo, HttpStatusCode.Conflict, "versao-desatualizada");
        var outra = Assert.Single((await CecGerarAsync(client, t.Dono, show.Id, new { custoId = cache, valorCentavos = 95_000, venceEm = CecVence, categoriaId = categoria })).Custos).Conta!;
        Assert.NotEqual(conta, outra.Id);
        Assert.Equal(("aberta", 95_000L), (outra.Situacao, outra.ValorCentavos));
        Assert.Equal(95_000L, (await CecLerAsync<CecDre>(client, t.Dono, Janeiro)).Atual.Plano.DespesasCentavos);
        await CecCancelarAsync(client, t.Dono, outra.Id);
        await FinSalvarAsync(client, t.Dono, show.Id, new { versao = 2 });
    }

    [Fact]
    public async Task Each_date_of_a_series_has_its_own_bill_and_the_bill_follows_the_date()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var categoria = await CecCategoriaAsync(client, t.Dono);
        var serie = await CalItemAsync(client, t.Dono, CalEvento("Pagode", CalSegunda, FinSemanal));
        var (s2, s3) = (CalSegunda.AddDays(7), CalSegunda.AddDays(14));
        var cache = (await FinSalvarAsync(client, t.Dono, serie.Id, new { custos = FinCache(50_000) })).Custos[0].Id;
        object Corpo(DateOnly? data) => new { data, custoId = cache, valorCentavos = 50_000, venceEm = CecVence, categoriaId = categoria };

        await ExpectAsync(client, HttpMethod.Post, FinRota(serie.Id) + "/contas", t.Dono, Corpo(null), HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, FinRota(serie.Id) + "/contas", t.Dono, Corpo(s2.AddDays(1)), HttpStatusCode.BadRequest, "invalido");
        var ids = new Dictionary<DateOnly, Guid>();
        foreach (var dia in new[] { CalSegunda, s2, s3 })
        {
            ids[dia] = Assert.Single((await CecGerarAsync(client, t.Dono, serie.Id, Corpo(dia))).Custos).Conta!.Id;
        }

        Assert.Equal(3, ids.Values.Distinct().Count());
        Assert.False(Assert.Single((await CecVerAsync(client, t.Dono, serie.Id, s3.AddDays(7))).Custos).ContaGerada);
        Assert.Null(Assert.Single((await CecVerAsync(client, t.Dono, serie.Id)).Custos).Conta);
        await ExpectAsync(client, HttpMethod.Put, FinRota(serie.Id), t.Dono, new { versao = 1 }, HttpStatusCode.Conflict, "custo-com-conta");

        // The second date moves to Tuesday with the ones after it: its bill goes along, the first stays, the third is now a Monday the new series does not have.
        using var divisao = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{serie.Id:D}", t.Dono, new { item = CalEvento("Terça", s2.AddDays(1), FinSemanal), escopo = "esta-e-seguintes", dataOcorrencia = s2, versao = 1 });
        Assert.Equal(HttpStatusCode.OK, divisao.StatusCode);
        var terca = (await divisao.Content.ReadFromJsonAsync<CalItemBody>())!.Id;
        Assert.Equal(ids[CalSegunda], Assert.Single((await CecVerAsync(client, t.Dono, serie.Id, CalSegunda)).Custos).Conta!.Id);
        Assert.Equal(ids[s2], Assert.Single((await CecVerAsync(client, t.Dono, terca, s2.AddDays(1))).Custos).Conta!.Id);

        // It stops repeating and starts again: still the same bill.
        await FinAlterarItemAsync(client, t.Dono, terca, new { item = CalEvento("Só uma", s2.AddDays(1)), versao = 1 });
        Assert.Equal(ids[s2], Assert.Single((await CecVerAsync(client, t.Dono, terca)).Custos).Conta!.Id);
        await FinAlterarItemAsync(client, t.Dono, terca, new { item = CalEvento("Volta", s2.AddDays(1), FinSemanal), versao = 2 });
        Assert.Equal(ids[s2], Assert.Single((await CecVerAsync(client, t.Dono, terca, s2.AddDays(1))).Custos).Conta!.Id);

        // A cost only this date has: giving the values back to the series would drop it.
        var propria = await FinSalvarAsync(client, t.Dono, serie.Id, new { data = CalSegunda, custos = new object[] { new { custoId = cache, descricao = "Cachê", previstoCentavos = 50_000 }, new { descricao = "Som", previstoCentavos = 7_000 } } });
        var som = await CecGerarAsync(client, t.Dono, serie.Id, new { data = CalSegunda, custoId = propria.Custos[1].Id, valorCentavos = 7_000, venceEm = CecVence, categoriaId = categoria });
        await ExpectAsync(client, HttpMethod.Delete, FinRota(serie.Id, CalSegunda) + "&versao=1", t.Dono, null, HttpStatusCode.Conflict, "custo-com-conta");
        await CecCancelarAsync(client, t.Dono, som.Custos[1].Conta!.Id);
        await ExpectAsync(client, HttpMethod.Delete, FinRota(serie.Id, CalSegunda) + "&versao=1", t.Dono, null, HttpStatusCode.OK);
        Assert.Equal(ids[CalSegunda], Assert.Single((await CecVerAsync(client, t.Dono, serie.Id, CalSegunda)).Custos).Conta!.Id);
    }

    [Fact]
    public async Task Generating_asks_for_both_rights_and_refuses_what_is_not_a_bill()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var categoria = await CecCategoriaAsync(client, t.Dono);
        var show = await CalItemAsync(client, t.Dono, CalEvento("Show", CalSegunda));
        var custos = (await FinSalvarAsync(client, t.Dono, show.Id, new { custos = new object[] { new { descricao = "Cachê", previstoCentavos = 80_000 }, new { descricao = "Permuta", previstoCentavos = 0 } } })).Custos;
        object Corpo(Guid? custo = null, long valor = 80_000, Guid? cat = null) => new { custoId = custo ?? custos[0].Id, valorCentavos = valor, venceEm = CecVence, categoriaId = cat ?? categoria };
        var rota = FinRota(show.Id) + "/contas";

        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        async Task<string> ComAsync(Guid pessoa, string nome, params string[] permissoes)
        {
            var perfil = await perfis.CriarAsync(dono, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
            Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, pessoa, perfil.Id!.Value));
            return await MintAsync(api, pessoa, OrgA);
        }

        // Only the event, then only the bills: neither is enough.
        var soEvento = await ComAsync(Garcom2, "Produtor", "calendario:ver", "evento:ver-resultado", "evento:editar-financeiro");
        await ExpectAsync(client, HttpMethod.Post, rota, soEvento, Corpo(), HttpStatusCode.Forbidden);
        var (_, funcionario) = await CalPerfisAsync(api);
        await ExpectAsync(client, HttpMethod.Post, rota, funcionario, Corpo(), HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, rota, null, Corpo(), HttpStatusCode.Unauthorized);
        await ExpectAsync(client, HttpMethod.Post, rota, t.DonoB, Corpo(), HttpStatusCode.NotFound, "nao-encontrado");

        foreach (var corpo in new[] { Corpo(Guid.NewGuid()), Corpo(custos[1].Id, 0), Corpo(cat: Guid.NewGuid()) })
        {
            await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        await ExpectAsync(client, HttpMethod.Post, rota, t.Dono, Corpo(valor: 1), HttpStatusCode.Conflict, "versao-desatualizada");
        Assert.Empty(await CecContasAsync(client, t.Dono));

        // Who may not see bills learns that this one exists and nothing else of it.
        await CecGerarAsync(client, t.Dono, show.Id, Corpo());
        var visto = (await CecVerAsync(client, soEvento, show.Id)).Custos[0];
        Assert.True(visto.ContaGerada);
        Assert.Null(visto.Conta);
    }
}
