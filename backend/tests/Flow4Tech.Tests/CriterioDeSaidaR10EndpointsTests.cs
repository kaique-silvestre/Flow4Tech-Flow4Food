using Flow4Tech.Api;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0321, exit criterion of phase 7 (R10): what only shows when the tickets of the slice run together. The long reports agree with each other over twelve months, and the accountant package of a month already
/// archived is the one the owner would have downloaded before. The other tests named <c>R10_</c> live beside the ticket they prove.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    [Fact]
    public async Task R10_RelatoriosLongos_Twelve_months_agree_to_the_cent_in_the_long_report_the_income_statement_the_cost_report_and_the_cash_flow()
    {
        await using var api = new Api(_appConnection, "1");
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var gestao = api.Services.GetRequiredService<GestaoDeAgregadosMensais>();
        var mesAtual = await AgMesAtualAsync(client, t.Dono);
        await SemearAnoAsync(OrgA, UnitA, mesAtual, Guid.NewGuid());
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            // The money of the same sales, already in the account: one posting a month.
            for (var i = 0; i < 12; i++)
            {
                await Exec(
                    tx,
                    "INSERT INTO lancamentos_financeiros (id, organizacao_id, conta_id, valor_centavos, competencia, caixa_em, unidade_id, origem, chave, motivo, usuario_id, criado_em) VALUES (@i, @o, @c, @v, @d, @d, @u, 'avulso', @k, 'Vendas do mes', @p, now())",
                    ("i", Guid.CreateVersion7()), ("o", OrgA), ("c", ContaFinanceiraPadrao), ("v", 1000L * (i + 1)), ("d", mesAtual.AddMonths(i - 12).AddDays(9)), ("u", UnitA), ("k", $"r10:{i}"), ("p", DonoA));
            }
        });
        Assert.Equal(12, await gestao.FecharMesesEncerradosAsync(UnidadeA));
        var periodo = $"de={AgDia(mesAtual.AddMonths(-12))}&ate={AgDia(mesAtual.AddDays(-1))}";

        var pedido = await AgPedirAsync(client, t.Dono, mesAtual.AddMonths(-12), mesAtual.AddDays(-1));
        await gestao.ProcessarPedidosAsync(UnidadeA);
        var longo = (await AgLerAsync(client, t.Dono, pedido.Id)).Resultado!;
        var dre = (await RcmAsync<DreCompleto>(client, t.Dono, $"{Dre}?{periodo}")).Atual.Plano;
        var cmv = await RcmAsync<PcCmv>(client, t.Dono, $"/relatorios/cmv-por-produto?{periodo}");
        var fluxo = await FluxoAsync(client, t.Dono, $"{periodo}&agrupar=mes");

        Assert.Equal((12, 0), (longo.Fonte.MesesDosAgregados, longo.Fonte.DiasLidos));
        Assert.Equal((78_000L, 400L, 77_600L, (long?)7_800L), (longo.ReceitaBrutaCentavos, longo.EstornosCentavos, longo.ReceitaLiquidaCentavos, longo.CmvCentavos));
        Assert.Equal((longo.ReceitaBrutaCentavos, longo.EstornosCentavos, longo.ReceitaLiquidaCentavos, longo.CmvCentavos), (dre.ReceitaBrutaCentavos, dre.EstornosCentavos, dre.ReceitaLiquidaCentavos, dre.CmvCentavos));
        Assert.Equal((longo.ReceitaBrutaCentavos, longo.CmvCentavos), (cmv.ReceitaCentavos, cmv.CustoCentavos));
        Assert.Equal(12, fluxo.Periodos.Count);
        Assert.Equal((0L, longo.ReceitaBrutaCentavos, longo.ReceitaBrutaCentavos), (fluxo.SaldoInicialCentavos, fluxo.Periodos.Sum(p => p.RealizadoEntradasCentavos), fluxo.SaldoFinalCentavos));
    }

    [Fact]
    public async Task R10_PacoteDoContador_The_package_of_a_month_already_archived_is_the_one_from_before_the_archiving()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "r10-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection, "1", frio: true);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var (produto, _, _) = await CardapioAsync(client, t.Dono);
            var mesAtual = await AgMesAtualAsync(client, t.Dono);
            await SemearAnoAsync(OrgA, UnitA, mesAtual, produto);
            var mes = mesAtual.AddMonths(-1);
            var quando = new DateTimeOffset(mes.AddDays(9).ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);
            await AsOwnerAsync(OrgA, UnitA, async tx =>
            {
                var comanda = Guid.NewGuid();
                await Exec(tx, "INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, estado, aberta_em, fechada_em, taxa_servico_percentual, taxa_servico_removida) VALUES (@i, @o, @u, @d, 1, 'Mesa 1', @g, 'fechada', @q, @q, 10, true)", ("i", comanda), ("o", OrgA), ("u", UnitA), ("d", mes.AddDays(9)), ("g", DonoA), ("q", quando));
                await Exec(tx, "INSERT INTO pagamentos (id, organizacao_id, unidade_id, comanda_id, metodo, recebido_centavos, aplicado_centavos, troco_centavos, operador_id, registrado_em, saldo_apos_centavos, comanda_versao, metodo_nome, gorjeta_centavos, estado) VALUES (@i, @o, @u, @c, 'pix', 12000, 12000, 0, @g, @q, 0, 2, 'pix', 0, 'confirmado')", ("i", Guid.NewGuid()), ("o", OrgA), ("u", UnitA), ("c", comanda), ("g", DonoA), ("q", quando));
            });

            var antes = await PedirPacoteAsync(client, t.Dono, AgDia(mes));
            await ProcessarPacotesAsync(api);
            var zipAntes = await AbrirZipAsync(await BaixarPacoteAsync(client, t.Dono, antes.Id));

            var arquivador = new ArquivamentoMensal(
                api.Services.GetRequiredService<IUnitOfWork>(),
                new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), [.. Enumerable.Range(1, 32).Select(i => (byte)i)]),
                ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services),
                api.Services.GetRequiredService<IAuditLog>(),
                api.Services.GetRequiredService<IClock>(),
                true);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await arquivador.ArquivarMesAsync(UnidadeA, mes));
            Assert.Equal(0, await ContarLinhasAsync("pagamentos"));

            var depois = await PedirPacoteAsync(client, t.Dono, AgDia(mes));
            Assert.NotEqual(antes.Id, depois.Id);
            await ProcessarPacotesAsync(api);
            var zipDepois = await AbrirZipAsync(await BaixarPacoteAsync(client, t.Dono, depois.Id));

            Assert.Equal(12_000L, LinhasDoCsv(zipDepois, "vendas-por-dia-e-metodo.csv").Skip(1).Sum(l => Centavos(l[5])));
            Assert.Equal(zipAntes.Keys.Order(StringComparer.Ordinal), zipDepois.Keys.Order(StringComparer.Ordinal));
            foreach (var nome in zipAntes.Keys.Where(n => n is not ("LEIAME.txt" or "INDICE.csv")))
            {
                Assert.True(zipAntes[nome].AsSpan().SequenceEqual(zipDepois[nome]), nome);
            }
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }
}
