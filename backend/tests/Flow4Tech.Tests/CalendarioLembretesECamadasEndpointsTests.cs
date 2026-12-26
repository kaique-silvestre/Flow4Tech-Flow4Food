using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0311: reminders pushed to the center, the new layers (each behind its own permission), the organization's switches for layers and for the kinds of notice that show as markers. Real routes against
/// PostgreSQL; the reminder round is run directly with the real clock (same fixture as the layers of F4-0234).
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private sealed record CalConfigCamada(string Camada, bool Mostrar);

    private sealed record CalConfigAviso(string Tipo, string Area, bool Mostrar);

    private sealed record CalConfig(List<CalConfigCamada> Camadas, List<CalConfigAviso> Avisos);

    private static Task RodarLembretesAsync(Api api) => api.Services.GetRequiredService<LembretesEntregues>().RodarAsync(new OrganizationContext(OrgA, UnitA), CancellationToken.None);

    private static DateOnly CalHojeLocal() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));

    private static async Task<CalConfig> CalConfigAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/calendario/configuracao", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CalConfig>())!;
    }

    private static async Task<List<CamItemDoSistema>> CalCamadaAsync(HttpClient client, string token, string camada)
    {
        var hoje = CalHojeLocal();
        using var response = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?de={hoje.AddDays(-1):yyyy-MM-dd}&ate={hoje.AddDays(10):yyyy-MM-dd}&camadas={camada}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CamItemDoSistema>>())!;
    }

    [Fact]
    public async Task A_due_reminder_is_pushed_once_per_occurrence_and_person_with_no_screen_open_and_a_dated_notice_becomes_a_marker_only_when_marked()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var agenda = await TokenDeAsync(api, Garcom, "Agenda empurrada", Permite("calendario:ver"));
        var hoje = CalHojeLocal();
        var item = await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Dedetizacao", data = hoje, diaInteiro = true, lembreteMinutos = 0, responsaveis = new[] { DonoA, Garcom } });
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Sem lembrete", data = hoje, diaInteiro = true, responsaveis = new[] { DonoA } });

        await RodarLembretesAsync(api);
        await RodarLembretesAsync(api);

        foreach (var token in new[] { t.Dono, agenda })
        {
            var lista = await AvisosDeAsync(client, token);
            var aviso = Assert.Single(lista.Itens, i => i.Tipo == "calendario-lembrete");
            Assert.Equal("Lembrete: Dedetizacao", aviso.Titulo);
            Assert.Equal("/gestao/calendario", aviso.Link);
        }

        Assert.Equal(2, await ContarLinhasAsync("avisos WHERE tipo = 'calendario-lembrete'"));
        Assert.Equal(2, await ContarLinhasAsync($"avisos WHERE tipo = 'calendario-lembrete' AND data_marcador = '{hoje:yyyy-MM-dd}'"));
        Assert.Equal(2, await ContarLinhasAsync($"calendario_lembretes WHERE item_id = '{item.Id:D}'"));
        Assert.Equal(2, await ContarLinhasAsync("auditoria_registros WHERE acao = 'calendario:receber-lembrete'"));

        // The screen's own pull finds nothing left (same record of delivery) and another organization never sees it.
        Assert.Empty(await CamReceberAsync(client, t.Dono));
        Vazio(await AvisosDeAsync(client, t.DonoB));

        // A notice with no date never becomes a marker; one with a date does, only after the kind was marked, and only for its own person.
        await api.Services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            new OrganizationContext(OrgA, UnitA),
            ct => api.Services.GetRequiredService<IAvisos>().PublicarAsync(new OrganizationContext(OrgA, UnitA), new PedidoDeAviso(TiposDoAviso.LembreteDoCalendario, "teste:sem-data", UnitA, "Sem data", "Sem data", null, DonoA), ct),
            CancellationToken.None);
        Assert.Empty(await CalCamadaAsync(client, t.Dono, "avisos"));

        using var negado = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/avisos/calendario-lembrete", agenda, new { mostrar = true });
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        using var invalido = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/avisos/nao-existe", t.Dono, new { mostrar = true });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        Assert.False((await CalConfigAsync(client, t.Dono)).Avisos.Single(a => a.Tipo == "calendario-lembrete").Mostrar);
        using var marcou = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/avisos/calendario-lembrete", t.Dono, new { mostrar = true });
        Assert.Equal(HttpStatusCode.OK, marcou.StatusCode);
        Assert.True((await CalConfigAsync(client, t.Dono)).Avisos.Single(a => a.Tipo == "calendario-lembrete").Mostrar);

        foreach (var token in new[] { t.Dono, agenda })
        {
            var marcador = Assert.Single(await CalCamadaAsync(client, token, "avisos"));
            Assert.Equal(("avisos", "aviso", "Lembrete: Dedetizacao", hoje, "nao-lido", false), (marcador.Camada, marcador.Origem, marcador.Titulo, marcador.Data, marcador.Situacao, marcador.Reagendavel));
        }

        Assert.Empty(await CalCamadaAsync(client, t.DonoB, "avisos"));
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'calendario:configurar-aviso'"));
    }

    [Fact]
    public async Task The_scheduled_round_and_the_screen_pull_each_deliver_to_the_center_and_by_email_and_an_organization_wide_item_is_not_lost_in_another_unit()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var agenda = await TokenDeAsync(api, Garcom, "Agenda sem tela", Permite("calendario:ver"));
        var hoje = CalHojeLocal();
        // A second unit, visited FIRST (smaller id), where the waiter does not work: an item of the whole organization must still reach him.
        var outra = Guid.Parse("0197f000-0000-7000-8000-0000000000a0");
        await AsOwnerAsync(OrgA, outra, async tx =>
        {
            await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", outra), ("o", OrgA));
            await Exec(tx, "INSERT INTO resumo_do_dia_unidades (organizacao_id, unidade_id) VALUES (@o, @u), (@o, @a)", ("o", OrgA), ("u", outra), ("a", UnitA));
        });
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Inventario geral", data = hoje, diaInteiro = true, lembreteMinutos = 0, daOrganizacao = true, responsaveis = new[] { Garcom } });

        var rodada = api.Services.GetRequiredService<LembretesEntregues>();
        await rodada.RodarAsync(CancellationToken.None);
        await rodada.RodarAsync(CancellationToken.None);

        Assert.Equal("Lembrete: Inventario geral", Assert.Single((await AvisosDeAsync(client, agenda)).Itens, i => i.Tipo == "calendario-lembrete").Titulo);
        Assert.Equal(1, await ContarLinhasAsync("avisos WHERE tipo = 'calendario-lembrete'"));

        // The screen asked first: the same delivery reaches the center and the e-mail, and the round adds nothing.
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Reuniao", data = hoje, diaInteiro = true, lembreteMinutos = 0, responsaveis = new[] { DonoA } });
        Assert.Equal("Reuniao", Assert.Single(await CamReceberAsync(client, t.Dono)).Titulo);
        await rodada.RodarAsync(CancellationToken.None);

        Assert.Equal("Lembrete: Reuniao", Assert.Single((await AvisosDeAsync(client, t.Dono)).Itens, i => i.Tipo == "calendario-lembrete").Titulo);
        var email = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>().Enviadas;
        Assert.Single(email, m => m.Para == "dono@a.test" && m.Assunto == "Você tem um lembrete no calendário");
    }

    [Fact]
    public async Task A_bill_and_an_archiving_notice_mark_their_own_day_when_their_kind_is_marked_and_a_settled_bill_leaves_the_calendar()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var vence = CalHojeLocal().AddDays(2);
        var conta = await UmaContaAsync(client, p.Editor, 4_000, vence, "Gas da cozinha");
        await RodarVencimentosAsync(api);
        await api.Services.GetRequiredService<AvisoDeArquivamento>().RodarAsync(new OrganizationContext(OrgA, UnitA), 24, 31, CancellationToken.None);
        Assert.Equal(0, await ContarLinhasAsync("avisos WHERE tipo = 'arquivamento-proximo' AND data_marcador IS NULL"));

        // Not marked yet: nothing on the calendar.
        Assert.Empty(await CalCamadaAsync(client, p.Dono, "avisos"));
        using var marcou = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/avisos/conta-pagar-vence-em-breve", p.Dono, new { mostrar = true });
        Assert.Equal(HttpStatusCode.OK, marcou.StatusCode);

        var marcador = Assert.Single(await CalCamadaAsync(client, p.Dono, "avisos"));
        Assert.Equal(("Conta a pagar vence em breve", vence), (marcador.Titulo, marcador.Data));
        Assert.Null(marcador.ValorCentavos);

        using var paga = await PagarAsync(client, p.Dono, conta.Id, 4_000);
        Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        Assert.Empty(await CalCamadaAsync(client, p.Dono, "avisos"));
    }

    [Fact]
    public async Task Each_new_layer_leaves_only_with_its_own_permission_and_the_organization_can_turn_a_layer_off()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var hoje = CalHojeLocal();
        var receita = await CategoriaDaReceitaAsync(client, t.Dono);
        using var avulsa = await SendAsync(client, HttpMethod.Post, "/financeiro/contas-a-receber/avulsas", t.Dono, new { valorCentavos = 4_000, venceEm = hoje.AddDays(2), descricao = "Evento da firma", categoriaDeReceitaId = receita });
        Assert.Equal(HttpStatusCode.Created, avulsa.StatusCode);
        using var categoria = await SendAsync(client, HttpMethod.Post, "/cardapio/categorias", t.Dono, new { nome = "Bebidas da agenda" });
        var categoriaId = (await categoria.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>())!["id"]!.GetValue<Guid>();
        var agora = DateTimeOffset.UtcNow;
        using var produto = await SendAsync(client, HttpMethod.Post, "/cardapio/produtos", t.Dono, new { codigo = "AG1", nome = "Chopp", precoCentavos = 1000, categoriaId, ativo = true, promocao = new { precoCentavos = 700, inicio = agora.AddHours(-1), fim = agora.AddHours(2) } });
        Assert.Equal(HttpStatusCode.Created, produto.StatusCode);
        using var turno = await SendAsync(client, HttpMethod.Post, "/caixa/turnos", t.Dono, new { fundoCentavos = 10_000 });
        Assert.Equal(HttpStatusCode.Created, turno.StatusCode);

        var so = await TokenDeAsync(api, SemCusto, "So calendario", Permite("calendario:ver"));
        var origemSem = await TokenDeAsync(api, Garcom, "Origem sem camada", Permite("calendario:ver"), Permite("conta-receber:ver"), Permite("produto:ver"), Permite("caixa:ver"), Permite("caixa:ver-todos"));
        var recebiveis = await TokenDeAsync(api, Estoquista, "Camada recebiveis", Permite("calendario:ver"), Permite("calendario:ver-recebiveis"));
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE organizacoes SET periodo_pago_ate = now() + interval '3 days' WHERE id = @o", ("o", OrgA)));

        // Owner: every layer with data comes. The origin's own permission is not the layer's permission.
        Assert.Equal("Evento da firma", Assert.Single(await CalCamadaAsync(client, t.Dono, "recebiveis")).Titulo);
        Assert.Equal("Promoção: Chopp", (await CalCamadaAsync(client, t.Dono, "promocoes")).First().Titulo);
        Assert.Contains(await CalCamadaAsync(client, t.Dono, "caixa"), i => i is { Titulo: "Abertura do caixa", Situacao: "aberto" });
        Assert.All(await CalCamadaAsync(client, t.Dono, "recebiveis"), i => Assert.Null(i.ValorCentavos));

        Assert.Equal("Vencimento da assinatura", Assert.Single(await CalCamadaAsync(client, t.Dono, "assinatura")).Titulo);

        foreach (var camada in new[] { "recebiveis", "promocoes", "caixa", "assinatura" })
        {
            Assert.Empty(await CalCamadaAsync(client, so, camada));
            Assert.Empty(await CalCamadaAsync(client, origemSem, camada));
        }

        Assert.Single(await CalCamadaAsync(client, recebiveis, "recebiveis"));
        Assert.Empty(await CalCamadaAsync(client, recebiveis, "promocoes"));
        Assert.Empty(await CalCamadaAsync(client, t.DonoB, "recebiveis"));

        // The app only offers what GET /sessao/permissoes answers.
        foreach (var (token, tem) in new[] { (t.Dono, true), (so, false) })
        {
            using var response = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", token);
            var permissoes = (await response.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>())!["permissoes"]!.AsArray().Select(p => p!.GetValue<string>()).ToList();
            foreach (var p in new[] { "calendario:ver-recebiveis", "calendario:ver-promocoes", "calendario:ver-caixa", "calendario:ver-assinatura", "calendario:configurar-camadas", "calendario:configurar-notificacoes" })
            {
                Assert.Equal(tem, permissoes.Contains(p));
            }
        }

        // Each permission opens its own layer (roles of the same account add up).
        foreach (var (conta, camada) in new[] { (Garcom, "promocoes"), (Garcom, "caixa"), (Garcom, "assinatura") })
        {
            var apenas = await TokenDeAsync(api, conta, $"Somente {camada}", Permite("calendario:ver"), Permite($"calendario:ver-{camada}"), Permite("caixa:ver-todos"));
            Assert.NotEmpty(await CalCamadaAsync(client, apenas, camada));
        }

        var soAssinatura = await TokenDeAsync(api, SemCusto, "Conferencia", Permite("calendario:ver"));
        Assert.Empty(await CalCamadaAsync(client, soAssinatura, "assinatura"));

        // Switching a layer off is the organization's call (its own permission) and hides it from everybody.
        using var semPermissao = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/camadas/recebiveis", recebiveis, new { mostrar = false });
        Assert.Equal(HttpStatusCode.Forbidden, semPermissao.StatusCode);
        using var outra = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/camadas/inventada", t.Dono, new { mostrar = false });
        Assert.Equal(HttpStatusCode.BadRequest, outra.StatusCode);
        using var desliga = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/camadas/recebiveis", t.Dono, new { mostrar = false });
        Assert.Equal(HttpStatusCode.OK, desliga.StatusCode);
        Assert.False((await CalConfigAsync(client, t.Dono)).Camadas.Single(c => c.Camada == "recebiveis").Mostrar);
        Assert.Empty(await CalCamadaAsync(client, t.Dono, "recebiveis"));
        Assert.Empty(await CalCamadaAsync(client, recebiveis, "recebiveis"));
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'calendario:configurar-camada'"));
        Assert.True((await CalConfigAsync(client, t.DonoB)).Camadas.Single(c => c.Camada == "recebiveis").Mostrar);
    }
}
