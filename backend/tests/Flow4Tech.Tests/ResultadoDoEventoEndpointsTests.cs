using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0363: was the event worth it, through the real authenticated routes against PostgreSQL. The event runs from 20:00 to 02:00 on the clock of the unit (America/Sao_Paulo, UTC-3), so its window is 23:00 to
/// 05:00 UTC and crosses the date in both.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record ResVendas(long ConsumoCentavos, long CouvertCentavos, long CouvertQuantidade, long CustoDoVendidoCentavos, int ProdutosSemCusto);

    private sealed record ResCustos(long PrevistoCentavos, long? RealCentavos, long UsadoCentavos, int SemReal);

    private sealed record ResBody(Guid ItemId, DateOnly? Data, string? Motivo, string? Estado, long? ResultadoCentavos, ResVendas? Vendas, ResCustos? Custos, int Comandas, int ComandasAbertas, List<string> NaMesmaHora, bool PodeRecalcular);

    private static readonly DateOnly ResDia = new(2026, 1, 10);

    private static DateTimeOffset ResUtc(int dia, int hora, int minuto = 0) => new(2026, 1, dia, hora, minuto, 0, TimeSpan.Zero);

    private static object ResShow(DateOnly dia, string titulo = "Show", string inicio = "20:00", string fim = "02:00", object? recorrencia = null) =>
        new { tipo = "evento", titulo, data = dia, horaInicio = inicio, horaFim = fim, recorrencia };

    private static string ResRota(Guid id, DateOnly? data = null, string acao = "") => $"/calendario/itens/{id:D}/financeiro/resultado{acao}" + (data is { } d ? $"?data={d:yyyy-MM-dd}" : "");

    private static async Task<ResBody> ResAsync(HttpClient client, string token, Guid id, DateOnly? data = null, bool recalcular = false)
    {
        using var response = await SendAsync(client, recalcular ? HttpMethod.Post : HttpMethod.Get, ResRota(id, data, recalcular ? "/recalcular" : ""), token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ResBody>())!;
    }

    private Task<Guid> ResComandaAsync(int numero, DateTimeOffset lancada, Guid produto, long[] precos, string estado = "fechada", long desconto = 0, Guid? unidade = null) =>
        ComandaDaExportacaoAsync(unidade ?? UnitA, numero, ResDia, estado, lancada, estado == "aberta" ? null : lancada.AddMinutes(10), Garcom, produto, precos, desconto: desconto);

    [Fact]
    public async Task The_event_adds_up_what_was_launched_in_its_hours_across_midnight_and_freezes_when_the_comandas_close()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
        var couvert = (await CreateProductAsync(client, t.Dono, "COU", "Couvert", 1_500)).Id;
        var show = await CalItemAsync(client, t.Dono, ResShow(ResDia));
        await FinSalvarAsync(client, t.Dono, show.Id, new
        {
            produtoId = couvert,
            custos = new object[] { new { descricao = "Cachê", previstoCentavos = 2_000, realCentavos = 2_500 }, new { descricao = "Som", previstoCentavos = 300 } },
        });

        // In: before midnight (with 8.00 off the whole comanda), after midnight. Out: one minute before, exactly at the end, a cancelled comanda, another unit.
        var c1 = await ResComandaAsync(1, ResUtc(10, 23), chope, [5_000, 3_000, 700, 9_000], desconto: 800);
        await ExecOwnerAsync(OrgA, $"UPDATE itens_comanda SET ficha_quantidade = 1, custo_centavos = 1000, custo_completo = true WHERE comanda_id = '{c1:D}'");
        await ExecOwnerAsync(OrgA, $"UPDATE itens_comanda SET tipo = 'cortesia', motivo_tipo = 'aniversario', tipo_por = '{DonoA:D}', tipo_em = now() WHERE comanda_id = '{c1:D}' AND posicao = 3");
        await ExecOwnerAsync(OrgA, $"UPDATE itens_comanda SET estado = 'cancelado', motivo_cancelamento = 'errado', cancelado_por = '{DonoA:D}', cancelado_em = now() WHERE comanda_id = '{c1:D}' AND posicao = 4");
        _ = await ResComandaAsync(2, ResUtc(11, 4, 59), couvert, [1_500, 1_500]);
        _ = await ResComandaAsync(3, ResUtc(10, 22, 59), chope, [111]);
        _ = await ResComandaAsync(4, ResUtc(11, 5), chope, [222]);
        _ = await ResComandaAsync(5, ResUtc(10, 23, 30), chope, [333], "cancelada");
        _ = await ResComandaAsync(1, ResUtc(10, 23, 30), chope, [444], unidade: UnitA2);
        var aberta = await ResComandaAsync(6, ResUtc(11, 1), chope, [555], "aberta");

        // 5,000 + 3,000 - 800 of consumption, 3,000 of cover charge; 2,000 of what was sold; 2,500 (real) + 300 (planned) of the event. The service fee (10%) is nowhere.
        var provisorio = await ResAsync(client, t.Dono, show.Id);
        Assert.Equal(("provisorio", 5_400L, 2, 1, false), (provisorio.Estado, provisorio.ResultadoCentavos, provisorio.Comandas, provisorio.ComandasAbertas, provisorio.PodeRecalcular));
        Assert.Equal(new ResVendas(7_200, 3_000, 2, 2_000, 0), provisorio.Vendas);
        Assert.Equal(new ResCustos(2_300, 2_500, 2_800, 1), provisorio.Custos);
        Assert.Equal(0, await CountAsync("relatorio_vendas_janela"));

        // The last comanda closes: final, whoever reads first and however many read at once.
        await ExecOwnerAsync(OrgA, $"UPDATE comandas SET estado = 'fechada', fechada_em = aberta_em + interval '1 hour' WHERE id = '{aberta:D}'");
        var juntos = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ResAsync(client, t.Dono, show.Id)));
        Assert.All(juntos, r => Assert.Equal(("fechado", 5_955L, 1, true), (r.Estado, r.ResultadoCentavos, r.Vendas!.ProdutosSemCusto, r.PodeRecalcular)));
        Assert.Equal((1, 1), (await CountAsync("relatorio_vendas_janela"), await CountAsync("auditoria_registros WHERE acao = 'evento:congelar-resultado'")));

        // A launch that arrives later changes nothing until somebody asks to calculate again. A real cost typed later counts at once.
        _ = await ResComandaAsync(7, ResUtc(11, 2), chope, [1_000]);
        Assert.Equal(5_955L, (await ResAsync(client, t.Dono, show.Id)).ResultadoCentavos);
        Assert.Equal(6_955L, (await ResAsync(client, t.Dono, show.Id, recalcular: true)).ResultadoCentavos);
        Assert.Equal(6_955L, (await ResAsync(client, t.Dono, show.Id)).ResultadoCentavos);
        Assert.Equal(1, await CountAsync($"auditoria_registros WHERE acao = 'evento:recalcular-resultado' AND objeto_id = '{show.Id:D}'"));
        await FinSalvarAsync(client, t.Dono, show.Id, new { produtoId = couvert, custos = FinCache(2_000, 3_000), versao = 1 });
        Assert.Equal(6_755L, (await ResAsync(client, t.Dono, show.Id)).ResultadoCentavos);
    }

    [Fact]
    public async Task An_archived_month_keeps_the_frozen_result_of_its_events_and_refuses_to_calculate_again()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;

            // Nobody opens the result before the month goes. The second one crosses from January to February.
            var show = await CalItemAsync(client, t.Dono, ResShow(ResDia));
            var virada = await CalItemAsync(client, t.Dono, ResShow(new DateOnly(2026, 1, 31), "Virada"));
            _ = await ResComandaAsync(1, ResUtc(10, 23), chope, [5_000]);
            _ = await ResComandaAsync(2, new DateTimeOffset(2026, 2, 1, 4, 0, 0, TimeSpan.Zero), chope, [7_000]);

            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));
            Assert.Equal(0, await CountAsync("comandas"));

            foreach (var (item, valor) in new[] { (show, 5_000L), (virada, 7_000L) })
            {
                var lido = await ResAsync(client, t.Dono, item.Id);
                Assert.Equal(("fechado", valor, false), (lido.Estado, lido.ResultadoCentavos, lido.PodeRecalcular));
                await ExpectAsync(client, HttpMethod.Post, ResRota(item.Id, acao: "/recalcular"), t.Dono, null, HttpStatusCode.Conflict, "mes-arquivado");
            }

            // Hours nobody froze while the comandas were there: it says so instead of showing zero.
            var tarde = await CalItemAsync(client, t.Dono, ResShow(ResDia, "Tarde", "14:00", "17:00"));
            var semVendas = await ResAsync(client, t.Dono, tarde.Id);
            Assert.Equal(("mes-arquivado", null, null), (semVendas.Estado, semVendas.ResultadoCentavos, semVendas.Vendas));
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
    public async Task Events_at_the_same_time_each_get_the_whole_sale_and_say_so()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
        var show = await CalItemAsync(client, t.Dono, ResShow(ResDia));
        var madrugada = await CalItemAsync(client, t.Dono, ResShow(ResDia.AddDays(1), "Madrugada", "01:00", "04:00"));
        _ = await CalItemAsync(client, t.Dono, ResShow(ResDia.AddDays(1), "Depois", "02:00", "03:00"));
        _ = await CalItemAsync(client, t.Dono, new { tipo = "tarefa", titulo = "Contar", data = ResDia, horaInicio = "21:00", horaFim = "22:00" });
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Feriado", data = ResDia, diaInteiro = true });
        _ = await ResComandaAsync(1, ResUtc(11, 4, 30), chope, [5_000]);

        var (a, b) = (await ResAsync(client, t.Dono, show.Id), await ResAsync(client, t.Dono, madrugada.Id));
        Assert.Equal((5_000L, 5_000L), (a.ResultadoCentavos, b.ResultadoCentavos));
        Assert.Equal(["Madrugada"], a.NaMesmaHora);
        Assert.Equal(["Depois", "Show"], b.NaMesmaHora.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_repeating_event_answers_by_date_and_one_without_hours_says_what_is_missing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var chope = (await CreateProductAsync(client, t.Dono, "CHO", "Chope", 100)).Id;
        var serie = await CalItemAsync(client, t.Dono, ResShow(ResDia, recorrencia: FinSemanal));
        _ = await ResComandaAsync(1, ResUtc(11, 4), chope, [5_000]);
        _ = await ResComandaAsync(2, ResUtc(18, 23, 30), chope, [700]);

        Assert.Equal(5_000L, (await ResAsync(client, t.Dono, serie.Id, ResDia)).ResultadoCentavos);
        await ExpectAsync(client, HttpMethod.Get, ResRota(serie.Id), t.Dono, null, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Get, ResRota(serie.Id, ResDia.AddDays(1)), t.Dono, null, HttpStatusCode.BadRequest, "invalido");

        // The second date moved to the next day: its own hours count.
        await FinAlterarItemAsync(client, t.Dono, serie.Id, new { item = ResShow(ResDia.AddDays(8), recorrencia: FinSemanal), escopo = "esta", dataOcorrencia = ResDia.AddDays(7), versao = 1 });
        Assert.Equal(700L, (await ResAsync(client, t.Dono, serie.Id, ResDia.AddDays(7))).ResultadoCentavos);

        var futuro = await CalItemAsync(client, t.Dono, ResShow(CalSegunda));
        await FinSalvarAsync(client, t.Dono, futuro.Id, new { custos = FinCache(2_000) });
        var antes = await ResAsync(client, t.Dono, futuro.Id);
        Assert.Equal(("nao-comecou", null, null, 2_000L), (antes.Estado, antes.ResultadoCentavos, antes.Vendas, antes.Custos!.PrevistoCentavos));

        var semFim = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Sem fim", data = ResDia, horaInicio = "20:00" });
        Assert.Equal(("sem-horario", null), (await ResAsync(client, t.Dono, semFim.Id)) is var s ? (s.Motivo, s.Estado) : default);
        await ExpectAsync(client, HttpMethod.Post, ResRota(semFim.Id, acao: "/recalcular"), t.Dono, null, HttpStatusCode.Conflict, "sem-horario");
    }

    [Fact]
    public async Task Only_who_may_see_the_money_reads_the_result_and_another_organization_finds_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var show = await CalItemAsync(client, t.Dono, ResShow(ResDia));
        var pessoal = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Segredo", data = ResDia, horaInicio = "20:00", horaFim = "22:00", visibilidade = "pessoal" });
        var (gestor, _) = await CalPerfisAsync(api);
        await ExpectAsync(client, HttpMethod.Get, ResRota(show.Id), gestor, null, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, ResRota(show.Id), null, null, HttpStatusCode.Unauthorized);

        // Who only reads the result does not calculate it again, and learns nothing of a personal event at the same time.
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA));
        var leitor = await perfis.CriarAsync(dono, "Leitor do resultado", [new RegraDeAcesso(RuleEffect.Allow, "calendario:ver"), new RegraDeAcesso(RuleEffect.Allow, "evento:ver-resultado")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom2, leitor.Id!.Value));
        var le = await MintAsync(api, Garcom2, OrgA);
        Assert.Empty((await ResAsync(client, le, show.Id)).NaMesmaHora);
        Assert.Equal(["Segredo"], (await ResAsync(client, t.Dono, show.Id)).NaMesmaHora);
        await ExpectAsync(client, HttpMethod.Get, ResRota(pessoal.Id), le, null, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, ResRota(show.Id, acao: "/recalcular"), le, null, HttpStatusCode.Forbidden);

        await ExpectAsync(client, HttpMethod.Get, ResRota(show.Id), t.DonoB, null, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Post, ResRota(show.Id, acao: "/recalcular"), t.DonoB, null, HttpStatusCode.NotFound, "nao-encontrado");
    }

    [Fact]
    public async Task Only_an_event_may_end_on_the_next_day()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var show = await CalItemAsync(client, t.Dono, ResShow(IcalDia));
        Assert.Equal(("20:00", "02:00"), await CalObterAsync(client, t.Dono, show.Id) is var lido ? (lido.HoraInicio, lido.HoraFim) : default);
        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{show.Id:D}", t.Dono, new { item = new { tipo = "tarefa", titulo = "Show", data = IcalDia, horaInicio = "20:00", horaFim = "02:00" }, versao = 1 }, HttpStatusCode.BadRequest, "invalido");
        var recusa = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => ExecOwnerAsync(OrgA, $"UPDATE calendario_itens SET tipo = 'tarefa' WHERE id = '{show.Id:D}'"));
        Assert.Equal("calendario_itens_fim_depois_do_inicio", recusa.ConstraintName);

        using var feed = await SendAsync(client, HttpMethod.Get, (await IcalGerarAsync(client, t.Dono)).Caminho, null);
        Assert.Contains($"DTSTART:{IcalDia:yyyyMMdd}T200000\r\nDTEND:{IcalDia.AddDays(1):yyyyMMdd}T020000\r\n", await feed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
