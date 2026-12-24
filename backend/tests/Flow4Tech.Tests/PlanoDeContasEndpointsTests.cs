using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0297: the chart of accounts and the split of a bill among units through the real authenticated routes (two organizations).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Categorias = "/financeiro/categorias";

    private sealed record PcCategoria(Guid Id, string Nome, bool Ativo, string Tipo, string Grupo);

    private sealed record PcPartilha(Guid UnidadeDoRateioId, int PercentualBp, long ValorCentavos);

    private sealed record PcRateio(List<PcPartilha> Partilhas);

    private static async Task<List<PcCategoria>> PlanoAsync(HttpClient client, string token, string consulta = "?tipo=todas")
    {
        using var response = await SendAsync(client, HttpMethod.Get, Categorias + consulta, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<PcCategoria>>())!;
    }

    [Fact]
    public async Task The_default_plan_is_born_on_the_first_read_once_and_every_change_is_audited()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);

        var plano = await PlanoAsync(client, p.Editor);
        Assert.Equal((19, 4, 15), (plano.Count, plano.Count(c => c.Tipo == "receita"), plano.Count(c => c.Tipo == "despesa")));
        Assert.Equal(["Eventos e locação", "Outras receitas", "Taxa de serviço", "Vendas no salão"], plano.Where(c => c.Tipo == "receita").Select(c => c.Nome).Order(StringComparer.Ordinal));
        Assert.Equal(19, (await PlanoAsync(client, p.Editor)).Count);
        Assert.Equal(15, (await PlanoAsync(client, p.Editor, "")).Count);
        Assert.Equal(4, (await PlanoAsync(client, p.Editor, "?tipo=receita")).Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, Categorias + "?tipo=xis", p.Editor)).StatusCode);

        var nova = await SendAsync(client, HttpMethod.Post, Categorias, p.Editor, new { nome = "Gorjeta da casa", tipo = "receita" });
        Assert.Equal(HttpStatusCode.Created, nova.StatusCode);
        var criada = (await nova.Content.ReadFromJsonAsync<PcCategoria>())!;
        Assert.Equal(("receita", "receitas", true), (criada.Tipo, criada.Grupo, criada.Ativo));
        var renomeada = await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{criada.Id:D}", p.Editor, new { nome = "Gorjetas" });
        Assert.Equal("Gorjetas", (await renomeada.Content.ReadFromJsonAsync<PcCategoria>())!.Nome);
        var energia = (await PlanoAsync(client, p.Editor)).Single(c => c.Nome == "Internet e telefone");
        var movida = (await (await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{energia.Id:D}", p.Editor, new { grupo = "servicos" })).Content.ReadFromJsonAsync<PcCategoria>())!;
        Assert.Equal("servicos", movida.Grupo);
        var desativada = (await (await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{energia.Id:D}", p.Editor, new { ativo = false })).Content.ReadFromJsonAsync<PcCategoria>())!;
        Assert.False(desativada.Ativo);
        Assert.True((await (await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{energia.Id:D}", p.Editor, new { ativo = true })).Content.ReadFromJsonAsync<PcCategoria>())!.Ativo);

        Assert.Equal(
            ["financeiro:categoria-criar", "financeiro:categoria-renomear", "financeiro:categoria-mover", "financeiro:categoria-desativar", "financeiro:categoria-reativar"],
            await QueryAsync("SELECT acao FROM auditoria_registros WHERE acao LIKE 'financeiro:categoria-%' ORDER BY sequencia", r => r.GetString(0)));
        Assert.Equal(["Gorjeta da casa"], await QueryAsync("SELECT antes->>'nome' FROM auditoria_registros WHERE acao = 'financeiro:categoria-renomear'", r => r.GetString(0)));
    }

    [Fact]
    public async Task A_category_is_refused_a_group_of_another_type_an_unknown_group_a_taken_name_and_an_empty_change()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var plano = await PlanoAsync(client, p.Editor);
        var pessoal = plano.Single(c => c.Nome == "Pessoal");
        var vendas = plano.Single(c => c.Nome == "Vendas no salão");

        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{pessoal.Id:D}", p.Editor, new { grupo = "receitas" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{vendas.Id:D}", p.Editor, new { grupo = "cmv" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{pessoal.Id:D}", p.Editor, new { grupo = "inventado" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{pessoal.Id:D}", p.Editor, new { })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{pessoal.Id:D}", p.Editor, new { nome = "x" })));
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, Categorias, p.Editor, new { nome = "Nova", tipo = "receita", grupo = "cmv" })));
        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{pessoal.Id:D}", p.Editor, new { nome = "marketing" })));
        Assert.Equal((HttpStatusCode.Conflict, "nome-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, Categorias, p.Editor, new { nome = "OUTRAS receitas", tipo = "receita" })));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{Guid.NewGuid():D}", p.Editor, new { nome = "Qualquer" })));
        Assert.Empty(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao LIKE 'financeiro:categoria-%'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_category_with_a_bill_is_never_deleted_only_deactivated_and_a_deactivated_one_leaves_the_choices_not_the_history()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);

        Assert.Equal((HttpStatusCode.Conflict, "categoria-em-uso"), await ResultadoAsync(await SendAsync(client, HttpMethod.Delete, $"{Categorias}/{conta.CategoriaId:D}", p.Editor)));
        Assert.Contains(await PlanoAsync(client, p.Editor), c => c.Id == conta.CategoriaId);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{conta.CategoriaId:D}", p.Editor, new { ativo = false })).StatusCode);
        // No new bill in it, but the one that was made keeps its category and name.
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, ContasAPagar, p.Editor, new { descricao = "Outra", categoriaId = conta.CategoriaId, valorCentavos = 100, venceEm = Futuro })));
        var lida = (await LerAsync(client, p.Editor, conta.Id)).Conta;
        Assert.Equal((conta.CategoriaId, "Aluguel e condomínio"), (lida.CategoriaId, lida.Categoria));
        Assert.False((await PlanoAsync(client, p.Editor)).Single(c => c.Id == conta.CategoriaId).Ativo);

        // An unused one goes away, audited; a receita category cannot take a bill.
        var vazia = (await PlanoAsync(client, p.Editor)).Single(c => c.Nome == "Juros");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, HttpMethod.Delete, $"{Categorias}/{vazia.Id:D}", p.Editor)).StatusCode);
        Assert.DoesNotContain(await PlanoAsync(client, p.Editor), c => c.Id == vazia.Id);
        Assert.Equal(["financeiro:categoria-apagar"], await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{vazia.Id:D}' AND acao = 'financeiro:categoria-apagar'", r => r.GetString(0)));
        var receita = (await PlanoAsync(client, p.Editor)).Single(c => c.Nome == "Vendas no salão");
        Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Post, ContasAPagar, p.Editor, new { descricao = "Outra", categoriaId = receita.Id, valorCentavos = 100, venceEm = Futuro })));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Delete, $"{Categorias}/{vazia.Id:D}", p.Editor)));
    }

    [Fact]
    public async Task The_chart_routes_are_denied_without_the_permission_and_never_reach_another_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var plano = await PlanoAsync(client, p.Editor);
        var alvo = plano.Single(c => c.Nome == "Marketing");

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Categorias, new { nome = "Nova" }),
            (HttpMethod.Patch, $"{Categorias}/{alvo.Id:D}", new { ativo = false }),
            (HttpMethod.Delete, $"{Categorias}/{alvo.Id:D}", null),
        })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, method, path, p.Leitor, body)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, null, body)).StatusCode);
        }

        // The other organization's owner sees its own chart and cannot touch mine: the id is no category of theirs.
        Assert.Equal(19, (await PlanoAsync(client, p.DonoB)).Count);
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Patch, $"{Categorias}/{alvo.Id:D}", p.DonoB, new { ativo = false })));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Delete, $"{Categorias}/{alvo.Id:D}", p.DonoB)));
        Assert.True((await PlanoAsync(client, p.Editor)).Single(c => c.Id == alvo.Id).Ativo);
        Assert.Empty(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao LIKE 'financeiro:categoria-%'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task A_bill_is_split_among_units_by_percentage_to_the_exact_cent_and_wrong_splits_are_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var filial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA)));
        var conta = await UmaContaAsync(client, p.Editor, 10_001);
        var url = $"{ContasAPagar}/{conta.Id:D}/rateio";

        Assert.Empty((await (await SendAsync(client, HttpMethod.Get, url, p.Leitor)).Content.ReadFromJsonAsync<PcRateio>())!.Partilhas);
        var feito = await SendAsync(client, HttpMethod.Put, url, p.Editor, new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 6_000 }, new { unidadeDoRateioId = filial, percentualBp = 4_000 } } });
        Assert.Equal(HttpStatusCode.OK, feito.StatusCode);
        var partilhas = (await feito.Content.ReadFromJsonAsync<PcRateio>())!.Partilhas;
        Assert.Equal([(UnitA, 6_000, 6_001L), (filial, 4_000, 4_000L)], partilhas.Select(x => (x.UnidadeDoRateioId, x.PercentualBp, x.ValorCentavos)));
        Assert.Equal(conta.ValorCentavos, partilhas.Sum(x => x.ValorCentavos));
        Assert.Equal(partilhas, (await (await SendAsync(client, HttpMethod.Get, url, p.Leitor)).Content.ReadFromJsonAsync<PcRateio>())!.Partilhas);
        Assert.Equal(["conta-pagar:ratear"], await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{conta.Id:D}' AND acao = 'conta-pagar:ratear'", r => r.GetString(0)));

        // Replacing it keeps one split only.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Put, url, p.Editor, new { partilhas = new[] { new { unidadeDoRateioId = filial, percentualBp = 10_000 } } })).StatusCode);
        Assert.Equal(1, (await QueryAsync($"SELECT count(*)::int FROM contas_pagar_rateios WHERE conta_id = '{conta.Id:D}'", r => r.GetInt32(0))).Single());

        foreach (var corpo in new object[]
        {
            new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 5_000 }, new { unidadeDoRateioId = filial, percentualBp = 4_999 } } },
            new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 5_000 }, new { unidadeDoRateioId = filial, percentualBp = 5_001 } } },
            new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 5_000 }, new { unidadeDoRateioId = UnitA, percentualBp = 5_000 } } },
            new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 10_000 }, new { unidadeDoRateioId = filial, percentualBp = 0 } } },
            new { partilhas = new[] { new { unidadeDoRateioId = Guid.NewGuid(), percentualBp = 10_000 } } },
            new { partilhas = new[] { new { unidadeDoRateioId = UnitB, percentualBp = 10_000 } } },
            new { partilhas = Array.Empty<object>() },
        })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "invalido"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, corpo)));
        }

        Assert.Equal([(filial, 10_000, 10_001L)], (await (await SendAsync(client, HttpMethod.Get, url, p.Leitor)).Content.ReadFromJsonAsync<PcRateio>())!.Partilhas.Select(x => (x.UnidadeDoRateioId, x.PercentualBp, x.ValorCentavos)));
    }

    [Fact]
    public async Task The_split_needs_the_edit_permission_stays_off_closed_bills_and_never_reaches_another_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        var conta = await UmaContaAsync(client, p.Editor, 10_000);
        var url = $"{ContasAPagar}/{conta.Id:D}/rateio";
        var corpo = new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 10_000 } } };

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Put, url, p.Leitor, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Put, url, null, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, url, null)).StatusCode);
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.DonoB, new { partilhas = new[] { new { unidadeDoRateioId = UnitB, percentualBp = 10_000 } } })));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Get, url, p.DonoB)));
        Assert.Equal((HttpStatusCode.NotFound, "nao-encontrado"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{Guid.NewGuid():D}/rateio", p.Editor, corpo)));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta.Id:D}/cancelamento", p.Pagador, new { motivo = "Lançada por engano" })).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "conta-encerrada"), await ResultadoAsync(await SendAsync(client, HttpMethod.Put, url, p.Editor, corpo)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM contas_pagar_rateios", r => r.GetInt32(0)));
    }
}
