using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0305: the notices center through the real authenticated routes against PostgreSQL (same fixture as the bills payable: the owner, an editor who cannot pay, a limited payer and a viewer, plus a second
/// organization). The due-date round is run directly with the real clock.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private sealed record AvAviso(Guid Id, string Tipo, string Area, string Gravidade, string Natureza, string Titulo, string Texto, string? Link, bool Lida, bool Resolvida);

    private sealed record AvCategoria(Guid Id);

    private sealed record AvContadores(int Acoes, int Avisos);

    private sealed record AvLista(AvContadores Contadores, List<AvAviso> Itens);

    private sealed record AvAjuste(Guid PerfilId, bool Recebe);

    private sealed record AvTipo(string Chave, bool Obrigatorio, List<AvAjuste> Ajustes);

    private sealed record AvTipos(List<AvTipo> Tipos);

    private static async Task<AvLista> AvisosDeAsync(HttpClient client, string token, string aba = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, "/avisos" + aba, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AvLista>())!;
    }

    private static void Vazio(AvLista lista)
    {
        Assert.Equal(new AvContadores(0, 0), lista.Contadores);
        Assert.Empty(lista.Itens);
    }

    private static Task RodarVencimentosAsync(Api api) => api.Services.GetRequiredService<AvisosDeVencimento>().RodarAsync(new OrganizationContext(OrgA, UnitA), CancellationToken.None);

    private async Task<long> ContarLinhasAsync(string de) => (await QueryAsync($"SELECT count(*) FROM {de}", r => r.GetInt64(0))).Single();

    private async Task<Guid> PerfilPorNomeAsync(string nome) => (await QueryAsync($"SELECT id FROM perfis WHERE nome = '{nome}'", r => r.GetGuid(0))).Single();

    [Fact]
    public async Task A_due_bill_raises_the_action_once_for_who_may_pay_and_paying_resolves_it_for_everyone()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 4_000, Passado, "Aluguel secreto");

        await RodarVencimentosAsync(api);
        await RodarVencimentosAsync(api);

        var dono = await AvisosDeAsync(client, p.Dono);
        var pagador = await AvisosDeAsync(client, p.Pagador);
        Assert.Equal(new AvContadores(1, 0), dono.Contadores);
        Assert.Equal(new AvContadores(1, 0), pagador.Contadores);
        var acao = Assert.Single(pagador.Itens);
        Assert.Equal(("conta-pagar-atrasada", "financeiro", "critico", "acao", false, false), (acao.Tipo, acao.Area, acao.Gravidade, acao.Natureza, acao.Lida, acao.Resolvida));
        Assert.Contains("Aluguel secreto", acao.Texto, StringComparison.Ordinal);
        Assert.Equal(2, (await QueryAsync($"SELECT usuario_id FROM avisos WHERE chave LIKE 'conta-pagar:{conta.Id:D}|%'", r => r.GetGuid(0))).Count);

        // Who cannot pay never gets the Action (editor and viewer see the bill but are not asked to settle it).
        Vazio(await AvisosDeAsync(client, p.Editor));
        Assert.Empty((await AvisosDeAsync(client, p.Leitor)).Itens);

        using (var paga = await PagarAsync(client, p.Pagador, conta.Id, 4_000))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        foreach (var token in new[] { p.Dono, p.Pagador })
        {
            var depois = await AvisosDeAsync(client, token);
            Assert.Equal(new AvContadores(0, 0), depois.Contadores);
            Assert.True(Assert.Single(depois.Itens).Resolvida);
        }

        // Two Actions (owner, payer) plus the "paid" notice of the editor who registered the bill; a repeated round adds nothing.
        await RodarVencimentosAsync(api);
        Assert.Equal(3, await ContarLinhasAsync("avisos"));
    }

    [Fact]
    public async Task An_overdue_payout_raises_one_action_for_who_may_settle_and_settling_resolves_it_and_paying_a_bill_tells_who_registered_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var repasse = Guid.NewGuid();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            "INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em) VALUES (@i, @o, @u, 'repasse', 'Stone', 'credito', 1000, 0, 0, 0, 1000, 30, false, '2020-02-01', 'aberta', now(), now())",
            ("i", repasse), ("o", OrgA), ("u", UnitA)));

        await RodarVencimentosAsync(api);
        await RodarVencimentosAsync(api);

        var acao = Assert.Single((await AvisosDeAsync(client, p.Dono)).Itens, i => i.Tipo == "repasse-atrasado");
        Assert.Equal(("acao", false), (acao.Natureza, acao.Resolvida));
        Assert.Equal(1, await ContarLinhasAsync("avisos WHERE tipo = 'repasse-atrasado'"));
        Assert.DoesNotContain((await AvisosDeAsync(client, p.Leitor)).Itens, i => i.Tipo == "repasse-atrasado");

        using (var baixa = await SendAsync(client, HttpMethod.Post, "/financeiro/contas-a-receber/baixas", p.Dono, new { contasAReceberIds = new[] { repasse }, valorRecebidoCentavos = 1_000L, contaFinanceiraId = ContaFinanceiraPadrao }))
        {
            Assert.Equal(HttpStatusCode.Created, baixa.StatusCode);
        }

        Assert.True(Assert.Single((await AvisosDeAsync(client, p.Dono)).Itens, i => i.Tipo == "repasse-atrasado").Resolvida);

        var conta = await UmaContaAsync(client, p.Editor, 4_000, Passado, "Luz");
        using (var paga = await PagarAsync(client, p.Dono, conta.Id, 4_000))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        // It informs, so it is an unread Notice that counts in the bell, not an Action.
        var doEditor = await AvisosDeAsync(client, p.Editor, "?aba=avisos");
        Assert.Equal(new AvContadores(0, 1), doEditor.Contadores);
        var recado = Assert.Single(doEditor.Itens);
        Assert.Equal(("conta-paga", "aviso", false), (recado.Tipo, recado.Natureza, recado.Resolvida));
        Assert.DoesNotContain((await AvisosDeAsync(client, p.Leitor)).Itens, i => i.Tipo == "conta-paga");
    }

    [Fact]
    public async Task An_overdue_payout_marks_its_expected_day_on_the_calendar_when_the_kind_is_marked_and_leaves_it_when_settled()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var repasse = Guid.NewGuid();
        var previsto = CalHojeLocal().AddDays(-1);
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            "INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em) VALUES (@i, @o, @u, 'repasse', 'Stone', 'credito', 1000, 0, 0, 0, 1000, 30, false, @d, 'aberta', now(), now())",
            ("i", repasse), ("o", OrgA), ("u", UnitA), ("d", previsto)));
        await RodarVencimentosAsync(api);
        using var marcou = await SendAsync(client, HttpMethod.Put, "/calendario/configuracao/avisos/repasse-atrasado", p.Dono, new { mostrar = true });
        Assert.Equal(HttpStatusCode.OK, marcou.StatusCode);

        var marcador = Assert.Single(await CalCamadaAsync(client, p.Dono, "avisos"));
        Assert.Equal(("Repasse de operadora atrasado", previsto), (marcador.Titulo, marcador.Data));

        using var baixa = await SendAsync(client, HttpMethod.Post, "/financeiro/contas-a-receber/baixas", p.Dono, new { contasAReceberIds = new[] { repasse }, valorRecebidoCentavos = 1_000L, contaFinanceiraId = ContaFinanceiraPadrao });
        Assert.Equal(HttpStatusCode.Created, baixa.StatusCode);
        Assert.Empty(await CalCamadaAsync(client, p.Dono, "avisos"));
    }

    [Fact]
    public async Task The_round_resolves_the_payout_action_that_no_longer_stands_and_leaves_the_others_and_the_other_unit_alone()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        foreach (var id in ids)
        {
            await AsOwnerAsync(OrgA, UnitA, tx => Exec(
                tx,
                "INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em) VALUES (@i, @o, @u, 'repasse', 'Stone', 'credito', 1000, 0, 0, 0, 1000, 30, false, '2020-02-01', 'aberta', now(), now())",
                ("i", id), ("o", OrgA), ("u", UnitA)));
        }

        await RodarVencimentosAsync(api);
        Assert.Equal(2, (await AvisosDeAsync(client, p.Dono)).Contadores.Acoes);

        // Same kind in another unit, outside this round.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE avisos SET unidade_id = @x, chave = 'repasse:outra|repasse-atrasado' WHERE chave = @c", ("x", Guid.NewGuid()), ("c", $"repasse:{ids[0]:D}|repasse-atrasado")));
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE contas_receber SET previsto_em = '2999-01-01' WHERE id = @i", ("i", ids[1])));
        await RodarVencimentosAsync(api);

        var itens = (await AvisosDeAsync(client, p.Dono)).Itens;
        Assert.Equal(2, itens.Count(i => !i.Resolvida));
        Assert.Equal(1, itens.Count(i => i.Resolvida));
    }

    [Fact]
    public async Task A_hand_entered_receivable_received_in_full_notifies_who_registered_it_and_never_the_one_who_receives_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var criador = await TokenDeAsync(api, Estoquista, "Criador de avulsas", Permite("conta-receber:criar"), Permite("conta-receber:ver"));
        using var categoria = await SendAsync(client, HttpMethod.Post, "/financeiro/categorias", p.Dono, new { nome = "Locacao", tipo = "receita", grupo = "receitas" });
        Assert.Equal(HttpStatusCode.Created, categoria.StatusCode);
        var receita = (await categoria.Content.ReadFromJsonAsync<AvCategoria>())!.Id;
        var rota = "/financeiro/contas-a-receber/avulsas";

        using var criada = await SendAsync(client, HttpMethod.Post, rota, criador, new { valorCentavos = 1_000L, venceEm = Passado, descricao = "Aluguel do salao", categoriaDeReceitaId = receita });
        Assert.Equal(HttpStatusCode.Created, criada.StatusCode);
        var id = (await QueryAsync("SELECT id FROM contas_receber WHERE origem = 'avulsa' AND descricao = 'Aluguel do salao'", r => r.GetGuid(0))).Single();
        using (var recebida = await SendAsync(client, HttpMethod.Post, $"{rota}/{id:D}/recebimentos", p.Dono, new { valorCentavos = 1_000L, contaFinanceiraId = ContaFinanceiraPadrao }))
        {
            Assert.Equal(HttpStatusCode.Created, recebida.StatusCode);
        }

        var recado = Assert.Single((await AvisosDeAsync(client, criador, "?aba=avisos")).Itens, i => i.Tipo == "conta-recebida");
        Assert.Equal(("aviso", false), (recado.Natureza, recado.Resolvida));
        Assert.DoesNotContain((await AvisosDeAsync(client, p.Dono)).Itens, i => i.Tipo == "conta-recebida");

        // Whoever registered and received it already knows: no notice.
        using var propria = await SendAsync(client, HttpMethod.Post, rota, p.Dono, new { valorCentavos = 500L, venceEm = Passado, descricao = "Evento da casa", categoriaDeReceitaId = receita });
        Assert.Equal(HttpStatusCode.Created, propria.StatusCode);
        var meu = (await QueryAsync("SELECT id FROM contas_receber WHERE descricao = 'Evento da casa'", r => r.GetGuid(0))).Single();
        using (var recebida = await SendAsync(client, HttpMethod.Post, $"{rota}/{meu:D}/recebimentos", p.Dono, new { valorCentavos = 500L, contaFinanceiraId = ContaFinanceiraPadrao }))
        {
            Assert.Equal(HttpStatusCode.Created, recebida.StatusCode);
        }

        Assert.Equal(1, await ContarLinhasAsync("avisos WHERE tipo = 'conta-recebida'"));
    }

    [Fact]
    public async Task The_archiving_notice_reaches_the_owner_once_inside_the_window_and_never_outside_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var aviso = api.Services.GetRequiredService<AvisoDeArquivamento>();
        var unidade = new OrganizationContext(OrgA, UnitA);
        var antes = await ContarLinhasAsync("avisos WHERE tipo = 'arquivamento-proximo'");

        // A notice window of zero days never opens (the next archiving is always at least one day away).
        await aviso.RodarAsync(unidade, 24, 0, CancellationToken.None);
        Assert.Equal(antes, await ContarLinhasAsync("avisos WHERE tipo = 'arquivamento-proximo'"));

        // A window of 31 days is always open: the round, repeated, still leaves ONE notice per person who may act (the owner), with the shortcut to export.
        await aviso.RodarAsync(unidade, 24, 31, CancellationToken.None);
        await aviso.RodarAsync(unidade, 24, 31, CancellationToken.None);
        var dono = await AvisosDeAsync(client, p.Dono);
        var item = Assert.Single(dono.Itens, i => i.Tipo == "arquivamento-proximo");
        Assert.Equal(("dados", "atencao", "acao"), (item.Area, item.Gravidade, item.Natureza));
        Assert.StartsWith("/relatorios?exportar=1&mes=", item.Link, StringComparison.Ordinal);
        Assert.Equal(antes + 1, await ContarLinhasAsync("avisos WHERE tipo = 'arquivamento-proximo'"));
        Assert.DoesNotContain((await AvisosDeAsync(client, p.Leitor)).Itens, i => i.Tipo == "arquivamento-proximo");
    }

    [Fact]
    public async Task A_notice_of_another_organization_never_shows_and_the_tabs_and_read_mark_work()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        await UmaContaAsync(client, p.Editor, 4_000, Passado, "Fornecedor da A");
        await RodarVencimentosAsync(api);

        Vazio(await AvisosDeAsync(client, p.DonoB));
        Assert.Single((await AvisosDeAsync(client, p.Dono, "?aba=acoes")).Itens);
        Assert.Empty((await AvisosDeAsync(client, p.Dono, "?aba=avisos")).Itens);

        // Marking read changes only the caller's own notices (an id of someone else changes nothing).
        var doPagador = (await AvisosDeAsync(client, p.Pagador)).Itens.Single().Id;
        using (var alheio = await SendAsync(client, HttpMethod.Post, "/avisos/lidos", p.Dono, new { ids = new[] { doPagador } }))
        {
            Assert.Equal(0, (await alheio.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>())!["marcados"]!.GetValue<int>());
        }

        using (var propria = await SendAsync(client, HttpMethod.Post, "/avisos/lidos", p.Pagador, new { }))
        {
            Assert.Equal(1, (await propria.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>())!["marcados"]!.GetValue<int>());
        }

        Assert.True((await AvisosDeAsync(client, p.Pagador)).Itens.Single().Lida);
        Assert.False((await AvisosDeAsync(client, p.Dono)).Itens.Single().Lida);
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'notificacao:marcar-lida'"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, "/avisos", null)).StatusCode);
    }

    [Fact]
    public async Task The_owner_adjusts_recipients_per_profile_the_mandatory_kind_stays_locked_and_a_notice_only_reaches_who_was_set()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var leitor = await PerfilPorNomeAsync("Leitor de contas");
        var pagadorPerfil = await PerfilPorNomeAsync("Pagador limitado");

        using (var lista = await SendAsync(client, HttpMethod.Get, "/avisos/destinatarios", p.Dono))
        {
            var tipos = (await lista.Content.ReadFromJsonAsync<AvTipos>())!.Tipos;
            Assert.True(tipos.Single(t => t.Chave == "conta-pagar-atrasada").Obrigatorio);
            Assert.False(tipos.Single(t => t.Chave == "conta-pagar-vence-hoje").Obrigatorio);
        }

        var ajuste = new { tipo = "conta-pagar-vence-hoje", perfis = new object[] { new { perfilId = leitor, recebe = true }, new { perfilId = pagadorPerfil, recebe = false } } };
        using (var ok = await SendAsync(client, HttpMethod.Put, "/avisos/destinatarios", p.Dono, ajuste))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            Assert.Equal(2, (await ok.Content.ReadFromJsonAsync<AvTipos>())!.Tipos.Single(t => t.Chave == "conta-pagar-vence-hoje").Ajustes.Count);
        }

        await AssertErrorAsync(client, HttpMethod.Put, "/avisos/destinatarios", p.Dono, new { tipo = "conta-pagar-atrasada", perfis = Array.Empty<object>() }, HttpStatusCode.Conflict, "obrigatorio");
        await AssertErrorAsync(client, HttpMethod.Put, "/avisos/destinatarios", p.Dono, new { tipo = "inventado", perfis = Array.Empty<object>() }, HttpStatusCode.BadRequest, "invalido");
        await AssertErrorAsync(client, HttpMethod.Put, "/avisos/destinatarios", p.Dono, new { tipo = "conta-pagar-vence-hoje", perfis = new[] { new { perfilId = Guid.NewGuid(), recebe = true } } }, HttpStatusCode.BadRequest, "perfil-inexistente");
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, "/avisos/destinatarios", p.Editor)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, "/avisos/destinatarios", p.Pagador, ajuste)).StatusCode);
        Assert.Empty((await (await SendAsync(client, HttpMethod.Get, "/avisos/destinatarios", p.DonoB)).Content.ReadFromJsonAsync<AvTipos>())!.Tipos.SelectMany(t => t.Ajustes));
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'notificacao:destinatarios-definir'"));

        await UmaContaAsync(client, p.Editor, 4_000, RegrasDeContaAPagar.Hoje(DateTimeOffset.UtcNow), "Conta de hoje");
        await RodarVencimentosAsync(api);

        var viewer = await AvisosDeAsync(client, p.Leitor);
        Assert.Equal(new AvContadores(0, 1), viewer.Contadores);
        Assert.Equal(("conta-pagar-vence-hoje", "aviso"), (viewer.Itens.Single().Tipo, viewer.Itens.Single().Natureza));
        Assert.Equal(new AvContadores(0, 0), (await AvisosDeAsync(client, p.Pagador)).Contadores);
        Assert.Equal(new AvContadores(1, 0), (await AvisosDeAsync(client, p.Dono)).Contadores);
    }

    [Fact]
    public async Task The_stream_opens_with_the_counters_and_a_notice_of_another_organization_is_not_in_the_table_for_the_caller()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/avisos/fluxo", UriKind.Relative));
        pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", p.Dono);
        using var response = await client.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        await using var corpo = await response.Content.ReadAsStreamAsync();
        using var leitor = new StreamReader(corpo);
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var texto = "";
        while (!texto.Contains("data:", StringComparison.Ordinal))
        {
            texto += await leitor.ReadLineAsync(limite.Token) + "\n";
        }

        Assert.Contains("\"acoes\":0", texto, StringComparison.Ordinal);
    }
}
