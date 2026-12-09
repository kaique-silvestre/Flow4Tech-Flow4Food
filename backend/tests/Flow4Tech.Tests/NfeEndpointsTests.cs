using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0208: importing an NF-e through the real routes (same fixture as the stock items and the purchases).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Leitura = "/compras/nfe/leitura";
    private const string Importacao = "/compras/nfe";

    [Fact]
    public async Task A_note_is_read_conferred_entered_once_and_the_choice_is_remembered()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 25m, medida = "kg" } } });
        var sal = await CreateAsync(client, tokens.Estoquista, new { nome = "Sal", categoria = "Mercearia", unidadeBase = "g", codigoDeBarras = "7891234567895" });
        var arquivo = ArquivoNfe(NfeDeExemplo.Xml(itens:
        [
            new("F-1", "FARINHA DE TRIGO 25KG", "SC", 2, 180m),
            new("S-2", "SAL REFINADO", "KG", 3, 9m, "7891234567895"),
            new("P-3", "PALITO", "CX", 1, 4m),
        ]));

        var antes = await LerNotaAsync(client, tokens.Estoquista, arquivo);

        Assert.Null(antes.FornecedorId);
        Assert.Equal((NfeDeExemplo.Cnpj, "Distribuidora Exemplo Ltda", 48213L, 19300L, "2027-01-08"), (antes.Cnpj, antes.Emitente, antes.Numero, antes.TotalCentavos, antes.VenceEm!));
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, farinha.Id, 2m, "Saco"), (2, sal.Id, 3m, "kg"), (3, null, null, null)]), HttpStatusCode.Conflict, "fornecedor-nao-cadastrado");

        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var lida = await LerNotaAsync(client, tokens.Estoquista, arquivo);
        Assert.Equal(fornecedor.Id, lida.FornecedorId);
        Assert.Equal([(null, null), ("codigo-de-barras", (Guid?)sal.Id), (null, null)], lida.Itens.Select(i => (i.CasadoPor, i.InsumoId)));
        Assert.Equal(("kg", 3m), (lida.Itens[1].Medida!, lida.Itens[1].QuantidadeSugerida!.Value));

        var pedido = Confirmar(arquivo, [(1, farinha.Id, 2m, "Saco"), (2, sal.Id, 3m, "kg"), (3, null, null, null)]);
        using var criada = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, pedido);
        Assert.Equal(HttpStatusCode.Created, criada.StatusCode);
        var compra = (await criada.Content.ReadFromJsonAsync<CompraNaTela>())!;
        Assert.Equal(("vista", "recebida", 18900L), (compra.Tipo, compra.Situacao, compra.TotalCentavos!.Value));
        Assert.Equal(50000m, (await ListAsync(client, tokens.Estoquista)).Single(i => i.Id == farinha.Id).Saldo!.Quantidade);

        // The same request again answers the first purchase; the same note in a new request is refused.
        using var repetida = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, pedido);
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        Assert.Equal(compra.Id, (await repetida.Content.ReadFromJsonAsync<CompraNaTela>())!.Id);
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, farinha.Id, 2m, "Saco"), (2, null, null, null), (3, null, null, null)]), HttpStatusCode.Conflict, "nota-ja-importada");
        Assert.Equal(compra.Numero, (await LerNotaAsync(client, tokens.Estoquista, arquivo)).JaImportadaNaCompra);
        Assert.Single((await ListaDeComprasAsync(client, tokens.Estoquista)).Compras);

        Assert.Equal(["compra:importar-nfe", "compra:registrar"], await QueryAsync($"SELECT acao FROM auditoria_registros WHERE objeto_id = '{compra.Id:D}' ORDER BY acao", r => r.GetString(0)));
        Assert.Equal([arquivo], await QueryAsync("SELECT translate(encode(conteudo, 'base64'), E'\\n', '') FROM compra_nota_arquivos", r => r.GetString(0)));

        // The next note of this supplier comes already matched, ignored item included.
        var seguinte = await LerNotaAsync(client, tokens.Estoquista, ArquivoNfe(NfeDeExemplo.Xml(48214, [new("F-1", "FARINHA", "SC", 5, 450m), new("P-3", "PALITO", "CX", 1, 4m)])));
        var primeiro = seguinte.Itens[0];
        Assert.Equal(("lembrado", farinha.Id, "Saco", 5m, false), (primeiro.CasadoPor!, primeiro.InsumoId!.Value, primeiro.Medida!, primeiro.QuantidadeSugerida!.Value, primeiro.Ignorado));
        Assert.True(seguinte.Itens[1].Ignorado);

        // Reversing the purchase frees the note to be imported again.
        using var estorno = await SendAsync(client, HttpMethod.Post, $"{Compras}/{compra.Id}/estorno", tokens.Dono, new { motivo = "Casamento errado" });
        Assert.Equal(HttpStatusCode.OK, estorno.StatusCode);
        using var deNovo = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, farinha.Id, 2m, "Saco"), (2, sal.Id, 3m, "kg"), (3, null, null, null)], tipo: "prazo", venceEm: "2027-01-08"));
        Assert.Equal(HttpStatusCode.Created, deNovo.StatusCode);
    }

    [Fact]
    public async Task A_note_receives_a_scheduled_purchase_of_the_same_supplier()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var farinha = await CreateAsync(client, tokens.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 25m, medida = "kg" } } });
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        var fornecedor = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var agendada = await ComprarAsync(client, tokens.Estoquista, new { fornecedorId = fornecedor.Id, chave = Guid.NewGuid(), tipo = "agendada", previstoPara = "2027-01-02T12:00:00Z", itens = new[] { new { insumoId = farinha.Id, quantidade = 4m, medida = "Saco", valorTotalCentavos = 36000 } } });
        var arquivo = ArquivoNfe(NfeDeExemplo.Xml());

        Assert.Equal([agendada.Numero], (await LerNotaAsync(client, tokens.Estoquista, arquivo)).Pendentes.Select(p => p.Numero));
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, sal.Id, 1m, null)], agendada.Id), HttpStatusCode.Conflict, "item-fora-da-compra");

        using var recebida = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, farinha.Id, 50m, "kg")], agendada.Id));

        Assert.Equal(HttpStatusCode.Created, recebida.StatusCode);
        var compra = (await recebida.Content.ReadFromJsonAsync<CompraNaTela>())!;
        Assert.Equal((agendada.Id, "parcial", 18000L), (compra.Id, compra.Situacao, compra.RecebidoCentavos!.Value));
        Assert.Equal(50000m, compra.Itens[0].QuantidadeRecebidaNaBase);
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, farinha.Id, 50m, "kg")], agendada.Id), HttpStatusCode.Conflict, "nota-ja-importada");
    }

    [Fact]
    public async Task A_hostile_or_unconferred_file_is_refused_without_any_effect()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var xml = NfeDeExemplo.Xml();

        foreach (var (conteudo, codigo) in new[]
        {
            (xml.Replace("?>", "?><!DOCTYPE nfeProc [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>", StringComparison.Ordinal), "arquivo-invalido"),
            ("<html/>", "nao-e-nfe"),
            (NfeDeExemplo.Xml(cStat: "101"), "nota-nao-autorizada"),
        })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Leitura, tokens.Estoquista, new { arquivo = ArquivoNfe(conteudo) }, HttpStatusCode.BadRequest, codigo);
            await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(ArquivoNfe(conteudo), [(1, sal.Id, 1m, null)]), HttpStatusCode.BadRequest, codigo);
        }

        foreach (var tamanho in new[] { 520 * 1024, 2 * 1024 * 1024 })
        {
            using var grande = await SendAsync(client, HttpMethod.Post, Leitura, tokens.Estoquista, new { arquivo = Convert.ToBase64String(new byte[tamanho]) });
            Assert.Contains(grande.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
        }

        // Every line of the note must be conferred, and at least one must come in.
        foreach (var itens in new (int, Guid?, decimal?, string?)[][] { [], [(1, null, null, null)], [(2, sal.Id, 1m, null)], [(1, sal.Id, null, null)], [(1, sal.Id, 1m, "Caixa")], [(1, Guid.NewGuid(), 1m, null)] })
        {
            await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(ArquivoNfe(xml), itens), HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Empty((await ListaDeComprasAsync(client, tokens.Estoquista)).Compras);
        Assert.Empty(await QueryAsync("SELECT 1 FROM compra_notas", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM compra_nfe_casamentos", r => r.GetInt32(0)));
        Assert.Empty(await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'compra:importar-nfe'", r => r.GetInt32(0)));
    }

    [Fact]
    public async Task Concurrent_imports_of_one_note_buy_once()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var arquivo = ArquivoNfe(NfeDeExemplo.Xml());

        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, Confirmar(arquivo, [(1, sal.Id, 1m, null)]))));

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var r in respostas)
        {
            r.Dispose();
        }

        Assert.Single((await ListaDeComprasAsync(client, tokens.Estoquista)).Compras);
    }

    [Fact]
    public async Task Importing_needs_session_and_permission_and_stays_in_its_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var arquivo = ArquivoNfe(NfeDeExemplo.Xml());
        var pedido = Confirmar(arquivo, [(1, sal.Id, 1m, null)]);
        var semImportar = await PerfilAsync(api, "Sem nota", "fornecedor:ver", "compra:criar", "compra:receber");
        foreach (var (rota, corpo) in new (string, object)[] { (Leitura, new { arquivo }), (Importacao, pedido) })
        {
            using var anonimo = await SendAsync(client, HttpMethod.Post, rota, null, corpo);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var negado = await SendAsync(client, HttpMethod.Post, rota, semImportar, corpo);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        // The other organization sees neither our supplier nor our item, and our import does not block theirs.
        var deles = await LerNotaAsync(client, tokens.DonoB, arquivo);
        Assert.Null(deles.FornecedorId);
        using var nossa = await SendAsync(client, HttpMethod.Post, Importacao, tokens.Estoquista, pedido);
        Assert.Equal(HttpStatusCode.Created, nossa.StatusCode);
        await FornecedorAsync(client, tokens.DonoB, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        Assert.Null((await LerNotaAsync(client, tokens.DonoB, arquivo)).JaImportadaNaCompra);
        await AssertErrorAsync(client, HttpMethod.Post, Importacao, tokens.DonoB, pedido, HttpStatusCode.BadRequest, "invalido");
    }

    [Fact]
    public async Task Importing_alone_does_not_allow_buying()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        await FornecedorAsync(client, tokens.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var soImporta = await PerfilAsync(api, "So nota", "compra:importar-nfe");

        using var semCriar = await SendAsync(client, HttpMethod.Post, Importacao, soImporta, Confirmar(ArquivoNfe(NfeDeExemplo.Xml()), [(1, sal.Id, 1m, null)]));

        Assert.Equal(HttpStatusCode.Forbidden, semCriar.StatusCode);
        Assert.Empty(await QueryAsync("SELECT 1 FROM compra_notas", r => r.GetInt32(0)));
    }

    private static string ArquivoNfe(string xml) => Convert.ToBase64String(NfeDeExemplo.Bytes(xml));

    private static object Confirmar(string arquivo, (int Linha, Guid? InsumoId, decimal? Quantidade, string? Medida)[] itens, Guid? compraId = null, string? tipo = null, string? venceEm = null) =>
        new { arquivo, chave = Guid.NewGuid(), compraId, tipo, venceEm, itens = itens.Select(i => new { linha = i.Linha, insumoId = i.InsumoId, quantidade = i.Quantidade, medida = i.Medida }).ToArray() };

    private static async Task<NotaNaTela> LerNotaAsync(HttpClient client, string token, string arquivo)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Leitura, token, new { arquivo });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NotaNaTela>())!;
    }

    private sealed record ItemNaNota(int Linha, string Codigo, string Descricao, string Unidade, decimal Quantidade, long ValorCentavos, Guid? InsumoId, decimal? QuantidadeSugerida, string? Medida, string? CasadoPor, bool Ignorado);

    private sealed record PendenteNaTela(Guid Id, long Numero);

    private sealed record NotaNaTela(long Numero, string Cnpj, string Emitente, long TotalCentavos, string? VenceEm, Guid? FornecedorId, long? JaImportadaNaCompra, List<ItemNaNota> Itens, List<PendenteNaTela> Pendentes);
}
