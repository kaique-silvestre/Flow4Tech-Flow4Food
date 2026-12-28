using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0233: events and tasks with recurrence through the real authenticated routes against PostgreSQL: all-day and timed events, series with skip / this one / this and the following / all, tasks
/// with completion and lateness, who may mark what, and the denied and cross-organization cases. Same fixture as the comandas (its accounts are the responsible people).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private sealed record CalOcorrenciaBody(Guid ItemId, string Tipo, string Titulo, string? Descricao, DateOnly Data, bool DiaInteiro, string? HoraInicio, string? HoraFim, string? Cor, Guid? UnidadeId, List<Guid> Responsaveis, bool Recorrente, DateOnly DataOriginal, bool Editada, bool Concluida, bool Atrasada);

    private sealed record CalItemBody(Guid Id, string Tipo, string Titulo, string? Descricao, DateOnly Data, bool DiaInteiro, string? HoraInicio, string? HoraFim, string? Cor, Guid? UnidadeId, CalRecorrenciaBody? Recorrencia, bool Concluida, List<Guid> Responsaveis, int Versao, bool DaOrganizacao);

    private sealed record CalRecorrenciaBody(string Frequencia, int Intervalo, DateOnly? TerminaEm, int? Ocorrencias);

    private static readonly DateOnly CalSegunda = new(2030, 1, 7);

    private static async Task<CalItemBody> CalItemAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/calendario/itens", token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CalItemBody>())!;
    }

    private static async Task<List<CalOcorrenciaBody>> CalListaAsync(HttpClient client, string token, DateOnly de, DateOnly ate, string extra = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"/calendario?de={de:yyyy-MM-dd}&ate={ate:yyyy-MM-dd}{extra}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CalOcorrenciaBody>>())!;
    }

    private static async Task<CalItemBody> CalObterAsync(HttpClient client, string token, Guid id)
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"/calendario/itens/{id}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CalItemBody>())!;
    }

    private static object CalEvento(string titulo, DateOnly data, object? recorrencia = null, Guid[]? responsaveis = null) =>
        new { tipo = "evento", titulo, data, horaInicio = "20:00", horaFim = "22:00", cor = "#3366ff", recorrencia, responsaveis = responsaveis ?? [] };

    private static object CalTarefa(string titulo, DateOnly data, Guid[] responsaveis, object? recorrencia = null) =>
        new { tipo = "tarefa", titulo, data, diaInteiro = true, recorrencia, responsaveis };

    private async Task<(string Gestor, string Funcionario)> CalPerfisAsync(Api api)
    {
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new Flow4Tech.Kernel.OrganizationContext(OrgA, UnitA));
        var gestor = await perfis.CriarAsync(dono, "Agenda gestor", [new RegraDeAcesso(RuleEffect.Allow, "calendario:ver"), new RegraDeAcesso(RuleEffect.Allow, "calendario:gerenciar"), new RegraDeAcesso(RuleEffect.Allow, "calendario:concluir-tarefa")]);
        var funcionario = await perfis.CriarAsync(dono, "Agenda funcionario", [new RegraDeAcesso(RuleEffect.Allow, "calendario:ver"), new RegraDeAcesso(RuleEffect.Allow, "calendario:concluir-tarefa")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Supervisor, gestor.Id!.Value));
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Garcom, funcionario.Id!.Value));
        return (await MintAsync(api, Supervisor, OrgA), await MintAsync(api, Garcom, OrgA));
    }

    [Fact]
    public async Task Events_are_created_all_day_or_timed_listed_by_window_filtered_edited_deleted_and_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        var show = await CalItemAsync(client, t.Dono, CalEvento("  Show de samba ", CalSegunda.AddDays(2), responsaveis: [Garcom]));
        var feriado = await CalItemAsync(client, t.Dono, new { tipo = "Evento", titulo = "Feriado", data = CalSegunda, diaInteiro = true, daOrganizacao = true });
        Assert.Equal(("Show de samba", "20:00", "22:00", "#3366FF", 1), (show.Titulo, show.HoraInicio, show.HoraFim, show.Cor, show.Versao));
        Assert.True(feriado.DiaInteiro);

        var semana = await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(6));
        Assert.Equal(["Feriado", "Show de samba"], semana.Select(o => o.Titulo));
        Assert.Empty(await CalListaAsync(client, t.Dono, CalSegunda.AddDays(7), CalSegunda.AddDays(30)));
        Assert.Equal(["Feriado", "Show de samba"], (await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(6), "&soUnidadeAtiva=true")).Select(o => o.Titulo));
        Assert.Equal((null, UnitA), (feriado.UnidadeId, show.UnidadeId));
        Assert.Equal(["Show de samba"], (await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(6), $"&responsavelId={Garcom}")).Select(o => o.Titulo));
        Assert.Empty(await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(6), "&tipo=tarefa"));

        var corpo = new { item = CalEvento("Show de pagode", CalSegunda.AddDays(3)), versao = 1 };
        using (var alterado = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{show.Id}", t.Dono, corpo))
        {
            Assert.Equal(HttpStatusCode.OK, alterado.StatusCode);
            var item = (await alterado.Content.ReadFromJsonAsync<CalItemBody>())!;
            Assert.Equal(("Show de pagode", CalSegunda.AddDays(3), 2, 0), (item.Titulo, item.Data, item.Versao, item.Responsaveis.Count));
        }

        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{show.Id}", t.Dono, corpo, HttpStatusCode.Conflict, "versao-desatualizada");
        await ExpectAsync(client, HttpMethod.Delete, $"/calendario/itens/{feriado.Id}", t.Dono, null, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Get, $"/calendario/itens/{feriado.Id}", t.Dono, null, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(["Show de pagode"], (await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(6))).Select(o => o.Titulo));
        Assert.Equal(
            ["calendario:criar", "calendario:alterar"],
            await QueryAsync(OrgA, UnitA, $"SELECT acao FROM auditoria_registros WHERE objeto_id = '{show.Id:D}' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Equal(1, await CountAsync($"auditoria_registros WHERE acao = 'calendario:excluir' AND objeto_id = '{feriado.Id:D}'"));
    }

    [Fact]
    public async Task Bad_input_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var ok = await CalItemAsync(client, t.Dono, CalEvento("Ok", CalSegunda));

        foreach (var corpo in new object[]
        {
            new { tipo = "evento", titulo = "", data = CalSegunda, diaInteiro = true },
            new { tipo = "reuniao", titulo = "X", data = CalSegunda, diaInteiro = true },
            new { tipo = "evento", titulo = "X", diaInteiro = true },
            new { tipo = "evento", titulo = "X", data = CalSegunda },
            new { tipo = "evento", titulo = "X", data = CalSegunda, horaInicio = "9h" },
            new { tipo = "tarefa", titulo = "X", data = CalSegunda, horaInicio = "10:00", horaFim = "09:00" },
            new { tipo = "evento", titulo = "X", data = CalSegunda, horaInicio = "10:00", horaFim = "10:00" },
            new { tipo = "evento", titulo = "X", data = CalSegunda, diaInteiro = true, horaInicio = "10:00" },
            new { tipo = "evento", titulo = "X", data = CalSegunda, diaInteiro = true, cor = "azul" },
            new { tipo = "evento", titulo = "X", data = CalSegunda, diaInteiro = true, responsaveis = new[] { DonoB } },
            new { tipo = "evento", titulo = "X", data = CalSegunda, diaInteiro = true, recorrencia = new { frequencia = "quinzenal", intervalo = 1 } },
            new { tipo = "evento", titulo = "X", data = CalSegunda, diaInteiro = true, recorrencia = new { frequencia = "diaria", intervalo = 1, terminaEm = CalSegunda.AddDays(3), ocorrencias = 3 } },
        })
        {
            await ExpectAsync(client, HttpMethod.Post, "/calendario/itens", t.Dono, corpo, HttpStatusCode.BadRequest, "invalido");
        }

        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{ok.Id}", t.Dono, new { item = CalEvento("Ok", CalSegunda), escopo = "sempre", versao = 1 }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{Guid.NewGuid()}", t.Dono, new { item = CalEvento("Ok", CalSegunda), versao = 1 }, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Get, $"/calendario?de={CalSegunda:yyyy-MM-dd}&ate={CalSegunda.AddDays(500):yyyy-MM-dd}", t.Dono, null, HttpStatusCode.BadRequest, "janela-invalida");
        await ExpectAsync(client, HttpMethod.Get, $"/calendario?de={CalSegunda:yyyy-MM-dd}&ate={CalSegunda.AddDays(-1):yyyy-MM-dd}", t.Dono, null, HttpStatusCode.BadRequest, "janela-invalida");
        Assert.Equal(1, await CountAsync("calendario_itens"));
        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao LIKE 'calendario:%'"));
    }

    [Fact]
    public async Task A_series_is_skipped_edited_for_one_for_the_following_and_for_all_with_exceptions_stored_only_when_edited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var serie = await CalItemAsync(client, t.Dono, CalEvento("Reuniao", CalSegunda, new { frequencia = "semanal", intervalo = 1, ocorrencias = 6 }, [Garcom]));
        var fim = CalSegunda.AddDays(60);
        var url = $"/calendario/itens/{serie.Id}";

        Assert.Equal(6, (await CalListaAsync(client, t.Dono, CalSegunda, fim)).Count);
        Assert.Equal(0, await CountAsync("calendario_excecoes"));

        // Skip the 2nd; the series stays.
        await ExpectAsync(client, HttpMethod.Delete, $"{url}?escopo=esta&dataOcorrencia={CalSegunda.AddDays(7):yyyy-MM-dd}", t.Dono, null, HttpStatusCode.NoContent);
        Assert.Equal(5, (await CalListaAsync(client, t.Dono, CalSegunda, fim)).Count);
        Assert.Equal(1, await CountAsync("calendario_excecoes"));

        // A date the series does not produce is not an occurrence.
        await ExpectAsync(client, HttpMethod.Delete, $"{url}?escopo=esta&dataOcorrencia={CalSegunda.AddDays(1):yyyy-MM-dd}", t.Dono, null, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Delete, $"{url}?escopo=esta", t.Dono, null, HttpStatusCode.BadRequest, "invalido");

        // Only the 3rd: another title and day (moved), the rest untouched.
        var terceira = CalSegunda.AddDays(14);
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { item = CalEvento("Reuniao especial", terceira.AddDays(1)), escopo = "esta", dataOcorrencia = terceira, versao = 1 }, HttpStatusCode.OK);
        var depoisDaTerceira = await CalListaAsync(client, t.Dono, CalSegunda, fim);
        var especial = Assert.Single(depoisDaTerceira, o => o.Editada);
        Assert.Equal(("Reuniao especial", terceira.AddDays(1), terceira, true), (especial.Titulo, especial.Data, especial.DataOriginal, especial.Recorrente));
        Assert.Equal([Garcom], especial.Responsaveis);
        Assert.Equal(5, depoisDaTerceira.Count);
        Assert.Equal(2, await CountAsync("calendario_excecoes"));
        Assert.Equal(1, (await CalObterAsync(client, t.Dono, serie.Id)).Versao);

        // This one and the following (from the 4th): the old series ends the day before, a new one starts, the exceptions from there on go away.
        var quarta = CalSegunda.AddDays(21);
        using (var nova = await SendAsync(client, HttpMethod.Put, url, t.Dono, new { item = CalEvento("Reuniao nova", quarta, new { frequencia = "semanal", intervalo = 2 }), escopo = "esta-e-seguintes", dataOcorrencia = quarta, versao = 1 }))
        {
            Assert.Equal(HttpStatusCode.OK, nova.StatusCode);
            var item = (await nova.Content.ReadFromJsonAsync<CalItemBody>())!;
            Assert.NotEqual(serie.Id, item.Id);
            Assert.Equal(quarta, item.Data);
        }

        var antiga = await CalObterAsync(client, t.Dono, serie.Id);
        Assert.Equal((quarta.AddDays(-1), null, 2), (antiga.Recorrencia!.TerminaEm, antiga.Recorrencia.Ocorrencias, antiga.Versao));
        var lista = await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda.AddDays(60));
        Assert.Equal(["Reuniao", "Reuniao especial", "Reuniao nova", "Reuniao nova", "Reuniao nova"], lista.Select(o => o.Titulo));
        Assert.Equal(quarta.AddDays(14), lista.Where(o => o.Titulo == "Reuniao nova").ElementAt(1).Data);

        // All of the old series: the title changes everywhere, the skip and the move stay (their dates are still produced).
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { item = CalEvento("Reuniao semanal", CalSegunda, new { frequencia = "semanal", intervalo = 1, terminaEm = quarta.AddDays(-1) }), escopo = "todas", versao = 2 }, HttpStatusCode.OK);
        var antigas = (await CalListaAsync(client, t.Dono, CalSegunda, quarta.AddDays(-1))).Where(o => o.ItemId == serie.Id).ToList();
        Assert.Equal(["Reuniao semanal", "Reuniao especial"], antigas.Select(o => o.Titulo));

        // Moving the start so the exceptions' dates are no longer produced drops them.
        await ExpectAsync(client, HttpMethod.Put, url, t.Dono, new { item = CalEvento("Reuniao diaria", CalSegunda.AddDays(1), new { frequencia = "semanal", intervalo = 1, terminaEm = quarta.AddDays(-1) }), escopo = "todas", versao = 3 }, HttpStatusCode.OK);
        Assert.Equal(0, await CountAsync($"calendario_excecoes WHERE item_id = '{serie.Id:D}'"));

        // Delete this and the following from the new series' 2nd occurrence; then all of it.
        var nova2 = (await CalListaAsync(client, t.Dono, quarta, quarta.AddDays(60))).First(o => o.Titulo == "Reuniao nova");
        await ExpectAsync(client, HttpMethod.Delete, $"/calendario/itens/{nova2.ItemId}?escopo=esta-e-seguintes&dataOcorrencia={nova2.DataOriginal.AddDays(14):yyyy-MM-dd}", t.Dono, null, HttpStatusCode.NoContent);
        Assert.Single(await CalListaAsync(client, t.Dono, quarta, quarta.AddDays(60)), o => o.ItemId == nova2.ItemId);
        await ExpectAsync(client, HttpMethod.Delete, $"/calendario/itens/{nova2.ItemId}?escopo=todas", t.Dono, null, HttpStatusCode.NoContent);
        Assert.DoesNotContain(await CalListaAsync(client, t.Dono, quarta, quarta.AddDays(60)), o => o.ItemId == nova2.ItemId);
        Assert.True(await CountAsync("auditoria_registros WHERE acao IN ('calendario:alterar', 'calendario:excluir')") >= 7);
    }

    [Fact]
    public async Task A_late_open_task_is_flagged_and_each_person_marks_only_their_own_while_a_manager_marks_any()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (gestor, funcionario) = await CalPerfisAsync(api);
        var passado = new DateOnly(2020, 3, 2);

        var minha = await CalItemAsync(client, gestor, CalTarefa("Contar gelo", passado, [Garcom]));
        var alheia = await CalItemAsync(client, gestor, CalTarefa("Limpar chopeira", passado, [Supervisor]));
        var futura = await CalItemAsync(client, gestor, CalTarefa("Pedir copos", new DateOnly(2090, 1, 1), [Garcom]));

        var antes = await CalListaAsync(client, funcionario, passado, passado.AddDays(1));
        Assert.Equal([(true, false), (true, false)], antes.Select(o => (o.Atrasada, o.Concluida)));
        Assert.DoesNotContain(antes, o => o.Titulo == "Pedir copos");
        Assert.False((await CalListaAsync(client, funcionario, futura.Data, futura.Data)).Single().Atrasada);

        // A funcionario (no manage permission) marks only the tasks they answer for.
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{minha.Id}/concluir", funcionario, new { }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{alheia.Id}/concluir", funcionario, new { }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{Guid.NewGuid()}/concluir", funcionario, new { }, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{minha.Id}", funcionario, new { item = CalTarefa("Contar gelo", passado, [Garcom]), versao = 2 }, HttpStatusCode.Forbidden);
        var depois = (await CalListaAsync(client, funcionario, passado, passado.AddDays(1))).ToDictionary(o => o.Titulo);
        Assert.Equal((true, false), (depois["Contar gelo"].Concluida, depois["Contar gelo"].Atrasada));
        Assert.Equal((false, true), (depois["Limpar chopeira"].Concluida, depois["Limpar chopeira"].Atrasada));

        // A manager marks anyone's, and unmarking puts it back as late.
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{alheia.Id}/concluir", gestor, new { }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{minha.Id}/concluir", gestor, new { concluida = false }, HttpStatusCode.NoContent);
        var fim = (await CalListaAsync(client, gestor, passado, passado.AddDays(1))).ToDictionary(o => o.Titulo);
        Assert.Equal([(true, false), (false, true)], new[] { fim["Limpar chopeira"], fim["Contar gelo"] }.Select(o => (o.Concluida, o.Atrasada)));
        Assert.Equal(3, await CountAsync("auditoria_registros WHERE acao = 'calendario:concluir-tarefa'"));

        // An event is not a task.
        var evento = await CalItemAsync(client, gestor, CalEvento("Show", passado));
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{evento.Id}/concluir", gestor, new { }, HttpStatusCode.NotFound);
        Assert.False(Assert.Single(await CalListaAsync(client, gestor, passado, passado, "&tipo=evento")).Atrasada);
    }

    [Fact]
    public async Task A_repeating_task_is_completed_per_occurrence()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (gestor, funcionario) = await CalPerfisAsync(api);
        var passado = new DateOnly(2020, 3, 2);
        var diaria = await CalItemAsync(client, gestor, CalTarefa("Abrir caixa", passado, [Garcom], new { frequencia = "diaria", intervalo = 1, ocorrencias = 4 }));
        var url = $"/calendario/itens/{diaria.Id}/concluir";

        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { data = passado.AddDays(10) }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { data = passado.AddDays(1) }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { data = passado.AddDays(2) }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { data = passado.AddDays(2), concluida = false }, HttpStatusCode.NoContent);

        var lista = await CalListaAsync(client, funcionario, passado, passado.AddDays(10));
        Assert.Equal([(false, true), (true, false), (false, true), (false, true)], lista.Select(o => (o.Concluida, o.Atrasada)));
        Assert.Equal(1, await CountAsync("calendario_excecoes"));
        Assert.Equal(3, await CountAsync("auditoria_registros WHERE acao = 'calendario:concluir-tarefa'"));
    }

    [Fact]
    public async Task The_calendar_routes_are_denied_without_the_permission_and_never_cross_organizations()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (_, funcionario) = await CalPerfisAsync(api);
        var item = await CalItemAsync(client, t.Dono, CalTarefa("Contar gelo", CalSegunda, [Garcom]));
        var url = $"/calendario/itens/{item.Id}";
        var janela = $"/calendario?de={CalSegunda:yyyy-MM-dd}&ate={CalSegunda:yyyy-MM-dd}";

        // No session: 401. No permission at all (the waiter profile, the mute account): 403.
        await ExpectAsync(client, HttpMethod.Get, janela, null, null, HttpStatusCode.Unauthorized);
        foreach (var token in new[] { t.Garcom2, t.Mudo })
        {
            await ExpectAsync(client, HttpMethod.Get, janela, token, null, HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Get, url, token, null, HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Post, "/calendario/itens", token, CalEvento("X", CalSegunda), HttpStatusCode.Forbidden);
            await ExpectAsync(client, HttpMethod.Post, $"{url}/concluir", token, new { }, HttpStatusCode.Forbidden);
        }

        // Seeing and marking is not managing.
        await ExpectAsync(client, HttpMethod.Get, janela, funcionario, null, HttpStatusCode.OK);
        await ExpectAsync(client, HttpMethod.Post, "/calendario/itens", funcionario, CalEvento("X", CalSegunda), HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Delete, url, funcionario, null, HttpStatusCode.Forbidden);
        Assert.Equal(1, await CountAsync("calendario_itens"));

        // Another organization sees none of it and cannot touch it.
        Assert.Empty(await CalListaAsync(client, t.DonoB, CalSegunda, CalSegunda));
        await ExpectAsync(client, HttpMethod.Get, url, t.DonoB, null, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Put, url, t.DonoB, new { item = CalTarefa("X", CalSegunda, []), versao = 1 }, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Delete, url, t.DonoB, null, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Post, $"{url}/concluir", t.DonoB, new { }, HttpStatusCode.NotFound);
        var deB = await CalItemAsync(client, t.DonoB, CalEvento("Da B", CalSegunda));
        Assert.Equal(["Contar gelo"], (await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda)).Select(o => o.Titulo));
        Assert.Equal(["Da B"], (await CalListaAsync(client, t.DonoB, CalSegunda, CalSegunda)).Select(o => o.Titulo));
        Assert.NotEqual(item.Id, deB.Id);
    }

    [Fact]
    public async Task Editing_this_and_the_following_keeps_the_completions_and_a_stale_version_is_a_conflict_not_an_error()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (gestor, _) = await CalPerfisAsync(api);
        var passado = new DateOnly(2020, 3, 2);
        var serie = await CalItemAsync(client, gestor, CalTarefa("Abrir caixa", passado, [Garcom], new { frequencia = "diaria", intervalo = 1, ocorrencias = 6 }));
        foreach (var dia in new[] { 1, 4 })
        {
            await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{serie.Id}/concluir", gestor, new { data = passado.AddDays(dia) }, HttpStatusCode.NoContent);
        }

        var url = $"/calendario/itens/{serie.Id}";
        var terceira = passado.AddDays(2);
        await ExpectAsync(client, HttpMethod.Put, url, gestor, new { item = CalTarefa("Abrir o caixa", terceira, [Garcom], new { frequencia = "diaria", intervalo = 1, ocorrencias = 3 }), escopo = "esta-e-seguintes", dataOcorrencia = terceira, versao = 1 }, HttpStatusCode.OK);

        var lista = await CalListaAsync(client, gestor, passado, passado.AddDays(10));
        Assert.Equal(
            [("Abrir caixa", false), ("Abrir caixa", true), ("Abrir o caixa", false), ("Abrir o caixa", false), ("Abrir o caixa", true)],
            lista.Select(o => (o.Titulo, o.Concluida)));

        // The old series moved to version 2: a delete or an edit that still holds version 1 conflicts and changes nothing.
        await ExpectAsync(client, HttpMethod.Delete, $"{url}?escopo=esta-e-seguintes&dataOcorrencia={passado.AddDays(1):yyyy-MM-dd}&versao=1", gestor, null, HttpStatusCode.Conflict, "versao-desatualizada");
        await ExpectAsync(client, HttpMethod.Put, url, gestor, new { item = CalTarefa("X", terceira, [Garcom], new { frequencia = "diaria", intervalo = 1 }), escopo = "esta-e-seguintes", dataOcorrencia = passado.AddDays(1), versao = 1 }, HttpStatusCode.Conflict, "versao-desatualizada");
        Assert.Equal(5, (await CalListaAsync(client, gestor, passado, passado.AddDays(10))).Count);
        await ExpectAsync(client, HttpMethod.Delete, $"{url}?escopo=esta-e-seguintes&dataOcorrencia={passado.AddDays(1):yyyy-MM-dd}&versao=2", gestor, null, HttpStatusCode.NoContent);
        Assert.Equal(4, (await CalListaAsync(client, gestor, passado, passado.AddDays(10))).Count);
    }

    [Fact]
    public async Task Editing_an_organization_wide_item_keeps_it_unless_the_flag_says_otherwise()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var feriado = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Feriado", data = CalSegunda, diaInteiro = true, daOrganizacao = true });
        var daUnidade = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Show", data = CalSegunda, diaInteiro = true });
        Assert.Equal((true, false, null, UnitA), (feriado.DaOrganizacao, daUnidade.DaOrganizacao, feriado.UnidadeId, daUnidade.UnidadeId));

        // Omitted flag: it stays where it was.
        using (var mantido = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{feriado.Id}", t.Dono, new { item = new { tipo = "evento", titulo = "Feriado nacional", data = CalSegunda, diaInteiro = true }, versao = 1 }))
        {
            var item = (await mantido.Content.ReadFromJsonAsync<CalItemBody>())!;
            Assert.Equal((null, true), (item.UnidadeId, item.DaOrganizacao));
        }

        // Explicit false moves it to the active unit; explicit true widens the unit item.
        using (var movido = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{feriado.Id}", t.Dono, new { item = new { tipo = "evento", titulo = "Feriado nacional", data = CalSegunda, diaInteiro = true, daOrganizacao = false }, versao = 2 }))
        {
            Assert.Equal(UnitA, (await movido.Content.ReadFromJsonAsync<CalItemBody>())!.UnidadeId);
        }

        using var ampliado = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{daUnidade.Id}", t.Dono, new { item = new { tipo = "evento", titulo = "Show", data = CalSegunda, diaInteiro = true, daOrganizacao = true }, versao = 1 });
        Assert.Null((await ampliado.Content.ReadFromJsonAsync<CalItemBody>())!.UnidadeId);
    }

    private sealed record CalConfirmacaoBody(Guid UsuarioId, string Estado);

    private sealed record CalVisivelBody(Guid Id, string Visibilidade, Guid CriadoPor, bool PedeConfirmacao, Guid? UnidadeId, int Versao, List<CalConfirmacaoBody> Confirmacoes);

    [Fact]
    public async Task A_personal_item_of_someone_else_needs_see_of_others_sharing_needs_its_permission_and_only_the_responsible_answers()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (gestor, funcionario) = await CalPerfisAsync(api);

        // The manager (no see-of-others, no share) keeps a personal item: nobody else gets it, the owner (who holds see-of-others) does.
        using (var criado = await SendAsync(client, HttpMethod.Post, "/calendario/itens", gestor, new { tipo = "evento", titulo = "Dentista", data = CalSegunda, diaInteiro = true, visibilidade = "pessoal" }))
        {
            Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
            var pessoal = (await criado.Content.ReadFromJsonAsync<CalVisivelBody>())!;
            Assert.Equal(("pessoal", Supervisor), (pessoal.Visibilidade, pessoal.CriadoPor));
        }

        var aberto = await CalItemAsync(client, gestor, CalEvento("Reuniao", CalSegunda));
        var pessoalId = (await CalListaAsync(client, gestor, CalSegunda, CalSegunda)).Single(o => o.Titulo == "Dentista").ItemId;
        Assert.Equal(["Dentista", "Reuniao"], (await CalListaAsync(client, gestor, CalSegunda, CalSegunda)).Select(o => o.Titulo));
        Assert.Equal(["Reuniao"], (await CalListaAsync(client, funcionario, CalSegunda, CalSegunda)).Select(o => o.Titulo));
        Assert.Equal(["Dentista", "Reuniao"], (await CalListaAsync(client, t.Dono, CalSegunda, CalSegunda)).Select(o => o.Titulo));
        await ExpectAsync(client, HttpMethod.Get, $"/calendario/itens/{pessoalId}", funcionario, null, HttpStatusCode.NotFound, "nao-encontrado");
        await ExpectAsync(client, HttpMethod.Put, $"/calendario/itens/{pessoalId}", funcionario, new { item = CalEvento("X", CalSegunda), versao = 1 }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Get, $"/calendario/itens/{pessoalId}", t.Dono, null, HttpStatusCode.OK);

        // Widening to the unit or the organization needs calendario:compartilhar; keeping what it is does not.
        await ExpectAsync(client, HttpMethod.Post, "/calendario/itens", gestor, new { tipo = "evento", titulo = "Aberto", data = CalSegunda, diaInteiro = true, visibilidade = "organizacao" }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, "/calendario/itens", gestor, new { tipo = "evento", titulo = "Aberto", data = CalSegunda, diaInteiro = true, visibilidade = "publica" }, HttpStatusCode.BadRequest, "invalido");
        using (var ampla = await SendAsync(client, HttpMethod.Post, "/calendario/itens", t.Dono, new { tipo = "evento", titulo = "Festa", data = CalSegunda, diaInteiro = true, visibilidade = "organizacao" }))
        {
            var festa = (await ampla.Content.ReadFromJsonAsync<CalVisivelBody>())!;
            Assert.Equal(("organizacao", null), (festa.Visibilidade, festa.UnidadeId));
        }

        // Invitations: only the responsible person answers, only for themselves, and an edit keeps the answers of who stays.
        var convite = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Treino", data = CalSegunda, diaInteiro = true, responsaveis = new[] { Garcom, Supervisor }, pedeConfirmacao = true });
        var url = $"/calendario/itens/{convite.Id}/confirmar";
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { resposta = "aceito" }, HttpStatusCode.NoContent);
        await ExpectAsync(client, HttpMethod.Post, url, t.Dono, new { resposta = "aceito" }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, url, funcionario, new { resposta = "talvez" }, HttpStatusCode.BadRequest, "invalido");
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{aberto.Id}/confirmar", funcionario, new { resposta = "aceito" }, HttpStatusCode.Forbidden);
        await ExpectAsync(client, HttpMethod.Post, $"/calendario/itens/{Guid.NewGuid()}/confirmar", funcionario, new { resposta = "aceito" }, HttpStatusCode.NotFound);
        using (var depois = await SendAsync(client, HttpMethod.Get, $"/calendario/itens/{convite.Id}", t.Dono))
        {
            var item = (await depois.Content.ReadFromJsonAsync<CalVisivelBody>())!;
            Assert.True(item.PedeConfirmacao);
            Assert.Equal([("aceito", Garcom), ("sem-resposta", Supervisor)], item.Confirmacoes.OrderBy(c => c.Estado).Select(c => (c.Estado, c.UsuarioId)));
        }

        using (var editado = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{convite.Id}", t.Dono, new { item = new { tipo = "evento", titulo = "Treino 2", data = CalSegunda.AddDays(1), diaInteiro = true, responsaveis = new[] { Garcom } }, versao = 1 }))
        {
            var item = (await editado.Content.ReadFromJsonAsync<CalVisivelBody>())!;
            Assert.Equal([("aceito", Garcom)], item.Confirmacoes.Select(c => (c.Estado, c.UsuarioId)));
            Assert.True(item.PedeConfirmacao);
        }

        Assert.Equal(1, await CountAsync("auditoria_registros WHERE acao = 'calendario:confirmar-presenca'"));
    }
}
