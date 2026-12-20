using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0236: the daily summary through the real authenticated route (real PostgreSQL, RLS, real sessions, the real outbox worker). The owner holds every permission; the reader only the summary and the sales.
/// A closed day is made by moving the sale of today one day back in the read model (as the DRE tests do), because the job only summarizes a day that already ended.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string Resumo = "/relatorios/resumo-do-dia";

    private sealed record ResumoComparativo(long LiquidoCentavos, int Comandas, long? TicketMedioCentavos, long? VariacaoDoLiquidoPontosBase);

    private sealed record ResumoVendas(long LiquidoCentavos, int Comandas, long? TicketMedioCentavos, ResumoComparativo SemanaAnterior, ResumoComparativo MediaDeQuatroSemanas);

    private sealed record ResumoForma(string Metodo, long LiquidoCentavos, int Pagamentos);

    private sealed record ResumoCmv(long CustoCentavos, bool CustoCompleto, long? CmvPontosBase);

    private sealed record ResumoCaixa(int Turnos);

    private sealed record ResumoDia(string Dia, ResumoVendas? Vendas, List<ResumoForma>? FormasDePagamento, ResumoCmv? Cmv, ResumoCaixa? Caixa);


    private sealed record ResumoLido(List<string> Dias, ResumoDia? Resumo);

    private sealed record ResumoOrigem(string Origem, int DiasImportados, bool IncluiLegado, bool Completo, string? Motivo);

    private sealed record ResumoComOrigem(ResumoOrigem Origem);

    private sealed record ResumoDestinatario(Guid ContaId, string? Nome, List<string> Secoes, bool PorEmail);

    private sealed record ResumoDestinatarios(List<string> Secoes, List<ResumoDestinatario> Destinatarios);

    private static readonly string[] TodasAsSecoes = ["vendas", "formas-de-pagamento", "cmv", "caixa", "estoque-critico"];

    private static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<HttpResponseMessage> DefinirDestinatarioAsync(HttpClient client, string token, Guid conta, string[] secoes, bool porEmail) =>
        await SendAsync(client, HttpMethod.Put, $"{Resumo}/destinatarios/{conta:D}", token, new { secoes, porEmail });

    private static OrganizationContext UnidadeA => new(OrgA, UnitA);

    private static readonly string[] SoVendas = ["vendas"];

    private async Task<long> ResumoContarAsync(string tabelaEFiltro) => (await QueryAsync($"SELECT count(*) FROM {tabelaEFiltro}", r => r.GetInt64(0))).Single();

    /// <summary>A sale of 6600 (cost 1000) made today and moved to yesterday in the read model; returns yesterday, the day the summary is about.</summary>
    private async Task<DateOnly> VendaDeOntemAsync(HttpClient client, string dono, bool semanasAnteriores)
    {
        var (pizza, _, _) = await CardapioAsync(client, dono);
        var queijo = await InsumoComSaldoAsync(client, dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", dono, new { fundoCentavos = 0 });
        _ = await DreVendaAsync(client, dono, pizza, "Mesa 1");
        await AguardarAsync(async () => (await RcmAsync<DreLido>(client, dono, Dre)).Atual.ReceitaBrutaCentavos == 6600 && (await QueryAsync("SELECT count(*) FROM relatorio_vendas_dia", r => r.GetInt64(0))).Single() > 0);
        var hoje = DateOnly.Parse((await RcmAsync<DreLido>(client, dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "UPDATE relatorio_comandas SET dia = dia - 1");
            await Exec(tx, "UPDATE relatorio_vendas_dia SET dia = dia - 1");
            await Exec(tx, "UPDATE relatorio_itens_vendidos SET dia = dia - 1");
            if (semanasAnteriores)
            {
                // The same weekday one and two weeks before had 3300 and 1100 (the other two weeks had nothing): the average of four weeks is 1100.
                foreach (var (semanas, centavos) in new[] { (1, 3300L), (2, 1100L) })
                {
                    await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos) VALUES (@o, @u, @d, @p, 'dinheiro', 1, @c)", ("o", OrgA), ("u", UnitA), ("d", hoje.AddDays(-1 - (7 * semanas))), ("p", DonoA), ("c", centavos));
                }
            }
        });
        return hoje.AddDays(-1);
    }

    [Fact]
    public async Task The_summary_is_generated_once_per_unit_and_day_compared_and_delivered_by_e_mail_only_to_who_may_read_it()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var ontem = await VendaDeOntemAsync(client, t.Dono, semanasAnteriores: true);
        var gerador = api.Services.GetRequiredService<GeradorDoResumoDoDia>();
        var correio = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>();

        // The owner picks themselves (e-mail) and the stock keeper (e-mail), who does not hold the permission of the summary.
        using (var propria = await DefinirDestinatarioAsync(client, t.Dono, DonoA, TodasAsSecoes, true))
        {
            Assert.Equal(HttpStatusCode.OK, propria.StatusCode);
        }

        using (var semPermissao = await DefinirDestinatarioAsync(client, t.Dono, Estoquista, TodasAsSecoes, true))
        {
            Assert.Equal(HttpStatusCode.OK, semPermissao.StatusCode);
        }

        // The round finds the unit (registered by the sale), generates yesterday's summary; the same round again and a direct request write nothing more.
        await gerador.RodarAsync();
        await gerador.RodarAsync();
        Assert.False(await gerador.GerarAsync(UnidadeA, ontem));
        Assert.Equal(1L, await ResumoContarAsync($"resumos_do_dia WHERE dia = '{Dia(ontem)}'"));
        Assert.Equal(1L, await ResumoContarAsync("resumo_do_dia_envios"));
        var mensagem = Assert.Single(correio.Enviadas);
        Assert.Equal("dono@a.test", mensagem.Para);
        Assert.Contains("R$ 66,00", mensagem.Texto, StringComparison.Ordinal);
        Assert.Contains("CMV", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Dono", mensagem.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Mesa 1", mensagem.Texto, StringComparison.Ordinal);

        // The central: the figures, the comparison with last week (+100%) and with the four-week average (1100 -> +500%), the frozen cost.
        var lido = await RcmAsync<ResumoLido>(client, t.Dono, Resumo);
        Assert.Equal([Dia(ontem)], lido.Dias);
        var resumo = lido.Resumo!;
        Assert.Equal((6600L, 1, (long?)6600L), (resumo.Vendas!.LiquidoCentavos, resumo.Vendas.Comandas, resumo.Vendas.TicketMedioCentavos));
        Assert.Equal((3300L, (long?)10000L), (resumo.Vendas.SemanaAnterior.LiquidoCentavos, resumo.Vendas.SemanaAnterior.VariacaoDoLiquidoPontosBase));
        Assert.Equal((1100L, (long?)50000L), (resumo.Vendas.MediaDeQuatroSemanas.LiquidoCentavos, resumo.Vendas.MediaDeQuatroSemanas.VariacaoDoLiquidoPontosBase));
        Assert.Equal(("dinheiro", 6600L), (Assert.Single(resumo.FormasDePagamento!).Metodo, resumo.FormasDePagamento![0].LiquidoCentavos));
        Assert.Equal((1000L, true), (resumo.Cmv!.CustoCentavos, resumo.Cmv.CustoCompleto));
        Assert.Equal(0, resumo.Caixa!.Turnos);

        // A day without a summary is not found; the day asked is returned.
        using (var ausente = await SendAsync(client, HttpMethod.Get, $"{Resumo}?dia={Dia(ontem.AddDays(-30))}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.NotFound, ausente.StatusCode);
        }

        Assert.Equal(Dia(ontem), (await RcmAsync<ResumoLido>(client, t.Dono, $"{Resumo}?dia={Dia(ontem)}")).Resumo!.Dia);
    }

    [Fact]
    public async Task The_summary_declares_its_origin_when_an_imported_day_of_the_old_system_falls_in_its_comparisons()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var ontem = await VendaDeOntemAsync(client, t.Dono, semanasAnteriores: false);
        Assert.True(await api.Services.GetRequiredService<GeradorDoResumoDoDia>().GerarAsync(UnidadeA, ontem));

        // Nothing imported: the numbers are the whole story and the answer says so.
        var limpa = (await RcmAsync<ResumoComOrigem>(client, t.Dono, Resumo)).Origem;
        Assert.Equal(("novo", 0, false, true, (string?)null), (limpa.Origem, limpa.DiasImportados, limpa.IncluiLegado, limpa.Completo, limpa.Motivo));

        // The same weekday a week before was imported from the old system: the comparison would read it as no sales, so the summary declares itself incomplete.
        await AsOwnerAsync(OrgA, UnitA, async tx => await Exec(tx, "INSERT INTO relatorio_legado_dias (organizacao_id, unidade_id, dia, total_centavos, comandas, importado_por, importado_em) VALUES (@o, @u, @d, 5000, 4, @p, now())", ("o", OrgA), ("u", UnitA), ("d", ontem.AddDays(-7)), ("p", DonoA)));
        var origem = (await RcmAsync<ResumoComOrigem>(client, t.Dono, Resumo)).Origem;
        Assert.Equal((false, 1, "legado-sem-dados"), (origem.Completo, origem.DiasImportados, origem.Motivo));
    }

    [Fact]
    public async Task The_reader_gets_only_the_sections_chosen_and_permitted_and_no_cost_without_the_cost_permission()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var ontem = await VendaDeOntemAsync(client, t.Dono, semanasAnteriores: false);
        Assert.True(await api.Services.GetRequiredService<GeradorDoResumoDoDia>().GerarAsync(UnidadeA, ontem));

        // Summary and sales, nothing else: no cost word in the body, no cash, no stock.
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do resumo", Permite("relatorio:ver-resumo-do-dia"), Permite("relatorio:ver-vendas"));
        var corpo = await TextoAsync(client, leitor, Resumo);
        foreach (var palavra in (string[])["cmv", "custo", "lucro", "margem", "caixa", "estoque"])
        {
            Assert.DoesNotContain(palavra, corpo, StringComparison.OrdinalIgnoreCase);
        }

        var visto = (await RcmAsync<ResumoLido>(client, leitor, Resumo)).Resumo!;
        Assert.Equal(6600L, visto.Vendas!.LiquidoCentavos);
        Assert.NotNull(visto.FormasDePagamento);
        Assert.Null(visto.Cmv);

        // The owner chooses only the sales for themselves: the other sections leave their answer.
        using (var escolha = await DefinirDestinatarioAsync(client, t.Dono, DonoA, ["vendas"], false))
        {
            Assert.Equal(HttpStatusCode.OK, escolha.StatusCode);
        }

        var enxuto = (await RcmAsync<ResumoLido>(client, t.Dono, Resumo)).Resumo!;
        Assert.NotNull(enxuto.Vendas);
        Assert.Null(enxuto.FormasDePagamento);
        Assert.Null(enxuto.Cmv);
        Assert.Null(enxuto.Caixa);

        // Denied: without the permission (even with sales), with a profile that has none, and without a session; the recipient routes are the owner's.
        foreach (var token in (string[])[t.Garcom, t.Estoquista])
        {
            using var negado = await SendAsync(client, HttpMethod.Get, Resumo, token);
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            Assert.Empty(await negado.Content.ReadAsStringAsync());
        }

        using (var anonimo = await SendAsync(client, HttpMethod.Get, Resumo, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        }

        foreach (var (metodo, caminho) in new[] { (HttpMethod.Get, "/destinatarios"), (HttpMethod.Put, $"/destinatarios/{DonoA:D}"), (HttpMethod.Delete, $"/destinatarios/{DonoA:D}") })
        {
            using var negado = await SendAsync(client, metodo, Resumo + caminho, leitor, new { secoes = SoVendas, porEmail = true });
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        // Another organization sees no summary of this one, and cannot name this one's accounts as recipients.
        var outra = await RcmAsync<ResumoLido>(client, t.DonoB, Resumo);
        Assert.Empty(outra.Dias);
        Assert.Null(outra.Resumo);
        using (var alheia = await DefinirDestinatarioAsync(client, t.DonoB, DonoA, ["vendas"], true))
        {
            Assert.Equal(HttpStatusCode.NotFound, alheia.StatusCode);
        }
    }

    [Fact]
    public async Task Recipients_are_validated_audited_and_removed_and_a_quiet_day_is_stored_without_e_mail()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);

        using (var invalida = await DefinirDestinatarioAsync(client, t.Dono, DonoA, ["vendas", "inexistente"], true))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        using (var desconhecida = await DefinirDestinatarioAsync(client, t.Dono, Guid.NewGuid(), ["vendas"], true))
        {
            Assert.Equal(HttpStatusCode.NotFound, desconhecida.StatusCode);
        }

        using (var definida = await DefinirDestinatarioAsync(client, t.Dono, DonoA, ["caixa", "vendas", "vendas"], true))
        {
            Assert.Equal(HttpStatusCode.OK, definida.StatusCode);
        }

        var lista = await RcmAsync<ResumoDestinatarios>(client, t.Dono, $"{Resumo}/destinatarios");
        Assert.Equal(TodasAsSecoes, lista.Secoes);
        var dono = Assert.Single(lista.Destinatarios);
        Assert.Equal((DonoA, "Dono", true), (dono.ContaId, dono.Nome, dono.PorEmail));
        Assert.Equal(["vendas", "caixa"], dono.Secoes);

        // A quiet day (no sale) is stored once even when two jobs race, and sends no e-mail.
        var gerador = api.Services.GetRequiredService<GeradorDoResumoDoDia>();
        var hoje = DateOnly.Parse((await RcmAsync<DreLido>(client, t.Dono, Dre)).Atual.De, CultureInfo.InvariantCulture);
        var dia = hoje.AddDays(-3);
        var resultados = await Task.WhenAll(gerador.GerarAsync(UnidadeA, dia), gerador.GerarAsync(UnidadeA, dia));
        Assert.Single(resultados, true);
        Assert.Equal(1L, await ResumoContarAsync($"resumos_do_dia WHERE dia = '{Dia(dia)}'"));
        Assert.Equal(0L, await ResumoContarAsync("resumo_do_dia_envios"));
        Assert.False(await gerador.GerarAsync(UnidadeA, hoje), "a day that has not ended is not summarized");

        using (var removida = await SendAsync(client, HttpMethod.Delete, $"{Resumo}/destinatarios/{DonoA:D}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.NoContent, removida.StatusCode);
        }

        using (var repetida = await SendAsync(client, HttpMethod.Delete, $"{Resumo}/destinatarios/{DonoA:D}", t.Dono))
        {
            Assert.Equal(HttpStatusCode.NotFound, repetida.StatusCode);
        }

        Assert.Equal(1L, await ResumoContarAsync("auditoria_registros WHERE acao = 'relatorio:resumo-destinatario-definir'"));
        Assert.Equal(1L, await ResumoContarAsync("auditoria_registros WHERE acao = 'relatorio:resumo-destinatario-remover'"));
    }

    [Fact]
    public async Task Overlapping_runners_generate_one_summary_and_send_one_e_mail()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var ontem = await VendaDeOntemAsync(client, t.Dono, semanasAnteriores: false);
        var gerador = api.Services.GetRequiredService<GeradorDoResumoDoDia>();
        var correio = api.Services.GetRequiredService<EnviadorDeEmailDeDesenvolvimento>();
        using (var propria = await DefinirDestinatarioAsync(client, t.Dono, DonoA, TodasAsSecoes, true))
        {
            Assert.Equal(HttpStatusCode.OK, propria.StatusCode);
        }

        var geradas = await Task.WhenAll(gerador.GerarAsync(UnidadeA, ontem), gerador.GerarAsync(UnidadeA, ontem), gerador.GerarAsync(UnidadeA, ontem));
        Assert.Single(geradas, true);
        Assert.Equal(1L, await ResumoContarAsync($"resumos_do_dia WHERE dia = '{Dia(ontem)}'"));
        Assert.Equal(1L, await ResumoContarAsync("resumo_do_dia_envios"));

        await Task.WhenAll(gerador.EntregarPendentesAsync(UnidadeA), gerador.EntregarPendentesAsync(UnidadeA), gerador.EntregarPendentesAsync(UnidadeA));
        Assert.Single(correio.Enviadas);
        Assert.Equal(0L, await ResumoContarAsync("resumo_do_dia_envios WHERE enviado_em IS NULL"));
    }
}
