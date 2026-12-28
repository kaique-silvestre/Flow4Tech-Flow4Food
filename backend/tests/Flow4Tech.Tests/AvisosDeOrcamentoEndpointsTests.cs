using System.Net;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0371: a category that reaches 80% or 100% of its budget tells who sees the budget, through the real routes, the outbox and the bell: once per band, month and category whatever is redelivered, only the notice of the
/// limit when the first band is skipped, and none any more when the bill is cancelled or the ceiling raised.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const string PertoDoLimite = "orcamento.perto-do-limite";
    private const string NoLimite = "orcamento.estourado";
    private const string MesOrcado = "2089-05-01";

    /// <summary>The notices of the budget in the person's bell, by kind.</summary>
    private static async Task<List<AvAviso>> AvisosDoOrcamentoAsync(HttpClient client, string token) =>
        [.. (await AvisosDeAsync(client, token)).Itens.Where(i => i.Tipo.StartsWith("orcamento.", StringComparison.Ordinal) && !i.Resolvida)];

    private static async Task<CpConta> GastarAsync(HttpClient client, string token, Guid categoria, long valor, string vence = "2089-05-10") =>
        Assert.Single(await CriarContaAsync(client, token, new { descricao = "Conta sigilosa", categoriaId = categoria, valorCentavos = valor, venceEm = vence }));

    private static async Task CancelarContaAsync(HttpClient client, string token, Guid conta)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{conta:D}/cancelamento", token, new { motivo = "Lançada errada" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Every event of the expenses goes out again, as after a crash between the handling and its mark.</summary>
    private async Task ReentregarDespesasAsync(Api api)
    {
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "UPDATE outbox_eventos SET processado_em = NULL, falhou_em = NULL WHERE tipo = 'financeiro.despesas-mudaram'"));
        Assert.True(await EntregarEventosAsync(api) > 0);
    }

    [Fact]
    public async Task Reaching_80_and_then_100_percent_tells_who_sees_the_budget_once_per_band_even_when_redelivered()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var leitor = await TokenDeAsync(api, SemCusto, "Leitor do orçamento", Permite("orcamento:ver"));
        var sem = await TokenDeAsync(api, Estoquista, "Sem orçamento", Permite("conta-pagar:ver"));
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 100_000)));

        // One cent below the band, and a bill of the next month: nobody is told.
        _ = await GastarAsync(client, t.Dono, aluguel, 79_999);
        _ = await GastarAsync(client, t.Dono, aluguel, 50_000, "2089-06-01");
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDoOrcamentoAsync(client, leitor));

        _ = await GastarAsync(client, t.Dono, aluguel, 1);
        await EntregarEventosAsync(api);
        await ReentregarDespesasAsync(api);
        var perto = Assert.Single(await AvisosDoOrcamentoAsync(client, leitor));
        Assert.Equal((PertoDoLimite, "financeiro", "atencao", "aviso", "/financeiro?aba=orcamento"), (perto.Tipo, perto.Area, perto.Gravidade, perto.Natureza, perto.Link));
        Assert.Matches(@"^Aluguel e condomínio: R\$\s800,00 de R\$\s1\.000,00 em maio de 2089 \(80%\)$", perto.Texto);
        Assert.Equal(PertoDoLimite, Assert.Single(await AvisosDoOrcamentoAsync(client, t.Dono)).Tipo);
        Assert.Empty(await AvisosDoOrcamentoAsync(client, sem));
        Assert.Empty(await AvisosDoOrcamentoAsync(client, t.DonoB));

        // The limit takes the place of the first notice, and later bills say nothing new.
        _ = await GastarAsync(client, t.Dono, aluguel, 20_000);
        await EntregarEventosAsync(api);
        _ = await GastarAsync(client, t.Dono, aluguel, 9_000);
        await EntregarEventosAsync(api);
        await ReentregarDespesasAsync(api);
        var limite = Assert.Single(await AvisosDoOrcamentoAsync(client, leitor));
        Assert.Equal((NoLimite, "critico"), (limite.Tipo, limite.Gravidade));
        Assert.Equal(1, await ContarLinhasAsync($"avisos WHERE tipo = '{PertoDoLimite}' AND usuario_id = '{SemCusto:D}'"));
        Assert.Equal(1, await ContarLinhasAsync($"avisos WHERE tipo = '{NoLimite}' AND usuario_id = '{SemCusto:D}'"));
    }

    [Fact]
    public async Task Jumping_past_100_percent_brings_only_the_notice_of_the_limit_and_cancelling_the_bill_takes_it_away()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var pessoal = await CategoriaAsync(client, t.Dono, "Pessoal");
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 10_000), (pessoal, 10_000)));

        var conta = await GastarAsync(client, t.Dono, aluguel, 15_000);
        await EntregarEventosAsync(api);
        Assert.Equal(NoLimite, Assert.Single(await AvisosDoOrcamentoAsync(client, t.Dono)).Tipo);
        Assert.Equal(0, await ContarLinhasAsync($"avisos WHERE tipo = '{PertoDoLimite}'"));

        await CancelarContaAsync(client, t.Dono, conta.Id);
        await EntregarEventosAsync(api);
        await ReentregarDespesasAsync(api);
        Assert.Empty(await AvisosDoOrcamentoAsync(client, t.Dono));
    }

    [Fact]
    public async Task Raising_the_ceiling_or_taking_it_away_ends_the_notice_and_a_lower_ceiling_raises_it()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        var pessoal = await CategoriaAsync(client, t.Dono, "Pessoal");
        _ = await GastarAsync(client, t.Dono, aluguel, 9_000);
        _ = await GastarAsync(client, t.Dono, pessoal, 9_000);

        // The bills came first: setting the ceiling is what crosses the band.
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 10_000), (pessoal, 9_000)));
        await EntregarEventosAsync(api);
        Assert.Equal([NoLimite, PertoDoLimite], (await AvisosDoOrcamentoAsync(client, t.Dono)).Select(a => a.Tipo).Order(StringComparer.Ordinal));

        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 20_000)));
        await EntregarEventosAsync(api);
        Assert.Equal(NoLimite, Assert.Single(await AvisosDoOrcamentoAsync(client, t.Dono)).Tipo);

        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (pessoal, null)));
        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDoOrcamentoAsync(client, t.Dono));
    }

    [Fact]
    public async Task A_bill_split_or_moved_to_another_month_is_judged_where_it_went_and_where_it_left()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var filial = Guid.CreateVersion7();
        await AsOwnerAsync(OrgA, UnitA, tx => Exec(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Filial')", ("u", filial), ("o", OrgA)));
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 10_000)));
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, "2089-06-01", (aluguel, 5_000)));
        var conta = await GastarAsync(client, t.Dono, aluguel, 10_000);
        await EntregarEventosAsync(api);
        Assert.Contains("maio", Assert.Single(await AvisosDoOrcamentoAsync(client, t.Dono)).Texto, StringComparison.Ordinal);

        // Half of it goes to the other unit: 50% is left here.
        using (var rateio = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{conta.Id:D}/rateio", t.Dono, new { partilhas = new[] { new { unidadeDoRateioId = UnitA, percentualBp = 5_000 }, new { unidadeDoRateioId = filial, percentualBp = 5_000 } } }))
        {
            Assert.Equal(HttpStatusCode.OK, rateio.StatusCode);
        }

        await EntregarEventosAsync(api);
        Assert.Empty(await AvisosDoOrcamentoAsync(client, t.Dono));

        // Moved to June, it fills the ceiling of June.
        var versao = (await QueryAsync($"SELECT versao FROM contas_pagar WHERE id = '{conta.Id:D}'", r => r.GetInt32(0))).Single();
        using (var alterada = await SendAsync(client, HttpMethod.Put, $"{ContasAPagar}/{conta.Id:D}", t.Dono, new { descricao = "Conta sigilosa", categoriaId = aluguel, valorCentavos = 10_000L, venceEm = "2089-06-10", versao }))
        {
            Assert.Equal(HttpStatusCode.OK, alterada.StatusCode);
        }

        await EntregarEventosAsync(api);
        Assert.Contains("junho", Assert.Single(await AvisosDoOrcamentoAsync(client, t.Dono)).Texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_the_area_switched_off_nobody_is_told()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var aluguel = await CategoriaAsync(client, t.Dono, "Aluguel");
        Assert.Equal(HttpStatusCode.NoContent, await DefinirOrcamentoAsync(client, t.Dono, MesOrcado, (aluguel, 10_000)));
        _ = await GastarAsync(client, t.Dono, aluguel, 15_000);

        await using var desligada = api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFuncionalidades, NenhumaArea>()));
        Assert.True(await desligada.Services.GetRequiredService<OutboxDispatcher>().DispatchAsync(new OrganizationContext(OrgA, UnitA)) > 0);

        Assert.Equal(0, await ContarLinhasAsync("avisos WHERE tipo LIKE 'orcamento.%'"));
        Assert.Equal(0, await ContarLinhasAsync("outbox_eventos WHERE tipo = 'financeiro.despesas-mudaram' AND processado_em IS NULL"));
    }

    private sealed class NenhumaArea : IFuncionalidades
    {
        public Task<IReadOnlySet<string>> LigadasAsync(Guid organizacaoId, Guid? unidadeId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }
}
