using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0209: the stock import (supplies, suppliers, opening balances) through the real authenticated routes (same fixture as the stock items). The preview writes nothing; the apply is all or nothing, writes the
/// balance only through the stock book (a <c>saldo-inicial</c> movement), is idempotent and audited once with counts; permissions and organizations are separated.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string ImportacaoRota = "/estoque/importacao";

    private const string CabecalhoDoEstoque = "tipo;nome;categoria;unidade;codigo_de_barras;cnpj;contato;telefone;email;quantidade;medida;valor_total";

    private const string PlanilhaDeEstoque =
        CabecalhoDoEstoque + "\r\n"
        + "insumo;Farinha de trigo;Mercearia;g;;;;;;;;\r\n"
        + "insumo;Limão;Hortifruti;un;;;;;;;;\r\n"
        + "fornecedor;Boa Safra;;;;11.222.333/0001-81;Rui;;;;;\r\n"
        + "saldo;Farinha de trigo;;;;;;;;10;kg;85,00\r\n"
        + "saldo;Limão;;;;;;;;40;;32,00\r\n";

    private sealed record ErroDaPlanilhaBody(int Linha, string Coluna, string Mensagem);

    private sealed record ResumoDeEstoqueBody(int InsumosCriados, int InsumosExistentes, int FornecedoresCriados, int FornecedoresExistentes, int SaldosLancados, int SaldosJaLancados);

    private sealed record ItemDaPreviaDeEstoqueBody(string Tipo, string Chave, string Acao, int Linha);

    private sealed record PreviaDeEstoqueBody(bool Valida, List<ErroDaPlanilhaBody> Erros, List<ItemDaPreviaDeEstoqueBody> Itens, ResumoDeEstoqueBody Resumo);

    private sealed record AplicadaDeEstoqueBody(ResumoDeEstoqueBody Resumo);

    private static object Arquivo(string csv) => new { formato = "csv", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)) };

    private async Task<long> ContarAsync(string tabelaEWhere) => (await QueryAsync($"SELECT count(*) FROM {tabelaEWhere}", r => r.GetInt64(0))).Single();

    [Fact]
    public async Task The_preview_says_what_would_happen_and_writes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var resposta = await SendAsync(client, HttpMethod.Post, ImportacaoRota + "/previa", tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var previa = (await resposta.Content.ReadFromJsonAsync<PreviaDeEstoqueBody>())!;

        Assert.True(previa.Valida);
        Assert.Equal(new ResumoDeEstoqueBody(2, 0, 1, 0, 2, 0), previa.Resumo);
        Assert.Equal(5, previa.Itens.Count);
        Assert.Equal(0L, await ContarAsync("insumos"));
        Assert.Equal(0L, await ContarAsync("estoque_movimentos"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao LIKE '%importar%'"));
        Assert.Equal(0L, await ContarAsync("outbox_eventos"));
    }

    [Fact]
    public async Task Applying_writes_items_supplier_and_the_opening_balance_as_a_movement_then_a_repeat_changes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var primeira = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, primeira.StatusCode);
        Assert.Equal(new ResumoDeEstoqueBody(2, 0, 1, 0, 2, 0), (await primeira.Content.ReadFromJsonAsync<AplicadaDeEstoqueBody>())!.Resumo);

        var lista = await ListAsync(client, tokens.Dono);
        Assert.Equal(10000m, lista.Single(i => i.Nome == "Farinha de trigo").Saldo!.Quantidade);
        Assert.Equal(40m, lista.Single(i => i.Nome == "Limão").Saldo!.Quantidade);
        Assert.Equal([("saldo-inicial", 10000m, 8500L), ("saldo-inicial", 40m, 3200L)], await QueryAsync("SELECT tipo, quantidade, valor_pago_centavos FROM estoque_movimentos ORDER BY quantidade DESC", r => (r.GetString(0), r.GetDecimal(1), r.GetInt64(2))));
        Assert.Equal(1L, await ContarAsync("fornecedores WHERE cnpj = '11222333000181'"));
        var auditoria = Assert.Single(await QueryAsync("SELECT depois::text FROM auditoria_registros WHERE acao = 'estoque:importar'", r => r.GetString(0)));
        Assert.Contains("\"saldosLancados\": 2", auditoria, StringComparison.Ordinal);

        // The same file again: every row is found, no movement, no second audit record.
        using var segunda = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal(new ResumoDeEstoqueBody(0, 2, 0, 1, 0, 2), (await segunda.Content.ReadFromJsonAsync<AplicadaDeEstoqueBody>())!.Resumo);
        Assert.Equal(2L, await ContarAsync("estoque_movimentos"));
        Assert.Equal(2L, await ContarAsync("insumos"));
        Assert.Equal(1L, await ContarAsync("fornecedores"));
        Assert.Equal(1L, await ContarAsync("auditoria_registros WHERE acao = 'estoque:importar'"));
    }

    [Fact]
    public async Task A_wrong_row_refuses_the_whole_sheet_with_its_line_and_column_and_writes_nothing()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var csv = PlanilhaDeEstoque + "insumo;Gelo;Gelados;kg;;;;;;;;\r\n";

        using var resposta = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(csv));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        var previa = (await resposta.Content.ReadFromJsonAsync<PreviaDeEstoqueBody>())!;
        Assert.False(previa.Valida);
        Assert.Equal([(7, "unidade")], previa.Erros.Where(e => e.Coluna == "unidade").Select(e => (e.Linha, e.Coluna)));

        // The cross-checks against the catalogue run only once the sheet itself reads cleanly: a balance for an item nobody declared is its own refusal.
        using var semInsumo = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque + "saldo;Fantasma;;;;;;;;5;;\r\n"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, semInsumo.StatusCode);
        var semInsumoPrevia = (await semInsumo.Content.ReadFromJsonAsync<PreviaDeEstoqueBody>())!;
        Assert.Contains(semInsumoPrevia.Erros, e => e.Linha == 7 && e.Coluna == "nome");
        Assert.Equal(0L, await ContarAsync("insumos"));
        Assert.Equal(0L, await ContarAsync("estoque_movimentos"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'estoque:importar'"));
    }

    [Fact]
    public async Task An_item_that_already_moved_or_already_has_another_opening_balance_takes_none()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, new { nome = "Sal", categoria = "Mercearia", unidadeBase = "g" });
        using var entrada = await SendAsync(client, HttpMethod.Post, $"{Rota}/{sal.Id}/entradas", tokens.Estoquista, new { quantidade = 100m, motivo = "Contagem", chave = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Created, entrada.StatusCode);

        using var movido = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(CabecalhoDoEstoque + "\r\nsaldo;Sal;;;;;;;;5;;\r\n"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, movido.StatusCode);

        using var ok = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var outroValor = PlanilhaDeEstoque.Replace(";10;kg;85,00", ";11;kg;85,00", StringComparison.Ordinal);
        using var diferente = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(outroValor));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, diferente.StatusCode);
        Assert.Equal(10000m, (await ListAsync(client, tokens.Dono)).Single(i => i.Nome == "Farinha de trigo").Saldo!.Quantidade);
    }

    [Fact]
    public async Task Without_the_permission_nothing_is_read_or_written_and_a_row_needs_its_own_permission()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        foreach (var (metodo, rota) in new[] { (HttpMethod.Get, ImportacaoRota + "/modelo"), (HttpMethod.Post, ImportacaoRota + "/previa"), (HttpMethod.Post, ImportacaoRota) })
        {
            using var sem = await SendAsync(client, metodo, rota, tokens.Estoquista, metodo == HttpMethod.Get ? null : Arquivo(PlanilhaDeEstoque));
            using var anonimo = await SendAsync(client, metodo, rota, null, metodo == HttpMethod.Get ? null : Arquivo(PlanilhaDeEstoque));
            Assert.Equal(HttpStatusCode.Forbidden, sem.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        // May import, but may not create supplies: the sheet that creates one is refused, preview and apply.
        var soImporta = await PerfilAsync(api, "So importa", "estoque:importar", "estoque:ver");
        using var previa = await SendAsync(client, HttpMethod.Post, ImportacaoRota + "/previa", soImporta, Arquivo(PlanilhaDeEstoque));
        using var aplicar = await SendAsync(client, HttpMethod.Post, ImportacaoRota, soImporta, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.Forbidden, previa.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, aplicar.StatusCode);
        Assert.Equal(0L, await ContarAsync("insumos"));
        Assert.Equal(0L, await ContarAsync("auditoria_registros WHERE acao = 'estoque:importar'"));
    }

    [Fact]
    public async Task The_same_names_in_another_organization_are_independent_and_nothing_crosses()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        using var a = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        Assert.Empty(await ListAsync(client, tokens.DonoB));

        using var b = await SendAsync(client, HttpMethod.Post, ImportacaoRota, tokens.DonoB, Arquivo(PlanilhaDeEstoque));
        Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        Assert.Equal(new ResumoDeEstoqueBody(2, 0, 1, 0, 2, 0), (await b.Content.ReadFromJsonAsync<AplicadaDeEstoqueBody>())!.Resumo);
        Assert.Equal(2, (await ListAsync(client, tokens.DonoB)).Count);
        Assert.Equal(2L, await ContarAsync("insumos"));
    }

    [Fact]
    public async Task A_hostile_file_is_refused_before_anything_is_read_as_data()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);

        foreach (var (corpo, codigo) in new (object, string)[]
        {
            (Arquivo(CabecalhoDoEstoque + "\r\ninsumo;=1+1;X;un;;;;;;;;\r\n"), "arquivo-com-formula"),
            (new { formato = "exe", conteudoBase64 = "AAAA" }, "formato-invalido"),
            (new { formato = "xlsx", conteudoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("not a zip")) }, "arquivo-invalido"),
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, ImportacaoRota, tokens.Dono, corpo, HttpStatusCode.BadRequest, codigo);
        }

        Assert.Equal(0L, await ContarAsync("insumos"));
    }
}
