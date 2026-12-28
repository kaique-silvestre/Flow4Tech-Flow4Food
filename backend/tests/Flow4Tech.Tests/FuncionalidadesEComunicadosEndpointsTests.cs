using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0283 (features) and F4-0284 (announcements) against real PostgreSQL through the real routes: the platform side (the matrix, the preview count, the announcement and who read it) and the app side
/// (the areas that are on, the server refusal of an area that is off, the announcements of the session's organization). Observed from outside, with a real owner session of each organization.
/// </summary>
public sealed partial class FuncionalidadesEComunicadosEndpointsTests(PlataformaDatabase db) : IClassFixture<PlataformaDatabase>
{
    private const string Operador = "ana.operadora";
    private const string NovaSenha = "senha-longa-do-super-2026";
    private const string IpPermitido = "203.0.113.7";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static (string Email, string Token)? _super;

    private sealed record SessaoDto(string Token);

    private sealed record AppSessaoDto(string AccessToken);

    private sealed record CriadaDto(Guid OrganizacaoId, Guid? UnidadeId, string? CredencialTemporaria);

    private sealed record LigadasDto(List<string> Ligadas);

    private sealed record AfetadasDto(int Afetadas);

    private sealed record ErroDto(string Codigo, string? Funcionalidade);

    private sealed record ComunicadoDto(Guid Id, string Titulo, string Tipo);

    private sealed record CriadoDto(Guid Id);

    private sealed record LeituraDto(Guid OrganizacaoId, Guid UsuarioId, string Nome);

    private sealed record OrgLeituraDto(Guid OrganizacaoId, int Usuarios, int Lidos);

    private sealed record ResumoComDto(Guid Id, int Organizacoes, int Lidos, string Estado);

    private sealed record DetalheDto(ResumoComDto Resumo, List<OrgLeituraDto> Organizacoes, List<LeituraDto> Leituras);

    private sealed record RegraDto(string Funcionalidade, Guid? OrganizacaoId, Guid? UnidadeId, bool Ligada);

    private sealed record MatrizDto(List<RegraDto> Regras, bool PodeAlterarGlobal);

    [GeneratedRegex(@"^credencial-temporaria: (\S+)$", RegexOptions.Multiline)]
    private static partial Regex CredencialRegex();

    private sealed record Casa(Guid Organizacao, Guid Unidade, string Dono);

    // ---- scaffolding ----

    private static string NovoEmail(string prefixo) => $"{prefixo}-{Guid.NewGuid():N}@flow4.test";

    private static HttpRequestMessage Pedido(HttpMethod metodo, string caminho, string? token, object? corpo = null, bool control = true)
    {
        var request = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
        if (corpo is not null)
        {
            request.Content = JsonContent.Create(corpo);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Headers.Add("X-F4T-Csrf", "1");
        if (control)
        {
            request.Headers.Add(IpDoTeste.Header, IpPermitido);
        }

        return request;
    }

    private async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string caminho, string? token, object? corpo = null, bool control = true)
    {
        using var client = db.Api.CreateClient();
        using var request = Pedido(metodo, caminho, token, corpo, control);
        return await client.SendAsync(request);
    }

    private async Task<(string Email, string Token)> SuperAsync()
    {
        await Trava.WaitAsync();
        try
        {
            if (_super is { } pronto)
            {
                return pronto;
            }

            var email = NovoEmail("super");
            using var output = new StringWriter();
            Assert.Equal(0, await ConsoleDeOperacao.RunAsync(db.Console.Services, ["criar-super-admin", "--operador", Operador, "--nome", "Super Admin", "--email", email], output, true, CancellationToken.None));
            var credencial = CredencialRegex().Match(output.ToString()).Groups[1].Value;
            using var temporaria = await EnviarAsync(HttpMethod.Post, "/control/login", null, new { email, senha = credencial });
            var sessao = (await temporaria.Content.ReadFromJsonAsync<SessaoDto>(Web))!;
            using var nova = await EnviarAsync(HttpMethod.Post, "/control/trocar-senha", sessao.Token, new { senhaAtual = credencial, novaSenha = NovaSenha });
            Assert.Equal(HttpStatusCode.OK, nova.StatusCode);
            _super = (email, (await nova.Content.ReadFromJsonAsync<SessaoDto>(Web))!.Token);
            return _super.Value;
        }
        finally
        {
            Trava.Release();
        }
    }

    private async Task<string> AdministradorAsync(string perfil, IReadOnlyCollection<Guid>? escopo = null)
    {
        await SuperAsync();
        var id = Guid.NewGuid();
        var email = NovoEmail(perfil);
        var senha = "senha-do-" + perfil + "-2026";
        var hash = await db.Api.Services.GetRequiredService<IPasswordHasher>().HashAsync(senha);
        await ExecutarAsync(
            db.OwnerConnection,
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, versao_credencial, criado_em, escopo_restrito) VALUES (@id, 'Pessoa', @e, @p, false, true, @h, false, 1, now(), @r)",
            ("id", id), ("e", email), ("p", perfil), ("h", hash), ("r", escopo is not null));
        foreach (var org in escopo ?? [])
        {
            await ExecutarAsync(db.OwnerConnection, "INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES (@a, @o, now())", ("a", id), ("o", org));
        }

        using var resposta = await EnviarAsync(HttpMethod.Post, "/control/login", null, new { email, senha });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<SessaoDto>(Web))!.Token;
    }

    private async Task<Casa> CasaAsync()
    {
        var (_, super) = await SuperAsync();
        var email = NovoEmail("dono");
        using var resposta = await EnviarAsync(HttpMethod.Post, "/control/api/organizacoes", super, new { chave = "chave-" + Guid.NewGuid().ToString("N")[..14], nome = "Bar " + Guid.NewGuid().ToString("N")[..8], primeiraUnidade = "Centro", donoEmail = email, donoNome = "Dona do Bar" });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var c = (await resposta.Content.ReadFromJsonAsync<CriadaDto>(Web))!;
        using var login = await EnviarAsync(HttpMethod.Post, "/login", null, new { email, senha = c.CredencialTemporaria }, control: false);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var provisorio = (await login.Content.ReadFromJsonAsync<AppSessaoDto>(Web))!.AccessToken;
        using var troca = await EnviarAsync(HttpMethod.Post, "/sessao/trocar-senha", provisorio, new { senhaAtual = c.CredencialTemporaria, novaSenha = "senha-longa-do-dono-2026" }, control: false);
        Assert.Equal(HttpStatusCode.OK, troca.StatusCode);
        return new Casa(c.OrganizacaoId, c.UnidadeId!.Value, (await troca.Content.ReadFromJsonAsync<AppSessaoDto>(Web))!.AccessToken);
    }

    private async Task<List<string>> LigadasAsync(Casa casa)
    {
        using var r = await EnviarAsync(HttpMethod.Get, "/funcionalidades", casa.Dono, control: false);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<LigadasDto>(Web))!.Ligadas;
    }

    private async Task<HttpResponseMessage> DefinirAsync(string token, string chave, Guid? org, Guid? unidade, bool? ligada, string motivo = "liberacao gradual combinada") =>
        await EnviarAsync(HttpMethod.Put, "/control/api/funcionalidades", token, new { funcionalidade = chave, organizacaoAlvo = org, unidadeAlvo = unidade, ligada, motivo });

    private static async Task ExecutarAsync(string conexao, string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(conexao);
        await using var command = source.CreateCommand(sql);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAsync(string conexao, string sql, params (string Nome, object Valor)[] args)
    {
        await using var source = NpgsqlDataSource.Create(conexao);
        await using var command = source.CreateCommand(sql);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        return (long)(await command.ExecuteScalarAsync())!;
    }

    // ---- features: the app side ----

    [Fact]
    public async Task An_area_switched_off_for_one_organization_leaves_its_list_and_the_server_refuses_its_routes_while_the_other_organization_keeps_it()
    {
        var (_, super) = await SuperAsync();
        var a = await CasaAsync();
        var b = await CasaAsync();
        Assert.Contains("estoque", await LigadasAsync(a));
        using (var antes = await EnviarAsync(HttpMethod.Get, "/estoque/insumos", a.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.OK, antes.StatusCode);
        }

        using var desligar = await DefinirAsync(super, "estoque", a.Organizacao, null, false);
        Assert.Equal(HttpStatusCode.OK, desligar.StatusCode);
        Assert.Equal(1, (await desligar.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);

        Assert.DoesNotContain("estoque", await LigadasAsync(a));
        Assert.Contains("compras", await LigadasAsync(a));
        using (var recusada = await EnviarAsync(HttpMethod.Get, "/estoque/insumos", a.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            var erro = (await recusada.Content.ReadFromJsonAsync<ErroDto>(Web))!;
            Assert.Equal("funcionalidade-desligada", erro.Codigo);
            Assert.Equal("estoque", erro.Funcionalidade);
        }

        Assert.Contains("estoque", await LigadasAsync(b));
        using (var outra = await EnviarAsync(HttpMethod.Get, "/estoque/insumos", b.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.OK, outra.StatusCode);
        }

        // Back to inherit: the area returns.
        using var herdar = await DefinirAsync(super, "estoque", a.Organizacao, null, null);
        Assert.Equal(HttpStatusCode.OK, herdar.StatusCode);
        Assert.Contains("estoque", await LigadasAsync(a));
    }

    [Fact]
    public async Task The_budget_is_born_off_and_its_routes_exist_only_for_the_organization_that_gets_it()
    {
        var (_, super) = await SuperAsync();
        var a = await CasaAsync();
        var b = await CasaAsync();
        foreach (var casa in new[] { a, b })
        {
            Assert.DoesNotContain("orcamento", await LigadasAsync(casa));
            using var recusada = await EnviarAsync(HttpMethod.Get, "/financeiro/orcamento", casa.Dono, control: false);
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            Assert.Equal("orcamento", (await recusada.Content.ReadFromJsonAsync<ErroDto>(Web))!.Funcionalidade);
        }

        using var ligar = await DefinirAsync(super, "orcamento", a.Organizacao, null, true);
        Assert.Equal(HttpStatusCode.OK, ligar.StatusCode);
        Assert.Equal(1, (await ligar.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);
        Assert.Contains("orcamento", await LigadasAsync(a));
        using (var aceita = await EnviarAsync(HttpMethod.Get, "/financeiro/orcamento", a.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.OK, aceita.StatusCode);
        }

        Assert.DoesNotContain("orcamento", await LigadasAsync(b));
    }

    [Fact]
    public async Task The_margin_area_is_born_off_and_exists_only_after_the_platform_switches_it_on()
    {
        var (_, super) = await SuperAsync();
        var casa = await CasaAsync();
        Assert.DoesNotContain("margem", await LigadasAsync(casa));
        using (var recusada = await EnviarAsync(HttpMethod.Get, "/cardapio/margem", casa.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            Assert.Equal(new ErroDto("funcionalidade-desligada", "margem"), await recusada.Content.ReadFromJsonAsync<ErroDto>(Web));
        }

        using var ligar = await DefinirAsync(super, "margem", casa.Organizacao, null, true);
        Assert.Equal(1, (await ligar.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);

        Assert.Contains("margem", await LigadasAsync(casa));
        using var liberada = await EnviarAsync(HttpMethod.Get, "/cardapio/margem", casa.Dono, control: false);
        Assert.Equal(HttpStatusCode.OK, liberada.StatusCode);
    }

    [Fact]
    public async Task The_result_of_events_is_born_off_and_turning_it_on_opens_only_that_part_of_the_calendar()
    {
        var (_, super) = await SuperAsync();
        var a = await CasaAsync();
        var b = await CasaAsync();
        var rota = $"/calendario/itens/{Guid.CreateVersion7():D}/financeiro";
        foreach (var casa in new[] { a, b })
        {
            Assert.DoesNotContain("resultado-de-evento", await LigadasAsync(casa));
            Assert.Contains("calendario", await LigadasAsync(casa));
            using var recusada = await EnviarAsync(HttpMethod.Get, rota, casa.Dono, control: false);
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
            Assert.Equal("resultado-de-evento", (await recusada.Content.ReadFromJsonAsync<ErroDto>(Web))!.Funcionalidade);
        }

        using var ligar = await DefinirAsync(super, "resultado-de-evento", a.Organizacao, null, true);
        Assert.Equal(1, (await ligar.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);
        Assert.Contains("resultado-de-evento", await LigadasAsync(a));
        Assert.DoesNotContain("resultado-de-evento", await LigadasAsync(b));
        using var aberta = await EnviarAsync(HttpMethod.Get, rota, a.Dono, control: false);
        Assert.Equal(HttpStatusCode.NotFound, aberta.StatusCode);
    }

    [Fact]
    public async Task The_assistant_is_off_until_the_platform_switches_it_on_for_the_organization()
    {
        var (_, super) = await SuperAsync();
        var (casa, outra) = (await CasaAsync(), await CasaAsync());
        Assert.DoesNotContain("assistente", await LigadasAsync(casa));
        using (var antes = await EnviarAsync(HttpMethod.Get, "/assistente/configuracao", casa.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, antes.StatusCode);
            Assert.Contains("funcionalidade-desligada", await antes.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using var ligar = await DefinirAsync(super, "assistente", casa.Organizacao, null, true);
        Assert.Equal(HttpStatusCode.OK, ligar.StatusCode);

        using var depois = await EnviarAsync(HttpMethod.Get, "/assistente/configuracao", casa.Dono, control: false);
        Assert.Equal(HttpStatusCode.OK, depois.StatusCode);
        Assert.DoesNotContain("assistente", await LigadasAsync(outra));
    }

    [Fact]
    public async Task The_exception_of_a_unit_beats_the_rule_of_the_organization()
    {
        var (_, super) = await SuperAsync();
        var casa = await CasaAsync();
        using (var org = await DefinirAsync(super, "equipe", casa.Organizacao, null, false))
        {
            Assert.Equal(HttpStatusCode.OK, org.StatusCode);
        }

        Assert.DoesNotContain("equipe", await LigadasAsync(casa));
        using (var recusada = await EnviarAsync(HttpMethod.Get, "/equipe/colaboradores", casa.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, recusada.StatusCode);
        }

        using (var excecao = await DefinirAsync(super, "equipe", casa.Organizacao, casa.Unidade, true))
        {
            Assert.Equal(HttpStatusCode.OK, excecao.StatusCode);
        }

        Assert.Contains("equipe", await LigadasAsync(casa));
        using (var liberada = await EnviarAsync(HttpMethod.Get, "/equipe/colaboradores", casa.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.OK, liberada.StatusCode);
        }

        using var matriz = await EnviarAsync(HttpMethod.Get, "/control/api/funcionalidades", super);
        var m = (await matriz.Content.ReadFromJsonAsync<MatrizDto>(Web))!;
        Assert.Contains(m.Regras, r => r.Funcionalidade == "equipe" && r.UnidadeId == casa.Unidade && r.Ligada);
    }

    // ---- features: the platform side ----

    [Fact]
    public async Task The_preview_counts_the_organizations_that_change_and_a_repeat_changes_none()
    {
        var (_, super) = await SuperAsync();
        var casa = await CasaAsync();
        await CasaAsync();
        var total = await ContarAsync(db.OwnerConnection, "SELECT count(*) FROM operacao_organizacoes");

        using var tudo = await EnviarAsync(HttpMethod.Post, "/control/api/funcionalidades/previa", super, new { funcionalidade = "calendario", ligada = false });
        Assert.Equal(HttpStatusCode.OK, tudo.StatusCode);
        Assert.Equal(total, (await tudo.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);

        using var uma = await EnviarAsync(HttpMethod.Post, "/control/api/funcionalidades/previa", super, new { funcionalidade = "calendario", organizacaoAlvo = casa.Organizacao, ligada = false });
        Assert.Equal(1, (await uma.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);

        using var aplicada = await DefinirAsync(super, "calendario", casa.Organizacao, null, false);
        Assert.Equal(HttpStatusCode.OK, aplicada.StatusCode);
        using var repetida = await EnviarAsync(HttpMethod.Post, "/control/api/funcionalidades/previa", super, new { funcionalidade = "calendario", organizacaoAlvo = casa.Organizacao, ligada = false });
        Assert.Equal(0, (await repetida.Content.ReadFromJsonAsync<AfetadasDto>(Web))!.Afetadas);
        Assert.Equal(1, await ContarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'funcionalidade:definir' AND objeto_id = 'calendario'"));
    }

    [Fact]
    public async Task Only_who_manages_features_changes_them_and_the_scope_of_the_administrator_applies()
    {
        var dentro = await CasaAsync();
        var fora = await CasaAsync();
        var leitura = await AdministradorAsync(PerfisDaPlataforma.Leitura);
        var financeiro = await AdministradorAsync(PerfisDaPlataforma.Financeiro);
        var operacoes = await AdministradorAsync(PerfisDaPlataforma.Operacoes);
        var restrito = await AdministradorAsync(PerfisDaPlataforma.Operacoes, [dentro.Organizacao]);

        foreach (var token in new[] { leitura, financeiro })
        {
            using var nega = await DefinirAsync(token, "reservas", dentro.Organizacao, null, false);
            Assert.Equal(HttpStatusCode.Forbidden, nega.StatusCode);
            using var previa = await EnviarAsync(HttpMethod.Post, "/control/api/funcionalidades/previa", token, new { funcionalidade = "reservas", ligada = false });
            Assert.Equal(HttpStatusCode.Forbidden, previa.StatusCode);
        }

        using var le = await EnviarAsync(HttpMethod.Get, "/control/api/funcionalidades", leitura);
        Assert.Equal(HttpStatusCode.OK, le.StatusCode);

        using var ok = await DefinirAsync(operacoes, "reservas", dentro.Organizacao, null, false);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var invalida = await DefinirAsync(operacoes, "inexistente", dentro.Organizacao, null, false);
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        using var semMotivo = await DefinirAsync(operacoes, "reservas", dentro.Organizacao, null, true, "ok");
        Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);

        using var naoVe = await DefinirAsync(restrito, "reservas", fora.Organizacao, null, false);
        Assert.Equal(HttpStatusCode.NotFound, naoVe.StatusCode);
        using var global = await DefinirAsync(restrito, "reservas", null, null, false);
        Assert.Equal(HttpStatusCode.Conflict, global.StatusCode);
        Assert.Equal("escopo-insuficiente", (await global.Content.ReadFromJsonAsync<ErroDto>(Web))!.Codigo);
        using var propria = await DefinirAsync(restrito, "reservas", dentro.Organizacao, null, true);
        Assert.Equal(HttpStatusCode.OK, propria.StatusCode);

        // The app token never opens the platform door.
        using var reino = await EnviarAsync(HttpMethod.Get, "/control/api/funcionalidades", dentro.Dono);
        Assert.Equal(HttpStatusCode.Unauthorized, reino.StatusCode);
    }

    // ---- announcements ----

    private async Task<Guid> PublicarAsync(string token, object corpo)
    {
        using var r = await EnviarAsync(HttpMethod.Post, "/control/api/comunicados", token, corpo);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<CriadoDto>(Web))!.Id;
    }

    private async Task<List<ComunicadoDto>> PendentesAsync(Casa casa)
    {
        using var r = await EnviarAsync(HttpMethod.Get, "/comunicados", casa.Dono, control: false);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<List<ComunicadoDto>>(Web))!;
    }

    [Fact]
    public async Task An_announcement_reaches_only_its_target_is_read_once_and_the_reading_shows_in_the_Control_Tower()
    {
        var (_, super) = await SuperAsync();
        var alvo = await CasaAsync();
        var fora = await CasaAsync();
        var id = await PublicarAsync(super, new { titulo = "Manutencao de sabado", corpo = "O sistema fica fora do ar das 2h as 3h.", tipo = "manutencao", paraTodas = false, organizacoes = new[] { alvo.Organizacao }, expiraEm = DateTimeOffset.UtcNow.AddDays(2) });

        Assert.Contains(await PendentesAsync(alvo), c => c.Id == id && c.Tipo == "manutencao");
        Assert.DoesNotContain(await PendentesAsync(fora), c => c.Id == id);
        using (var cruzado = await EnviarAsync(HttpMethod.Post, $"/comunicados/{id}/lido", fora.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.NotFound, cruzado.StatusCode);
        }

        using (var lido = await EnviarAsync(HttpMethod.Post, $"/comunicados/{id}/lido", alvo.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.NoContent, lido.StatusCode);
        }

        using (var repetido = await EnviarAsync(HttpMethod.Post, $"/comunicados/{id}/lido", alvo.Dono, control: false))
        {
            Assert.Equal(HttpStatusCode.NoContent, repetido.StatusCode);
        }

        Assert.DoesNotContain(await PendentesAsync(alvo), c => c.Id == id);

        using var detalhe = await EnviarAsync(HttpMethod.Get, $"/control/api/comunicados/{id}", super);
        Assert.Equal(HttpStatusCode.OK, detalhe.StatusCode);
        var d = (await detalhe.Content.ReadFromJsonAsync<DetalheDto>(Web))!;
        Assert.Equal(1, d.Resumo.Organizacoes);
        Assert.Equal(1, d.Resumo.Lidos);
        Assert.Equal("vigente", d.Resumo.Estado);
        var leitura = Assert.Single(d.Leituras);
        Assert.Equal(alvo.Organizacao, leitura.OrganizacaoId);
        Assert.Equal("Dona do Bar", leitura.Nome);
        Assert.Equal(1, Assert.Single(d.Organizacoes).Lidos);
        Assert.Equal(1, await ContarAsync(db.OwnerConnection, "SELECT count(*) FROM auditoria_registros WHERE acao = 'comunicado:ler' AND organizacao_id = @o", ("o", alvo.Organizacao)));
    }

    [Fact]
    public async Task An_announcement_for_all_reaches_every_organization_and_an_expired_one_is_gone()
    {
        var (_, super) = await SuperAsync();
        var a = await CasaAsync();
        var b = await CasaAsync();
        var todas = await PublicarAsync(super, new { titulo = "Novidade no caixa", corpo = "Chegou a conferencia de caixa.", tipo = "novidade", paraTodas = true, expiraEm = DateTimeOffset.UtcNow.AddDays(1) });
        Assert.Contains(await PendentesAsync(a), c => c.Id == todas);
        Assert.Contains(await PendentesAsync(b), c => c.Id == todas);

        // Expired: no route publishes one in the past, so it is written by the owner credential.
        var expirado = Guid.NewGuid();
        await ExecutarAsync(
            db.OwnerConnection,
            "INSERT INTO plataforma_comunicados (id, titulo, corpo, tipo, para_todas, publicado_em, expira_em, administrador_id) VALUES (@i, 'Antigo', 'Ja passou', 'aviso', true, now() - interval '3 days', now() - interval '1 day', (SELECT id FROM plataforma_administradores LIMIT 1))",
            ("i", expirado));
        Assert.DoesNotContain(await PendentesAsync(a), c => c.Id == expirado);
        using var lido = await EnviarAsync(HttpMethod.Post, $"/comunicados/{expirado}/lido", a.Dono, control: false);
        Assert.Equal(HttpStatusCode.NotFound, lido.StatusCode);

        using var lista = await EnviarAsync(HttpMethod.Get, "/control/api/comunicados", super);
        var itens = (await lista.Content.ReadFromJsonAsync<List<ResumoComDto>>(Web))!;
        Assert.Equal("expirado", itens.Single(i => i.Id == expirado).Estado);
    }

    [Fact]
    public async Task Only_who_publishes_announcements_does_and_the_input_and_the_scope_are_checked()
    {
        var dentro = await CasaAsync();
        var fora = await CasaAsync();
        var financeiro = await AdministradorAsync(PerfisDaPlataforma.Financeiro);
        var operacoes = await AdministradorAsync(PerfisDaPlataforma.Operacoes);
        var restrito = await AdministradorAsync(PerfisDaPlataforma.Operacoes, [dentro.Organizacao]);
        var futuro = DateTimeOffset.UtcNow.AddDays(1);

        using var nega = await EnviarAsync(HttpMethod.Post, "/control/api/comunicados", financeiro, new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = true, expiraEm = futuro });
        Assert.Equal(HttpStatusCode.Forbidden, nega.StatusCode);
        foreach (var corpo in new object[]
                 {
                     new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = true, expiraEm = DateTimeOffset.UtcNow.AddMinutes(-1) },
                     new { titulo = "Aviso", corpo = "Texto", tipo = "estranho", paraTodas = true, expiraEm = futuro },
                     new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = false, organizacoes = Array.Empty<Guid>(), expiraEm = futuro },
                     new { titulo = "A", corpo = "Texto", tipo = "aviso", paraTodas = true, expiraEm = futuro },
                 })
        {
            using var invalido = await EnviarAsync(HttpMethod.Post, "/control/api/comunicados", operacoes, corpo);
            Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        }

        using var todas = await EnviarAsync(HttpMethod.Post, "/control/api/comunicados", restrito, new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = true, expiraEm = futuro });
        Assert.Equal(HttpStatusCode.Conflict, todas.StatusCode);
        using var alheia = await EnviarAsync(HttpMethod.Post, "/control/api/comunicados", restrito, new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = false, organizacoes = new[] { fora.Organizacao }, expiraEm = futuro });
        Assert.Equal(HttpStatusCode.NotFound, alheia.StatusCode);
        var antes = await ContarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'comunicado:publicar'");
        _ = await PublicarAsync(restrito, new { titulo = "Aviso", corpo = "Texto", tipo = "aviso", paraTodas = false, organizacoes = new[] { dentro.Organizacao }, expiraEm = futuro });
        Assert.Equal(antes + 1, await ContarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'comunicado:publicar'"));
    }
}
