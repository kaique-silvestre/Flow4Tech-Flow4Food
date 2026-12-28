using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0364: how much more the event brought than an ordinary night, how much it has to sell, and the ranking, through the real authenticated routes against PostgreSQL. The event is on Saturday 2026-03-28 from
/// 20:00 to 02:00 in São Paulo (23:00 to 05:00 UTC).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private const string Ranking = "/relatorios/eventos";

    private static readonly DateOnly CmpDia = new(2026, 3, 28);

    private sealed record CmpComparacao(List<DateOnly> Datas, long VendasMediaCentavos, long? VendasAMaisCentavos, long? ResultadoAMaisCentavos);

    private sealed record CmpBody(string? Estado, long? ResultadoCentavos, CmpComparacao? Comparacao, long? EmpateCentavos, bool EmpateFaltaCusto);

    private sealed record RankLinha(string? Nome, int Eventos, int NaMesmaHora, long VendasCentavos, long CustoDoVendidoCentavos, long CustosCentavos, long ResultadoCentavos, long VendasMediaCentavos, long ResultadoMedioCentavos);

    private sealed record RankEvento(Guid ItemId, DateOnly Dia, string Titulo, string? Tipo, string? Atracao, bool NaMesmaHora, long VendasCentavos, long ResultadoCentavos, bool FaltaCusto);

    private sealed record RankBody(DateOnly De, DateOnly Ate, List<RankLinha> PorAtracao, List<RankLinha> PorTipo, List<RankEvento> Eventos, int Provisorios, int SemVendas);

    private static async Task<CmpBody> CmpAsync(HttpClient client, string token, Guid id, DateOnly? data = null)
    {
        using var response = await SendAsync(client, HttpMethod.Get, ResRota(id, data), token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CmpBody>())!;
    }

    private static async Task<RankBody> RankAsync(HttpClient client, string token, string periodo = "?de=2026-01-01&ate=2026-04-30")
    {
        using var response = await SendAsync(client, HttpMethod.Get, Ranking + periodo, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RankBody>())!;
    }

    /// <summary>One closed comanda launched at 22:00 of the day (01:00 UTC of the next), with a cost of 30% unless it has none, and the day in the read model of the reports as the closing puts it there.</summary>
    private async Task CmpNoiteAsync(int numero, DateOnly dia, Guid produto, long valor, bool comCusto = true)
    {
        var lancada = new DateTimeOffset(dia.AddDays(1), new TimeOnly(1, 0), TimeSpan.Zero);
        var id = await ComandaDaExportacaoAsync(UnitA, numero, dia, "fechada", lancada, lancada.AddMinutes(10), Garcom, produto, [valor]);
        if (comCusto)
        {
            await ExecOwnerAsync(OrgA, $"UPDATE itens_comanda SET ficha_quantidade = 1, custo_centavos = {valor * 3 / 10}, custo_completo = true WHERE comanda_id = '{id:D}'");
        }

        await CmpAbertaAsync(dia);
    }

    /// <summary>The house opened on the day.</summary>
    private Task CmpAbertaAsync(DateOnly dia) =>
        ExecOwnerAsync(OrgA, $"INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, total_centavos) VALUES ('{OrgA:D}', '{Guid.NewGuid():D}', '{UnitA:D}', 1, 'fechada', '{dia:yyyy-MM-dd}', '{Garcom:D}', 100)");

    [Fact]
    public async Task The_event_is_compared_with_the_last_four_ordinary_nights_of_the_same_weekday()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
        var show = await CalItemAsync(client, t.Dono, ResShow(CmpDia));
        await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(70_000) });
        await CmpNoiteAsync(1, CmpDia, chope, 300_000);

        // One ordinary night is not a base.
        await CmpNoiteAsync(2, CmpDia.AddDays(-7), chope, 100_000);
        var semBase = await CmpAsync(client, t.Dono, show.Id);
        Assert.Equal(("fechado", 140_000L, null, 100_000L), (semBase.Estado, semBase.ResultadoCentavos, semBase.Comparacao, semBase.EmpateCentavos));

        // -14 had another event (across midnight), -21 the house was closed, -28 was a holiday of the whole organization; -35 opened and sold nothing in those hours; a personal item on -42 changes nothing.
        await CmpNoiteAsync(3, CmpDia.AddDays(-14), chope, 900_000);
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Madrugada", data = CmpDia.AddDays(-13), horaInicio = "01:00", horaFim = "03:00" });
        await CmpNoiteAsync(4, CmpDia.AddDays(-28), chope, 900_000);
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Feriado", data = CmpDia.AddDays(-28), diaInteiro = true, daOrganizacao = true });
        await CmpAbertaAsync(CmpDia.AddDays(-35));
        await CmpNoiteAsync(5, CmpDia.AddDays(-42), chope, 200_000);
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Dentista", data = CmpDia.AddDays(-42), horaInicio = "20:00", horaFim = "21:00", visibilidade = "pessoal" });
        await CmpNoiteAsync(6, CmpDia.AddDays(-49), chope, 100_000);
        await CmpNoiteAsync(7, CmpDia.AddDays(-56), chope, 900_000);

        var r = await CmpAsync(client, t.Dono, show.Id);
        Assert.Equal([CmpDia.AddDays(-7), CmpDia.AddDays(-35), CmpDia.AddDays(-42), CmpDia.AddDays(-49)], r.Comparacao!.Datas);

        // (100,000 + 0 + 200,000 + 100,000) / 4 sold; 70,000 left of it, against 140,000 left of the event.
        Assert.Equal((100_000L, 200_000L, 70_000L), (r.Comparacao.VendasMediaCentavos, r.Comparacao.VendasAMaisCentavos, r.Comparacao.ResultadoAMaisCentavos));

        // Reading a comparison freezes only the event itself.
        Assert.Equal(1, await CountAsync("relatorio_vendas_janela"));

        // Another event of the house at those hours stops being ordinary at once.
        _ = await CalItemAsync(client, t.Dono, ResShow(CmpDia.AddDays(-7), "Jogo", "22:00", "23:00"));
        Assert.DoesNotContain(CmpDia.AddDays(-7), (await CmpAsync(client, t.Dono, show.Id)).Comparacao!.Datas);
    }

    [Fact]
    public async Task Before_the_event_it_says_how_much_to_sell_only_with_a_known_margin()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
        var hoje = DateOnly.FromDateTime(api.Services.GetRequiredService<IClock>().UtcNow.UtcDateTime);
        var show = await CalItemAsync(client, t.Dono, ResShow(hoje.AddDays(70)));
        await FinSalvarAsync(client, t.Dono, show.Id, new { custos = FinCache(70_000) });

        var semBase = await CmpAsync(client, t.Dono, show.Id);
        Assert.Equal(("nao-comecou", null, null, false), (semBase.Estado, semBase.Comparacao, semBase.EmpateCentavos, semBase.EmpateFaltaCusto));

        await CmpNoiteAsync(1, hoje.AddDays(-7), chope, 100_000);
        Assert.Null((await CmpAsync(client, t.Dono, show.Id)).EmpateCentavos);
        await CmpNoiteAsync(2, hoje.AddDays(-14), chope, 300_000);

        // 700.00 of costs over a margin of 70%.
        var antes = await CmpAsync(client, t.Dono, show.Id);
        Assert.Equal((100_000L, 200_000L, null), (antes.EmpateCentavos, antes.Comparacao!.VendasMediaCentavos, antes.Comparacao.VendasAMaisCentavos));

        await CmpNoiteAsync(3, hoje.AddDays(-21), chope, 100_000, comCusto: false);
        var semCusto = await CmpAsync(client, t.Dono, show.Id);
        Assert.Equal((null, true, 3), (semCusto.EmpateCentavos, semCusto.EmpateFaltaCusto, semCusto.Comparacao!.Datas.Count));
    }

    [Fact]
    public async Task An_archived_month_still_answers_the_comparison_of_a_later_event()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
            var show = await CalItemAsync(client, t.Dono, ResShow(new DateOnly(2026, 2, 14)));
            await CmpNoiteAsync(1, new DateOnly(2026, 2, 14), chope, 500_000);
            await CmpNoiteAsync(2, new DateOnly(2026, 1, 31), chope, 100_000);
            await CmpNoiteAsync(3, new DateOnly(2026, 1, 24), chope, 200_000);

            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));
            Assert.Equal(1, await CountAsync("comandas"));

            var r = await CmpAsync(client, t.Dono, show.Id);
            Assert.Equal((150_000L, 350_000L, 2), (r.Comparacao!.VendasMediaCentavos, r.Comparacao.VendasAMaisCentavos, r.Comparacao.Datas.Count));
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    [Fact]
    public async Task The_ranking_tells_which_act_and_which_kind_leave_the_most_marks_shared_hours_and_exports()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;

        // A weekly series of the same act (the second date has another act and cost of its own), a match at the hours of the first, a meeting without money and an event that did not start.
        var roda = await CalItemAsync(client, t.Dono, ResShow(CmpDia.AddDays(-7), "Roda", recorrencia: new { frequencia = "semanal", intervalo = 1, ocorrencias = 2 }));
        await FinSalvarAsync(client, t.Dono, roda.Id, new { tipo = "Pagode", atracao = "Grupo Sol", custos = FinCache(10_000) });
        await FinSalvarAsync(client, t.Dono, roda.Id, new { data = CmpDia, tipo = "pagode", atracao = "=Banda Lua", custos = FinCache(10_000, 20_000) });
        var jogo = await CalItemAsync(client, t.Dono, ResShow(CmpDia.AddDays(-7), "Jogo", "21:00", "23:00"));
        await FinSalvarAsync(client, t.Dono, jogo.Id, new { tipo = "Jogo", custos = FinCache(1_000) });
        _ = await CalItemAsync(client, t.Dono, ResShow(CmpDia.AddDays(-3), "Reunião", "10:00", "11:00"));
        await CmpNoiteAsync(1, CmpDia.AddDays(-7), chope, 100_000);
        await CmpNoiteAsync(2, CmpDia, chope, 300_000);

        var r = await RankAsync(client, t.Dono);
        Assert.Equal(["=Banda Lua", "Grupo Sol", null], r.PorAtracao.Select(l => l.Nome));
        Assert.Equal(new RankLinha("=Banda Lua", 1, 0, 300_000, 90_000, 20_000, 190_000, 300_000, 190_000), r.PorAtracao[0]);
        Assert.Equal(["pagode", "Jogo"], r.PorTipo.Select(l => l.Nome));
        Assert.Equal(new RankLinha("pagode", 2, 1, 400_000, 120_000, 30_000, 250_000, 200_000, 125_000), r.PorTipo[0]);
        Assert.Equal([("Roda", CmpDia, false), ("Jogo", CmpDia.AddDays(-7), true), ("Roda", CmpDia.AddDays(-7), true)], r.Eventos.Select(e => (e.Titulo, e.Dia, e.NaMesmaHora)));
        Assert.Equal((0, 0), (r.Provisorios, r.SemVendas));

        // The same number as the tab of the event, and the same again from what was frozen.
        Assert.Equal(190_000L, (await CmpAsync(client, t.Dono, roda.Id, CmpDia)).ResultadoCentavos);
        Assert.Equal(r.Eventos, (await RankAsync(client, t.Dono)).Eventos);

        using var csv = await SendAsync(client, HttpMethod.Get, Ranking + "/exportar?de=2026-03-01&ate=2026-03-31", t.Dono);
        Assert.Equal((HttpStatusCode.OK, "ranking-de-eventos_2026-03-01_2026-03-31.csv"), (csv.StatusCode, csv.Content.Headers.ContentDisposition?.FileName));
        var linhas = (await csv.Content.ReadAsStringAsync()).Split("\r\n");
        Assert.Contains("Atracao;'=Banda Lua;;1;0;3000,00;900,00;200,00;1900,00;3000,00;1900,00", linhas);
        Assert.Contains("Evento;Jogo;21/03/2026;1;1;1000,00;300,00;10,00;690,00;1000,00;690,00", linhas);
        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao = 'relatorio:exportar' AND depois->>'relatorio' = 'ranking-de-eventos'"));

        // A comanda still open leaves its event out, and it says so.
        var aberto = await CalItemAsync(client, t.Dono, ResShow(CmpDia.AddDays(7), "Aberto"));
        await FinSalvarAsync(client, t.Dono, aberto.Id, new { custos = FinCache(1_000) });
        _ = await ResComandaAsync(9, new DateTimeOffset(2026, 4, 5, 1, 0, 0, TimeSpan.Zero), chope, [500], "aberta");
        var com = await RankAsync(client, t.Dono);
        Assert.Equal((3, 1), (com.Eventos.Count, com.Provisorios));

        foreach (var invalido in new[] { "?de=2026-02-01&ate=2026-01-01", "?de=2025-01-01&ate=2026-01-03" })
        {
            await ExpectAsync(client, HttpMethod.Get, Ranking + invalido, t.Dono, null, HttpStatusCode.BadRequest, "invalido");
            await ExpectAsync(client, HttpMethod.Get, Ranking + "/exportar" + invalido, t.Dono, null, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Empty((await RankAsync(client, t.Dono, "?ate=0001-01-01&de=0001-01-01")).Eventos);
        Assert.Empty((await RankAsync(client, t.Dono, "?de=9999-12-31&ate=9999-12-31")).Eventos);
    }

    [Fact]
    public async Task Only_who_may_see_the_money_reads_the_ranking_and_another_organization_sees_only_its_own()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var show = await CalItemAsync(client, t.Dono, ResShow(CmpDia));
        await FinSalvarAsync(client, t.Dono, show.Id, new { atracao = "Grupo Sol", custos = FinCache(1_000) });
        var pessoal = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Segredo", data = CmpDia, horaInicio = "20:00", horaFim = "22:00", visibilidade = "pessoal" });
        await FinSalvarAsync(client, t.Dono, pessoal.Id, new { custos = FinCache(1_000) });
        var (gestor, _) = await CalPerfisAsync(api);
        foreach (var rota in new[] { Ranking, Ranking + "/exportar" })
        {
            await ExpectAsync(client, HttpMethod.Get, rota, gestor, null, HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Get, rota, null, null, HttpStatusCode.Unauthorized);
        }

        async Task<string> ComAsync(string nome, params string[] permissoes)
        {
            var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
            var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
            var perfil = await perfis.CriarAsync(dono, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
            Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom2, perfil.Id!.Value));
            return await MintAsync(api, Garcom2, OrgA);
        }

        // Seeing is not exporting, and nothing of a personal event of somebody else shows, not even that it shares the hours.
        var le = await ComAsync("So le", "calendario:ver", EventoPermissions.VerResultado);
        var r = await RankAsync(client, le);
        Assert.Equal([("Show", false)], r.Eventos.Select(e => (e.Titulo, e.NaMesmaHora)));
        await ExpectAsync(client, HttpMethod.Get, Ranking + "/exportar", le, null, HttpStatusCode.Forbidden);
        Assert.Equal([("Segredo", true), ("Show", true)], (await RankAsync(client, t.Dono)).Eventos.Select(e => (e.Titulo, e.NaMesmaHora)).Order());

        Assert.Empty((await RankAsync(client, t.DonoB)).Eventos);
    }
}
