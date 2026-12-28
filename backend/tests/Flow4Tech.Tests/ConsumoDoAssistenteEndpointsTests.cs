using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0375 on the same host, database and simulated provider: the questions of the day, the ceiling of the month with its reservations, what each ending costs, the turn of the day and of the month where the house is,
/// the notices at 80% and 100%, and who may see and change it.
/// </summary>
public sealed partial class AssistenteEndpointsTests
{
    private sealed record LimitesBody(int MensagensPorDia, long? TetoMensal);

    private sealed record PessoaBody(string Pessoa, string Unidade, int Mensagens, long Tokens);

    private sealed record ConsumoBody(DateOnly Mes, int Mensagens, long Tokens, long? TetoMensal, string Situacao, List<PessoaBody> Pessoas);

    private sealed record AvisoBody(string Tipo, string Gravidade, string Natureza, string Titulo, string Texto, string? Link, bool Resolvida);

    private sealed record AvisosBody(List<AvisoBody> Itens);

    // ---- the day ----

    [Fact]
    public async Task The_day_ends_at_the_limit_in_every_unit_and_only_for_that_person()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var naPraia = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        await SalvaAsync(dono, Chave);
        await DarAsync(api, Garcom, "Assistente", "ia:usar");
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);
        Assert.Equal(new LimitesBody(50, null), await LimitesAsync(dono));
        await LimitarAsync(dono, 2, null);
        Responder(Fala("ok"));

        var id = Guid.Parse(Campo((await PerguntarAsync(dono, null, "um"))[0], "conversaId")!);
        await PerguntarAsync(naPraia, null, "dois");
        var antes = _provedor.Pedidos.Count;
        await RecusaAsync(HttpStatusCode.Conflict, "limite-do-dia", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = "tres" }));
        await RecusaAsync(HttpStatusCode.Conflict, "limite-do-dia", await dono.PostAsJsonAsync($"/assistente/conversas/{id:D}/perguntas", new { texto = "tres" }));
        await RecusaAsync(HttpStatusCode.Conflict, "limite-do-dia", await naPraia.PostAsJsonAsync("/assistente/conversas", new { texto = "tres" }));
        Assert.Equal(antes, _provedor.Pedidos.Count);
        Assert.Single((await ConversaAsync(dono, id)).Trocas);
        Assert.Single(await ListaAsync(dono));

        await PerguntarAsync(garcom, null, "um");
        await LimitarAsync(dono, 3, null);
        await PerguntarAsync(dono, null, "tres");
        Assert.Equal(0, await ReservasAsync());
    }

    [Fact]
    public async Task Many_questions_at_once_never_pass_the_limit_of_the_day()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        await LimitarAsync(dono, 3, null);
        Responder(Fala("ok"));

        var respostas = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => dono.PostAsJsonAsync("/assistente/conversas", new { texto = "pergunta " + i })));
        Assert.Equal((3, 5), (respostas.Count(r => r.StatusCode == HttpStatusCode.OK), respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict)));
        Array.ForEach(respostas, r => r.Dispose());
        Assert.Equal(3, (await ConsumoAsync(dono)).Mensagens);
    }

    // ---- the ceiling ----

    [Fact]
    public async Task Two_questions_at_the_end_of_the_ceiling_never_pass_it_together()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var reserva = await ReservaDeUmaPerguntaAsync(dono, "oi");
        Assert.InRange(reserva, RegrasDoConsumo.SaidaPorPasso, RegrasDoConsumo.MenorTeto / 2); // the smallest ceiling still pays for some questions

        // Room for one and a half.
        await UsarAsync(1_000_000 - (reserva * 3 / 2) - (await ConsumoAsync(dono)).Tokens);
        await LimitarAsync(dono, 50, 1_000_000);
        var solta = new TaskCompletionSource();
        _provedor.Roteiro = async r =>
        {
            if (r.Method != HttpMethod.Post)
            {
                return null;
            }

            await solta.Task;
            return Sse(ComUso(reserva - 16_000, 16_000)); // the worst it could be
        };

        async Task PrimeiraAsync() => Assert.Equal("completa", Campo((await PerguntarAsync(dono, null, "oi"))[^1], "estado"));

        async Task SegundaAsync()
        {
            await AteAsync(async () => await ReservasAsync() == 1);
            await RecusaAsync(HttpStatusCode.Conflict, "muitos-pedidos", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" }));
            solta.SetResult();
        }

        await Task.WhenAll(PrimeiraAsync(), SegundaAsync());
        Assert.InRange((await ConsumoAsync(dono)).Tokens, 1_000_000 - reserva, 1_000_000);

        // Now it is not a matter of waiting.
        await RecusaAsync(HttpStatusCode.Conflict, "teto-do-mes", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" }));
        Assert.Equal((0, "no-teto"), (await ReservasAsync(), (await ConsumoAsync(dono)).Situacao));

        await LimitarAsync(dono, 50, 2_000_000);
        Assert.Equal("completa", Campo((await PerguntarAsync(dono, null, "oi"))[^1], "estado"));
    }

    [Fact]
    public async Task A_crowd_at_the_end_of_the_ceiling_never_passes_it()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var reserva = await ReservaDeUmaPerguntaAsync(dono, "oi");
        await UsarAsync(1_000_000 - (reserva * 3) - (await ConsumoAsync(dono)).Tokens);
        await LimitarAsync(dono, 50, 1_000_000);
        Responder(ComUso(reserva - 16_000, 16_000));

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => dono.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" })));
        Assert.Equal(3, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Array.ForEach(respostas, r => r.Dispose());
        Assert.Equal((1_000_000L, 0), ((await ConsumoAsync(dono)).Tokens, await ReservasAsync()));
    }

    [Fact]
    public async Task The_ceiling_reached_between_two_steps_stops_the_question_and_counts_the_first()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var reserva = await ReservaDeUmaPerguntaAsync(dono, "oi");
        var antes = (await ConsumoAsync(dono)).Tokens;
        await UsarAsync(1_000_000 - (reserva * 3 / 2) - antes);
        await LimitarAsync(dono, 50, 1_000_000);
        Responder([ComUso(reserva - 5, 0)[0], .. PedeTela("Caixa", "Vou te levar.").Skip(1)], Fala("nunca chega"));

        var passos = Conversas().Count;
        var eventos = await PerguntarAsync(dono, null, "oi");
        Assert.Equal(("falhou", "teto-do-mes"), (Campo(eventos[^1], "estado"), Campo(eventos[^1], "falha")));
        Assert.Equal(passos + 1, Conversas().Count);
        Assert.Equal("Vou te levar.", (await ConversaAsync(dono, Guid.Parse(Campo(eventos[0], "conversaId")!))).Trocas[0].Resposta);
        Assert.Equal((1_000_000 - (reserva * 3 / 2) + reserva, 0), ((await ConsumoAsync(dono)).Tokens, await ReservasAsync()));
    }

    // ---- what each ending costs ----

    [Fact]
    public async Task Every_step_is_counted_with_what_was_read_and_written_in_the_cache()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var comCache = Linha(new
        {
            type = "message_start",
            message = new { id = "msg_1", type = "message", role = "assistant", content = Array.Empty<object>(), usage = new { input_tokens = 100, cache_creation_input_tokens = 2000, cache_read_input_tokens = 30_000, output_tokens = 1 } },
        });
        Responder([comCache, .. PedeTela("Caixa").Skip(1)], [comCache, .. Fala("Pronto.").Skip(1)]);

        await PerguntarAsync(dono, null, "caixa");
        var consumo = await ConsumoAsync(dono);
        Assert.Equal((1, 2 * (32_100L + 5)), (consumo.Mensagens, consumo.Tokens));
        Assert.Equal(0, await ReservasAsync());
    }

    [Fact]
    public async Task A_failure_gives_back_the_reservation_and_the_question_of_the_day()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        await LimitarAsync(dono, 1, 100_000);
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? ProvedorSimulado.Erro(529, "overloaded_error") : null);
        await PerguntarAsync(dono, null, "um");
        await PerguntarAsync(dono, null, "dois");
        var consumo = await ConsumoAsync(dono);
        Assert.Equal((0, 0L, 0), (consumo.Mensagens, consumo.Tokens, await ReservasAsync()));
        Assert.Empty(consumo.Pessoas);

        // One that broke after writing did cost.
        Responder([.. Fala("Começo").Take(3)]);
        await PerguntarAsync(dono, null, "tres");
        consumo = await ConsumoAsync(dono);
        Assert.Equal((1, 0), (consumo.Mensagens, await ReservasAsync()));
        Assert.InRange(consumo.Tokens, 11, 20);
        await RecusaAsync(HttpStatusCode.Conflict, "limite-do-dia", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = "quatro" }));
    }

    [Fact]
    public async Task Stopping_in_the_middle_counts_what_was_already_written()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var cano = new Pipe();
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(cano.Reader.AsStream()) } : null);
        await cano.Writer.WriteAsync(Encoding.UTF8.GetBytes(string.Concat(Fala(new string('a', 300)).Take(3))));

        using (var pedido = new HttpRequestMessage(HttpMethod.Post, "/assistente/conversas") { Content = JsonContent.Create(new { texto = "conte tudo" }) })
        using (var resposta = await dono.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead))
        await using (var corpo = await resposta.Content.ReadAsStreamAsync())
        {
            var lido = new StringBuilder();
            var pedaco = new byte[4096];
            while (!lido.ToString().Contains("aaa", StringComparison.Ordinal))
            {
                lido.Append(Encoding.UTF8.GetString(pedaco, 0, await corpo.ReadAsync(pedaco)));
            }

            Assert.Equal(1, await ReservasAsync());
        }

        await AteAsync(async () => await ReservasAsync() == 0);
        var consumo = await ConsumoAsync(dono);
        Assert.Equal((1, 10L + 100), (consumo.Mensagens, consumo.Tokens));
    }

    [Fact]
    public async Task A_reservation_nobody_came_back_for_stops_holding_the_ceiling()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        await LimitarAsync(dono, 50, 100_000);
        Responder(Fala("ok"));
        await NaCasaAsync("INSERT INTO assistente_reservas (id, organizacao_id, tokens, criada_em) VALUES (@i, @o, 99000, now() - interval '1 minute')", ("i", Guid.CreateVersion7()), ("o", OrgA));
        await RecusaAsync(HttpStatusCode.Conflict, "muitos-pedidos", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" }));
        await NaCasaAsync("UPDATE assistente_reservas SET criada_em = now() - interval '6 minutes'");
        await PerguntarAsync(dono, null, "oi");
        Assert.Equal(0, await ReservasAsync());
    }

    // ---- the turn of the day and of the month ----

    [Fact]
    public async Task The_day_and_the_month_turn_where_the_house_is()
    {
        var relogio = new RelogioMovel();
        await using var api = Host(s => s.Replace(ServiceDescriptor.Singleton<IClock>(relogio)));
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        using (var fuso = await dono.PutAsJsonAsync("/configuracoes/dia-operacional.fuso", new { camada = "organizacao", valor = "America/Manaus", vigenteAPartirDe = DateTimeOffset.UtcNow.AddDays(1) }))
        {
            Assert.True(fuso.IsSuccessStatusCode, await fuso.Content.ReadAsStringAsync());
        }

        await LimitarAsync(dono, 1, 1_000_000);
        Responder(ComUso(990_000, 5));

        // The sessions of the test are not that old, so the services are asked directly.
        var pedinte = new Pedinte(DonoA, OrgA, UnitA);
        var conversas = api.Services.GetRequiredService<ConversasDoAssistente>();
        var consumo = api.Services.GetRequiredService<ConsumoDoAssistente>();
        var ano = DateTime.UtcNow.Year + 1;
        void Agora(DateTimeOffset quando) => relogio.Adiante = quando - TimeProvider.System.GetUtcNow();

        async Task<string?> PerguntaAsync()
        {
            var p = await conversas.PerguntarAsync(pedinte, null, "oi");
            await foreach (var e in p.Eventos ?? AsyncEnumerable.Empty<EventoDaResposta>())
            {
                Assert.True(e is not RespostaEncerrada f || f.Estado == EstadoDaTroca.Completa);
            }

            return p.Limite;
        }

        // 03:30 UTC of the first of March: already March in São Paulo, still February in Manaus.
        Agora(new DateTimeOffset(ano, 3, 1, 3, 30, 0, TimeSpan.Zero));
        Assert.Null(await PerguntaAsync());
        Assert.Equal((new DateOnly(ano, 2, 1), 990_005L, FaixaDoTeto.NoTeto), await MesAsync());
        Assert.Equal("limite-do-dia", await PerguntaAsync());

        Agora(new DateTimeOffset(ano, 3, 1, 4, 1, 0, TimeSpan.Zero));
        Assert.Equal((new DateOnly(ano, 3, 1), 0L, FaixaDoTeto.Livre), await MesAsync());
        Assert.Null(await PerguntaAsync());
        Agora(new DateTimeOffset(ano, 3, 2, 3, 59, 0, TimeSpan.Zero));
        Assert.Equal("limite-do-dia", await PerguntaAsync());
        Agora(new DateTimeOffset(ano, 3, 2, 4, 1, 0, TimeSpan.Zero));
        Assert.Equal("teto-do-mes", await PerguntaAsync());

        async Task<(DateOnly Mes, long Tokens, FaixaDoTeto Faixa)> MesAsync()
        {
            var m = await consumo.DoMesAsync(pedinte);
            return (m.Mes, m.Tokens, m.Faixa);
        }
    }

    // ---- the notices ----

    [Fact]
    public async Task The_house_is_told_at_80_and_at_100_percent_and_raising_the_ceiling_ends_it()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var donoB = await ClienteAsync(api, DonoB, OrgB, UnitB);
        await SalvaAsync(dono, Chave);
        await DarAsync(api, Garcom, "Assistente", "ia:usar");
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);
        await LimitarAsync(dono, 50, 1_000_000);

        Responder(ComUso(799_994, 5));
        await PerguntarAsync(garcom, null, "oi");
        Assert.Empty(await AvisosAsync(dono));
        Assert.Equal("livre", (await ConsumoAsync(dono)).Situacao);

        Responder(ComUso(0, 1));
        await PerguntarAsync(garcom, null, "oi");
        await PerguntarAsync(garcom, null, "oi"); // the second one crosses nothing
        var perto = Assert.Single(await AvisosAsync(dono));
        Assert.Equal(("assistente.perto-do-teto", "atencao", "aviso", "/gestao/agenda/assistente"), (perto.Tipo, perto.Gravidade, perto.Natureza, perto.Link));
        Assert.Contains("(80%)", perto.Texto, StringComparison.Ordinal);
        Assert.Equal("perto", (await ConsumoAsync(dono)).Situacao);

        Responder(ComUso(190_000, 5));
        await PerguntarAsync(garcom, null, "oi");
        await RecusaAsync(HttpStatusCode.Conflict, "teto-do-mes", await garcom.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" }));
        var parado = Assert.Single(await AvisosAsync(dono));
        Assert.Equal(("assistente.no-teto", "critico"), (parado.Tipo, parado.Gravidade));
        Assert.Empty(await AvisosAsync(garcom));
        Assert.Empty(await AvisosAsync(donoB));

        await LimitarAsync(dono, 50, 1_200_000);
        Assert.Equal("assistente.perto-do-teto", Assert.Single(await AvisosAsync(dono)).Tipo);
        await LimitarAsync(dono, 50, null);
        Assert.Empty(await AvisosAsync(dono));

        // Reaching the line again tells again.
        await LimitarAsync(dono, 50, 1_000_000);
        Assert.Equal("assistente.no-teto", Assert.Single(await AvisosAsync(dono)).Tipo);
    }

    // ---- who may ----

    [Fact]
    public async Task Each_permission_opens_only_its_own_route_and_a_person_shows_only_in_the_units_of_who_looks()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var naPraia = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        await SalvaAsync(dono, Chave);
        Responder(ComUso(995, 5));
        await PerguntarAsync(dono, null, "oi");
        await PerguntarAsync(naPraia, null, "oi");
        await PerguntarAsync(naPraia, null, "oi");

        var perfil = await DarAsync(api, Garcom, "Le o consumo", "ia:ver-consumo");
        using (var leitor = await ClienteAsync(api, Garcom, OrgA, UnitA))
        {
            var visto = await ConsumoAsync(leitor);
            Assert.Equal((3, 3000L), (visto.Mensagens, visto.Tokens)); // the ceiling is of the house, and so is the sum
            Assert.Equal(new PessoaBody("Dono", "Unidade a1", 1, 1000), Assert.Single(visto.Pessoas));
            using var limites = await leitor.GetAsync(new Uri("/assistente/limites", UriKind.Relative));
            using var definir = await leitor.PutAsJsonAsync("/assistente/limites", new { mensagensPorDia = 1 });
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (limites.StatusCode, definir.StatusCode));
        }

        Assert.Equal([new PessoaBody("Dono", "Unidade a2", 2, 2000), new PessoaBody("Dono", "Unidade a1", 1, 1000)], (await ConsumoAsync(dono)).Pessoas);
        Assert.Equal(ResultadoGestao.Ok, await api.Services.GetRequiredService<GestaoDePerfis>().RemoverAtribuicaoAsync(new Pedinte(DonoA, OrgA, UnitA), Garcom, perfil));
        await DarAsync(api, Garcom, "Define os limites", "ia:configurar-limites");
        using var quemDefine = await ClienteAsync(api, Garcom, OrgA, UnitA);
        await LimitarAsync(quemDefine, 7, 500_000);
        Assert.Equal(new LimitesBody(7, 500_000), await LimitesAsync(dono));
        using var consumo = await quemDefine.GetAsync(new Uri("/assistente/consumo", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, consumo.StatusCode);
    }

    [Fact]
    public async Task The_limits_and_the_use_of_one_organization_are_not_of_the_other()
    {
        await using var api = Host();
        using var donoA = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var donoB = await ClienteAsync(api, DonoB, OrgB, UnitB);
        await SalvaAsync(donoA, Chave);
        await SalvaAsync(donoB, OutraChave);
        await LimitarAsync(donoA, 1, 100_000);
        Responder(ComUso(99_000, 5));
        await PerguntarAsync(donoA, null, "oi");

        Assert.Equal(new LimitesBody(50, null), await LimitesAsync(donoB));
        var deB = await ConsumoAsync(donoB);
        Assert.Equal((0, 0L, null, "livre"), (deB.Mensagens, deB.Tokens, deB.TetoMensal, deB.Situacao));
        Assert.Empty(deB.Pessoas);
        await LimitarAsync(donoB, 9, 200_000);
        await PerguntarAsync(donoB, null, "oi");
        Assert.Equal(new LimitesBody(1, 100_000), await LimitesAsync(donoA));
        Assert.Equal(99_005, (await ConsumoAsync(donoA)).Tokens);
    }

    [Fact]
    public async Task A_change_of_the_limits_is_audited_once_and_what_cannot_be_right_is_refused()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await LimitarAsync(dono, 30, 5_000_000);
        await LimitarAsync(dono, 30, 5_000_000);
        var trilha = await ConsultarAsync(OrgA, UnitA, "SELECT antes::text, depois::text FROM auditoria_registros WHERE acao = 'ia:limites-alterar'", r => (Antes: r.GetString(0), Depois: r.GetString(1)));
        var (antes, depois) = Assert.Single(trilha);
        Assert.Equal((50, JsonValueKind.Null), (Ler(antes).GetProperty("mensagensPorDia").GetInt32(), Ler(antes).GetProperty("tetoMensal").ValueKind));
        Assert.Equal((30, 5_000_000L), (Ler(depois).GetProperty("mensagensPorDia").GetInt32(), Ler(depois).GetProperty("tetoMensal").GetInt64()));

        foreach (var (mensagens, teto) in new (int, long?)[] { (0, null), (-1, null), (1001, null), (50, 0), (50, 99_999), (50, -5), (50, 100_000_000_001) })
        {
            await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await dono.PutAsJsonAsync("/assistente/limites", new { mensagensPorDia = mensagens, tetoMensal = teto }));
        }

        Assert.Equal(new LimitesBody(30, 5_000_000), await LimitesAsync(dono));
        static JsonElement Ler(string json) => JsonDocument.Parse(json).RootElement;
    }

    // ---- support ----

    /// <summary>An answer that says exactly what it used.</summary>
    internal static string[] ComUso(long entrada, long saida) =>
    [
        Linha(new { type = "message_start", message = new { id = "msg_1", type = "message", role = "assistant", content = Array.Empty<object>(), usage = new { input_tokens = entrada, output_tokens = 0 } } }),
        Linha(new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } }),
        Linha(new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = "ok" } }),
        Linha(new { type = "content_block_stop", index = 0 }),
        Linha(new { type = "message_delta", delta = new { stop_reason = "end_turn", stop_sequence = (string?)null }, usage = new { output_tokens = saida } }),
        Linha(new { type = "message_stop" }),
    ];

    private static async Task<LimitesBody> LimitesAsync(HttpClient cliente) => (await cliente.GetFromJsonAsync<LimitesBody>("/assistente/limites"))!;

    private static async Task LimitarAsync(HttpClient cliente, int mensagensPorDia, long? tetoMensal)
    {
        using var r = await cliente.PutAsJsonAsync("/assistente/limites", new { mensagensPorDia, tetoMensal });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static async Task<ConsumoBody> ConsumoAsync(HttpClient cliente) => (await cliente.GetFromJsonAsync<ConsumoBody>("/assistente/consumo"))!;

    private static async Task<List<AvisoBody>> AvisosAsync(HttpClient cliente) =>
        [.. (await cliente.GetFromJsonAsync<AvisosBody>("/avisos"))!.Itens.Where(a => a.Tipo.StartsWith("assistente.", StringComparison.Ordinal) && !a.Resolvida)];

    private async Task<int> ReservasAsync() => (await ConsultarAsync(OrgA, UnitA, "SELECT count(*)::integer FROM assistente_reservas", r => r.GetInt32(0))).Single();

    /// <summary>What a question with this text holds while it is answered, read from one that is.</summary>
    private async Task<long> ReservaDeUmaPerguntaAsync(HttpClient cliente, string texto)
    {
        var solta = new TaskCompletionSource();
        _provedor.Roteiro = async r =>
        {
            if (r.Method != HttpMethod.Post)
            {
                return null;
            }

            await solta.Task;
            return Sse(Fala("ok"));
        };
        var pergunta = PerguntarAsync(cliente, null, texto);
        await AteAsync(async () => await ReservasAsync() == 1);
        var reserva = (await ConsultarAsync(OrgA, UnitA, "SELECT tokens FROM assistente_reservas", r => r.GetInt64(0))).Single();
        solta.SetResult();
        await pergunta;
        return reserva;
    }

    /// <summary>Tokens spent earlier today by the owner.</summary>
    private Task UsarAsync(long tokens) =>
        NaCasaAsync(
            """
            INSERT INTO assistente_consumo (organizacao_id, dia, conta_id, unidade_id, mensagens, tokens) VALUES (@o, (now() AT TIME ZONE 'America/Sao_Paulo')::date, @c, @u, 0, @t)
            ON CONFLICT (organizacao_id, dia, conta_id, unidade_id) DO UPDATE SET tokens = assistente_consumo.tokens + EXCLUDED.tokens
            """,
            ("o", OrgA),
            ("c", DonoA),
            ("u", UnitA),
            ("t", tokens));

    private async Task NaCasaAsync(string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(_conexao);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
        await ExecAsync(tx, sql, args);
        await tx.CommitAsync();
    }

    private static async Task AteAsync(Func<Task<bool>> pronto)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await pronto())
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("it never happened");
    }
}
