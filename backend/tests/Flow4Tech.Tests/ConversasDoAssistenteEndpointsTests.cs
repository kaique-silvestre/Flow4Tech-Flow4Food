using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text;
using System.Text.Json;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0373 on the same host, database and simulated provider: the answer as it is written, the button of a screen the person may open, stopping, a provider that fails, continuing, reading again, deleting, the time
/// a conversation is kept, and the walls between people, units and organizations. No test calls a real provider.
/// </summary>
public sealed partial class AssistenteEndpointsTests
{
    private const string Pergunta = "Como fecho o caixa da pergunta-secreta?";

    private sealed record TelaBody(string Nome, string Caminho);

    private sealed record TrocaBody(Guid Id, string Pergunta, string Resposta, List<TelaBody> Telas, string Estado, string? Falha, List<CartaoBody>? Propostas = null);

    private sealed record ConversaBody(Guid Id, string Titulo, List<TrocaBody> Trocas);

    private sealed record ItemBody(Guid Id, string Titulo, DateTimeOffset UsadaEm);

    private sealed record SituacaoBody(bool Pronto);

    private sealed class RelogioMovel : IClock
    {
        public TimeSpan Adiante { get; set; }

        public DateTimeOffset UtcNow => TimeProvider.System.GetUtcNow() + Adiante;
    }

    // ---- the answer ----

    [Fact]
    public async Task The_answer_comes_in_pieces_is_kept_and_the_next_question_remembers_it()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        Responder(Fala("Abra o Caixa", " e toque em Fechar."));

        var eventos = await PerguntarAsync(dono, null, Pergunta);
        Assert.Equal(["inicio", "texto", "texto", "fim"], eventos.Select(e => e.Nome));
        Assert.Equal("Abra o Caixa e toque em Fechar.", Texto(eventos));
        Assert.Equal("completa", Campo(eventos[^1], "estado"));
        var id = Guid.Parse(Campo(eventos[0], "conversaId")!);

        var lida = await ConversaAsync(dono, id);
        Assert.Equal(Pergunta, lida.Titulo);
        Assert.Equal((Pergunta, "Abra o Caixa e toque em Fechar.", "completa", null), (lida.Trocas[0].Pergunta, lida.Trocas[0].Resposta, lida.Trocas[0].Estado, lida.Trocas[0].Falha));

        await PerguntarAsync(dono, id, "E depois?");
        Assert.Equal(2, (await ConversaAsync(dono, id)).Trocas.Count);
        Assert.Equal(id, Assert.Single(await ListaAsync(dono)).Id);

        // What the provider got: the past, the question, and nothing that says which house or person this is.
        var conversas = Conversas();
        var mensagens = conversas[1].RootElement.GetProperty("messages").EnumerateArray().Select(m => (m.GetProperty("role").GetString(), m.GetProperty("content").GetString())).ToList();
        Assert.Equal([("user", Pergunta), ("assistant", "Abra o Caixa e toque em Fechar."), ("user", "E depois?")], mensagens);
        foreach (var pedido in _provedor.Pedidos)
        {
            foreach (var segredo in new[] { OrgA, UnitA, DonoA }.Select(g => g.ToString("D")).Append("dono@a.test").Append(Chave).Append("Unidade a1"))
            {
                Assert.DoesNotContain(segredo, pedido.Corpo, StringComparison.OrdinalIgnoreCase);
            }
        }

        // The same instructions for every question, marked to be cached, with the guides of the system in them.
        var instrucoes = conversas.Select(c => c.RootElement.GetProperty("system")[0]).ToList();
        Assert.Equal(instrucoes[0].GetProperty("text").GetString(), instrucoes[1].GetProperty("text").GetString());
        Assert.Contains("Guia do caixa", instrucoes[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal("ephemeral", instrucoes[0].GetProperty("cache_control").GetProperty("type").GetString());

        // The text of a conversation is in its own tables and nowhere else.
        Assert.DoesNotContain("pergunta-secreta", _registro.Tudo, StringComparison.Ordinal);
        Assert.DoesNotContain("pergunta-secreta", string.Concat(await ConsultarAsync(OrgA, UnitA, "SELECT row_to_json(r)::text FROM auditoria_registros r", r => r.GetString(0))), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Asked_to_go_to_the_DRE_it_offers_the_screen_and_sends_the_step_back_unchanged()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        Responder(PedeTela("DRE", "Vou te levar."), Fala("O DRE está no botão."));

        var eventos = await PerguntarAsync(dono, null, "me leve ao DRE");
        Assert.Equal(["inicio", "texto", "tela", "texto", "fim"], eventos.Select(e => e.Nome));
        Assert.Equal(("DRE", "/gestao/relatorios?aba=dre"), (Campo(eventos[2], "nome"), Campo(eventos[2], "caminho")));
        Assert.Equal("Vou te levar.\n\nO DRE está no botão.", Texto(eventos));

        var troca = (await ConversaAsync(dono, Guid.Parse(Campo(eventos[0], "conversaId")!))).Trocas[0];
        Assert.Equal([new TelaBody("DRE", "/gestao/relatorios?aba=dre")], troca.Telas);

        // The model's own step goes back as it came, its signed thinking included, and the result goes as data.
        var volta = Conversas()[1].RootElement.GetProperty("messages");
        var passo = volta[1].GetProperty("content");
        Assert.Equal(("thinking", "", "assinatura-1"), (passo[0].GetProperty("type").GetString(), passo[0].GetProperty("thinking").GetString(), passo[0].GetProperty("signature").GetString()));
        Assert.Equal("""{"tela":"DRE"}""", passo[2].GetProperty("input").GetRawText());
        var resultado = Assert.Single(volta[2].GetProperty("content").EnumerateArray());
        Assert.Equal(("tool_result", "chamada-1", false), (resultado.GetProperty("type").GetString(), resultado.GetProperty("tool_use_id").GetString(), resultado.GetProperty("is_error").GetBoolean()));
        Assert.StartsWith("""{"dados":""", resultado.GetProperty("content").GetString(), StringComparison.Ordinal);

        var uso = Assert.Single(await UsosAsync());
        Assert.Equal(("abrir_tela", true), uso);
    }

    [Fact]
    public async Task Only_screens_the_person_may_open_are_offered_even_when_the_model_insists()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var perfil = await DarAsync(api, Garcom, "Salao com assistente", "ia:usar", "comanda:ver", "caixa:ver");
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);

        Responder(PedeTela("DRE"), Fala("Seu acesso não inclui o DRE."), PedeTela("/gestao/relatorios"), Fala("Não achei."), PedeTela("Caixa"), Fala("Pronto."));
        var negada = await PerguntarAsync(garcom, null, "me leve ao DRE");
        var inventada = await PerguntarAsync(garcom, null, "me leve aos relatorios");
        Assert.DoesNotContain("tela", negada.Concat(inventada).Select(e => e.Nome));
        var permitida = await PerguntarAsync(garcom, null, "me leve ao caixa");
        Assert.Equal("/salao/caixa", Campo(permitida.Single(e => e.Nome == "tela"), "caminho"));

        var oferecidas = Conversas()[0].RootElement.GetProperty("tools")[0];
        Assert.Equal(["Comandas", "Caixa"], oferecidas.GetProperty("input_schema").GetProperty("properties").GetProperty("tela").GetProperty("enum").EnumerateArray().Select(t => t.GetString()));
        Assert.DoesNotContain("DRE", oferecidas.GetRawText(), StringComparison.Ordinal);
        Assert.Equal([("abrir_tela", false), ("abrir_tela", false), ("abrir_tela", true)], await UsosAsync());

        // Read again after losing the access, the old button is gone.
        var id = Guid.Parse(Campo(permitida[0], "conversaId")!);
        Assert.Single((await ConversaAsync(garcom, id)).Trocas[0].Telas);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var pedido = new Pedinte(DonoA, OrgA, UnitA);
        Assert.Equal(ResultadoGestao.Ok, await perfis.RemoverAtribuicaoAsync(pedido, Garcom, perfil));
        await DarAsync(api, Garcom, "So o assistente", "ia:usar");
        using var semCaixa = await ClienteAsync(api, Garcom, OrgA, UnitA); // changing the access ended the session
        Assert.Empty((await ConversaAsync(semCaixa, id)).Trocas[0].Telas);
    }

    [Fact]
    public async Task A_model_that_never_stops_asking_for_tools_is_made_to_answer()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? Sse(PedeTela("Caixa")) : null);

        var eventos = await PerguntarAsync(dono, null, "caixa");
        Assert.Single(eventos, e => e.Nome == "tela"); // the same screen is offered once
        Assert.Equal("completa", Campo(eventos[^1], "estado"));
        Assert.Equal(8, (await UsosAsync()).Count);
        var escolhas = Conversas().Select(c => c.RootElement.GetProperty("tool_choice").GetProperty("type").GetString()).ToList();
        Assert.Equal(Enumerable.Repeat("auto", 8).Append("none"), escolhas);
    }

    // ---- stopping and failing ----

    [Fact]
    public async Task Stopping_in_the_middle_keeps_what_was_written_and_the_conversation_goes_on()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var cano = new Pipe();
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(cano.Reader.AsStream()) } : null);
        await cano.Writer.WriteAsync(Encoding.UTF8.GetBytes(string.Concat(Fala("Primeiro, conte o dinheiro").Take(3))));

        Guid id;
        using (var pedido = new HttpRequestMessage(HttpMethod.Post, "/assistente/conversas") { Content = JsonContent.Create(new { texto = Pergunta }) })
        using (var resposta = await dono.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead))
        await using (var corpo = await resposta.Content.ReadAsStreamAsync())
        {
            await using var eventos = SseParser.Create(corpo).EnumerateAsync().GetAsyncEnumerator();
            Assert.True(await eventos.MoveNextAsync());
            id = JsonDocument.Parse(eventos.Current.Data).RootElement.GetProperty("conversaId").GetGuid();
            Assert.True(await eventos.MoveNextAsync());
            Assert.Equal("texto", eventos.Current.EventType);
            Assert.Equal("andamento", (await ConversaAsync(dono, id)).Trocas[0].Estado); // another tab reading it now
        }

        var parada = await EsperarAsync(dono, id, "interrompida");
        Assert.Equal("Primeiro, conte o dinheiro", parada.Resposta);

        Responder(Fala("Depois, confira."));
        await PerguntarAsync(dono, id, "continue");
        Assert.Equal(["interrompida", "completa"], (await ConversaAsync(dono, id)).Trocas.Select(t => t.Estado));
        Assert.Equal(3, Conversas()[^1].RootElement.GetProperty("messages").GetArrayLength());
    }

    [Theory]
    [InlineData(401, "authentication_error", "chave-recusada")]
    [InlineData(402, "billing_error", "sem-credito")]
    [InlineData(429, "rate_limit_error", "muitos-pedidos")]
    [InlineData(404, "not_found_error", "modelo-recusado")]
    [InlineData(400, "invalid_request_error", "provedor-fora")]
    [InlineData(529, "overloaded_error", "provedor-fora")]
    public async Task A_provider_that_says_no_leaves_the_question_marked_with_a_plain_code(int status, string tipo, string esperado)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? ProvedorSimulado.Erro(status, tipo) : null);

        var eventos = await PerguntarAsync(dono, null, Pergunta);
        Assert.Equal(("falhou", esperado), (Campo(eventos[^1], "estado"), Campo(eventos[^1], "falha")));
        var troca = (await ConversaAsync(dono, Guid.Parse(Campo(eventos[0], "conversaId")!))).Trocas[0];
        Assert.Equal(("falhou", esperado, ""), (troca.Estado, troca.Falha, troca.Resposta));
        Assert.DoesNotContain("texto do provedor", _registro.Tudo + string.Concat(eventos.Select(e => e.Dados.GetRawText())), StringComparison.Ordinal);
        Assert.DoesNotContain(Chave, _registro.Tudo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cai", "falhou", "provedor-fora")]
    [InlineData("erro", "falhou", "muitos-pedidos")]
    [InlineData("lixo", "falhou", "provedor-fora")]
    [InlineData("recusa", "falhou", "recusou")]
    [InlineData("corta", "interrompida", null)]
    public async Task An_answer_that_breaks_in_the_middle_keeps_its_beginning(string como, string estado, string? falha)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var comeco = Fala("Começo").Take(3);
        Responder([.. comeco, .. como switch
        {
            "erro" => [Linha(new { type = "error", error = new { type = "rate_limit_error", message = "texto do provedor" } })],
            "lixo" => ["data: <html>\n\n"],
            "recusa" => Final("refusal"),
            "corta" => Final("max_tokens"),
            _ => Array.Empty<string>(),
        }]);

        var eventos = await PerguntarAsync(dono, null, Pergunta);
        Assert.Equal((estado, falha), (Campo(eventos[^1], "estado"), Campo(eventos[^1], "falha")));
        var troca = (await ConversaAsync(dono, Guid.Parse(Campo(eventos[0], "conversaId")!))).Trocas[0];
        Assert.Equal((estado, falha, "Começo"), (troca.Estado, troca.Falha, troca.Resposta));
    }

    [Fact]
    public async Task An_answer_nobody_is_writing_any_more_is_read_as_interrupted_and_does_not_hold_the_conversation()
    {
        var relogio = new RelogioMovel();
        await using var api = Host(s => s.Replace(ServiceDescriptor.Singleton<IClock>(relogio)));
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        Responder(Fala("ok"));
        var id = Guid.Parse(Campo((await PerguntarAsync(dono, null, "oi"))[0], "conversaId")!);
        await using (var source = NpgsqlDataSource.Create(_conexao))
        {
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
            await ExecAsync(tx, "UPDATE assistente_trocas SET estado = 'andamento', resposta = ''"); // the server went down while answering
            await tx.CommitAsync();
        }

        Assert.Equal("andamento", (await ConversaAsync(dono, id)).Trocas[0].Estado);
        relogio.Adiante = TimeSpan.FromMinutes(6);
        using var depois = await ClienteAsync(api, DonoA, OrgA, UnitA);
        Assert.Equal("interrompida", (await ConversaAsync(depois, id)).Trocas[0].Estado);
        await PerguntarAsync(depois, id, "e agora?");
        Assert.Equal(["interrompida", "completa"], (await ConversaAsync(depois, id)).Trocas.Select(t => t.Estado));
    }

    // ---- whose it is ----

    [Fact]
    public async Task A_conversation_is_only_of_who_wrote_it_in_that_unit()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var donoNaOutraUnidade = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        using var donoB = await ClienteAsync(api, DonoB, OrgB, UnitB);
        await SalvaAsync(dono, Chave);
        await SalvaAsync(donoB, OutraChave);
        await DarAsync(api, Garcom, "Assistente", "ia:usar");
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);
        Responder(Fala("Resposta do garcom"));
        var doGarcom = Guid.Parse(Campo((await PerguntarAsync(garcom, null, Pergunta))[0], "conversaId")!);
        var doDono = Guid.Parse(Campo((await PerguntarAsync(dono, null, "minha"))[0], "conversaId")!);
        var antes = _provedor.Pedidos.Count;

        foreach (var (intruso, alvo) in new[] { (dono, doGarcom), (garcom, doDono), (donoNaOutraUnidade, doDono), (donoB, doGarcom), (donoB, doDono) })
        {
            var endereco = $"/assistente/conversas/{alvo:D}";
            using var ler = await intruso.GetAsync(new Uri(endereco, UriKind.Relative));
            using var apagar = await intruso.DeleteAsync(new Uri(endereco, UriKind.Relative));
            using var continuar = await intruso.PostAsJsonAsync(endereco + "/perguntas", new { texto = "e ai?" });
            Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound], new[] { ler, apagar, continuar }.Select(r => r.StatusCode));
            Assert.DoesNotContain(await ListaAsync(intruso), c => c.Id == alvo);
        }

        Assert.Equal(antes, _provedor.Pedidos.Count);
        Assert.Equal("Resposta do garcom", (await ConversaAsync(garcom, doGarcom)).Trocas.Single().Resposta);
        Assert.Single((await ConversaAsync(dono, doDono)).Trocas);
    }

    [Fact]
    public async Task Deleting_takes_the_text_away_for_real()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        Responder(Fala("ok"));
        var id = Guid.Parse(Campo((await PerguntarAsync(dono, null, Pergunta))[0], "conversaId")!);
        var endereco = new Uri($"/assistente/conversas/{id:D}", UriKind.Relative);
        using var apagada = await dono.DeleteAsync(endereco);
        using var deNovo = await dono.DeleteAsync(endereco);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NotFound), (apagada.StatusCode, deNovo.StatusCode));
        Assert.Equal(0L, await QuantasAsync(OrgA, UnitA));
        Assert.Equal(1, (await AuditoriaAsync(OrgA)).Count(t => t.Acao == "ia:conversa-apagar"));
    }

    [Fact]
    public async Task Expired_conversations_disappear_at_once_and_are_deleted_by_the_round_each_unit_with_its_own_time()
    {
        var relogio = new RelogioMovel();
        await using var api = Host(s => s.Replace(ServiceDescriptor.Singleton<IClock>(relogio)));
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var donoB = await ClienteAsync(api, DonoB, OrgB, UnitB);
        await SalvaAsync(dono, Chave);
        await SalvaAsync(donoB, OutraChave);
        using (var regra = await donoB.PutAsJsonAsync("/configuracoes/assistente.retencao-dias", new { camada = "organizacao", valor = "7" }))
        {
            Assert.True(regra.IsSuccessStatusCode, await regra.Content.ReadAsStringAsync());
        }

        Responder(Fala("ok"));
        await PerguntarAsync(dono, null, "antiga");
        await PerguntarAsync(donoB, null, "antiga");
        var servico = api.Services.GetRequiredService<ConversasDoAssistente>();
        Assert.Equal(0, await servico.ApagarVencidasAsync());

        // Past the time the conversation is gone for whoever reads, before any round runs. Read as the person would: the session of the test is older than that, so the service is asked directly.
        relogio.Adiante = TimeSpan.FromDays(8);
        Assert.Empty(await servico.ListarAsync(new Pedinte(DonoB, OrgB, UnitB)));
        Assert.Single(await servico.ListarAsync(new Pedinte(DonoA, OrgA, UnitA)));
        Assert.Equal(1, await servico.ApagarVencidasAsync());
        Assert.Equal((1L, 0L), (await QuantasAsync(OrgA, UnitA), await QuantasAsync(OrgB, UnitB)));

        relogio.Adiante = TimeSpan.FromDays(91);
        Assert.Equal(1, await servico.ApagarVencidasAsync());
        Assert.Equal(0L, await QuantasAsync(OrgA, UnitA));
    }

    // ---- without a key, and what is refused ----

    [Fact]
    public async Task Without_a_key_nothing_is_asked_nor_stored_and_a_unit_without_AI_stays_without()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var naPraia = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        Assert.False(await ProntoAsync(dono));
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await dono.PostAsJsonAsync("/assistente/conversas", new { texto = Pergunta }));
        Assert.Equal(0L, await QuantasAsync(OrgA, UnitA));
        Assert.Empty(_provedor.Pedidos);

        await SalvaAsync(dono, Chave);
        using (var semIa = await naPraia.PutAsync(new Uri("/assistente/unidade/sem-ia", UriKind.Relative), null))
        {
            Assert.Equal(HttpStatusCode.NoContent, semIa.StatusCode);
        }

        Assert.Equal((true, false), (await ProntoAsync(dono), await ProntoAsync(naPraia)));

        // A unit's own key is the one used there.
        using (var propria = await SalvarAsync(naPraia, OutraChave, camada: "unidade"))
        {
            Assert.Equal(HttpStatusCode.NoContent, propria.StatusCode);
        }

        Responder(Fala("ok"));
        await PerguntarAsync(naPraia, null, "oi");
        Assert.Equal($"Bearer {OutraChave}", _provedor.Pedidos.Last().Autorizacao);
    }

    [Fact]
    public async Task An_empty_or_too_long_question_is_refused_before_anything()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var antes = _provedor.Pedidos.Count;
        foreach (var texto in new[] { null, "", "  \n ", "\0", new string('a', 2001) })
        {
            await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await dono.PostAsJsonAsync("/assistente/conversas", new { texto }));
        }

        Assert.Equal(antes, _provedor.Pedidos.Count);
        Assert.Equal(0L, await QuantasAsync(OrgA, UnitA));
    }

    // ---- support ----

    private sealed record Evento(string Nome, JsonElement Dados);

    private sealed record Pedinte(Guid UserId, Guid Org, Guid Unidade) : IRequestContext
    {
        public Guid SessionId { get; init; } = Guid.NewGuid();

        public OrganizationContext Organization => new(Org, Unidade);
    }

    /// <summary>What the provider streams, one list of events per step, in order; the last one repeats.</summary>
    private void Responder(params string[][] passos)
    {
        var fila = new Queue<string[]>(passos);
        _provedor.Roteiro = r => Task.FromResult<HttpResponseMessage?>(r.Method == HttpMethod.Post ? Sse(fila.Count > 1 ? fila.Dequeue() : fila.Peek()) : null);
    }

    internal static HttpResponseMessage Sse(string[] linhas) => new(HttpStatusCode.OK) { Content = new StringContent(string.Concat(linhas), Encoding.UTF8, "text/event-stream") };

    private static string Linha(object dados)
    {
        var json = JsonSerializer.Serialize(dados);
        return $"event: {JsonDocument.Parse(json).RootElement.GetProperty("type").GetString()}\ndata: {json}\n\n";
    }

    private static string[] Final(string motivo) =>
    [
        Linha(new { type = "content_block_stop", index = 0 }),
        Linha(new { type = "message_delta", delta = new { stop_reason = motivo, stop_sequence = (string?)null }, usage = new { output_tokens = 5 } }),
        Linha(new { type = "message_stop" }),
    ];

    internal static string[] Fala(params string[] pedacos) =>
    [
        Linha(new { type = "message_start", message = new { id = "msg_1", type = "message", role = "assistant", content = Array.Empty<object>(), usage = new { input_tokens = 10 } } }),
        Linha(new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } }),
        .. pedacos.Select(p => Linha(new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = p } })),
        .. Final("end_turn"),
    ];

    /// <summary>A step with signed thinking, some words and the request of a screen, its input cut in pieces.</summary>
    private static string[] PedeTela(string tela, string? antes = null) =>
    [
        Linha(new { type = "message_start", message = new { id = "msg_1", type = "message", role = "assistant", content = Array.Empty<object>() } }),
        Linha(new { type = "content_block_start", index = 0, content_block = new { type = "thinking", thinking = "", signature = "" } }),
        Linha(new { type = "content_block_delta", index = 0, delta = new { type = "signature_delta", signature = "assinatura-1" } }),
        Linha(new { type = "content_block_stop", index = 0 }),
        Linha(new { type = "content_block_start", index = 1, content_block = new { type = "text", text = "" } }),
        .. antes is null ? Array.Empty<string>() : [Linha(new { type = "content_block_delta", index = 1, delta = new { type = "text_delta", text = antes } })],
        Linha(new { type = "content_block_start", index = 2, content_block = new { type = "tool_use", id = "chamada-1", name = "abrir_tela", input = new { } } }),
        Linha(new { type = "content_block_delta", index = 2, delta = new { type = "input_json_delta", partial_json = "{\"tela\":" } }),
        Linha(new { type = "content_block_delta", index = 2, delta = new { type = "input_json_delta", partial_json = JsonSerializer.Serialize(tela) + "}" } }),
        .. Final("tool_use"),
    ];

    /// <summary>The questions that reached the provider, without the check made when the key was saved.</summary>
    private List<JsonDocument> Conversas() => [.. _provedor.Pedidos.Where(p => p.Metodo == "POST").Select(p => JsonDocument.Parse(p.Corpo)).Where(d => d.RootElement.TryGetProperty("stream", out _))];

    private static async Task<List<Evento>> PerguntarAsync(HttpClient cliente, Guid? conversa, string texto)
    {
        using var resposta = await cliente.PostAsJsonAsync(conversa is { } id ? $"/assistente/conversas/{id:D}/perguntas" : "/assistente/conversas", new { texto });
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, $"{resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        Assert.Equal("text/event-stream", resposta.Content.Headers.ContentType?.MediaType);
        var eventos = new List<Evento>();
        await foreach (var e in SseParser.Create(await resposta.Content.ReadAsStreamAsync()).EnumerateAsync())
        {
            eventos.Add(new Evento(e.EventType, JsonDocument.Parse(e.Data).RootElement));
        }

        return eventos;
    }

    private static string? Campo(Evento evento, string nome) => evento.Dados.GetProperty(nome).GetString();

    private static string Texto(IEnumerable<Evento> eventos) => string.Concat(eventos.Where(e => e.Nome == "texto").Select(e => Campo(e, "texto")));

    private static async Task<ConversaBody> ConversaAsync(HttpClient cliente, Guid id) => (await cliente.GetFromJsonAsync<ConversaBody>($"/assistente/conversas/{id:D}"))!;

    private static async Task<List<ItemBody>> ListaAsync(HttpClient cliente) => (await cliente.GetFromJsonAsync<List<ItemBody>>("/assistente/conversas"))!;

    private static async Task<bool> ProntoAsync(HttpClient cliente) => (await cliente.GetFromJsonAsync<SituacaoBody>("/assistente/situacao"))!.Pronto;

    private static async Task<TrocaBody> EsperarAsync(HttpClient cliente, Guid conversa, string estado)
    {
        for (var i = 0; i < 100; i++)
        {
            if ((await ConversaAsync(cliente, conversa)).Trocas[^1] is { } troca && troca.Estado == estado)
            {
                return troca;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"the answer never became {estado}");
    }

    private async Task<List<(string Ferramenta, bool Permitida)>> UsosAsync() =>
        await ConsultarAsync(OrgA, UnitA, "SELECT objeto_id, (depois->>'permitida')::boolean FROM auditoria_registros WHERE acao = 'ia:ferramenta-usar' ORDER BY sequencia", r => (r.GetString(0), r.GetBoolean(1)));

    private async Task<long> QuantasAsync(Guid org, Guid unidade) =>
        (await ConsultarAsync(org, unidade, "SELECT (SELECT count(*) FROM assistente_conversas) + (SELECT count(*) FROM assistente_trocas WHERE NOT EXISTS (SELECT 1 FROM assistente_conversas))", r => r.GetInt64(0))).Single();

    private static async Task<Guid> DarAsync(WebApplicationFactory<Program> api, Guid pessoa, string nome, params string[] permissoes)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var pedido = new Pedinte(DonoA, OrgA, UnitA);
        var criado = await perfis.CriarAsync(pedido, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
        Assert.Equal(ResultadoGestao.Ok, criado.Resultado);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(pedido, pessoa, criado.Id!.Value));
        return criado.Id.Value;
    }
}
