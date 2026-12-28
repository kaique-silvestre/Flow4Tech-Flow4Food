using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Assistente.Infrastructure;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// The provider of the tests: it stands where the network would be, so the real adapter runs (address, headers, body, reading of the answer) and no test ever calls a real provider. It answers as the Anthropic
/// documentation says unless a script is set, and keeps every request.
/// </summary>
internal sealed class ProvedorSimulado : HttpMessageHandler
{
    public const string Opus = "claude-opus-5-6";
    public const string Haiku = "claude-haiku-5-5";

    public ConcurrentQueue<(string Metodo, Uri Endereco, string? Autorizacao, string? Versao, string Corpo)> Pedidos { get; } = [];

    /// <summary>Set it to answer something else; null falls back to the normal answer.</summary>
    public Func<HttpRequestMessage, Task<HttpResponseMessage?>>? Roteiro { get; set; }

    public static HttpResponseMessage Json(HttpStatusCode status, object corpo) => new(status) { Content = JsonContent.Create(corpo) };

    public static HttpResponseMessage Erro(int status, string tipo, string? codigo = null) =>
        Json((HttpStatusCode)status, new { type = "error", error = new { type = tipo, message = "texto do provedor que ninguem deve ver", details = codigo is null ? null : new { error_code = codigo } }, request_id = "req_1" });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Pedidos.Enqueue((
            request.Method.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("anthropic-version", out var v) ? v.Single() : null,
            request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
        if (Roteiro is { } roteiro && await roteiro(request) is { } resposta)
        {
            return resposta;
        }

        return request.Method == HttpMethod.Get
            ? Json(HttpStatusCode.OK, new
            {
                data = new object[]
                {
                    new { type = "model", id = Opus, display_name = "Claude Opus 5.6", created_at = "2026-12-01T00:00:00Z", campo_novo = 1 },
                    new { type = "model", id = Haiku, display_name = "Claude Haiku 5.5", created_at = "2026-10-01T00:00:00Z" },
                },
                has_more = false,
            })
            : Json(HttpStatusCode.OK, new { id = "msg_1", type = "message", content = new[] { new { type = "text", text = "O" } }, stop_reason = "max_tokens" });
    }
}

/// <summary>A second provider, to switch to.</summary>
internal sealed class OutroProvedor : IProvedorDeIa
{
    public string Id => "outro";

    public string Nome => "Outro";

    public Task<ModelosDoProvedor> ListarModelosAsync(string chave, CancellationToken cancellationToken) => Task.FromResult(new ModelosDoProvedor([new ModeloDeIa("outro-1", "Outro 1")]));

    public Task<FalhaDoProvedor?> ConferirAsync(string chave, string modelo, CancellationToken cancellationToken) => Task.FromResult<FalhaDoProvedor?>(null);

    public async IAsyncEnumerable<ParteDoPasso> ConversarAsync(string chave, PassoPedido pedido, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        yield return FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel);
    }
}

/// <summary>
/// F4-0372 through the real authenticated routes, on real PostgreSQL with the application credential (RLS on) and the simulated provider: register, test, replace and remove the key, the model, the notice, the unit
/// with its own key or without AI, what the provider refuses, a server with no master key, denied and cross-organization. The key never comes back, and is in no log, audit record or error.
/// </summary>
public sealed partial class AssistenteEndpointsTests : IAsyncLifetime, IDisposable
{
    private const string Chave = "chave-de-mentira-para-teste-AbCdEf-1234";
    private const string OutraChave = "chave-de-mentira-para-teste-GhIjKl-5678";

    private static readonly Guid OrgA = Guid.Parse("0197b372-0000-7000-8000-00000000000a");
    private static readonly Guid UnitA = Guid.Parse("0197b372-0000-7000-8000-0000000000a1");
    private static readonly Guid UnitA2 = Guid.Parse("0197b372-0000-7000-8000-0000000000a2");
    private static readonly Guid DonoA = Guid.Parse("0197b372-0000-7000-8000-0000000000d1");
    private static readonly Guid Garcom = Guid.Parse("0197b372-0000-7000-8000-0000000000c1");
    private static readonly Guid OrgB = Guid.Parse("0197b372-0000-7000-8000-00000000000b");
    private static readonly Guid UnitB = Guid.Parse("0197b372-0000-7000-8000-0000000000b1");
    private static readonly Guid DonoB = Guid.Parse("0197b372-0000-7000-8000-0000000000e1");
    private static readonly string Mestra = Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray());

    private readonly BancoDeTeste _postgres = BancoMigrado.Novo();
    private readonly ProvedorSimulado _provedor = new();
    private readonly Registro _registro = new();
    private string _conexao = "";

    public void Dispose()
    {
        _provedor.Dispose();
        _registro.Dispose();
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var owner = _postgres.GetConnectionString();
        _conexao = new NpgsqlConnectionStringBuilder(owner) { Username = "flow4tech_app", Password = "app-secret-for-test" }.ConnectionString;
        await using var source = NpgsqlDataSource.Create(owner);
        foreach (var (org, unidades, dono, email) in new[] { (OrgA, new[] { UnitA, UnitA2 }, DonoA, "dono@a.test"), (OrgB, [UnitB], DonoB, "dono@b.test") })
        {
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(org, unidades[0]));
            await ExecAsync(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, 'Bar')", ("o", org));
            await ExecAsync(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, email, dono, criada_em) VALUES (@i, @o, 'email', 'Dono', @e, true, now())", ("i", dono), ("o", org), ("e", email));
            foreach (var u in unidades)
            {
                await ExecAsync(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, @n)", ("u", u), ("o", org), ("n", "Unidade " + u.ToString("N")[^2..]));
                await ExecAsync(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", org), ("u", dono), ("n", u));
            }

            if (org == OrgA)
            {
                await ExecAsync(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', 'Garcom', 'garcom', now())", ("i", Garcom), ("o", org));
                await ExecAsync(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", org), ("u", Garcom), ("n", UnitA));
            }

            await tx.CommitAsync();
        }
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    // ---- register, and the key never comes back ----

    [Fact]
    public async Task The_owner_tests_accepts_and_saves_and_only_the_last_four_characters_are_ever_seen_again()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);

        var vazia = await LerAsync(dono);
        Assert.True(vazia.Disponivel);
        Assert.Null(vazia.DaOrganizacao);
        Assert.Equal(["anthropic", "openai", "google"], vazia.Provedores.Select(p => p.Id));
        Assert.Contains("Anthropic", vazia.Provedores[0].Aviso[0], StringComparison.Ordinal);

        using var teste = await dono.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic", chave = Chave });
        Assert.Equal(HttpStatusCode.OK, teste.StatusCode);
        var modelos = (await teste.Content.ReadFromJsonAsync<ModelosBody>())!.Modelos;
        Assert.Equal([(ProvedorSimulado.Opus, "Claude Opus 5.6"), (ProvedorSimulado.Haiku, "Claude Haiku 5.5")], modelos.Select(m => (m.Id, m.Nome)));
        Assert.Empty(await LinhasAsync(OrgA)); // testing stores nothing

        await RecusaAsync(HttpStatusCode.Conflict, "aceite-necessario", await SalvarAsync(dono, Chave, aviso: null));
        await RecusaAsync(HttpStatusCode.Conflict, "aceite-necessario", await SalvarAsync(dono, Chave, aviso: 99));
        Assert.Empty(await LinhasAsync(OrgA));

        using var salva = await SalvarAsync(dono, Chave);
        Assert.Equal(HttpStatusCode.NoContent, salva.StatusCode);
        var depois = await LerAsync(dono);
        Assert.Equal(("anthropic", "1234", ProvedorSimulado.Haiku, "Claude Haiku 5.5", false), (depois.DaOrganizacao!.Provedor, depois.DaOrganizacao.Final, depois.DaOrganizacao.Modelo, depois.DaOrganizacao.ModeloNome, depois.DaOrganizacao.AceitarDeNovo));
        Assert.Null(depois.DaUnidade);
        Assert.False(depois.UnidadeSemIa);

        // The notice and the key are two audited facts, with the version of the text.
        var trilha = await AuditoriaAsync(OrgA);
        Assert.Equal(["ia:aviso-aceitar", "ia:chave-cadastrar"], trilha.Select(t => t.Acao));
        Assert.Equal(AvisoDeEnvio.Versao, JsonDocument.Parse(trilha[0].Depois).RootElement.GetProperty("avisoVersao").GetInt32());
        Assert.Contains("1234", trilha[1].Depois, StringComparison.Ordinal);

        // Nowhere: no answer, no log line (everything from Trace up), no column of any table of the organization.
        var respostas = await dono.GetStringAsync(new Uri("/assistente/configuracao", UriKind.Relative)) + await teste.Content.ReadAsStringAsync();
        var gravado = string.Concat(await ConsultarAsync(OrgA, UnitA, "SELECT row_to_json(a)::text FROM assistente_chaves a UNION ALL SELECT row_to_json(r)::text FROM auditoria_registros r", r => r.GetString(0)));
        foreach (var texto in new[] { respostas, gravado, _registro.Tudo })
        {
            Assert.NotEmpty(texto);
            Assert.DoesNotContain(Chave, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(Chave[..^4], texto, StringComparison.Ordinal);
            Assert.DoesNotContain(Convert.ToHexString(Encoding.UTF8.GetBytes(Chave)), texto, StringComparison.OrdinalIgnoreCase);
        }

        // What reached the provider: its fixed address, the key in the header, and a question with nothing of the house.
        Assert.All(_provedor.Pedidos, p => Assert.Equal(("https", "api.anthropic.com", $"Bearer {Chave}", "2026-10-21"), (p.Endereco.Scheme, p.Endereco.Host, p.Autorizacao, p.Versao)));
        Assert.All(_provedor.Pedidos, p => Assert.DoesNotContain(Chave, p.Endereco + p.Corpo, StringComparison.Ordinal));
        var pergunta = Assert.Single(_provedor.Pedidos, p => p.Metodo == "POST");
        Assert.Equal("""{"model":"claude-haiku-5-5","max_tokens":1,"messages":[{"role":"user","content":"Oi"}]}""", pergunta.Corpo);
    }

    [Fact]
    public async Task The_model_changes_without_pasting_the_key_again_and_the_key_is_replaced_and_removed()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);

        using (var modelos = await dono.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic" }))
        {
            Assert.Equal(HttpStatusCode.OK, modelos.StatusCode);
        }

        using (var troca = await SalvarAsync(dono, null, modelo: ProvedorSimulado.Opus, aviso: null))
        {
            Assert.Equal(HttpStatusCode.NoContent, troca.StatusCode);
        }

        Assert.All(_provedor.Pedidos, p => Assert.Equal($"Bearer {Chave}", p.Autorizacao));
        var comOpus = (await LerAsync(dono)).DaOrganizacao!;
        Assert.Equal(("1234", ProvedorSimulado.Opus), (comOpus.Final, comOpus.Modelo));

        using (var troca = await SalvarAsync(dono, OutraChave, aviso: null))
        {
            Assert.Equal(HttpStatusCode.NoContent, troca.StatusCode); // same provider, same text: the notice stands
        }

        Assert.Equal("5678", (await LerAsync(dono)).DaOrganizacao!.Final);
        Assert.Equal($"Bearer {OutraChave}", _provedor.Pedidos.Last().Autorizacao);

        await RemoverAsync(dono, "organizacao");
        await RemoverAsync(dono, "organizacao"); // again: nothing happens
        Assert.Null((await LerAsync(dono)).DaOrganizacao);
        Assert.Empty(await LinhasAsync(OrgA)); // forgotten for real
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await SalvarAsync(dono, null));
        Assert.Equal(["ia:aviso-aceitar", "ia:chave-cadastrar", "ia:modelo-trocar", "ia:chave-trocar", "ia:chave-remover"], (await AuditoriaAsync(OrgA)).Select(t => t.Acao));
    }

    [Fact]
    public async Task Another_provider_asks_for_the_notice_again()
    {
        await using var api = Host(s => s.AddSingleton<IProvedorDeIa, OutroProvedor>());
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);

        // The stored key belongs to the other provider: it is never sent to this one.
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await dono.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "outro" }));
        await RecusaAsync(HttpStatusCode.Conflict, "aceite-necessario", await SalvarAsync(dono, OutraChave, provedor: "outro", modelo: "outro-1", aviso: null));
        Assert.Equal("anthropic", (await LerAsync(dono)).DaOrganizacao!.Provedor);
        using var troca = await SalvarAsync(dono, OutraChave, provedor: "outro", modelo: "outro-1");
        Assert.Equal(HttpStatusCode.NoContent, troca.StatusCode);

        Assert.Equal("outro", (await LerAsync(dono)).DaOrganizacao!.Provedor);
        var aceites = (await AuditoriaAsync(OrgA)).Where(t => t.Acao == "ia:aviso-aceitar").ToList();
        Assert.Equal(2, aceites.Count);
        Assert.Contains("outro", aceites[1].Depois, StringComparison.Ordinal);
    }

    // ---- the unit ----

    [Fact]
    public async Task A_unit_may_have_its_own_key_or_work_without_AI_and_the_others_keep_the_one_of_the_house()
    {
        await using var api = Host();
        using var centro = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var praia = await ClienteAsync(api, DonoA, OrgA, UnitA2);
        await SalvaAsync(centro, Chave);

        await RecusaAsync(HttpStatusCode.Conflict, "aceite-necessario", await SalvarAsync(praia, OutraChave, camada: "unidade", aviso: null));
        using (var propria = await SalvarAsync(praia, OutraChave, camada: "unidade"))
        {
            Assert.Equal(HttpStatusCode.NoContent, propria.StatusCode);
        }

        var naPraia = await LerAsync(praia);
        Assert.Equal(("1234", "5678"), (naPraia.DaOrganizacao!.Final, naPraia.DaUnidade!.Final));
        Assert.Null((await LerAsync(centro)).DaUnidade);

        using (var semIa = await praia.PutAsync(new Uri("/assistente/unidade/sem-ia", UriKind.Relative), null))
        {
            Assert.Equal(HttpStatusCode.NoContent, semIa.StatusCode);
        }

        naPraia = await LerAsync(praia);
        Assert.True(naPraia.UnidadeSemIa);
        Assert.Null(naPraia.DaUnidade);
        Assert.Single(await LinhasAsync(OrgA), l => l.TemChave); // the unit's own key was forgotten
        Assert.False((await LerAsync(centro)).UnidadeSemIa);

        await RemoverAsync(praia, "unidade");
        naPraia = await LerAsync(praia);
        Assert.Equal((false, "1234"), (naPraia.UnidadeSemIa, naPraia.DaOrganizacao!.Final));
        Assert.Equal(["ia:unidade-desligar", "ia:unidade-ligar"], (await AuditoriaAsync(OrgA)).Select(t => t.Acao).TakeLast(2));
    }

    // ---- what the provider answers ----

    [Theory]
    [InlineData(401, "authentication_error", null, "chave-recusada")]
    [InlineData(402, "billing_error", null, "sem-credito")]
    [InlineData(429, "rate_limit_error", "enforced_spend_limit_reached", "sem-credito")]
    [InlineData(429, "rate_limit_error", null, "muitos-pedidos")]
    [InlineData(403, "permission_error", null, "sem-permissao")]
    [InlineData(400, "invalid_request_error", null, "modelo-recusado")]
    [InlineData(404, "not_found_error", null, "modelo-recusado")]
    [InlineData(500, "api_error", null, "provedor-fora")]
    [InlineData(529, "overloaded_error", null, "provedor-fora")]
    [InlineData(302, "redirect", null, "provedor-fora")]
    public async Task A_refusal_of_the_provider_becomes_a_plain_code_and_nothing_is_saved(int status, string tipo, string? codigo, string esperado)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);

        // On the question (the list worked): the case of a good key with no credit.
        _provedor.Roteiro = r => Task.FromResult(r.Method == HttpMethod.Post ? ProvedorSimulado.Erro(status, tipo, codigo) : null);
        await RecusaAsync(HttpStatusCode.UnprocessableEntity, esperado, await SalvarAsync(dono, Chave));

        _provedor.Roteiro = _ => Task.FromResult<HttpResponseMessage?>(ProvedorSimulado.Erro(status, tipo, codigo));
        await RecusaAsync(HttpStatusCode.UnprocessableEntity, esperado, await dono.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic", chave = Chave }));

        Assert.Empty(await LinhasAsync(OrgA));
        Assert.Empty(await AuditoriaAsync(OrgA));
        Assert.DoesNotContain("texto do provedor", _registro.Tudo, StringComparison.Ordinal);
        Assert.DoesNotContain(Chave, _registro.Tudo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rede")]
    [InlineData("lento")]
    [InlineData("pagina")]
    [InlineData("vazia")]
    public async Task A_provider_that_is_down_slow_or_answers_nonsense_is_said_to_be_out(string como)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        _provedor.Roteiro = _ => como switch
        {
            "rede" => throw new HttpRequestException("sem rede"),
            "lento" => throw new TaskCanceledException("tempo esgotado"),
            "pagina" => Task.FromResult<HttpResponseMessage?>(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") }),
            _ => Task.FromResult<HttpResponseMessage?>(ProvedorSimulado.Json(HttpStatusCode.OK, new { data = Array.Empty<object>() })),
        };
        await RecusaAsync(HttpStatusCode.UnprocessableEntity, "provedor-fora", await SalvarAsync(dono, Chave));
        Assert.Empty(await LinhasAsync(OrgA));
    }

    [Fact]
    public async Task A_model_the_key_may_not_use_is_refused_before_any_question()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await RecusaAsync(HttpStatusCode.UnprocessableEntity, "modelo-recusado", await SalvarAsync(dono, Chave, modelo: "inventado"));
        Assert.DoesNotContain(_provedor.Pedidos, p => p.Metodo == "POST");
    }

    [Fact]
    public async Task A_change_made_while_the_provider_answers_is_not_overwritten()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        var removida = false;
        _provedor.Roteiro = async r =>
        {
            if (r.Method == HttpMethod.Post && !removida)
            {
                removida = true;
                await RemoverAsync(dono, "organizacao");
            }

            return null;
        };
        await RecusaAsync(HttpStatusCode.Conflict, "mudou", await SalvarAsync(dono, null, modelo: ProvedorSimulado.Opus));
        Assert.Empty(await LinhasAsync(OrgA)); // removed stays removed
    }

    // ---- the server without its master key ----

    [Theory]
    [InlineData(null)]
    [InlineData("isto-nao-sao-32-bytes")]
    public async Task Without_a_valid_master_key_the_server_starts_and_says_the_assistant_is_unavailable(string? mestra)
    {
        await using var api = Host(mestra: mestra);
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var vivo = await dono.GetAsync(new Uri("/health/live", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, vivo.StatusCode);
        Assert.False((await LerAsync(dono)).Disponivel);
        await RecusaAsync(HttpStatusCode.Conflict, "indisponivel", await dono.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic", chave = Chave }));
        await RecusaAsync(HttpStatusCode.Conflict, "indisponivel", await SalvarAsync(dono, Chave));
        Assert.Empty(_provedor.Pedidos);
        Assert.Equal(mestra is not null, _registro.Tudo.Contains("ASSISTENTE_MASTER_KEY is set but", StringComparison.Ordinal));
        Assert.DoesNotContain("isto-nao-sao", _registro.Tudo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_the_master_key_changes_the_stored_key_must_be_pasted_again()
    {
        await using (var antes = Host())
        {
            using var dono = await ClienteAsync(antes, DonoA, OrgA, UnitA);
            await SalvaAsync(dono, Chave);
        }

        await using var depois = Host(mestra: Convert.ToBase64String(new byte[32]));
        using var cliente = await ClienteAsync(depois, DonoA, OrgA, UnitA);
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await cliente.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic" }));
        await SalvaAsync(cliente, OutraChave);
        Assert.Equal("5678", (await LerAsync(cliente)).DaOrganizacao!.Final);
    }

    // ---- input, permission and the other organization ----

    [Fact]
    public async Task What_cannot_be_right_is_refused_before_the_provider_is_called()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await SalvarAsync(dono, Chave, camada: "sistema"));
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await SalvarAsync(dono, Chave, provedor: "http://endereco.do.cliente"));
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await SalvarAsync(dono, "curta"));
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await SalvarAsync(dono, Chave + "\r\nX-Outro: 1"));
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await SalvarAsync(dono, Chave, modelo: " "));
        await RecusaAsync(HttpStatusCode.BadRequest, "invalido", await dono.DeleteAsync(new Uri("/assistente/chave", UriKind.Relative)));
        Assert.Empty(_provedor.Pedidos);
    }

    [Fact]
    public async Task Only_who_may_configure_enters_and_a_refusal_carries_nothing()
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        using var garcom = await ClienteAsync(api, Garcom, OrgA, UnitA);
        using var ninguem = api.CreateClient();
        foreach (var (cliente, esperado) in new[] { (garcom, HttpStatusCode.Forbidden), (ninguem, HttpStatusCode.Unauthorized) })
        {
            foreach (var resposta in await TodasAsRotasAsync(cliente))
            {
                using (resposta)
                {
                    Assert.Equal(esperado, resposta.StatusCode);
                    Assert.DoesNotContain("1234", await resposta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }
            }
        }

        Assert.Equal("1234", (await LerAsync(dono)).DaOrganizacao!.Final);
    }

    [Fact]
    public async Task Another_organization_neither_sees_nor_touches_the_key_and_a_copied_row_does_not_open()
    {
        await using var api = Host();
        using var donoA = await ClienteAsync(api, DonoA, OrgA, UnitA);
        using var donoB = await ClienteAsync(api, DonoB, OrgB, UnitB);
        await SalvaAsync(donoA, Chave);

        Assert.Null((await LerAsync(donoB)).DaOrganizacao);
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await SalvarAsync(donoB, null));
        await RemoverAsync(donoB, "organizacao");
        Assert.Equal("1234", (await LerAsync(donoA)).DaOrganizacao!.Final);
        Assert.Empty(await LinhasAsync(OrgB));

        // Even with A's bytes planted in B's own row, the key does not open there.
        await SalvaAsync(donoB, OutraChave);
        var deA = (await ConsultarAsync(OrgA, UnitA, "SELECT chave_cifrada FROM assistente_chaves", r => r.GetFieldValue<byte[]>(0))).Single();
        await using (var source = NpgsqlDataSource.Create(_conexao))
        {
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgB, UnitB));
            await ExecAsync(tx, "UPDATE assistente_chaves SET chave_cifrada = @c", ("c", deA));
            await tx.CommitAsync();
        }

        var antes = _provedor.Pedidos.Count;
        await RecusaAsync(HttpStatusCode.Conflict, "sem-chave", await donoB.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic" }));
        Assert.Equal(antes, _provedor.Pedidos.Count);
    }

    // ---- support ----

    internal static async Task<List<HttpResponseMessage>> TodasAsRotasAsync(HttpClient cliente) =>
    [
        await cliente.GetAsync(new Uri("/assistente/configuracao", UriKind.Relative)),
        await cliente.PostAsJsonAsync("/assistente/chave/testar", new { camada = "organizacao", provedor = "anthropic", chave = Chave }),
        await SalvarAsync(cliente, Chave),
        await cliente.DeleteAsync(new Uri("/assistente/chave?camada=organizacao", UriKind.Relative)),
        await cliente.PutAsync(new Uri("/assistente/unidade/sem-ia", UriKind.Relative), null),
        await cliente.GetAsync(new Uri("/assistente/dados", UriKind.Relative)),
        await cliente.PutAsJsonAsync("/assistente/dados/vendas", new { ligada = false }),
        await cliente.GetAsync(new Uri("/assistente/limites", UriKind.Relative)),
        await cliente.PutAsJsonAsync("/assistente/limites", new { mensagensPorDia = 1 }),
        await cliente.GetAsync(new Uri("/assistente/consumo", UriKind.Relative)),
        await cliente.GetAsync(new Uri("/assistente/situacao", UriKind.Relative)),
        await cliente.GetAsync(new Uri("/assistente/conversas", UriKind.Relative)),
        await cliente.GetAsync(new Uri($"/assistente/conversas/{Guid.CreateVersion7():D}", UriKind.Relative)),
        await cliente.DeleteAsync(new Uri($"/assistente/conversas/{Guid.CreateVersion7():D}", UriKind.Relative)),
        await cliente.PostAsJsonAsync("/assistente/conversas", new { texto = "oi" }),
        await cliente.PostAsJsonAsync($"/assistente/conversas/{Guid.CreateVersion7():D}/perguntas", new { texto = "oi" }),
        await cliente.GetAsync(new Uri("/assistente/acoes", UriKind.Relative)),
        await cliente.PutAsJsonAsync("/assistente/acoes", new { ligada = true, camada = "organizacao" }),
        await cliente.PostAsync(new Uri($"/assistente/propostas/{Guid.CreateVersion7():D}/confirmar", UriKind.Relative), null),
        await cliente.PostAsync(new Uri($"/assistente/propostas/{Guid.CreateVersion7():D}/descartar", UriKind.Relative), null),
    ];

    private sealed record ChaveBody(string Provedor, string Final, string Modelo, string ModeloNome, DateTimeOffset AceitoEm, bool AceitarDeNovo);

    private sealed record ProvedorBody(string Id, string Nome, List<string> Aviso);

    private sealed record ConfiguracaoBody(bool Disponivel, int AvisoVersao, List<ProvedorBody> Provedores, ChaveBody? DaOrganizacao, ChaveBody? DaUnidade, bool UnidadeSemIa);

    private sealed record ModeloBody(string Id, string Nome);

    private sealed record ModelosBody(List<ModeloBody> Modelos);

    private sealed record ErroBody(string Codigo);

    private static Task<HttpResponseMessage> SalvarAsync(HttpClient cliente, string? chave, string camada = "organizacao", string provedor = "anthropic", string modelo = ProvedorSimulado.Haiku, int? aviso = AvisoDeEnvio.Versao) =>
        cliente.PutAsJsonAsync("/assistente/chave", new { camada, provedor, chave, modelo, avisoVersao = aviso });

    private static async Task SalvaAsync(HttpClient cliente, string chave)
    {
        using var r = await SalvarAsync(cliente, chave);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static async Task RemoverAsync(HttpClient cliente, string camada)
    {
        using var r = await cliente.DeleteAsync(new Uri("/assistente/chave?camada=" + camada, UriKind.Relative));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static async Task<ConfiguracaoBody> LerAsync(HttpClient cliente) => (await cliente.GetFromJsonAsync<ConfiguracaoBody>("/assistente/configuracao"))!;

    /// <summary>The whole body is the code: nothing of the provider and nothing of the key.</summary>
    private static async Task RecusaAsync(HttpStatusCode status, string codigo, HttpResponseMessage resposta)
    {
        using (resposta)
        {
            Assert.Equal((status, $$"""{"codigo":"{{codigo}}"}"""), (resposta.StatusCode, await resposta.Content.ReadAsStringAsync()));
        }
    }

    private WebApplicationFactory<Program> Host(Action<IServiceCollection>? servicos = null) => Host(Mestra, servicos);

    private WebApplicationFactory<Program> Host(string? mestra, Action<IServiceCollection>? servicos = null) => new Api(_conexao, mestra, services =>
    {
        services.RemoveAll<TransporteDosProvedores>();
        services.AddSingleton(_ => new TransporteDosProvedores(new Repasse(_provedor)));
        services.AddLogging(l => l.AddProvider(_registro).SetMinimumLevel(LogLevel.Trace).AddFilter<Registro>(null, LogLevel.Trace));
        servicos?.Invoke(services);
    });

    private async Task<HttpClient> ClienteAsync(WebApplicationFactory<Program> api, Guid pessoa, Guid org, Guid unidade)
    {
        var versao = (await ConsultarAsync(org, unidade, $"SELECT versao_credencial FROM contas WHERE id = '{pessoa:D}'", r => r.GetInt32(0))).Single();
        var token = (await api.Services.GetRequiredService<Sessoes>().IniciarAsync(pessoa, org, versao, false, new ClienteDaSessao("127.0.0.1", "testes"))).AccessToken;
        var cliente = api.CreateClient();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        // A person with two units starts by choosing one.
        using var escolha = await cliente.PostAsJsonAsync("/sessao/unidade-ativa", new { unidadeDestinoId = unidade });
        if (escolha.IsSuccessStatusCode && (await escolha.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("accessToken", out var novo))
        {
            cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", novo.GetString());
        }

        return cliente;
    }

    private Task<List<(string Modo, bool TemChave)>> LinhasAsync(Guid org) => ConsultarAsync(org, org == OrgA ? UnitA : UnitB, "SELECT modo, chave_cifrada IS NOT NULL FROM assistente_chaves", r => (r.GetString(0), r.GetBoolean(1)));

    private Task<List<(string Acao, string Depois)>> AuditoriaAsync(Guid org) =>
        ConsultarAsync(org, UnitA, "SELECT acao, coalesce(depois::text, '') FROM auditoria_registros WHERE acao LIKE 'ia:%' ORDER BY sequencia", r => (r.GetString(0), r.GetString(1)));

    private async Task<List<T>> ConsultarAsync<T>(Guid org, Guid unidade, string sql, Func<NpgsqlDataReader, T> ler)
    {
        await using var source = NpgsqlDataSource.Create(_conexao);
        await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(org, unidade));
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        var linhas = new List<T>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            linhas.Add(ler(reader));
        }

        return linhas;
    }

    private static async Task ExecAsync(TenantTransaction tx, string sql, params (string Nome, object Valor)[] args)
    {
        await using var command = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (nome, valor) in args)
        {
            command.Parameters.AddWithValue(nome, valor);
        }

        await command.ExecuteNonQueryAsync();
    }

    private sealed class Api(string conexao, string? mestra, Action<IServiceCollection> servicos) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = conexao,
                ["Flow4Tech:Tokens:AppKey"] = "chave-de-teste-nao-usar-em-producao-0123456789",
                ["Flow4Tech:Identidade:TempoMinimoDeLoginMs"] = "0",
                ["ASSISTENTE_MASTER_KEY"] = mestra,
            }));
            builder.ConfigureTestServices(servicos);
        }
    }

    /// <summary>The host disposes its transport; the provider of the test outlives it.</summary>
    internal sealed class Repasse(ProvedorSimulado provedor) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _interno = new(provedor, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => _interno.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _interno.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Every log line of the host, scopes and exceptions included.</summary>
    private sealed class Registro : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _linhas = [];

        public string Tudo => string.Join('\n', _linhas);

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            _linhas.Enqueue(state.ToString() ?? "");
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => _linhas.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }
}
