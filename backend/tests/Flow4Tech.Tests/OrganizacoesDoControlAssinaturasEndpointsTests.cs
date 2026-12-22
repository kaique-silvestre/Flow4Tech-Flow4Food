using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0286: the cycle of the subscription through the real routes against real PostgreSQL. One test per state proves what the app lets through and refuses; the routines run at the instant the test chooses and
/// twice; the limits, the "only the super releases a block", the scope, the history and the two trails. Reuses the scaffolding of the organizations tests (same fixture, same class).
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private sealed record AgendamentoDto(Guid Id, string Para, string? Modo, DateTimeOffset Quando, string Motivo, string Origem);

    private sealed record EventoAssinaturaDto(DateTimeOffset Em, string Por, string Acao, string? De, string? Para, string? Motivo);

    private sealed record LimitesDto(int? ProrrogarTesteDias, int? CortesiaDias, int? ExcecaoDias);

    private sealed record AssinaturaDto(
        Guid OrganizacaoId,
        string Estado,
        string? Modo,
        string? Motivo,
        DateTimeOffset? TesteFim,
        DateTimeOffset? PeriodoPagoAte,
        int ToleranciaDias,
        DateTimeOffset? ExcecaoAte,
        DateTimeOffset? LeituraAte,
        string Acesso,
        bool EmAtraso,
        List<string> Alcancaveis,
        List<AgendamentoDto> Agendamentos,
        List<EventoAssinaturaDto> Historico,
        LimitesDto Limites,
        bool PodeLiberarBloqueada);

    private sealed record EstadoDoAppDto(string Estado, string Acesso, string? Modo, string? Motivo, int? DiasRestantesDoTeste, bool EmTolerancia, string? Texto);

    private sealed record RecusaDoAppDto(string Codigo, string Estado);

    private static string Rota(Guid org, string ato) => $"/control/api/organizacoes/{org}/assinatura{ato}";

    private async Task<AssinaturaDto> AssinaturaAsync(string token, Guid org) => await LerAsync<AssinaturaDto>(await EnviarAsync(HttpMethod.Get, Rota(org, ""), token));

    private async Task<(HttpStatusCode Status, string? Codigo)> AtoAsync(string token, Guid org, string ato, object corpo)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, Rota(org, ato), token, corpo);
        string? codigo = null;
        if (resposta.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.Forbidden && resposta.Content.Headers.ContentLength != 0)
        {
            codigo = (await resposta.Content.ReadFromJsonAsync<RecusaDto>(Web))?.Codigo;
        }

        return (resposta.StatusCode, codigo);
    }

    private async Task<(Guid Org, string Dono, string Nome)> OrganizacaoComDonoAsync(string superToken)
    {
        var (criada, email, nome) = await CriarOrganizacaoAsync(superToken);
        return (criada.OrganizacaoId, await TokenDoDonoAsync(email, criada.CredencialTemporaria!), nome);
    }

    /// <summary>What the app does with this call: the status and, when the subscription refused it, the code and the state.</summary>
    private async Task<(HttpStatusCode Status, RecusaDoAppDto? Recusa)> DoAppAsync(HttpMethod metodo, string caminho, string token, object? corpo = null)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        if (corpo is not null)
        {
            request.Content = JsonContent.Create(corpo);
        }

        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-F4T-Csrf", "1");
        using var resposta = await client.SendAsync(request);
        RecusaDoAppDto? recusa = null;
        if (resposta.StatusCode == HttpStatusCode.Forbidden && resposta.Content.Headers.ContentType?.MediaType == "application/json")
        {
            var corpoLido = await resposta.Content.ReadFromJsonAsync<RecusaDoAppDto>(Web);
            recusa = corpoLido?.Codigo is { } c && c.StartsWith("assinatura-", StringComparison.Ordinal) ? corpoLido : null;
        }

        return (resposta.StatusCode, recusa);
    }

    private async Task<EstadoDoAppDto> EstadoDoAppAsync(string dono)
    {
        using var client = db.Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/assinatura/estado", UriKind.Relative));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", dono);
        using var resposta = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<EstadoDoAppDto>(Web))!;
    }

    private RotinaDaAssinatura Rotina() => db.Api.Services.GetRequiredService<RotinaDaAssinatura>();

    private Task AssinaturaNoBancoAsync(Guid org, string set) => ExecutarAsync(db.OwnerConnection, $"UPDATE organizacoes SET {set} WHERE id = @o", ("o", org));

    [Fact]
    public async Task R9_Estado_Each_state_lets_the_app_do_what_it_allows_and_refuses_the_rest_with_its_own_code()
    {
        var (_, token) = await SuperAsync();
        var (org, dono, nome) = await OrganizacaoComDonoAsync(token);

        // ativa (the state of every existing organization): everything passes and the state route says so.
        Assert.Equal(HttpStatusCode.OK, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        var ativa = await EstadoDoAppAsync(dono);
        Assert.Equal(("ativa", "total", false), (ativa.Estado, ativa.Acesso, ativa.EmTolerancia));

        // em_teste: total access, with the days left.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/iniciar-teste", new { dias = 10, motivo = "Piloto combinado" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        var teste = await EstadoDoAppAsync(dono);
        Assert.Equal(("em_teste", "total", 10), (teste.Estado, teste.Acesso, teste.DiasRestantesDoTeste));

        // suspensa, reading: GET passes, every write is refused with the read-only code (session alive).
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/suspender", new { modo = "leitura", motivo = "Cobranca em aberto" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        var escrita = await DoAppAsync(HttpMethod.Post, "/unidades", dono, new { nome = "Praia" });
        Assert.Equal((HttpStatusCode.Forbidden, "assinatura-somente-leitura", "suspensa"), (escrita.Status, escrita.Recusa?.Codigo, escrita.Recusa?.Estado));
        var leitura = await EstadoDoAppAsync(dono);
        Assert.Equal(("suspensa", "leitura", "leitura", "Cobranca em aberto"), (leitura.Estado, leitura.Acesso, leitura.Modo, leitura.Motivo));

        // suspensa, nothing: even the GET is refused, only the state route answers.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/reativar", new { para = "ativa", motivo = "Pagou" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/suspender", new { modo = "nenhum", motivo = "Sem acesso nenhum" })).Status);
        var semAcesso = await DoAppAsync(HttpMethod.Get, "/unidades", dono);
        Assert.Equal((HttpStatusCode.Forbidden, "assinatura-sem-acesso"), (semAcesso.Status, semAcesso.Recusa?.Codigo));
        Assert.Equal("nenhum", (await EstadoDoAppAsync(dono)).Acesso);

        // bloqueada: neutral (no reason shown), nothing passes.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/bloquear", new { motivo = "Fraude em investigacao" })).Status);
        var bloqueada = await EstadoDoAppAsync(dono);
        Assert.Equal(("bloqueada", "nenhum", null), (bloqueada.Estado, bloqueada.Acesso, bloqueada.Motivo));
        Assert.Equal("assinatura-sem-acesso", (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Recusa?.Codigo);

        // The super releases it; the app answers again at once, on the next request.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/reativar", new { para = "ativa", motivo = "Investigacao encerrada" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        Assert.Null((await DoAppAsync(HttpMethod.Post, "/unidades", dono, new { nome = "Praia" })).Recusa);

        // encerrada: typing the name is required; then the window of reading, then nothing.
        Assert.Equal((HttpStatusCode.Conflict, "confirmacao-diferente"), await AtoAsync(token, org, "/encerrar", new { confirmacao = "outro nome", motivo = "Cliente saiu" }));
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(token, org, "/encerrar", new { confirmacao = nome, motivo = "Cliente saiu" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        Assert.Equal("assinatura-somente-leitura", (await DoAppAsync(HttpMethod.Post, "/unidades", dono, new { nome = "Outra" })).Recusa?.Codigo);
        var encerrada = await EstadoDoAppAsync(dono);
        Assert.Equal(("encerrada", "leitura", true), (encerrada.Estado, encerrada.Acesso, encerrada.Texto is not null));
        await AssinaturaNoBancoAsync(org, "leitura_ate = now() - interval '1 minute'");
        Assert.Equal("assinatura-sem-acesso", (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Recusa?.Codigo);

        // The end is final: nothing leaves encerrada.
        Assert.Equal((HttpStatusCode.Conflict, "transicao-invalida"), await AtoAsync(token, org, "/reativar", new { para = "ativa", motivo = "Voltou" }));
    }

    [Fact]
    public async Task R9_Estado_Only_the_super_admin_releases_a_blocked_organization_and_the_profile_limits_hold_on_the_server()
    {
        var (_, super) = await SuperAsync();
        var (financeiro, tokenFinanceiro) = await AdministradorAsync("financeiro");
        var (_, operacoes) = await AdministradorAsync("operacoes");
        var (_, leitura) = await AdministradorAsync("leitura");
        var (org, _, _) = await OrganizacaoComDonoAsync(super);
        Assert.NotEqual(Guid.Empty, financeiro);

        // Blocked by operations; operations cannot release it, neither by "reativar" nor by "suspender"; the super can.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(operacoes, org, "/bloquear", new { motivo = "Risco" })).Status);
        Assert.Equal((HttpStatusCode.Forbidden, "so-o-super-libera"), await AtoAsync(operacoes, org, "/reativar", new { para = "ativa", motivo = "Tentativa" }));
        Assert.Equal((HttpStatusCode.Forbidden, "so-o-super-libera"), await AtoAsync(operacoes, org, "/suspender", new { modo = "leitura", motivo = "Tentativa" }));
        Assert.Equal("bloqueada", (await AssinaturaAsync(super, org)).Estado);
        Assert.False((await AssinaturaAsync(operacoes, org)).PodeLiberarBloqueada);
        Assert.True((await AssinaturaAsync(super, org)).PodeLiberarBloqueada);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/reativar", new { para = "ativa", motivo = "Liberada" })).Status);

        // A reason is mandatory; a profile without the permission is refused; one without a limit asks too much.
        Assert.Equal(HttpStatusCode.BadRequest, (await AtoAsync(super, org, "/suspender", new { modo = "leitura", motivo = " " })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await AtoAsync(leitura, org, "/suspender", new { modo = "leitura", motivo = "x" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await AtoAsync(tokenFinanceiro, org, "/bloquear", new { motivo = "x" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(tokenFinanceiro, org, "/iniciar-teste", new { dias = 20, motivo = "Piloto" })).Status);
        Assert.Equal((HttpStatusCode.Conflict, "acima-do-limite"), await AtoAsync(tokenFinanceiro, org, "/prorrogar-teste", new { dias = 31, motivo = "Mais um pouco" }));
        Assert.Equal((HttpStatusCode.Conflict, "acima-do-limite"), await AtoAsync(operacoes, org, "/prorrogar-teste", new { dias = 16, motivo = "Mais um pouco" }));
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(tokenFinanceiro, org, "/prorrogar-teste", new { dias = 30, motivo = "Combinado" })).Status);
        Assert.Equal((HttpStatusCode.Conflict, "acima-do-limite"), await AtoAsync(tokenFinanceiro, org, "/cortesia", new { dias = 61, motivo = "Cortesia" }));
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/prorrogar-teste", new { dias = 200, motivo = "Sem limite para o super" })).Status);
        var ficha = await AssinaturaAsync(tokenFinanceiro, org);
        Assert.Equal((30, 60, 15), (ficha.Limites.ProrrogarTesteDias, ficha.Limites.CortesiaDias, ficha.Limites.ExcecaoDias));
        Assert.Null((await AssinaturaAsync(super, org)).Limites.ProrrogarTesteDias);
    }

    [Fact]
    public async Task R9_Estado_The_routines_apply_the_end_of_the_trial_the_tolerance_and_the_schedules_at_the_right_instant_and_never_twice()
    {
        var (_, super) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoComDonoAsync(super);
        var agora = DateTimeOffset.UtcNow;

        // Trial: before its end nothing happens; at its end it is suspended (reading, the default policy) once.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/iniciar-teste", new { dias = 5, motivo = "Piloto" })).Status);
        await Rotina().ExecutarAsync(agora, CancellationToken.None);
        Assert.Equal("em_teste", (await AssinaturaAsync(super, org)).Estado);
        await Rotina().ExecutarAsync(agora.AddDays(5).AddMinutes(1), CancellationToken.None);
        var depois = await AssinaturaAsync(super, org);
        Assert.Equal(("suspensa", "leitura"), (depois.Estado, depois.Modo));
        await Rotina().ExecutarAsync(agora.AddDays(5).AddMinutes(2), CancellationToken.None);
        Assert.Equal(["assinatura:fim-do-teste"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'assinatura:fim-do-teste'", ("o", org.ToString("D"))));
        Assert.Equal("assinatura-somente-leitura", (await DoAppAsync(HttpMethod.Post, "/unidades", dono, new { nome = "Praia" })).Recusa?.Codigo);

        // Tolerance: an active subscription past its due date is "em atraso" and, after the tolerance days, suspended; a manual exception moves that.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/reativar", new { para = "ativa", motivo = "Voltou" })).Status);
        await AssinaturaNoBancoAsync(org, $"periodo_pago_ate = now() - interval '2 days', excecao_ate = NULL, tolerancia_dias = 5");
        var atrasada = await AssinaturaAsync(super, org);
        Assert.True(atrasada.EmAtraso);
        Assert.Equal("total", atrasada.Acesso);
        Assert.True((await EstadoDoAppAsync(dono)).EmTolerancia);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/excecao", new { ate = DateTimeOffset.UtcNow.AddDays(10), motivo = "Promessa de pagamento" })).Status);
        await Rotina().ExecutarAsync(DateTimeOffset.UtcNow.AddDays(4), CancellationToken.None);
        Assert.Equal("ativa", (await AssinaturaAsync(super, org)).Estado);
        await Rotina().ExecutarAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);
        Assert.Equal("suspensa", (await AssinaturaAsync(super, org)).Estado);

        // Schedules: a suspension for later is applied once, at its instant; a cancelled one never.
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/reativar", new { para = "ativa", motivo = "Voltou de novo" })).Status);
        var quando = DateTimeOffset.UtcNow.AddHours(3);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/agendar", new { para = "suspensa", modo = "nenhum", quando, motivo = "Fim do contrato" })).Status);
        Assert.Equal((HttpStatusCode.BadRequest, "data-invalida"), await AtoAsync(super, org, "/agendar", new { para = "suspensa", modo = "nenhum", quando = DateTimeOffset.UtcNow.AddDays(-1), motivo = "No passado" }));
        var agendado = Assert.Single((await AssinaturaAsync(super, org)).Agendamentos);
        await Rotina().ExecutarAsync(quando.AddMinutes(-1), CancellationToken.None);
        Assert.Equal("ativa", (await AssinaturaAsync(super, org)).Estado);
        await Rotina().ExecutarAsync(quando.AddMinutes(1), CancellationToken.None);
        var aplicada = await AssinaturaAsync(super, org);
        Assert.Equal(("suspensa", "nenhum"), (aplicada.Estado, aplicada.Modo));
        Assert.Empty(aplicada.Agendamentos);
        await Rotina().ExecutarAsync(quando.AddMinutes(2), CancellationToken.None);
        Assert.Equal(["assinatura:aplicar-agendamento"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao = 'assinatura:aplicar-agendamento'", ("o", org.ToString("D"))));
        Assert.NotEqual(Guid.Empty, agendado.Id);

        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/reativar", new { para = "ativa", motivo = "Ultima volta" })).Status);
        var cancelavel = DateTimeOffset.UtcNow.AddHours(2);
        await AtoAsync(super, org, "/agendar", new { para = "bloqueada", quando = cancelavel, motivo = "Engano" });
        var id = Assert.Single((await AssinaturaAsync(super, org)).Agendamentos).Id;
        using var cancelado = await EnviarAsync(HttpMethod.Post, Rota(org, $"/agendamentos/{id}/cancelar"), super, new { motivo = "Foi engano" });
        Assert.Equal(HttpStatusCode.OK, cancelado.StatusCode);
        await Rotina().ExecutarAsync(cancelavel.AddMinutes(5), CancellationToken.None);
        Assert.Equal("ativa", (await AssinaturaAsync(super, org)).Estado);

        // Cancelling ends the subscription at the end of the paid period, not before; undoing it before then keeps it.
        await AssinaturaNoBancoAsync(org, "periodo_pago_ate = now() + interval '10 days'");
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/cancelar", new { motivo = "Cliente pediu" })).Status);
        var cancelamento = Assert.Single((await AssinaturaAsync(super, org)).Agendamentos);
        Assert.Equal(("encerrada", "cancelamento"), (cancelamento.Para, cancelamento.Origem));
        await Rotina().ExecutarAsync(DateTimeOffset.UtcNow.AddDays(5), CancellationToken.None);
        Assert.Equal("ativa", (await AssinaturaAsync(super, org)).Estado);
        await Rotina().ExecutarAsync(DateTimeOffset.UtcNow.AddDays(11), CancellationToken.None);
        var fim = await AssinaturaAsync(super, org);
        Assert.Equal(("encerrada", "leitura"), (fim.Estado, fim.Acesso));
        Assert.NotNull(fim.LeituraAte);
        // The reading window ends by the routine too.
        await Rotina().ExecutarAsync(fim.LeituraAte.Value.AddMinutes(1), CancellationToken.None);
        Assert.Equal("nenhum", (await AssinaturaAsync(super, org)).Acesso);
    }

    [Fact]
    public async Task The_history_names_who_what_and_why_and_both_trails_record_the_act_and_an_administrator_out_of_scope_sees_nothing()
    {
        var (_, super) = await SuperAsync();
        var (org, _, _) = await OrganizacaoComDonoAsync(super);
        var (_, fora) = await AdministradorAsync("operacoes", [Guid.NewGuid()]);

        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/suspender", new { modo = "leitura", motivo = "Cobranca em aberto" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await AtoAsync(super, org, "/reativar", new { para = "ativa", motivo = "Pagou" })).Status);

        var ficha = await AssinaturaAsync(super, org);
        var primeiro = ficha.Historico.Single(e => e.Acao == "assinatura:suspender");
        Assert.Equal(("ativa", "suspensa", "Cobranca em aberto"), (primeiro.De, primeiro.Para, primeiro.Motivo));
        Assert.False(string.IsNullOrWhiteSpace(primeiro.Por));
        Assert.Equal(["assinatura:suspender", "assinatura:reativar"], ficha.Historico.Select(e => e.Acao).Where(a => a is "assinatura:suspender" or "assinatura:reativar").OrderByDescending(a => a == "assinatura:suspender").ToList());

        // Platform trail: the attempt, the act; organization trail: the change of its own subscription.
        Assert.Equal(["assinatura:suspender", "assinatura:reativar"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_tipo = 'organizacao' AND objeto_id = @o AND acao LIKE 'assinatura:%' ORDER BY sequencia", ("o", org.ToString("D"))));
        Assert.Equal(["operacao:alterar-assinatura", "operacao:alterar-assinatura"], await DaOrganizacaoAsync(org, "SELECT acao FROM auditoria_registros WHERE acao = 'operacao:alterar-assinatura' ORDER BY sequencia"));

        using var escondida = await EnviarAsync(HttpMethod.Get, Rota(org, ""), fora);
        Assert.Equal(HttpStatusCode.NotFound, escondida.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AtoAsync(fora, org, "/suspender", new { modo = "leitura", motivo = "Fora do escopo" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await AtoAsync(super, Guid.NewGuid(), "/suspender", new { modo = "leitura", motivo = "Nao existe" })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AtoAsync("token-invalido", org, "/suspender", new { modo = "leitura", motivo = "x" })).Status);
    }

    [Fact]
    public async Task R9_Estado_The_emergency_suspension_of_the_console_stays_a_hard_lock_and_shows_as_a_suspended_subscription()
    {
        var (_, super) = await SuperAsync();
        var (org, dono, _) = await OrganizacaoComDonoAsync(super);

        using var suspensa = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/suspender", super, new { motivo = "Emergencia de seguranca" });
        Assert.Equal(HttpStatusCode.OK, suspensa.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DoAppAsync(HttpMethod.Get, "/unidades", dono)).Status);
        var ficha = await AssinaturaAsync(super, org);
        Assert.Equal(("suspensa", "nenhum"), (ficha.Estado, ficha.Modo));

        using var reativada = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/reativar", super, new { motivo = "Resolvido" });
        Assert.Equal(HttpStatusCode.OK, reativada.StatusCode);
        Assert.Equal("ativa", (await AssinaturaAsync(super, org)).Estado);
    }
}
