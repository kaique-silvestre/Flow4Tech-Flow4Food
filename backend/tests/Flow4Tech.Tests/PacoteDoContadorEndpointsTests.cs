using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0316: the monthly accountant package through the real authenticated routes and the real job against PostgreSQL and the cold layer on disk.</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Pacotes = "/financeiro/pacotes-contador";

    private sealed record PcPacote(Guid Id, string Mes, List<Guid> Unidades, string Estado, DateTimeOffset? ExpiraEm, long? TamanhoBytes, string? Sha256, int? Arquivos);

    private sealed record PcLista(List<PcPacote> Pacotes);

    private sealed record PcCmv(long ReceitaCentavos, long? CustoCentavos);

    private static long Centavos(string texto) => long.Parse(texto.Replace(",", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);

    private static async Task<Dictionary<string, byte[]>> AbrirZipAsync(byte[] bytes)
    {
        await using var zip = new ZipArchive(new MemoryStream(bytes));
        var arquivos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entrada in zip.Entries)
        {
            await using var fluxo = await entrada.OpenAsync();
            using var copia = new MemoryStream();
            await fluxo.CopyToAsync(copia);
            arquivos[entrada.FullName] = copia.ToArray();
        }

        return arquivos;
    }

    private static List<string[]> LinhasDoCsv(Dictionary<string, byte[]> zip, string nome)
    {
        var texto = new UTF8Encoding(false).GetString(zip[nome]);
        Assert.StartsWith("\uFEFF", texto, StringComparison.Ordinal);
        return [.. texto[1..].Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(';'))];
    }

    private static async Task<PcPacote> PedirPacoteAsync(HttpClient client, string token, string mes, Guid[]? unidades = null)
    {
        using var r = await SendAsync(client, HttpMethod.Post, Pacotes, token, new { mes, unidadeIds = unidades });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<PcPacote>())!;
    }

    private static Task ProcessarPacotesAsync(Api api) => api.Services.GetRequiredService<GestaoDoPacoteDoContador>().ProcessarAsync(new OrganizationContext(OrgA, UnitA));

    private static async Task<byte[]> BaixarPacoteAsync(HttpClient client, string token, Guid id)
    {
        using var r = await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{id:D}/arquivo", token);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/zip", r.Content.Headers.ContentType!.MediaType);
        return await r.Content.ReadAsByteArrayAsync();
    }

    [Fact]
    public async Task R10_PacoteDoContador_The_package_of_a_known_month_lists_its_files_and_every_total_equals_the_reports_with_the_index_hashes_and_the_original_XML()
    {
        await using var api = new Api(_appConnection, "1", frio: true);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, _, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        _ = await DreVendaAsync(client, t.Dono, pizza, "Mesa 1");
        await AguardarAsync(async () => (await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.Plano.ReceitaBrutaCentavos == 6600);
        var hoje = DateOnly.Parse((await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        var mes = new DateOnly(hoje.Year, hoje.Month, 1);

        // A paid bill with an accent and a comma-worthy value, an open one, an operator receivable, and an imported purchase note.
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var paga = Assert.Single(await CriarContaAsync(client, t.Dono, new { descricao = "Aluguel do salão", categoriaId = aluguel, valorCentavos = 200_005, venceEm = Futuro }));
        using (var pagou = await PagarAsync(client, t.Dono, paga.Id, paga.ValorCentavos, pagoEm: hoje))
        {
            Assert.Equal(HttpStatusCode.OK, pagou.StatusCode);
        }

        _ = await UmaContaAsync(client, t.Dono, 4_000, hoje, "Conta aberta do mês");
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(
            tx,
            """
            INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, operadora, metodo_nome, bruto_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos, prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em)
            VALUES (@i, @o, @u, 'repasse', 'Stone', 'Crédito', 3000, 500, 0, 150, 2850, 0, false, @p, 'aberta', now(), now())
            """,
            ("i", Guid.CreateVersion7()), ("o", OrgA), ("u", UnitA), ("p", hoje)));
        var farinha = await CreateAsync(client, t.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g", embalagens = new[] { new { nome = "Saco", quantidade = 25m, medida = "kg" } } });
        _ = await FornecedorAsync(client, t.Estoquista, new { nome = "Exemplo", cnpj = NfeDeExemplo.Cnpj });
        var xml = ArquivoNfe(NfeDeExemplo.Xml(itens: [new("F-1", "FARINHA DE TRIGO 25KG", "SC", 2, 180m)]));
        using (var importada = await SendAsync(client, HttpMethod.Post, Importacao, t.Estoquista, Confirmar(xml, [(1, farinha.Id, 2m, "Saco")])))
        {
            Assert.Equal(HttpStatusCode.Created, importada.StatusCode);
        }

        // The purchase becomes a bill through the outbox: wait for it, or the package may be made before it exists.
        await AguardarAsync(async () => await ContarLinhasAsync("contas_pagar WHERE descricao = 'Compra #1'") == 1);

        var mesTexto = DiaTexto(mes);
        var pedido = await PedirPacoteAsync(client, t.Dono, mesTexto);
        Assert.Equal("pendente", pedido.Estado);
        Assert.Equal(pedido.Id, (await PedirPacoteAsync(client, t.Dono, mesTexto)).Id);
        using (var cedo = await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}/arquivo", t.Dono))
        {
            Assert.Equal(HttpStatusCode.Conflict, cedo.StatusCode);
        }

        await ProcessarPacotesAsync(api);
        var pronto = await RcmAsync<PcPacote>(client, t.Dono, $"{Pacotes}/{pedido.Id:D}");
        Assert.Equal("pronto", pronto.Estado);
        Assert.True(pronto.ExpiraEm > DateTimeOffset.UtcNow.AddDays(6));
        Assert.Equal([pedido.Id], (await RcmAsync<PcLista>(client, t.Dono, Pacotes)).Pacotes.Select(p => p.Id));

        Assert.Equal(1, await ContarLinhasAsync($"avisos WHERE tipo = 'pacote-contador-pronto' AND link = '/financeiro?pacote={pedido.Id:D}'"));

        var bytes = await BaixarPacoteAsync(client, t.Dono, pedido.Id);
        Assert.Equal(pronto.TamanhoBytes, bytes.Length);
        Assert.Equal(pronto.Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var zip = await AbrirZipAsync(bytes);
        var nomes = zip.Keys.Order(StringComparer.Ordinal).ToList();
        Assert.Equal(nomes.Count, pronto.Arquivos);
        var nota = Assert.Single(nomes, n => n.StartsWith("notas-de-compra/", StringComparison.Ordinal));
        Assert.Equal(
            ["INDICE.csv", "LEIAME.txt", "cmv.csv", "contas-a-pagar-abertas.csv", "contas-a-receber-abertas.csv", "contas-pagas.csv", "dre.csv", "extratos-das-contas.csv", nota, "recebimentos-e-repasses.csv", "vendas-por-dia-e-metodo.csv"],
            nomes);

        // The index: every file but itself, with its size and SHA-256; the note is the original XML byte for byte.
        var indice = LinhasDoCsv(zip, "INDICE.csv");
        Assert.Equal(nomes.Count - 1, indice.Count - 1);
        foreach (var linha in indice.Skip(1))
        {
            Assert.Equal((zip[linha[0]].Length.ToString(CultureInfo.InvariantCulture), Convert.ToHexStringLower(SHA256.HashData(zip[linha[0]]))), (linha[1], linha[2]));
        }

        Assert.Equal(Convert.FromBase64String(xml), zip[nota]);

        // Totals equal the reports of the same period.
        var dre = (await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?de={mesTexto}&ate={DiaTexto(new DateOnly(mes.Year, mes.Month, DateTime.DaysInMonth(mes.Year, mes.Month)))}")).Atual.Plano;
        var dreCsv = LinhasDoCsv(zip, "dre.csv").ToDictionary(l => l[0], l => l[1]);
        Assert.Equal(("caixa", "competencia"), (dreCsv["Regime das despesas"], dreCsv["Regime da receita e do CMV"]));
        Assert.Equal((dre.ReceitaBrutaCentavos, dre.DespesasCentavos, dre.ResultadoCentavos), (Centavos(dreCsv["Receita bruta"]), Centavos(dreCsv["(-) Total de despesas"]), Centavos(dreCsv["Resultado"])));
        var pagas = LinhasDoCsv(zip, "contas-pagas.csv").Skip(1).ToList();
        Assert.Equal(dre.DespesasCentavos, pagas.Sum(l => Centavos(l[5])));
        Assert.Contains(pagas, l => l[2] == "Aluguel do salão" && l[5] == "2000,05");
        var vendas = await RcmAsync<DshVendas>(client, t.Dono, $"/relatorios/vendas-do-dia?dia={DiaTexto(hoje)}");
        Assert.Equal(vendas.Totais.LiquidoCentavos, LinhasDoCsv(zip, "vendas-por-dia-e-metodo.csv").Skip(1).Sum(l => Centavos(l[7])));
        Assert.Equal(["Compra #1", "Conta aberta do mês"], LinhasDoCsv(zip, "contas-a-pagar-abertas.csv").Skip(1).Select(l => l[2]).Order(StringComparer.Ordinal));
        var repasse = Assert.Single(LinhasDoCsv(zip, "recebimentos-e-repasses.csv").Skip(1));
        Assert.Equal(("Stone", "Crédito", "30,00", "1,50", "28,50"), (repasse[3], repasse[4], repasse[6], repasse[7], repasse[8]));
        var aReceber = Assert.Single(LinhasDoCsv(zip, "contas-a-receber-abertas.csv").Skip(1));
        Assert.Equal(("Stone", "30,00", "1,50", "28,50"), (aReceber[3], aReceber[5], aReceber[6], aReceber[7]));
        var aPagar = Assert.Single(LinhasDoCsv(zip, "contas-a-pagar-abertas.csv"), l => l[2] == "Conta aberta do mês");
        Assert.Equal(("40,00", "40,00"), (aPagar[5], aPagar[7]));
        var periodo = $"?de={mesTexto}&ate={DiaTexto(new DateOnly(mes.Year, mes.Month, DateTime.DaysInMonth(mes.Year, mes.Month)))}";
        var cmv = await RcmAsync<PcCmv>(client, t.Dono, $"/relatorios/cmv-por-produto{periodo}");
        var cmvCsv = LinhasDoCsv(zip, "cmv.csv").Skip(1).ToList();
        Assert.Equal((cmv.ReceitaCentavos, cmv.CustoCentavos), (cmvCsv.Sum(l => Centavos(l[3])), (long?)cmvCsv.Sum(l => Centavos(l[4]))));
        var extratos = LinhasDoCsv(zip, "extratos-das-contas.csv").Skip(1).ToList();
        var contasFinanceiras = await ContasFinanceirasAsync(client, t.Dono, "?incluirInativas=true");
        Assert.Equal(contasFinanceiras.Select(c => c.Nome).Order(StringComparer.Ordinal), extratos.Select(l => l[0]).Distinct().Order(StringComparer.Ordinal));
        var movimentos = 0;
        foreach (var conta in contasFinanceiras)
        {
            var extrato = await ExtratoFinanceiroAsync(client, t.Dono, conta.Id, periodo);
            var linhas = extratos.Where(l => l[0] == conta.Nome).ToList();
            Assert.Equal(("saldo-anterior", extrato.SaldoAnteriorCentavos), (linhas[0][4], Centavos(linhas[0][7])));
            Assert.Equal(extrato.Linhas.Select(l => (l.Lancamento.ValorCentavos, l.SaldoAposCentavos)), linhas.Skip(1).Select(l => (Centavos(l[6]), Centavos(l[7]))));
            movimentos += extrato.Linhas.Count;
        }

        Assert.True(movimentos > 0);
        Assert.Contains("Descrição", LinhasDoCsv(zip, "contas-pagas.csv")[0]);
        Assert.Contains("Período", new UTF8Encoding(false).GetString(zip["LEIAME.txt"]), StringComparison.Ordinal);

        // The download is on the trail (once), the request too; nobody else, another organization, or someone without the permission gets it.
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'financeiro:exportar'"));
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'financeiro:pacote-solicitar'"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}/arquivo", t.DonoB)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}", t.DonoB)).StatusCode);
        var outro = await TokenDeAsync(api, Garcom, "Outro com exportar", Permite("financeiro:exportar"), Permite("financeiro:ver-dre"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}/arquivo", outro)).StatusCode);
        var semExportar = await TokenDeAsync(api, SemCusto, "Sem exportar", Permite("financeiro:ver-dre"));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, Pacotes, semExportar, new { mes = mesTexto })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}/arquivo", semExportar)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{pedido.Id:D}/arquivo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, Pacotes, t.Dono, new { mes = DiaTexto(mes.AddMonths(2)) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, Pacotes, t.Dono, new { mes = DiaTexto(mes.AddDays(1)) })).StatusCode);
        Assert.Equal(1, await ContarLinhasAsync("auditoria_registros WHERE acao = 'financeiro:exportar'"));
    }

    [Fact]
    public async Task Choosing_units_limits_the_content_and_the_link_expires()
    {
        await using var api = new Api(_appConnection, "1", frio: true);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var filial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA)));
        var hoje = DateOnly.Parse((await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        var mes = DiaTexto(new DateOnly(hoje.Year, hoje.Month, 1));
        var conta = await UmaContaAsync(client, t.Dono, 10_001, descricao: "Contador");
        using (var rateio = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{conta.Id:D}/rateio", t.Dono, new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 6_000 }, new { unidadeDoRateioId = filial, percentualBp = 4_000 } } }))
        {
            Assert.Equal(HttpStatusCode.OK, rateio.StatusCode);
        }

        using (var paga = await PagarAsync(client, t.Dono, conta.Id, 10_001, pagoEm: hoje))
        {
            Assert.Equal(HttpStatusCode.OK, paga.StatusCode);
        }

        var soA = await PedirPacoteAsync(client, t.Dono, mes);
        var ambas = await PedirPacoteAsync(client, t.Dono, mes, [UnitA, filial]);
        Assert.NotEqual(soA.Id, ambas.Id);
        await ProcessarPacotesAsync(api);
        var zipA = await AbrirZipAsync(await BaixarPacoteAsync(client, t.Dono, soA.Id));
        var zipAmbas = await AbrirZipAsync(await BaixarPacoteAsync(client, t.Dono, ambas.Id));
        Assert.Equal(6_001L, LinhasDoCsv(zipA, "contas-pagas.csv").Skip(1).Sum(l => Centavos(l[5])));
        Assert.Equal(10_001L, LinhasDoCsv(zipAmbas, "contas-pagas.csv").Skip(1).Sum(l => Centavos(l[5])));
        Assert.Equal(["Centro", "Filial"], LinhasDoCsv(zipAmbas, "contas-pagas.csv").Skip(1).Select(l => l[0]).Distinct().Order());
        Assert.Equal(["Centro"], LinhasDoCsv(zipA, "contas-pagas.csv").Skip(1).Select(l => l[0]).Distinct());
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do DRE", Permite("financeiro:exportar"), Permite("financeiro:ver-dre"));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Post, Pacotes, leitor, new { mes, unidadeIds = new[] { UnitA, filial } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Post, Pacotes, t.Dono, new { mes, unidadeIds = new[] { Guid.CreateVersion7() } })).StatusCode);

        // Without relatorio:ver-custos the package comes without the CMV file, and says so.
        // A ready package does not hold the next request back: the books may have changed since.
        Assert.NotEqual(soA.Id, (await PedirPacoteAsync(client, t.Dono, mes)).Id);

        var semCusto = await PedirPacoteAsync(client, leitor, mes);
        await ProcessarPacotesAsync(api);
        var zipSemCusto = await AbrirZipAsync(await BaixarPacoteAsync(client, leitor, semCusto.Id));
        Assert.DoesNotContain("cmv.csv", zipSemCusto.Keys);
        Assert.Contains("sem cmv.csv", Encoding.UTF8.GetString(zipSemCusto["LEIAME.txt"]), StringComparison.Ordinal);

        // The link expires: past its validity the download is refused (410) and the round removes the file.
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE pacotes_contador SET expira_em = now() - interval '1 hour' WHERE id = @i", ("i", soA.Id)));
        using (var expirado = await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{soA.Id:D}/arquivo", t.Dono))
        {
            Assert.Equal(HttpStatusCode.Gone, expirado.StatusCode);
        }

        await ProcessarPacotesAsync(api);
        Assert.Equal("expirado", (await RcmAsync<PcPacote>(client, t.Dono, $"{Pacotes}/{soA.Id:D}")).Estado);
        Assert.Equal(HttpStatusCode.Gone, (await SendAsync(client, HttpMethod.Get, $"{Pacotes}/{soA.Id:D}/arquivo", t.Dono)).StatusCode);
        Assert.Equal(3, await ContarLinhasAsync("auditoria_registros WHERE acao = 'financeiro:exportar'"));
    }

    [Fact]
    public async Task Two_instances_preparing_the_same_request_leave_one_valid_file_and_one_notice()
    {
        await using var api = new Api(_appConnection, "1", frio: true);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var hoje = DateOnly.Parse((await RcmAsync<DreCompleto>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        var pedido = await PedirPacoteAsync(client, t.Dono, DiaTexto(new DateOnly(hoje.Year, hoje.Month, 1)));

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => ProcessarPacotesAsync(api))));

        var pronto = await RcmAsync<PcPacote>(client, t.Dono, $"{Pacotes}/{pedido.Id:D}");
        Assert.Equal("pronto", pronto.Estado);
        Assert.Equal(pronto.Sha256, Convert.ToHexStringLower(SHA256.HashData(await BaixarPacoteAsync(client, t.Dono, pedido.Id))));
        Assert.Equal(1, await ContarLinhasAsync("avisos WHERE tipo = 'pacote-contador-pronto'"));
    }
}
