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

        await RodarVencimentosAsync(api);
        Assert.Equal(2, await ContarLinhasAsync("avisos"));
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
