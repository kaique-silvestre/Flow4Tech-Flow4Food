using Flow4Tech.Api;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0318 (exit criterion of the data lifecycle): one month of one organization with known data is archived against real PostgreSQL (RLS on, application credential). Only that organization and that month leave the database;
/// the month answers the same through its aggregates; a tampered file is refused BEFORE anything is deleted; a sale that arrives between the export and the deletion is not deleted; the rebuild refuses the frozen month.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private static readonly DateOnly Janeiro = new(2026, 1, 1);

    /// <summary>Tables the routine archives (children first for reading), counted for one organization.</summary>
    private static readonly string[] TabelasArquivadas = ["comandas", "rodadas", "itens_comanda", "pagamentos", "estornos_pagamento", "descontos_comanda", "divisoes", "divisao_partes", "pedidos_de_preparo", "itens_de_preparo", "transicoes_de_preparo", "reenvios_de_preparo", "trabalhos_de_impressao", "outbox_eventos"];

    private async Task<Dictionary<string, long>> ContagensAsync(Guid org, Guid unit)
    {
        var contagens = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var tabela in TabelasArquivadas)
        {
            contagens[tabela] = (await QueryAsync(org, unit, $"SELECT count(*) FROM {tabela}", r => r.GetInt64(0))).Single();
        }

        return contagens;
    }

    private static string DiaDeJaneiro(int dia) => $"2026-01-{dia:00}";

    /// <summary>Unit A, January: C1 closed (two items, a discount, two payments, a refund), C2 cancelled after a refunded payment, C3 closed and split in three; C4 still OPEN; C5 closed in February. Unit A2 has a closed one in January. Organization B has a closed one in January with a payment.</summary>
    private async Task<(Guid C1, Guid C4, Guid C5)> MontarJaneiroAsync(Guid produto)
    {
        var aberta = new DateTimeOffset(2026, 1, 10, 15, 0, 0, TimeSpan.Zero);
        var c1 = await ComandaDaExportacaoAsync(UnitA, 1, new DateOnly(2026, 1, 10), "fechada", aberta, aberta.AddMinutes(12), Garcom, produto, [2500, 2500], desconto: 1000);
        var pix = await PagamentoDaExportacaoAsync(c1, UnitA, "pix", 3000, aberta.AddMinutes(10), gorjeta: 200);
        _ = await PagamentoDaExportacaoAsync(c1, UnitA, "dinheiro", 1400, aberta.AddMinutes(11), troco: 600);
        await EstornoDaExportacaoAsync(pix, c1, "pix", 500, aberta.AddHours(1));
        var c2 = await ComandaDaExportacaoAsync(UnitA, 2, new DateOnly(2026, 1, 10), "cancelada", aberta.AddHours(2), aberta.AddHours(2).AddMinutes(5), Garcom, produto, []);
        var pago = await PagamentoDaExportacaoAsync(c2, UnitA, "pix", 800, aberta.AddHours(2));
        await EstornoDaExportacaoAsync(pago, c2, "pix", 800, aberta.AddHours(2).AddMinutes(4));
        var c3 = await ComandaDaExportacaoAsync(UnitA, 3, new DateOnly(2026, 1, 11), "fechada", aberta.AddDays(1), aberta.AddDays(1).AddHours(1), Garcom, produto, [6000]);
        var divisao = Guid.NewGuid();
        await DivisaoDaExportacaoAsync(divisao, c3, 3, 2200);
        _ = await PagamentoDaExportacaoAsync(c3, UnitA, "pix", 2200, aberta.AddDays(1).AddMinutes(50), parte: (divisao, 1));
        var c4 = await ComandaDaExportacaoAsync(UnitA, 4, new DateOnly(2026, 1, 12), "aberta", aberta.AddDays(2), null, Garcom, produto, [500], semTaxa: true);
        var c5 = await ComandaDaExportacaoAsync(UnitA, 5, new DateOnly(2026, 2, 3), "fechada", aberta.AddDays(24), aberta.AddDays(24).AddMinutes(20), Garcom, produto, [900], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(c5, UnitA, "pix", 900, aberta.AddDays(24).AddMinutes(10));
        var outra = await ComandaDaExportacaoAsync(UnitA2, 1, new DateOnly(2026, 1, 10), "fechada", aberta, aberta.AddMinutes(31), Garcom, produto, [777], semTaxa: true);
        _ = await PagamentoDaExportacaoAsync(outra, UnitA2, "pix", 777, aberta.AddMinutes(30));

        // What the kitchen did with each round (F4-0334): one order, its items served, sent again once.
        await RunAsync(
            $"""
            INSERT INTO pedidos_de_preparo (id, organizacao_id, unidade_id, comanda_id, rodada_id, praca_id, enviado_em, versao, reenviado_em)
              SELECT gen_random_uuid(), r.organizacao_id, r.unidade_id, r.comanda_id, r.id, NULL, r.enviada_em, 1, r.enviada_em + interval '1 minute' FROM rodadas r;
            INSERT INTO itens_de_preparo (item_id, organizacao_id, unidade_id, comanda_id, pedido_id, produto_id, produto_nome, posicao, quantidade, opcoes, enviado_em, etapa, etapa_em, entregue_em)
              SELECT i.id, i.organizacao_id, p.unidade_id, i.comanda_id, p.id, i.produto_id, i.produto_nome, i.posicao, i.quantidade, ARRAY['Ao ponto', 'Com "molho"'], p.enviado_em, 'entregue', p.enviado_em, p.enviado_em
              FROM itens_comanda i JOIN pedidos_de_preparo p ON p.rodada_id = i.rodada_id;
            INSERT INTO transicoes_de_preparo (id, organizacao_id, unidade_id, acao_id, acao, alvo_id, pedido_id, item_id, de, para, usuario_id, em)
              SELECT gen_random_uuid(), i.organizacao_id, i.unidade_id, gen_random_uuid(), 'entregue', i.pedido_id, i.pedido_id, i.item_id, 'pronto', 'entregue', '{Garcom:D}', i.enviado_em FROM itens_de_preparo i;
            INSERT INTO impressoras (id, organizacao_id, unidade_id, nome, largura, criada_em) SELECT gen_random_uuid(), u.organizacao_id, u.unidade_id, 'Quente', 80, now() FROM (SELECT DISTINCT organizacao_id, unidade_id FROM pedidos_de_preparo) u;
            INSERT INTO trabalhos_de_impressao (id, organizacao_id, unidade_id, impressora_id, pedido_id, tipo, conteudo, largura, estado, estacao_id, criado_em, enfileirado_em, entregue_em, confirmado_em)
              SELECT gen_random_uuid(), p.organizacao_id, p.unidade_id, i.id, p.id, 'pedido', E'!COZINHA\n 1x "Prato"', 80, 'confirmado', gen_random_uuid(), p.enviado_em, p.enviado_em, p.enviado_em, p.enviado_em
              FROM pedidos_de_preparo p JOIN impressoras i ON i.organizacao_id = p.organizacao_id AND i.unidade_id = p.unidade_id;
            INSERT INTO reenvios_de_preparo (organizacao_id, acao_id, unidade_id, pedido_id, usuario_id, em)
              SELECT p.organizacao_id, gen_random_uuid(), p.unidade_id, p.id, '{Garcom:D}', p.reenviado_em FROM pedidos_de_preparo p;
            """);

        // Events already delivered: two in January, one in February.
        await RunAsync(
            $"""
            INSERT INTO outbox_eventos (id, organizacao_id, tipo, payload, ocorrido_em, processado_em) VALUES
              ('{Guid.NewGuid():D}', '{OrgA:D}', 'teste.arquivo', '[]'::jsonb, '2026-01-10 15:00+00', '2026-01-10 15:00:01+00'),
              ('{Guid.NewGuid():D}', '{OrgA:D}', 'teste.arquivo', '[]'::jsonb, '2026-01-31 23:00+00', '2026-01-31 23:00:01+00'),
              ('{Guid.NewGuid():D}', '{OrgA:D}', 'teste.arquivo', '[]'::jsonb, '2026-02-01 00:30+00', '2026-02-01 00:30:01+00');
            """);

        // The daily read model of January (what the monthly aggregate sums): 10,000 and 3,000 cents in two days.
        await RunAsync(
            $"""
            INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos, estornos, estornado_centavos) VALUES
              ('{OrgA:D}', '{UnitA:D}', '2026-01-10', '{DonoA:D}', 'pix', 2, 10000, 1, 500),
              ('{OrgA:D}', '{UnitA:D}', '2026-01-11', '{DonoA:D}', 'pix', 1, 3000, 0, 0);
            INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, total_centavos) VALUES
              ('{OrgA:D}', '{c1:D}', '{UnitA:D}', 1, 'fechada', '2026-01-10', '{Garcom:D}', 4400),
              ('{OrgA:D}', '{Guid.NewGuid():D}', '{UnitA:D}', 3, 'fechada', '2026-01-11', '{Garcom:D}', 6600);
            """);

        // Organization B, same month: its comanda must never be touched.
        await using (var source = Npgsql.NpgsqlDataSource.Create(_appConnection))
        await using (var tx = await new Flow4Tech.Infrastructure.Data.TenantDatabase(source).BeginAsync(new OrganizationContext(OrgB, UnitB)))
        {
            var b = Guid.NewGuid();
            await Exec(tx, "INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, estado, aberta_em, fechada_em, taxa_servico_percentual, taxa_servico_removida) VALUES (@i, @o, @u, '2026-01-10', 1, 'B', @g, 'fechada', '2026-01-10 15:00+00', '2026-01-10 15:10+00', 10, false)", ("i", b), ("o", OrgB), ("u", UnitB), ("g", DonoB));
            await Exec(tx, "INSERT INTO pagamentos (id, organizacao_id, unidade_id, comanda_id, metodo, recebido_centavos, aplicado_centavos, troco_centavos, operador_id, registrado_em, saldo_apos_centavos, comanda_versao, metodo_nome, gorjeta_centavos, estado) VALUES (@i, @o, @u, @c, 'pix', 100, 100, 0, @g, '2026-01-10 15:05+00', 0, 2, 'pix', 0, 'confirmado')", ("i", Guid.NewGuid()), ("o", OrgB), ("u", UnitB), ("c", b), ("g", DonoB));
            await tx.CommitAsync();
        }

        return (c1, c4, c5);
    }

    /// <summary>Unit of work that fails on its Nth call (simulates a run that dies in the middle of the deletion).</summary>
    private sealed class QuedaNaChamada(IUnitOfWork inner, int falharNa) : IUnitOfWork
    {
        private int _chamadas;

        public Task<T> ExecuteAsync<T>(OrganizationContext organization, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref _chamadas) == falharNa ? throw new InvalidOperationException("queda simulada") : inner.ExecuteAsync(organization, work, cancellationToken);
    }

    private static ArquivamentoMensal Arquivador(Api api, string pasta, bool apagar, int? quedaNaChamada = null)
    {
        var camada = new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), ChaveMestraDeTeste);
        return new ArquivamentoMensal(
            quedaNaChamada is { } n ? new QuedaNaChamada(api.Services.GetRequiredService<IUnitOfWork>(), n) : api.Services.GetRequiredService<IUnitOfWork>(),
            camada,
            ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services),
            api.Services.GetRequiredService<IAuditLog>(),
            api.Services.GetRequiredService<IClock>(),
            apagar);
    }

    private static readonly string[] AcoesDoArquivamento = ["arquivamento:mes-apagado", "arquivamento:mes-exportado"];

    private static readonly byte[] ChaveMestraDeTeste = [.. Enumerable.Range(1, 32).Select(i => (byte)i)];

    [Fact]
    public async Task R10_CamadaFria_Archiving_a_month_removes_only_that_organization_and_month_answers_the_same_refuses_a_tampered_file_and_spares_a_late_sale()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var produto = (await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id;
            var (c1, c4, c5) = await MontarJaneiroAsync(produto);
            var antesA = await ContagensAsync(OrgA, UnitA);
            var antesB = await ContagensAsync(OrgB, UnitB);
            Assert.Equal((6L, 1L), (antesA["comandas"], antesB["comandas"]));
            var uow = api.Services.GetRequiredService<IUnitOfWork>();
            var agregados = api.Services.GetRequiredService<IAgregadosStore>();
            Task<IReadOnlyDictionary<DateOnly, Agregado>> DoMesAsync() => uow.ExecuteAsync(new OrganizationContext(OrgA, UnitA), ct => agregados.MesesAsync(OrgA, UnitA, Janeiro, Janeiro.AddMonths(1).AddDays(-1), ct));

            // Step 1 to 4 without deleting: the files are written and read back, the register says "exportado", and the database is untouched.
            var soExporta = Arquivador(api, pasta, apagar: false);
            Assert.Equal(ResultadoDoArquivamento.SoExportado, await soExporta.ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));
            Assert.Equal(antesA, await ContagensAsync(OrgA, UnitA));
            Assert.Equal("exportado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());
            var mesAntes = await DoMesAsync();
            Assert.Equal((2, 13_000L), (mesAntes[Janeiro].Comandas, mesAntes[Janeiro].Metodos.Sum(m => m.AplicadoCentavos)));

            // A file tampered with after the export: the deletion is refused before a single row goes.
            var arquivo = Path.Combine(pasta, ArquivamentoMensal.ChaveDoArquivo(OrgA, Janeiro, "pagamentos").Replace('/', Path.DirectorySeparatorChar));
            var original = await File.ReadAllBytesAsync(arquivo);
            var adulterado = (byte[])original.Clone();
            adulterado[^1] ^= 0xFF;
            await File.WriteAllBytesAsync(arquivo, adulterado);
            var apaga = Arquivador(api, pasta, apagar: true);
            _ = await Assert.ThrowsAsync<ArquivoFrioInvalidoException>(() => apaga.ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));
            Assert.Equal(antesA, await ContagensAsync(OrgA, UnitA));
            Assert.Equal(0L, (await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM relatorio_mes WHERE congelado", r => r.GetInt64(0))).Single());
            await File.WriteAllBytesAsync(arquivo, original);

            // A sale that arrives between the export and the deletion (closed, in January): it is not in the file, so it is not deleted.
            var tardia = await ComandaDaExportacaoAsync(UnitA, 6, new DateOnly(2026, 1, 20), "fechada", new DateTimeOffset(2026, 1, 20, 15, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 20, 15, 30, 0, TimeSpan.Zero), Garcom, produto, [1234], semTaxa: true);
            _ = await PagamentoDaExportacaoAsync(tardia, UnitA, "pix", 1234, new DateTimeOffset(2026, 1, 20, 15, 20, 0, TimeSpan.Zero));

            Assert.Equal(ResultadoDoArquivamento.Apagado, await apaga.ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));
            Assert.Equal(ResultadoDoArquivamento.JaArquivado, await apaga.ArquivarMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro));

            // Only this organization and this month left: C4 (open) and C5 (February) and the late sale stay; the other organization is untouched.
            Assert.Equal(new List<Guid> { tardia, c4, c5 }.Order().ToList(), (await QueryAsync(OrgA, UnitA, "SELECT id FROM comandas ORDER BY id", r => r.GetGuid(0))).Order().ToList());
            Assert.Equal(0L, (await QueryAsync(OrgA, UnitA, $"SELECT count(*) FROM comandas WHERE id = '{c1:D}'", r => r.GetInt64(0))).Single());
            Assert.Equal((1L, 1L, 1L, 1L, 2L), (await QueryAsync(OrgA, UnitA, "SELECT (SELECT count(*) FROM pagamentos WHERE comanda_id IN (SELECT id FROM comandas WHERE numero = 5)), (SELECT count(*) FROM pagamentos WHERE comanda_id IN (SELECT id FROM comandas WHERE numero = 6)), (SELECT count(*) FROM itens_comanda WHERE comanda_id IN (SELECT id FROM comandas WHERE numero = 4)), (SELECT count(*) FROM outbox_eventos WHERE tipo = 'teste.arquivo'), (SELECT count(*) FROM relatorio_mes WHERE congelado)", r => (r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4)))).Single());
            Assert.Equal(antesB, await ContagensAsync(OrgB, UnitB));
            Assert.Equal(("apagado", true), (await QueryAsync(OrgA, UnitA, "SELECT estado, apagado_em IS NOT NULL FROM arquivamentos WHERE mes = '2026-01-01'", r => (r.GetString(0), r.GetBoolean(1)))).Single());
            Assert.Equal(0L, (await QueryAsync(OrgB, UnitB, "SELECT count(*) FROM arquivamentos", r => r.GetInt64(0))).Single());
            Assert.Equal(AcoesDoArquivamento, (await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao LIKE 'arquivamento:%' ORDER BY acao", r => r.GetString(0))).ToArray());

            // The month answers the same through its aggregates, and the rebuild refuses it (nothing of the read model is touched).
            var mesDepois = await DoMesAsync();
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(mesAntes[Janeiro]), System.Text.Json.JsonSerializer.Serialize(mesDepois[Janeiro]));
            var diasAntes = await CountAsync("relatorio_vendas_dia");
            var reconstrucao = await api.Services.GetRequiredService<GestaoDeRelatorios>().ReconstruirAsync(new FakeRequest(DonoA, new OrganizationContext(OrgA, UnitA)), CancellationToken.None);
            Assert.True(reconstrucao.Recusada);
            Assert.Equal(diasAntes, await CountAsync("relatorio_vendas_dia"));
            Assert.False(await api.Services.GetRequiredService<GestaoDeAgregadosMensais>().FecharMesAsync(new OrganizationContext(OrgA, UnitA), Janeiro, true));
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    private async Task<long> ContarEmAsync(string sql) => (await QueryAsync(OrgA, UnitA, sql, r => r.GetInt64(0))).Single();

    [Fact]
    public async Task A_run_that_died_in_the_middle_of_the_deletion_resumes_and_finishes_without_losing_anything()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var produto = (await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id;
            _ = await MontarJaneiroAsync(produto);
            var org = new OrganizationContext(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.SoExportado, await Arquivador(api, pasta, apagar: false).ArquivarMesAsync(org, Janeiro));
            var estornos = await ContarEmAsync("SELECT count(*) FROM estornos_pagamento");

            // Calls: register, freeze, then one batch per table in deletion order (events, the five of the kitchen, refunds, discounts...). Dies on the 10th: events, kitchen and refunds are already gone, the rest is not.
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => Arquivador(api, pasta, apagar: true, quedaNaChamada: 10).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(0L, await ContarEmAsync("SELECT count(*) FROM outbox_eventos WHERE tipo = 'teste.arquivo' AND ocorrido_em < '2026-02-01'"));
            Assert.Equal(0L, await ContarEmAsync("SELECT count(*) FROM estornos_pagamento"));
            Assert.Equal(0L, await ContarEmAsync("SELECT count(*) FROM pedidos_de_preparo p JOIN comandas c ON c.id = p.comanda_id WHERE c.numero NOT IN (4, 5)"));
            Assert.True(estornos > 0);
            Assert.True(await ContarEmAsync("SELECT count(*) FROM pagamentos") > 0);
            Assert.Equal("exportado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());

            // The next run finds those batches already gone (success) and finishes the rest.
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(2L, await ContarEmAsync("SELECT count(*) FROM comandas WHERE numero IN (4, 5)"));
            Assert.Equal(2L, await ContarEmAsync("SELECT count(*) FROM comandas"));
            Assert.Equal("apagado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    [Fact]
    public async Task A_late_child_of_an_archived_comanda_stops_the_run_without_loss_and_the_run_resumes_once_the_row_is_handled()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            var produto = (await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id;
            var (c1, _, _) = await MontarJaneiroAsync(produto);
            var org = new OrganizationContext(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.SoExportado, await Arquivador(api, pasta, apagar: false).ArquivarMesAsync(org, Janeiro));

            // A refund of an exported payment arrives after the export: it is not in the file.
            var pix = (await QueryAsync(OrgA, UnitA, $"SELECT id FROM pagamentos WHERE comanda_id = '{c1:D}' AND metodo = 'pix'", r => r.GetGuid(0))).Single();
            var tardio = Guid.NewGuid();
            await RunAsync($"INSERT INTO estornos_pagamento (id, organizacao_id, unidade_id, pagamento_id, comanda_id, metodo, valor_centavos, motivo, operador_id, registrado_em) VALUES ('{tardio:D}', '{OrgA:D}', '{UnitA:D}', '{pix:D}', '{c1:D}', 'pix', -100, 'tardio', '{DonoA:D}', '2026-01-25 12:00+00')");

            // The foreign key stops the deletion of the payment: the run fails, the late row and the comanda are still there, the register still says "exportado".
            _ = await Assert.ThrowsAnyAsync<Exception>(() => Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(1L, await ContarEmAsync($"SELECT count(*) FROM estornos_pagamento WHERE id = '{tardio:D}'"));
            Assert.Equal(1L, await ContarEmAsync($"SELECT count(*) FROM comandas WHERE id = '{c1:D}'"));
            Assert.Equal("exportado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());

            // Unblock (ADR-036): support copies the late row aside and removes it; the next round resumes from the same files.
            await using (var ownerSource = Npgsql.NpgsqlDataSource.Create(_ownerConnection))
            await using (var tx = await new TenantDatabase(ownerSource).BeginAsync(org))
            {
                await Exec(tx, "DELETE FROM estornos_pagamento WHERE id = @i", ("i", tardio));
                await tx.CommitAsync();
            }

            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(0L, await ContarEmAsync($"SELECT count(*) FROM comandas WHERE id = '{c1:D}'"));
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    private sealed class PrazosDaPlataforma(PrazosQuentes? prazos) : IPrazosQuentes
    {
        public Task<PrazosQuentes> LerAsync(CancellationToken cancellationToken) => prazos is null ? throw new InvalidOperationException("plataforma fora do ar") : Task.FromResult(prazos);
    }

    [Fact]
    public async Task The_archiving_round_follows_the_hot_period_of_each_organization_and_archives_nothing_when_it_cannot_read_them()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            _ = await MontarJaneiroAsync((await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id);
            await VendaDeBNoRelatorioAsync();
            RodadaDeArquivamento Rodada(PrazosQuentes? prazos) => new(Arquivador(api, pasta, apagar: false), api.Services.GetRequiredService<SalesUnitsDatabase>(), new PrazosDaPlataforma(prazos), api.Services.GetRequiredService<ITechnicalLog>(), api.Services.GetRequiredService<IClock>());

            // Without the periods the round archives nobody and does not throw.
            await Rodada(null).RodarAsync(CancellationToken.None);
            Assert.Empty(await ArquivadosAsync(OrgA, UnitA));

            // The global period keeps January hot for everyone.
            await Rodada(new PrazosQuentes(1200, new Dictionary<Guid, int>())).RodarAsync(CancellationToken.None);
            Assert.Empty(await ArquivadosAsync(OrgA, UnitA));

            // The plan of A keeps one month only; B stays on the global one.
            await Rodada(new PrazosQuentes(1200, new Dictionary<Guid, int> { [OrgA] = 1 })).RodarAsync(CancellationToken.None);
            Assert.Contains(("2026-01", "exportado"), await ArquivadosAsync(OrgA, UnitA));
            Assert.Empty(await ArquivadosAsync(OrgB, UnitB));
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
