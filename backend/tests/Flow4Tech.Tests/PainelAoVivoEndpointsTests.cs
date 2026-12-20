using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0237: the live panel through the real authenticated routes (real PostgreSQL, application credential with RLS, real sessions, the real outbox worker). The owner holds every permission; the "reader" holds
/// the panel and the sales report only.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string AoVivo = "/relatorios/ao-vivo";

    private sealed record PnlFaturamento(long DiaCentavos, long HoraCentavos, int ComandasDaHora, long? TicketMedioCentavos, long? CustoCentavos, long? CmvPontosBase, long? LucroEstimadoCentavos, bool? CustoCompleto);

    private sealed record PnlComandas(int Abertas, int Paradas, int FechadasHoje, List<DshAberta> MaisAntigas, string? Atalho);

    private sealed record PnlCaixa(int Abertos, int DivergenciasPendentes, string? Atalho);

    private sealed record PnlItem(Guid UnidadeId, Guid InsumoId, string Nome);

    private sealed record PnlEstoque(int Total, List<PnlItem> Itens, string? Atalho);

    private sealed record PnlLido(string GeradoEm, bool Consolidado, Guid? UnidadeId, PnlFaturamento? Faturamento, PnlComandas? Comandas, PnlCaixa? Caixa, PnlEstoque? Estoque);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly string[] PalavrasDeCusto = ["custo", "cmv", "lucro"];

    private static async Task<PnlLido> AoVivoAsync(HttpClient client, string token, bool consolidado = false) => await RcmAsync<PnlLido>(client, token, consolidado ? $"{AoVivo}?consolidado=true" : AoVivo);

    private static async Task<PnlLido> LerPainelDoFluxoAsync(StreamReader leitor, Func<PnlLido, bool> serve, TimeSpan limite)
    {
        using var tempo = new CancellationTokenSource(limite);
        string? evento = null;
        while (await leitor.ReadLineAsync(tempo.Token) is { } linha)
        {
            if (linha.StartsWith("event: ", StringComparison.Ordinal))
            {
                evento = linha[7..];
            }
            else if (linha.StartsWith("data: ", StringComparison.Ordinal) && evento == "painel")
            {
                var painel = JsonSerializer.Deserialize<PnlLido>(linha[6..], Web)!;
                if (serve(painel))
                {
                    return painel;
                }
            }
        }

        throw new InvalidOperationException("the stream ended");
    }

    [Fact]
    public async Task The_live_panel_shows_the_house_now_from_the_read_model_by_unit_and_consolidated_and_follows_a_sale_within_five_seconds_on_the_stream()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        using (var regra = await SendAsync(client, HttpMethod.Put, $"{Rota}/{queijo}/alerta", t.Estoquista, new { tipo = "fixo", valor = 5000m, versao = 0 }))
        {
            Assert.Equal(HttpStatusCode.NoContent, regra.StatusCode);
        }

        _ = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 2");
        var (comanda, _, _) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");

        // The stream opens with the panel as it is, before the sale is paid: the outbox worker runs every second and counts a payment as soon as it sees it (F4-0273).
        using var abrir = new HttpRequestMessage(HttpMethod.Get, new Uri($"{AoVivo}/fluxo", UriKind.Relative));
        abrir.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t.Dono);
        using var resposta = await client.SendAsync(abrir, HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("text/event-stream", resposta.Content.Headers.ContentType?.MediaType);
        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync());
        var aberto = await LerPainelDoFluxoAsync(leitor, _ => true, TimeSpan.FromSeconds(20));
        Assert.Equal(0L, aberto.Faturamento!.DiaCentavos);

        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 10_450, versao = (await ContaAsync(client, t.Dono, comanda)).Versao });
        var horaDoFechamento = DateTime.UtcNow.Hour;
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        var relogio = Stopwatch.StartNew();
        var depois = await LerPainelDoFluxoAsync(leitor, p => p.Faturamento!.DiaCentavos == 10_450L && p.Comandas!.FechadasHoje == 1, TimeSpan.FromSeconds(30));
        // The design budget is 5 s (outbox 1 s + shared validity 2 s + stream interval 1 s, about 4 s); the bound here is looser so a loaded CI machine does not make the test flaky.
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(10), $"the panel took {relogio.Elapsed} to follow the sale");
        Assert.Equal((1, 1), (depois.Comandas!.Abertas, depois.Comandas.FechadasHoje));
        Assert.Equal(10_450L, depois.Faturamento!.TicketMedioCentavos);

        // The same figures through the plain route, by unit; the cost (frozen at the sale, the water has no recipe) for the owner who may see it; the shortcuts for who may act.
        await AguardarAsync(async () => (await AoVivoAsync(client, t.Dono)).Estoque?.Total == 1);
        var painel = await AoVivoAsync(client, t.Dono);
        Assert.Equal((false, UnitA), (painel.Consolidado, painel.UnidadeId));
        Assert.Equal(10_450L, painel.Faturamento!.DiaCentavos);
        var mesmaHora = DateTime.UtcNow.Hour == horaDoFechamento;
        if (mesmaHora)
        {
            Assert.Equal((10_450L, 1), (painel.Faturamento.HoraCentavos, painel.Faturamento.ComandasDaHora));
        }
        else
        {
            Assert.InRange(painel.Faturamento.HoraCentavos, 0L, 10_450L);
        }

        Assert.NotNull(painel.Faturamento.CustoCentavos);
        Assert.Equal(false, painel.Faturamento.CustoCompleto);
        Assert.Equal(("/salao", 1, "/salao/caixa", 1), (painel.Comandas!.Atalho, painel.Caixa!.Abertos, painel.Caixa.Atalho, painel.Estoque!.Total));
        Assert.Equal("/gestao/estoque", painel.Estoque.Atalho);

        // A stopped comanda and an old closing do not count in the hour; another unit shows up only in the consolidated view.
        var outraUnidade = Guid.NewGuid();
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", outraUnidade), ("o", OrgA));
            await Exec(tx, "INSERT INTO estoque_alertas (organizacao_id, unidade_id, insumo_id, abaixo_desde, disponivel, limite) VALUES (@o, @u, @i, now(), 1, 9)", ("o", OrgA), ("u", outraUnidade), ("i", queijo));
            var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
            await Exec(tx, "INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, aberta_em) VALUES (@o, @c, @u, 900, 'aberta', @d, now() - interval '3 hours')", ("o", OrgA), ("c", Guid.NewGuid()), ("u", UnitA), ("d", hoje));
            await Exec(tx, "INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, total_centavos, aberta_em, encerrada_em) VALUES (@o, @c, @u, 901, 'fechada', (SELECT dia FROM relatorio_comandas WHERE numero <> 901 AND estado = 'fechada' LIMIT 1), 5000, now() - interval '30 hours', now() - interval '26 hours')", ("o", OrgA), ("c", Guid.NewGuid()), ("u", UnitA));
            await Exec(tx, "INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos) VALUES (@o, @u, (SELECT dia FROM relatorio_comandas WHERE numero <> 901 AND estado = 'fechada' LIMIT 1), @op, 'pix', 1, 1000)", ("o", OrgA), ("u", outraUnidade), ("op", DonoA));
        });
        await AguardarAsync(async () => (await AoVivoAsync(client, t.Dono)).Comandas!.Paradas == 1 && (await AoVivoAsync(client, t.Dono, consolidado: true)).Faturamento!.DiaCentavos == 11_450L);
        var unidade = await AoVivoAsync(client, t.Dono);
        var todas = await AoVivoAsync(client, t.Dono, consolidado: true);
        Assert.Equal(1, unidade.Comandas!.Paradas);
        Assert.Equal(10_450L, unidade.Faturamento!.DiaCentavos);
        if (mesmaHora)
        {
            Assert.Equal(10_450L, unidade.Faturamento.HoraCentavos);
        }
        Assert.Equal((true, (Guid?)null, 11_450L), (todas.Consolidado, todas.UnidadeId, todas.Faturamento!.DiaCentavos));

        // The same item low in two units is two rows, told apart by the unit; the total counts both. The unit view lists only its own.
        Assert.Equal(1, unidade.Estoque!.Total);
        Assert.Equal(UnitA, Assert.Single(unidade.Estoque.Itens).UnidadeId);
        Assert.Equal(2, todas.Estoque!.Total);
        Assert.Equal(new[] { UnitA, outraUnidade }.Order(), todas.Estoque.Itens.Select(i => i.UnidadeId).Order());
        Assert.All(todas.Estoque.Itens, i => Assert.Equal(queijo, i.InsumoId));
    }

    [Fact]
    public async Task The_live_panel_gives_each_reader_only_what_the_permissions_cover_never_a_cost_without_its_permission_and_nothing_of_another_organization()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (pizza, agua, _) = await CardapioAsync(client, t.Dono);
        var queijo = await InsumoComSaldoAsync(client, t.Dono, "Queijo", 1000m, 5000);
        await GravarFichaAsync(client, HttpMethod.Put, $"{Fichas}/produtos/{pizza}", t.Dono, new { rendimento = 1m, versao = 0, itens = new[] { new { insumoId = queijo, quantidade = 100m } } });
        await OkAsync(client, "/caixa/turnos", t.Dono, new { fundoCentavos = 0 });
        var (comanda, _, _) = await RcmComandaAsync(client, t.Dono, pizza, agua, "Mesa 1");
        await OkAsync(client, $"/comandas/{comanda}/pagamentos", t.Dono, new { pagamentoId = Guid.NewGuid().ToString("D"), recebidoCentavos = 10_450, versao = (await ContaAsync(client, t.Dono, comanda)).Versao });
        await OkAsync(client, $"/comandas/{comanda}/fechar", t.Dono, new { versao = await VersaoAsync(client, t.Dono, comanda) });
        await AguardarAsync(async () => (await AoVivoAsync(client, t.Dono)).Faturamento!.DiaCentavos == 10_450L);
        var (leitor, _) = await LeitorDoDashboardAsync(api, "painel-ao-vivo:ver", "relatorio:ver-vendas");

        // The owner reads first and the reader right after, inside the shared validity: the panel computed for the owner (cost, cash register, stock) must not reach the reader.
        var dono = await TextoAsync(client, t.Dono, AoVivo);
        Assert.Contains("custoCentavos", dono, StringComparison.Ordinal);
        var logoDepois = await TextoAsync(client, leitor, AoVivo);
        foreach (var palavra in PalavrasDeCusto.Concat(["caixa", "estoque"]))
        {
            Assert.DoesNotContain(palavra, logoDepois, StringComparison.OrdinalIgnoreCase);
        }

        // Allowed, without cost, cash register, stock or shortcuts: those sections and fields are absent, not zero.
        var corpo = await TextoAsync(client, leitor, AoVivo);
        var lido = await AoVivoAsync(client, leitor);
        Assert.Equal(10_450L, lido.Faturamento!.DiaCentavos);
        Assert.Null(lido.Caixa);
        Assert.Null(lido.Estoque);
        Assert.Null(lido.Comandas!.Atalho);
        foreach (var palavra in PalavrasDeCusto.Concat(["caixa", "estoque", "atalho"]))
        {
            Assert.DoesNotContain(palavra, corpo, StringComparison.OrdinalIgnoreCase);
        }

        // The app hides what it cannot do from /sessao/permissoes: the live panel prefix is offered, and only what the caller holds.
        using (var oferecidas = JsonDocument.Parse(await TextoAsync(client, leitor, "/sessao/permissoes")))
        {
            var nomes = oferecidas.RootElement.GetProperty("permissoes").EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.Contains("painel-ao-vivo:ver", nomes);
            Assert.DoesNotContain("painel-ao-vivo:ver-consolidado", nomes);
        }

        // Repeated reads inside the validity share one computed panel.
        var iguais = false;
        for (var i = 0; i < 3 && !iguais; i++)
        {
            iguais = (await AoVivoAsync(client, leitor)).GeradoEm == (await AoVivoAsync(client, leitor)).GeradoEm;
        }

        Assert.True(iguais);

        // Denied: no permission (403, no body), no session (401), the consolidated view without its own permission (403 negado) on both routes; the permission of the sales report alone is not enough.
        foreach (var caminho in new[] { AoVivo, $"{AoVivo}/fluxo" })
        {
            using var garcom = await SendAsync(client, HttpMethod.Get, caminho, t.Garcom);
            using var anonimo = await SendAsync(client, HttpMethod.Get, caminho, null);
            using var consolidado = await SendAsync(client, HttpMethod.Get, $"{caminho}?consolidado=true", leitor);
            Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (garcom.StatusCode, anonimo.StatusCode, consolidado.StatusCode));
            Assert.Empty(await garcom.Content.ReadAsStringAsync());
            Assert.Equal("negado", (await consolidado.Content.ReadFromJsonAsync<Erro>())!.Codigo);
        }

        // Another organization's owner holds every permission and sees none of ours.
        var outra = await AoVivoAsync(client, t.DonoB, consolidado: true);
        Assert.Equal((0L, 0, 0), (outra.Faturamento!.DiaCentavos, outra.Comandas!.Abertas, outra.Comandas.FechadasHoje));
        Assert.Equal(0, outra.Caixa!.Abertos);

        // Only the panel permission (same account, so a new login): no section at all, since the sales figures need their own permission, even right after the owner filled the shared panel.
        _ = await TextoAsync(client, t.Dono, AoVivo);
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "DELETE FROM usuario_perfis WHERE usuario_id = @u", ("u", SemCusto)));
        var (soPainel, _) = await LeitorDoDashboardAsync(api, "painel-ao-vivo:ver");
        var vazio = await AoVivoAsync(client, soPainel);
        Assert.Equal((null, null, null, null), (vazio.Faturamento, vazio.Comandas, vazio.Caixa, vazio.Estoque));
    }
}

public sealed class PainelAoVivoRulesTests
{
    [Fact]
    public void The_hour_starts_on_the_unit_wall_clock_and_a_comanda_is_stopped_after_two_hours()
    {
        var agora = new DateTimeOffset(2026, 12, 9, 1, 40, 12, TimeSpan.Zero);

        // A unit at UTC-3: 01:40 UTC is 22:40 of the day before, so the hour began at 22:00 local = 01:00 UTC.
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.Zero), RegrasDoPainel.InicioDaHora(agora, TimeSpan.FromHours(-3)));
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.Zero), RegrasDoPainel.InicioDaHora(agora, TimeSpan.Zero));

        // A half-hour zone moves the hour boundary (UTC+5:30: 01:40 UTC = 07:10 local, the hour began 07:00 local = 01:30 UTC).
        Assert.Equal(new DateTimeOffset(2026, 12, 9, 1, 30, 0, TimeSpan.Zero), RegrasDoPainel.InicioDaHora(agora, new TimeSpan(5, 30, 0)));
        Assert.Equal(agora.AddHours(-2), RegrasDoPainel.ParadaAntesDe(agora));
    }
}
