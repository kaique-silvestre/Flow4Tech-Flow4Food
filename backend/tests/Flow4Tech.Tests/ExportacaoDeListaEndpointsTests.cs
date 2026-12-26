using System.Net;
using Flow4Tech.Kernel.Importacao;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Cardapio.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>F4-0314: the generic list export through the real authenticated route against PostgreSQL (same fixture as the bills payable).</summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Exportar = "/exportacoes?lista=contas-a-pagar";

    [Fact]
    public async Task A_list_is_exported_as_CSV_and_Excel_with_the_screen_filters_audited_and_needs_both_permissions()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = (await SeedAsync(api)).Dono;
        await UmaContaAsync(client, dono, 4_000, Passado, "Atrasada de verdade");
        await UmaContaAsync(client, dono, 9_000, Futuro, "=cmd|' /C calc'!A0");
        var soExporta = await TokenDeAsync(api, Estoquista, "So exporta", Permite("exportacao:executar"));
        var soVe = await TokenDeAsync(api, SemCusto, "So ve", Permite("conta-pagar:ver"));
        var exportaEVe = await TokenDeAsync(api, Garcom, "Exporta e ve", Permite("exportacao:executar"), Permite("conta-pagar:ver"));

        using (var csv = await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv&situacao=atrasada", exportaEVe))
        {
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            var bytes = await csv.Content.ReadAsByteArrayAsync();
            Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
            var linhas = System.Text.Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, linhas.Length);
            Assert.Equal("Atrasada de verdade;avulsa;1/1;2020-01-15;40;0;atrasada", linhas[1]);
        }

        using (var xlsx = await SendAsync(client, HttpMethod.Get, Exportar + "&formato=xlsx", exportaEVe))
        {
            Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
            var leitura = new LeitorDePlanilha().Ler(FormatoDePlanilha.Xlsx, await xlsx.Content.ReadAsByteArrayAsync());
            Assert.Equal(ErroDeLeitura.Nenhum, leitura.Erro);
            Assert.Equal(3, leitura.Linhas.Count);
            Assert.Contains(leitura.Linhas, l => l.Celulas[0] == "'=cmd|' /C calc'!A0");
        }

        // Both permissions are needed (the list's own and the export one), the formats and filters are validated, and a denied or invalid call leaves nothing on the trail.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv", soExporta)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv", soVe)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=pdf", exportaEVe)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, "/exportacoes?lista=nao-existe&formato=csv", exportaEVe)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv&situacao=lixo", exportaEVe)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv", null)).StatusCode);
        Assert.Equal(2, await ContarLinhasAsync("auditoria_registros WHERE acao = 'exportacao:executar'"));
    }

    [Fact]
    public async Task The_period_and_category_filters_select_the_exported_bills_and_an_unreadable_one_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var dono = (await SeedAsync(api)).Dono;
        await UmaContaAsync(client, dono, 4_000, Passado, "Conta antiga");
        await UmaContaAsync(client, dono, 9_000, Futuro, "Conta futura");
        async Task<List<string>> DescricoesAsync(string filtros)
        {
            using var csv = await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv" + filtros, dono);
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            return [.. (await csv.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(l => l.Split(';')[0])];
        }

        Assert.Equal(["Conta antiga"], await DescricoesAsync($"&ate={Passado:yyyy-MM-dd}"));
        Assert.Equal(["Conta futura"], await DescricoesAsync($"&de={Passado.AddDays(1):yyyy-MM-dd}"));
        Assert.Empty(await DescricoesAsync($"&categoriaId={Guid.NewGuid():D}"));
        foreach (var filtro in new[] { "&de=01/02/2026", "&ate=2026-02-30", "&categoriaId=insumos" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv" + filtro, dono)).StatusCode);
        }
    }

    [Fact]
    public async Task A_volume_above_the_threshold_raises_a_critical_notice_to_the_owner_only_and_a_small_one_does_not()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var p = await PessoasAsync(api);
        await UmaContaAsync(client, p.Editor, 4_000, Passado);
        await UmaContaAsync(client, p.Editor, 5_000, Futuro);
        var exporta = await TokenDeAsync(api, Garcom, "Exporta", Permite("exportacao:executar"), Permite("conta-pagar:ver"));

        using (var pouco = await SendAsync(client, HttpMethod.Get, Exportar + "&formato=csv", exporta))
        {
            Assert.Equal(HttpStatusCode.OK, pouco.StatusCode);
        }

        Assert.Empty((await AvisosDeAsync(client, p.Dono)).Itens);

        api.Services.GetRequiredService<OpcoesDeExportacao>().LimiarDeAviso = 1;
        using (var muito = await SendAsync(client, HttpMethod.Get, Exportar + "&formato=xlsx", exporta))
        {
            Assert.Equal(HttpStatusCode.OK, muito.StatusCode);
        }

        var aviso = Assert.Single((await AvisosDeAsync(client, p.Dono)).Itens);
        Assert.Equal(("exportacao-volume-incomum", "critico", "acao"), (aviso.Tipo, aviso.Gravidade, aviso.Natureza));
        Assert.Empty((await AvisosDeAsync(client, exporta)).Itens);
        Assert.Empty((await AvisosDeAsync(client, p.DonoB)).Itens);
    }
}
