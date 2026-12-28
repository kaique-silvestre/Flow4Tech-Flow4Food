using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0361: the money side of an event through the real authenticated routes against PostgreSQL: plain event, series with a date of its own, split and conversion of a series, what the event needs to carry
/// money, stale versions, permissions, another unit and another organization, and that no common read of the calendar ever carries a value.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record FinCusto(Guid Id, string Descricao, long? PrevistoCentavos, long? RealCentavos);

    private sealed record FinBody(Guid ItemId, DateOnly? Data, bool Recorrente, string? Motivo, string Origem, string? Tipo, string? Atracao, List<FinCusto> Custos, long? CouvertCentavos, Guid? ProdutoId, string? ProdutoNome, long? ConsumacaoMinimaCentavos, long PrevistoCentavos, long? RealCentavos, int Versao, List<string> TiposUsados, List<string> AtracoesUsadas);

    private static readonly object FinSemanal = new { frequencia = "semanal", intervalo = 1 };

    private static string FinRota(Guid id, DateOnly? data = null) => $"/calendario/itens/{id:D}/financeiro" + (data is { } d ? $"?data={d:yyyy-MM-dd}" : "");

    private static async Task<FinBody> FinLerAsync(HttpClient client, string token, Guid id, DateOnly? data = null)
    {
        using var response = await SendAsync(client, HttpMethod.Get, FinRota(id, data), token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FinBody>())!;
    }

    private static async Task<FinBody> FinSalvarAsync(HttpClient client, string token, Guid id, object corpo)
    {
        using var response = await SendAsync(client, HttpMethod.Put, FinRota(id), token, corpo);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FinBody>())!;
    }

    private static async Task FinAlterarItemAsync(HttpClient client, string token, Guid id, object corpo)
    {
        using var response = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{id:D}", token, corpo);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static object[] FinCache(long previsto, long? real = null, Guid? id = null) => [new { custoId = id, descricao = "Cachê", previstoCentavos = previsto, realCentavos = real }];

    [Fact]
    public async Task The_money_of_an_event_is_saved_edited_audited_and_never_leaves_through_the_common_reads()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var couvert = await CreateProductAsync(client, t.Dono, "COUVERT", "Couvert artístico", 1_500);
        var show = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Show", data = IcalDia, horaInicio = "20:00", horaFim = "23:00", lembreteMinutos = 10_080 });

        var vazio = await FinLerAsync(client, t.Dono, show.Id);
        Assert.Equal(("nenhuma", null, 0, 0L, null), (vazio.Origem, vazio.Motivo, vazio.Versao, vazio.PrevistoCentavos, vazio.RealCentavos));

        var salvo = await FinSalvarAsync(client, t.Dono, show.Id, new
        {
            tipo = " Pagode ",
            atracao = "Grupo Segredo",
            custos = new object[] { new { descricao = "Cachê", previstoCentavos = 80_077 }, new { descricao = "Som", previstoCentavos = 20_000 } },
            couvertCentavos = 1_500,
            produtoId = couvert.Id,
            consumacaoMinimaCentavos = 5_000,
        });
        Assert.Equal(("evento", "Pagode", "Grupo Segredo", 1_500L, couvert.Id, "Couvert artístico", 5_000L, 100_077L, null, 1), (salvo.Origem, salvo.Tipo, salvo.Atracao, salvo.CouvertCentavos, salvo.ProdutoId, salvo.ProdutoNome, salvo.ConsumacaoMinimaCentavos, salvo.PrevistoCentavos, salvo.RealCentavos, salvo.Versao));
        Assert.Equal(["Pagode"], salvo.TiposUsados);
        Assert.Equal(["Grupo Segredo"], salvo.AtracoesUsadas);

        // The real cost comes later; the cost keeps its identity.
        var cache = salvo.Custos[0].Id;
        var depois = await FinSalvarAsync(client, t.Dono, show.Id, new { tipo = "Pagode", custos = FinCache(80_077, 90_000, cache), versao = 1 });
        Assert.Equal((cache, 90_000L, 2), (Assert.Single(depois.Custos).Id, depois.RealCentavos, depois.Versao));
        Assert.Null(depois.CouvertCentavos);
        await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), t.Dono, new { tipo = "Jogo", versao = 1 }, HttpStatusCode.Conflict, "versao-desatualizada");
        await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), t.Dono, new { tipo = "Jogo" }, HttpStatusCode.Conflict, "versao-desatualizada");
        Assert.Equal(2, await CountAsync($"auditoria_registros WHERE acao = 'evento:alterar-financeiro' AND objeto_id = '{show.Id:D}'"));

        foreach (var corpo in new object[]
        {
            new { custos = FinCache(-1), versao = 2 },
            new { custos = FinCache(1, id: Guid.NewGuid()), versao = 2 },
            new { custos = new[] { new { descricao = "Som" } }, versao = 2 },
            new { tipo = new string('x', 41), versao = 2 },
            new { couvertCentavos = -1, versao = 2 },
            new { produtoId = Guid.NewGuid(), versao = 2 },
            new { data = IcalDia, versao = 0 },
        })
        {
            await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), t.Dono, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        // The list, the item, the reminders and the public feed: no act, no value, not even the names of the fields.
        var feed = await IcalGerarAsync(client, t.Dono);
        foreach (var (metodo, caminho, token) in new[]
        {
            (HttpMethod.Get, $"/calendario?de={IcalDia:yyyy-MM-dd}&ate={IcalDia:yyyy-MM-dd}", t.Dono),
            (HttpMethod.Get, $"/calendario/itens/{show.Id:D}", t.Dono),
            (HttpMethod.Post, "/calendario/lembretes/receber", t.Dono),
            (HttpMethod.Get, feed.Caminho, (string?)null),
        })
        {
            using var response = await SendAsync(client, metodo, caminho, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var texto = await response.Content.ReadAsStringAsync();
            Assert.Contains("Show", texto, StringComparison.Ordinal);
            foreach (var segredo in new[] { "80077", "90000", "Segredo", "couvert", "custo", "Cach", "financeiro" })
            {
                Assert.DoesNotContain(segredo, texto, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task A_date_changes_alone_and_the_series_changes_without_erasing_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var serie = await CalItemAsync(client, t.Dono, CalEvento("Pagode", CalSegunda, FinSemanal));
        var (segunda, outra) = (CalSegunda.AddDays(7), CalSegunda.AddDays(14));

        var padrao = await FinSalvarAsync(client, t.Dono, serie.Id, new { tipo = "Pagode", custos = FinCache(50_000) });
        var cache = padrao.Custos[0].Id;
        var herdada = await FinLerAsync(client, t.Dono, serie.Id, segunda);
        Assert.Equal(("serie", 50_000L, 0, cache), (herdada.Origem, herdada.PrevistoCentavos, herdada.Versao, herdada.Custos[0].Id));

        var propria = await FinSalvarAsync(client, t.Dono, serie.Id, new { data = segunda, tipo = "Pagode", custos = FinCache(70_000, 75_000, cache) });
        Assert.Equal(("data", 70_000L, 75_000L, 1, cache), (propria.Origem, propria.PrevistoCentavos, propria.RealCentavos, propria.Versao, propria.Custos[0].Id));
        Assert.Equal(50_000L, (await FinLerAsync(client, t.Dono, serie.Id)).PrevistoCentavos);
        Assert.Equal(50_000L, (await FinLerAsync(client, t.Dono, serie.Id, outra)).PrevistoCentavos);

        await FinSalvarAsync(client, t.Dono, serie.Id, new { tipo = "Pagode", custos = FinCache(60_000, id: cache), versao = 1 });
        Assert.Equal(70_000L, (await FinLerAsync(client, t.Dono, serie.Id, segunda)).PrevistoCentavos);
        Assert.Equal(60_000L, (await FinLerAsync(client, t.Dono, serie.Id, outra)).PrevistoCentavos);

        // What was really spent has no place in the default, and a date must be one the series has.
        await ExpectAsync(client, HttpMethod.Put, FinRota(serie.Id), t.Dono, new { custos = FinCache(1, 1), versao = 2 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Get, FinRota(serie.Id, segunda.AddDays(1)), t.Dono, null, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Delete, $"/calendario/itens/{serie.Id:D}?escopo=esta&dataOcorrencia={outra:yyyy-MM-dd}", t.Dono, null, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Get, FinRota(serie.Id, outra), t.Dono, null, HttpStatusCode.BadRequest, "invalido");

        // Moving the date in the calendar keeps its values; giving them back returns to the series.
        await FinAlterarItemAsync(client, t.Dono, serie.Id, new { item = CalEvento("Pagode", segunda.AddDays(1), FinSemanal), escopo = "esta", dataOcorrencia = segunda, versao = 1 });
        Assert.Equal(70_000L, (await FinLerAsync(client, t.Dono, serie.Id, segunda)).PrevistoCentavos);
        await ExpectAsync(client, HttpMethod.Delete, FinRota(serie.Id, segunda) + "&versao=9", t.Dono, null, HttpStatusCode.Conflict, "versao-desatualizada");
        await ExpectAsync(client, HttpMethod.Delete, FinRota(serie.Id, segunda) + "&versao=1", t.Dono, null, HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Delete, FinRota(serie.Id, segunda) + "&versao=1", t.Dono, null, HttpStatusCode.NotFound, "nao-encontrado");
        var devolvida = await FinLerAsync(client, t.Dono, serie.Id, segunda);
        Assert.Equal(("serie", 60_000L), (devolvida.Origem, devolvida.PrevistoCentavos));
        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao = 'evento:remover-financeiro-da-data'"));
    }

    [Fact]
    public async Task Splitting_or_converting_a_series_carries_the_values_to_the_dates_that_remain()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var serie = await CalItemAsync(client, t.Dono, CalEvento("Pagode", CalSegunda, FinSemanal));
        var (s1, s2, s3) = (CalSegunda, CalSegunda.AddDays(14), CalSegunda.AddDays(21));
        await FinSalvarAsync(client, t.Dono, serie.Id, new { custos = FinCache(50_000) });
        foreach (var (dia, valor) in new[] { (s1, 10_000), (s2, 20_000), (s3, 30_000) })
        {
            await FinSalvarAsync(client, t.Dono, serie.Id, new { data = dia, custos = FinCache(valor) });
        }

        // This and the following: the past stays in the old series, the rest goes to the new one with the default.
        using var divisao = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{serie.Id:D}", t.Dono, new { item = CalEvento("Pagode novo", s2, FinSemanal), escopo = "esta-e-seguintes", dataOcorrencia = s2, versao = 1 });
        Assert.Equal(HttpStatusCode.OK, divisao.StatusCode);
        var nova = (await divisao.Content.ReadFromJsonAsync<CalItemBody>())!.Id;
        Assert.NotEqual(serie.Id, nova);
        Assert.Equal(10_000L, (await FinLerAsync(client, t.Dono, serie.Id, s1)).PrevistoCentavos);
        Assert.Equal(50_000L, (await FinLerAsync(client, t.Dono, serie.Id)).PrevistoCentavos);
        Assert.Equal(20_000L, (await FinLerAsync(client, t.Dono, nova, s2)).PrevistoCentavos);
        Assert.Equal(30_000L, (await FinLerAsync(client, t.Dono, nova, s3)).PrevistoCentavos);
        Assert.Equal(("serie", 50_000L), (await FinLerAsync(client, t.Dono, nova, s3.AddDays(7))) is var f ? (f.Origem, f.PrevistoCentavos) : default);

        // Moved to Tuesday from s3 on: the values of the first date go with it.
        using var movida = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{nova:D}", t.Dono, new { item = CalEvento("Terça", s3.AddDays(1), FinSemanal), escopo = "esta-e-seguintes", dataOcorrencia = s3, versao = 1 });
        var terca = (await movida.Content.ReadFromJsonAsync<CalItemBody>())!.Id;
        Assert.Equal(("data", 30_000L), (await FinLerAsync(client, t.Dono, terca, s3.AddDays(1))) is var g ? (g.Origem, g.PrevistoCentavos) : default);

        // It stops repeating: the values of the one date left win over the default.
        await FinAlterarItemAsync(client, t.Dono, terca, new { item = CalEvento("Só uma", s3.AddDays(1)), versao = 1 });
        var unica = await FinLerAsync(client, t.Dono, terca);
        Assert.Equal(("evento", 30_000L), (unica.Origem, unica.PrevistoCentavos));

        // It repeats again: what was really spent stays on its date, the plan becomes the default.
        await FinSalvarAsync(client, t.Dono, terca, new { custos = FinCache(30_000, 33_000, unica.Custos[0].Id), versao = unica.Versao });
        await FinAlterarItemAsync(client, t.Dono, terca, new { item = CalEvento("Volta", s3.AddDays(1), FinSemanal), versao = 2 });
        var primeira = await FinLerAsync(client, t.Dono, terca, s3.AddDays(1));
        Assert.Equal(("data", 33_000L), (primeira.Origem, primeira.RealCentavos));
        var seguinte = await FinLerAsync(client, t.Dono, terca, s3.AddDays(8));
        Assert.Equal(("serie", 30_000L, null), (seguinte.Origem, seguinte.PrevistoCentavos, seguinte.RealCentavos));
    }

    [Fact]
    public async Task The_event_says_what_is_missing_and_keeps_what_it_had()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var tarefa = await CalItemAsync(client, t.Dono, CalTarefa("Contar gelo", CalSegunda, []));
        var semFim = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Sem fim", data = CalSegunda, horaInicio = "20:00" });
        var daCasa = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Da casa toda", data = CalSegunda, horaInicio = "20:00", horaFim = "22:00", daOrganizacao = true });
        foreach (var (item, motivo) in new[] { (tarefa, "nao-e-evento"), (semFim, "sem-horario"), (daCasa, "sem-unidade") })
        {
            var lido = await FinLerAsync(client, t.Dono, item.Id);
            Assert.Equal((motivo, "nenhuma"), (lido.Motivo, lido.Origem));
            await ExpectAsync(client, HttpMethod.Put, FinRota(item.Id), t.Dono, new { tipo = "Jogo" }, HttpStatusCode.Conflict, motivo);
        }

        // An event that loses its hours hides the values without losing them; an event of another unit shows none.
        var show = await CalItemAsync(client, t.Dono, CalEvento("Show", CalSegunda));
        await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(80_000) });
        await FinAlterarItemAsync(client, t.Dono, show.Id, new { item = new { tipo = "evento", titulo = "Show", data = CalSegunda, diaInteiro = true }, versao = 1 });
        Assert.Equal(("sem-horario", 0), (await FinLerAsync(client, t.Dono, show.Id)) is var s ? (s.Motivo, s.Custos.Count) : default);
        await FinAlterarItemAsync(client, t.Dono, show.Id, new { item = CalEvento("Show", CalSegunda), versao = 2 });
        Assert.Equal(80_000L, (await FinLerAsync(client, t.Dono, show.Id)).PrevistoCentavos);
        await ExecOwnerAsync(OrgA, $"UPDATE calendario_itens SET unidade_id = '{UnitA2:D}' WHERE id = '{show.Id:D}'");
        Assert.Equal(("outra-unidade", 0), (await FinLerAsync(client, t.Dono, show.Id)) is var o ? (o.Motivo, o.Custos.Count) : default);
    }

    [Fact]
    public async Task Only_who_holds_each_right_reads_or_writes_and_another_organization_finds_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var show = await CalItemAsync(client, t.Dono, CalEvento("Show", CalSegunda));
        await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(80_000) });
        var pessoal = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Meu", data = CalSegunda, horaInicio = "20:00", horaFim = "22:00", visibilidade = "pessoal" });

        // Who manages the whole calendar still has no right to the money.
        var (gestor, funcionario) = await CalPerfisAsync(api);
        foreach (var token in new[] { gestor, funcionario })
        {
            Assert.Equal("Show", (await CalObterAsync(client, token, show.Id)).Titulo);
            await ExpectAsync(client, HttpMethod.Get, FinRota(show.Id), token, null, HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), token, new { versao = 1 }, HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Delete, FinRota(show.Id, CalSegunda) + "&versao=1", token, null, HttpStatusCode.Forbidden);
        }

        await ExpectAsync(client, HttpMethod.Get, FinRota(show.Id), null, null, HttpStatusCode.Unauthorized);

        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var leitor = await perfis.CriarAsync(dono, "Leitor do resultado", [new RegraDeAcesso(RuleEffect.Allow, "calendario:ver"), new RegraDeAcesso(RuleEffect.Allow, "evento:ver-resultado")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom2, leitor.Id!.Value));
        var le = await MintAsync(api, Garcom2, OrgA);
        Assert.Equal(80_000L, (await FinLerAsync(client, le, show.Id)).PrevistoCentavos);
        await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), le, new { versao = 1 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, FinRota(pessoal.Id), le, null, HttpStatusCode.NotFound, "nao-encontrado");

        await ExpectAsync(client, HttpMethod.Get, FinRota(show.Id), t.DonoB, null, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Put, FinRota(show.Id), t.DonoB, new { tipo = "Jogo", versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao LIKE 'evento:%'"));
    }

    [Fact]
    public async Task Two_people_saving_at_once_leave_one_version()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var show = await CalItemAsync(client, t.Dono, CalEvento("Show", CalSegunda));
        var respostas = await Task.WhenAll(Enumerable.Range(1, 5).Select(async i =>
        {
            using var r = await SendAsync(client, HttpMethod.Put, FinRota(show.Id), t.Dono, new { custos = FinCache(i * 100) });
            return r.StatusCode;
        }));
        Assert.Equal(1, respostas.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(4, respostas.Count(s => s == HttpStatusCode.Conflict));
        Assert.Equal(1, (await FinLerAsync(client, t.Dono, show.Id)).Versao);
    }
}
