using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0285: the plan catalog and the limits through the real routes against real PostgreSQL: allowed, denied by permission, outside the scope, the refusal of a limit below the use, the switch with a reason
/// and its trails, and the limits applied by the server of the app (platform and owner). Reuses the scaffolding of the organizations tests (same fixture, same class).
/// </summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private sealed record PlanoDto(Guid Id, string Nome, long? PrecoMensalEmCentavos, string Moeda, int? LimiteUsuarios, int? LimiteUnidades, bool Ativo, int Organizacoes, int MaiorUsoDeUsuarios, int MaiorUsoDeUnidades);

    private sealed record ResumoComPlanoDto(Guid Id, int Unidades, int? LimiteDeUnidades, int? LimiteProprio, int Usuarios, int? LimiteDeUsuarios, Guid? PlanoId, string? PlanoNome);

    private sealed record FichaComPlanoDto(ResumoComPlanoDto Resumo);

    private sealed record UnidadeDoDonoDto(Guid UnidadeId, int Usadas, int? Limite);

    private static string MigracoesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "modules.dependencies.json")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("backend root not found"), "migrations");
    }

    private static string NomeDePlano() => "Plano " + Guid.NewGuid().ToString("N")[..8];

    private async Task<PlanoDto> CriarPlanoAsync(string token, int? usuarios, int? unidades, long? preco = 9900, string? nome = null)
    {
        using var resposta = await EnviarAsync(HttpMethod.Post, "/control/api/planos", token, new { nome = nome ?? NomeDePlano(), precoMensalEmCentavos = preco, limiteUsuarios = usuarios, limiteUnidades = unidades, motivo = "Plano de venda" });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return await LerAsync<PlanoDto>(resposta);
    }

    private Task<HttpResponseMessage> TrocarPlanoAsync(string token, Guid org, Guid plano, string motivo = "Upgrade pedido pelo cliente") =>
        EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/plano", token, new { planoId = plano, motivo });

    [Fact]
    public async Task The_catalog_starts_with_one_pilot_plan_without_price_or_limit_and_plans_are_created_and_edited_with_a_reason_and_a_trail()
    {
        var (_, token) = await SuperAsync();

        var lista = await LerAsync<List<PlanoDto>>(await EnviarAsync(HttpMethod.Get, "/control/api/planos", token));
        var piloto = Assert.Single(lista, p => p.Nome == "Piloto");
        Assert.Equal((null, null, null, true), (piloto.PrecoMensalEmCentavos, piloto.LimiteUsuarios, piloto.LimiteUnidades, piloto.Ativo));

        var nome = NomeDePlano();
        var criado = await CriarPlanoAsync(token, 10, 2, 14900, nome);
        Assert.Equal((14900L, "BRL", 10, 2), (criado.PrecoMensalEmCentavos, criado.Moeda, criado.LimiteUsuarios, criado.LimiteUnidades));
        using var repetido = await EnviarAsync(HttpMethod.Post, "/control/api/planos", token, new { nome = nome.ToUpperInvariant(), motivo = "Outra vez" });
        Assert.Equal("nome-em-uso", (await LerAsync<RecusaDto>(repetido)).Codigo);
        foreach (var invalido in new object[]
                 {
                     new { nome, motivo = "" },
                     new { nome = NomeDePlano(), limiteUsuarios = 0, motivo = "Limite zero" },
                     new { nome = NomeDePlano(), limiteUnidades = 1001, motivo = "Limite alto" },
                     new { nome = NomeDePlano(), precoMensalEmCentavos = -1L, motivo = "Preco negativo" },
                     new { nome = "  ", motivo = "Sem nome" },
                 })
        {
            using var recusa = await EnviarAsync(HttpMethod.Post, "/control/api/planos", token, invalido);
            Assert.Equal(HttpStatusCode.BadRequest, recusa.StatusCode);
        }

        using var editado = await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{criado.Id}", token, new { nome, precoMensalEmCentavos = 19900L, limiteUsuarios = (int?)null, limiteUnidades = 3, ativo = true, motivo = "Reajuste" });
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        var depois = await LerAsync<PlanoDto>(editado);
        Assert.Equal((19900L, null, 3), (depois.PrecoMensalEmCentavos, depois.LimiteUsuarios, depois.LimiteUnidades));
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{Guid.NewGuid()}", token, new { nome = "X", motivo = "Nao existe" })).StatusCode);

        // The platform trail keeps who, what and why; a price change is in the record.
        Assert.Equal(["plano:criar", "plano:editar"], await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_tipo = 'plano' AND objeto_id = @p ORDER BY sequencia", ("p", criado.Id.ToString("D"))));
        Assert.Equal(["Reajuste"], await ConsultarAsync(db.OwnerConnection, "SELECT (depois::jsonb)->>'motivo' FROM plataforma_auditoria WHERE acao = 'plano:editar' AND objeto_id = @p", ("p", criado.Id.ToString("D"))));
    }

    [Fact]
    public async Task The_migration_backfill_links_the_organizations_that_already_exist_to_the_pilot_plan()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        Assert.Empty(await DaOrganizacaoAsync(org, "SELECT 1 FROM organizacoes WHERE plano_id IS NOT NULL"));

        // The very block the migration runs for the organizations that existed before it (house of today), taken from the file.
        var sql = await File.ReadAllTextAsync(Path.Combine(MigracoesDir(), "0390_planos_e_limites.sql"));
        var inicio = sql.IndexOf("DO $$", StringComparison.Ordinal);
        var bloco = sql[inicio..(sql.IndexOf("$$;", sql.IndexOf("END", inicio, StringComparison.Ordinal), StringComparison.Ordinal) + 3)];
        await ExecutarAsync(db.OwnerConnection, bloco);

        var resumo = (await LerAsync<FichaComPlanoDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", token))).Resumo;
        Assert.Equal(("Piloto", null, null), (resumo.PlanoNome, resumo.LimiteDeUnidades, resumo.LimiteDeUsuarios));
    }

    [Fact]
    public async Task Only_who_holds_plan_manage_changes_plans_and_who_holds_billing_view_reads_them()
    {
        var (_, super) = await SuperAsync();
        var (_, financeiro) = await AdministradorAsync("financeiro");
        var (_, suporte) = await AdministradorAsync("suporte");
        var (_, leitura) = await AdministradorAsync("leitura");
        var (criada, _, _) = await CriarOrganizacaoAsync(super);
        var plano = await CriarPlanoAsync(super, 5, 1);

        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Get, "/control/api/planos", leitura)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Get, "/control/api/planos", suporte)).StatusCode);
        foreach (var token in new[] { leitura, suporte })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, "/control/api/planos", token, new { nome = NomeDePlano(), motivo = "Tentativa" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{plano.Id}", token, new { nome = "X", motivo = "Tentativa" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await TrocarPlanoAsync(token, criada.OrganizacaoId, plano.Id)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Get, "/control/api/planos", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(HttpMethod.Post, "/control/api/planos", financeiro, new { nome = NomeDePlano(), motivo = "Plano novo do financeiro" })).StatusCode);
        Assert.Empty(await DaOrganizacaoAsync(criada.OrganizacaoId, "SELECT 1 FROM organizacoes WHERE plano_id IS NOT NULL"));
    }

    [Fact]
    public async Task Switching_the_plan_needs_a_reason_keeps_it_in_both_trails_and_answers_the_limits_of_the_new_plan()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var plano = await CriarPlanoAsync(token, 4, 2);

        Assert.Equal(HttpStatusCode.BadRequest, (await TrocarPlanoAsync(token, org, plano.Id, "")).StatusCode);
        Assert.Equal("plano-inexistente", (await LerAsync<RecusaDto>(await TrocarPlanoAsync(token, org, Guid.NewGuid()))).Codigo);
        using var trocada = await TrocarPlanoAsync(token, org, plano.Id, "Upgrade pedido pelo cliente");

        Assert.Equal(HttpStatusCode.OK, trocada.StatusCode);
        var resumo = await LerAsync<ResumoComPlanoDto>(trocada);
        Assert.Equal((plano.Id, plano.Nome, 2, 4), (resumo.PlanoId, resumo.PlanoNome, resumo.LimiteDeUnidades, resumo.LimiteDeUsuarios));
        Assert.Equal([plano.Id.ToString()], await DaOrganizacaoAsync(org, "SELECT plano_id FROM organizacoes"));
        // Repeating the same plan is harmless and writes nothing new.
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, plano.Id)).StatusCode);
        Assert.Equal(["1"], await ConsultarAsync(db.OwnerConnection, "SELECT count(*) FROM plataforma_auditoria WHERE acao = 'organizacao:trocar-plano' AND objeto_id = @o", ("o", org.ToString("D"))));

        var ficha = await LerAsync<FichaDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", token));
        var evento = Assert.Single(ficha.Historico, e => e.Acao == "organizacao:trocar-plano");
        Assert.Equal("Upgrade pedido pelo cliente", evento.Motivo);
        Assert.Equal(["Upgrade pedido pelo cliente"], await DaOrganizacaoAsync(org, "SELECT depois->>'motivo' FROM auditoria_registros WHERE acao = 'operacao:trocar-plano'"));
        // The attempt is written BEFORE the act (see docs/agents/plataforma.md): the attempt of the switch comes first, the finished act after it.
        var trilha = await ConsultarAsync(db.OwnerConnection, "SELECT acao FROM plataforma_auditoria WHERE objeto_id = @o AND acao IN ('organizacao:tentar', 'organizacao:trocar-plano') ORDER BY sequencia", ("o", org.ToString("D")));
        Assert.True(trilha.IndexOf("organizacao:tentar") < trilha.IndexOf("organizacao:trocar-plano"));

        // An administrator outside the scope gets the same 404 as for an organization that does not exist; an archived plan is not offered any more.
        var (_, fora) = await AdministradorAsync("financeiro", escopo: []);
        Assert.Equal(HttpStatusCode.NotFound, (await TrocarPlanoAsync(fora, org, plano.Id)).StatusCode);
        var arquivado = await CriarPlanoAsync(token, null, null);
        using var arquivar = await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{arquivado.Id}", token, new { nome = arquivado.Nome, ativo = false, motivo = "Nao vendemos mais" });
        Assert.Equal(HttpStatusCode.OK, arquivar.StatusCode);
        Assert.Equal("plano-arquivado", (await LerAsync<RecusaDto>(await TrocarPlanoAsync(token, org, arquivado.Id))).Codigo);
    }

    [Fact]
    public async Task The_user_limit_of_the_plan_refuses_the_platform_with_the_reason_and_a_plan_never_goes_below_the_use_of_any_of_its_organizations()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var unidade = criada.UnidadeId!.Value;
        var plano = await CriarPlanoAsync(token, 2, null);
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, plano.Id)).StatusCode);

        // The owner is the first active account; one more fits, the next is refused with the reason decided by the server.
        _ = await CriarUsuarioAsync(token, org, unidade);
        using var acima = await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{org}/usuarios", token, new { usuario = NovoUsuario(), nome = "Terceiro", unidadeIds = new[] { unidade }, motivo = "Mais um" });
        Assert.Equal(HttpStatusCode.Conflict, acima.StatusCode);
        Assert.Equal("limite-de-usuarios", (await LerAsync<RecusaDto>(acima)).Codigo);
        Assert.Equal(["2"], await DaOrganizacaoAsync(org, "SELECT count(*) FROM contas WHERE ativa"));

        // The plan cannot drop to one while this organization uses two; the refusal says the use and the limit asked.
        using var baixar = await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{plano.Id}", token, new { nome = plano.Nome, limiteUsuarios = 1, ativo = true, motivo = "Reduzir" });
        Assert.Equal(HttpStatusCode.Conflict, baixar.StatusCode);
        var recusa = await LerAsync<RecusaDto>(baixar);
        Assert.Equal(("limite-de-usuarios-abaixo-do-uso", 2, 1), (recusa.Codigo, recusa.Usadas, recusa.Limite));
        Assert.Equal(["2"], await ConsultarAsync(db.OwnerConnection, "SELECT limite_usuarios FROM plataforma_planos WHERE id = @p", ("p", plano.Id)));
        // Raising it, or removing it, is fine, and the listing shows the use that guards the limit.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(HttpMethod.Put, $"/control/api/planos/{plano.Id}", token, new { nome = plano.Nome, limiteUsuarios = 3, ativo = true, motivo = "Aumentar" })).StatusCode);
        var uso = (await LerAsync<List<PlanoDto>>(await EnviarAsync(HttpMethod.Get, "/control/api/planos", token))).Single(p => p.Id == plano.Id);
        Assert.Equal((1, 2), (uso.Organizacoes, uso.MaiorUsoDeUsuarios));

        // Moving the organization to a plan below its use is refused too, and the organization stays where it was.
        var pequeno = await CriarPlanoAsync(token, 1, 1);
        Assert.Equal("limite-de-usuarios-abaixo-do-uso", (await LerAsync<RecusaDto>(await TrocarPlanoAsync(token, org, pequeno.Id))).Codigo);
        Assert.Equal([plano.Id.ToString()], await DaOrganizacaoAsync(org, "SELECT plano_id FROM organizacoes"));
    }

    [Fact]
    public async Task Editing_a_plan_limit_waits_for_the_lock_of_the_organizations_of_the_plan_that_account_creation_also_takes()
    {
        var (_, token) = await SuperAsync();
        var (criada, _, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var plano = await CriarPlanoAsync(token, 5, null);
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, plano.Id)).StatusCode);

        // Another transaction holds the organization row exactly as a creation of an account does (FOR NO KEY UPDATE) while the edit arrives.
        await using var source = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var conexao = await source.OpenConnectionAsync();
        await using var transacao = await conexao.BeginTransactionAsync();
        await using (var trava = new NpgsqlCommand("SELECT set_config('app.organizacao_id', @o, true)", conexao, transacao))
        {
            trava.Parameters.AddWithValue("o", org.ToString());
            await trava.ExecuteNonQueryAsync();
        }

        await using (var trava = new NpgsqlCommand("SELECT 1 FROM organizacoes WHERE id = @o FOR NO KEY UPDATE", conexao, transacao))
        {
            trava.Parameters.AddWithValue("o", org);
            await trava.ExecuteScalarAsync();
        }

        var edicao = EnviarAsync(HttpMethod.Put, $"/control/api/planos/{plano.Id}", token, new { nome = plano.Nome, limiteUsuarios = 3, ativo = true, motivo = "Reduzir com a casa travada" });
        await Task.Delay(1500);
        Assert.False(edicao.IsCompleted, "the edit must wait for the organization's row lock");

        await transacao.CommitAsync();
        using var resposta = await edicao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task The_unit_limit_is_the_own_limit_of_the_organization_else_the_one_of_the_plan_and_the_owner_is_refused_with_the_reason()
    {
        var (_, token) = await SuperAsync();
        var (criada, email, _) = await CriarOrganizacaoAsync(token);
        var org = criada.OrganizacaoId;
        var dono = await TokenDoDonoAsync(email, criada.CredencialTemporaria!);
        var plano = await CriarPlanoAsync(token, null, 2);

        // On no plan the default (one unit) holds; on the plan, its limit; the own limit, when set, wins over the plan.
        using var semPlano = await AppRespostaAsync("/unidades", dono, new { nome = "Sem plano" });
        Assert.Equal(HttpStatusCode.Conflict, semPlano.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, plano.Id)).StatusCode);
        using var segunda = await AppRespostaAsync("/unidades", dono, new { nome = "Segunda" });
        Assert.Equal(HttpStatusCode.Created, segunda.StatusCode);
        var criadaDoDono = await LerAsync<UnidadeDoDonoDto>(segunda);
        Assert.Equal((2, 2), (criadaDoDono.Usadas, criadaDoDono.Limite));
        using var terceira = await AppRespostaAsync("/unidades", dono, new { nome = "Terceira" });
        Assert.Equal(HttpStatusCode.Conflict, terceira.StatusCode);
        var razao = await LerAsync<RecusaDto>(terceira);
        Assert.Equal(("limite-de-unidades", 2, 2), (razao.Codigo, razao.Usadas, razao.Limite));

        using var proprio = await EnviarAsync(HttpMethod.Put, $"/control/api/organizacoes/{org}/limite-de-unidades", token, new { limite = 3, motivo = "Excecao combinada" });
        Assert.Equal(HttpStatusCode.OK, proprio.StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await AppRespostaAsync("/unidades", dono, new { nome = "Terceira" })).StatusCode);
        // With an own limit the plan's unit limit does not apply to the organization: a plan of one unit still takes it.
        var umaUnidade = await CriarPlanoAsync(token, null, 1);
        Assert.Equal(HttpStatusCode.OK, (await TrocarPlanoAsync(token, org, umaUnidade.Id)).StatusCode);
        var ficha = await LerAsync<FichaDto>(await EnviarAsync(HttpMethod.Get, $"/control/api/organizacoes/{org}", token));
        Assert.Equal((3, 3), (ficha.Resumo.LimiteDeUnidades, ficha.Resumo.Unidades));
    }
}
