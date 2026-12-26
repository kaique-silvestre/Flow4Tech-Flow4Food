using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Flow4Tech.Api;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Kernel;
using Flow4Tech.Notificacoes.Application;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0319 against real PostgreSQL (RLS on, application credential), through the real routes and the real routine: an archived month is asked back by the owner, restored from the verified cold files with the same ids and
/// content (the whole database equals what it was before the archiving), asking again changes nothing, only the own organization and the permission get in, a tampered file inserts nothing, and the archiving takes the
/// month again after the deadline from the same files (no new file).
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    private static readonly string[] TabelasDoArquivo =
    [
        "comandas", "rodadas", "itens_comanda", "pagamentos", "estornos_pagamento", "descontos_comanda", "divisoes", "divisao_partes", "item_opcoes", "item_consumos",
        "pedidos_de_preparo", "itens_de_preparo", "transicoes_de_preparo", "reenvios_de_preparo", "trabalhos_de_impressao", "outbox_eventos", "avisos", "calendario_lembretes",
    ];

    private static readonly string[] SoJaneiro = ["2026-01"];
    private static readonly string[] JaneiroDuasVezes = ["2026-01", "2026-01"];
    private static readonly string[] FevereiroEJaneiro = ["2026-02", "2026-01"];
    private static readonly string[] MesInvalido = ["2026-13"];

    private sealed record RestauracaoMesBody(string Mes, string Resultado);

    private sealed record RestauracaoPedidosBody(List<RestauracaoMesBody> Pedidos);

    private sealed record MesArquivadoBody(string Mes, string Situacao, DateTimeOffset? PedidaEm, DateTimeOffset? RestauradaEm, DateTimeOffset? ExpiraEm);

    private sealed record MesesArquivadosBody(List<MesArquivadoBody> Itens);

    private sealed record RestauracaoCodigoBody(string Codigo);

    /// <summary>Every row of every archived table, as the database writes it, per table: the strongest "identical" there is.</summary>
    private async Task<Dictionary<string, List<string>>> FotoDoBancoAsync(Guid org, Guid unit, string semColuna = "")
    {
        var foto = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var tabela in TabelasDoArquivo)
        {
            // Outside: the notice of the restoration itself, and the events of the setup, which the outbox worker of the host delivers (and marks) at any moment.
            var onde = tabela switch
            {
                "avisos" => "WHERE t.tipo <> 'restauracao-de-arquivo-pronta'",
                "outbox_eventos" => "WHERE t.tipo = 'teste.arquivo'",
                _ => "",
            };
            foto[tabela] = [.. await QueryAsync(org, unit, $"SELECT (to_jsonb(t) - '{semColuna}')::text FROM {tabela} t {onde} ORDER BY 1", r => r.GetString(0))];
        }

        return foto;
    }

    private static void AssertFoto(Dictionary<string, List<string>> esperada, Dictionary<string, List<string>> atual)
    {
        foreach (var (tabela, linhas) in esperada)
        {
            Assert.True(linhas.SequenceEqual(atual[tabela]), $"{tabela}: expected {string.Join(" | ", linhas)} but was {string.Join(" | ", atual[tabela])}");
        }
    }

    private static RestauracaoDeArquivo Restaurador(Api api, string pasta) =>
        new(
            api.Services.GetRequiredService<IUnitOfWork>(),
            new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), ChaveMestraDeTeste),
            api.Services.GetRequiredService<Flow4Tech.Kernel.Audit.IAuditLog>(),
            new AvisoDeRestauracaoNoCentro(api.Services.GetRequiredService<IAvisos>()),
            api.Services.GetRequiredService<IClock>(),
            RestauracaoDeArquivo.PrazoPadrao);

    private static ArquivamentoMensal ArquivadorComRelogio(Api api, string pasta, IClock relogio) =>
        new(
            api.Services.GetRequiredService<IUnitOfWork>(),
            new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), ChaveMestraDeTeste),
            ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services),
            api.Services.GetRequiredService<Flow4Tech.Kernel.Audit.IAuditLog>(),
            relogio,
            true);

    private static Dictionary<string, string> HashesDaPasta(string pasta) =>
        Directory.GetFiles(pasta, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(pasta, f), f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))), StringComparer.Ordinal);

    [Fact]
    public async Task R10_CamadaFria_A_restored_month_comes_back_identical_only_for_the_asking_organization_asking_again_changes_nothing_and_the_archiving_takes_it_again_after_the_deadline_without_a_new_file()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "arquivo-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var api = new Api(_appConnection);
            using var client = api.CreateClient();
            var t = await SeedAsync(api);
            using (var permissoes = await SendAsync(client, HttpMethod.Get, "/sessao/permissoes", t.Dono))
            {
                Assert.Contains("\"dados:restaurar-arquivo\"", await permissoes.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }

            var produto = (await CreateProductAsync(client, t.Dono, "ARQ", "Chope", 100)).Id;
            _ = await MontarJaneiroAsync(produto);
            var org = new OrganizationContext(OrgA, UnitA);
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            var fotoB = await FotoDoBancoAsync(OrgB, UnitB);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            var aposArquivar = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.NotEqual(fotoA["comandas"], aposArquivar["comandas"]);
            var arquivosFrios = HashesDaPasta(pasta);
            var exportadoEm = (await QueryAsync(OrgA, UnitA, "SELECT exportado_em FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetDateTime(0))).Single();

            // Who may ask, and for what: the waiter has no permission; the other organization has no archived month; a bad month is refused.
            using (var negado = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Garcom, new { meses = SoJaneiro }))
            {
                Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
            }

            using (var deOutra = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.DonoB, new { meses = SoJaneiro }))
            {
                Assert.Equal(HttpStatusCode.Conflict, deOutra.StatusCode);
                Assert.Equal("mes-nao-arquivado", (await deOutra.Content.ReadFromJsonAsync<RestauracaoCodigoBody>())!.Codigo);
            }

            using (var invalido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = MesInvalido }))
            {
                Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
            }

            Assert.Empty((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.DonoB)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens);
            Assert.Equal(0L, (await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM restauracoes_arquivo", r => r.GetInt64(0))).Single());

            // The owner asks (twice: one request), the routine has not run yet.
            for (var vez = 0; vez < 2; vez++)
            {
                using var pedido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = JaneiroDuasVezes });
                Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
                Assert.Equal(vez == 0 ? "pedida" : "ja-pedida", Assert.Single((await pedido.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
            }

            Assert.Equal("pedida", Assert.Single((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.Dono)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens).Situacao);
            Assert.Equal(aposArquivar["comandas"], (await FotoDoBancoAsync(OrgA, UnitA))["comandas"]);

            // The routine restores: the whole database is what it was before the archiving (same ids, same content), the register says so, the owner is told.
            var restaurador = Restaurador(api, pasta);
            await restaurador.ProcessarAsync(org);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
            AssertFoto(fotoB, await FotoDoBancoAsync(OrgB, UnitB));
            var mes = Assert.Single((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.Dono)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens);
            Assert.Equal(("2026-01", "restaurada"), (mes.Mes, mes.Situacao));
            Assert.InRange(mes.ExpiraEm!.Value - mes.RestauradaEm!.Value, TimeSpan.FromDays(30).Subtract(TimeSpan.FromSeconds(1)), TimeSpan.FromDays(30).Add(TimeSpan.FromSeconds(1)));
            Assert.Equal(("exportado", false), (await QueryAsync(OrgA, UnitA, "SELECT estado, apagado_em IS NOT NULL FROM arquivamentos WHERE mes = '2026-01-01'", r => (r.GetString(0), r.GetBoolean(1)))).Single());
            Assert.Equal(1L, (await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM avisos WHERE tipo = 'restauracao-de-arquivo-pronta'", r => r.GetInt64(0))).Single());
            Assert.Equal(["arquivamento:mes-apagado", "arquivamento:mes-exportado", "arquivamento:mes-restaurado", "arquivamento:restauracao-pedida"], (await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao LIKE 'arquivamento:%' ORDER BY acao", r => r.GetString(0))).ToArray());

            // Idempotent: asking again and running again insert nothing and notify nothing more.
            using (var outra = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal("ja-restaurada", Assert.Single((await outra.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
            }

            await restaurador.ProcessarAsync(org);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
            Assert.Equal(1L, (await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM avisos WHERE tipo = 'restauracao-de-arquivo-pronta'", r => r.GetInt64(0))).Single());

            // The same request run again with the register saying the rows are gone, part of them really gone: the missing ones go back, the ones already there are not duplicated and the owner is not told twice.
            await RunAsync("UPDATE restauracoes_arquivo SET estado = 'pedida', restaurada_em = NULL, expira_em = NULL");
            await RunAsync("UPDATE arquivamentos SET estado = 'apagado', apagado_em = now()");
            await RunAsync($"DELETE FROM outbox_eventos WHERE tipo = 'teste.arquivo' AND organizacao_id = '{OrgA:D}' AND ocorrido_em < '2026-01-15'");
            Assert.Equal(fotoA["outbox_eventos"].Count - 1, (await FotoDoBancoAsync(OrgA, UnitA))["outbox_eventos"].Count);
            await restaurador.ProcessarAsync(org);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
            Assert.Equal(1L, (await QueryAsync(OrgA, UnitA, "SELECT count(*) FROM avisos WHERE tipo = 'restauracao-de-arquivo-pronta'", r => r.GetInt64(0))).Single());
            mes = Assert.Single((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.Dono)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens);
            Assert.Equal("restaurada", mes.Situacao);

            // Inside the deadline the archiving leaves the month alone; after it, it deletes the same rows again from the SAME files (nothing written, nothing re-exported).
            Assert.Equal(ResultadoDoArquivamento.EmRestauracao, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
            var depoisDoPrazo = new DayClock { UtcNow = mes.ExpiraEm!.Value.AddMinutes(1) };
            Assert.Equal(ResultadoDoArquivamento.Apagado, await ArquivadorComRelogio(api, pasta, depoisDoPrazo).ArquivarMesAsync(org, Janeiro));
            AssertFoto(aposArquivar, await FotoDoBancoAsync(OrgA, UnitA));
            Assert.Equal(arquivosFrios, HashesDaPasta(pasta));
            Assert.Equal(exportadoEm, (await QueryAsync(OrgA, UnitA, "SELECT exportado_em FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetDateTime(0))).Single());
            Assert.Equal("arquivado", Assert.Single((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.Dono)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens).Situacao);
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
    public async Task A_tampered_cold_file_refuses_the_restoration_without_inserting_anything_and_a_new_request_after_the_file_is_back_succeeds()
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
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            var aposArquivar = await FotoDoBancoAsync(OrgA, UnitA);
            var arquivo = Path.Combine(pasta, ArquivamentoMensal.ChaveDoArquivo(OrgA, Janeiro, "pagamentos").Replace('/', Path.DirectorySeparatorChar));
            var original = await File.ReadAllBytesAsync(arquivo);
            var adulterado = (byte[])original.Clone();
            adulterado[^1] ^= 0xFF;
            await File.WriteAllBytesAsync(arquivo, adulterado);

            using (var pedido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
            }

            // Comandas come first in the order of the insert: if the check were per table, they would already be back. Nothing is.
            await Restaurador(api, pasta).ProcessarAsync(org);
            AssertFoto(aposArquivar, await FotoDoBancoAsync(OrgA, UnitA));
            Assert.Equal("falhou", Assert.Single((await (await SendAsync(client, HttpMethod.Get, "/dados/arquivos", t.Dono)).Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens).Situacao);
            Assert.Equal("apagado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());
            Assert.Contains("arquivamento:restauracao-falhou", await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros", r => r.GetString(0)));

            // The file is put back (support copies the original over it) and the owner asks again.
            await File.WriteAllBytesAsync(arquivo, original);
            using (var outra = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal("pedida", Assert.Single((await outra.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
            }

            await Restaurador(api, pasta).ProcessarAsync(org);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
        }
        finally
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    private async Task AlterarEsquemaAsync(string sql)
    {
        await using var owner = Npgsql.NpgsqlDataSource.Create(_ownerConnection);
        await using var command = owner.CreateCommand(sql);
        _ = await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<MesArquivadoBody>> MesesArquivadosAsync(HttpClient client, string token)
    {
        using var resposta = await SendAsync(client, HttpMethod.Get, "/dados/arquivos", token);
        return (await resposta.Content.ReadFromJsonAsync<MesesArquivadosBody>())!.Itens;
    }

    [Fact]
    public async Task A_restored_month_takes_the_default_of_a_column_added_after_the_archiving_and_is_then_kept_in_the_database_instead_of_archived_again()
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
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            var arquivosFrios = HashesDaPasta(pasta);
            await AlterarEsquemaAsync("ALTER TABLE pagamentos ADD COLUMN coluna_nova integer NOT NULL DEFAULT 7");

            using (var pedido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
            }

            var restaurador = Restaurador(api, pasta);
            await restaurador.ProcessarAsync(org);
            var mes = Assert.Single(await MesesArquivadosAsync(client, t.Dono));
            Assert.Equal("restaurada", mes.Situacao);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA, "coluna_nova"));
            Assert.Equal(7, Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT DISTINCT coluna_nova FROM pagamentos", r => r.GetInt32(0))));

            // After the deadline the files no longer describe the whole row: nothing is deleted, not even the unchanged tables, and no file is rewritten.
            var depoisDoPrazo = new DayClock { UtcNow = mes.ExpiraEm!.Value.AddMinutes(1) };
            Assert.Equal(ResultadoDoArquivamento.EsquemaMudou, await ArquivadorComRelogio(api, pasta, depoisDoPrazo).ArquivarMesAsync(org, Janeiro));
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA, "coluna_nova"));
            Assert.Equal(arquivosFrios, HashesDaPasta(pasta));
            Assert.Equal("exportado", (await QueryAsync(OrgA, UnitA, "SELECT estado FROM arquivamentos WHERE mes = '2026-01-01'", r => r.GetString(0))).Single());

            // A month past its deadline and still (partly) in the database is listed again and can be asked for: the missing rows come back.
            await RunAsync("UPDATE restauracoes_arquivo SET restaurada_em = now() - interval '31 days', expira_em = now() - interval '1 day'");
            await RunAsync($"DELETE FROM outbox_eventos WHERE tipo = 'teste.arquivo' AND organizacao_id = '{OrgA:D}' AND ocorrido_em < '2026-02-01'");
            Assert.Equal("arquivado", Assert.Single(await MesesArquivadosAsync(client, t.Dono)).Situacao);
            using (var outra = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal("pedida", Assert.Single((await outra.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
            }

            Assert.Equal(ResultadoDoArquivamento.EmRestauracao, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            await restaurador.ProcessarAsync(org);
            Assert.Equal("restaurada", Assert.Single(await MesesArquivadosAsync(client, t.Dono)).Situacao);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA, "coluna_nova"));
        }
        finally
        {
            await AlterarEsquemaAsync("ALTER TABLE pagamentos DROP COLUMN IF EXISTS coluna_nova");
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    [Fact]
    public async Task A_restored_month_is_marked_failed_on_a_permanent_insert_error_and_the_next_month_still_comes_back()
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
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro.AddMonths(1)));
            await AlterarEsquemaAsync("ALTER TABLE pagamentos ADD CONSTRAINT recusa_janeiro CHECK (registrado_em >= '2026-02-01') NOT VALID");

            using (var pedido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = FevereiroEJaneiro }))
            {
                Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
                Assert.Equal(FevereiroEJaneiro, (await pedido.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos.Select(p => p.Mes));
            }

            var restaurador = Restaurador(api, pasta);
            await restaurador.ProcessarAsync(org);
            Assert.Equal([("2026-02", "restaurada"), ("2026-01", "falhou")], (await MesesArquivadosAsync(client, t.Dono)).Select(m => (m.Mes, m.Situacao)));
            Assert.Single(await QueryAsync(OrgA, UnitA, "SELECT acao FROM auditoria_registros WHERE acao = 'arquivamento:restauracao-falhou'", r => r.GetString(0)));

            await AlterarEsquemaAsync("ALTER TABLE pagamentos DROP CONSTRAINT recusa_janeiro");
            using (var outra = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                Assert.Equal("pedida", Assert.Single((await outra.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
            }

            await restaurador.ProcessarAsync(org);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
        }
        finally
        {
            await AlterarEsquemaAsync("ALTER TABLE pagamentos DROP CONSTRAINT IF EXISTS recusa_janeiro");
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, true);
            }
        }
    }

    /// <summary>Runs <paramref name="antes"/> right before the Nth call (something that happens while the routine is in the middle of its work).</summary>
    private sealed class NoMeioDaRotina(IUnitOfWork inner, int chamada, Func<Task> antes) : IUnitOfWork
    {
        private int _chamadas;

        public async Task<T> ExecuteAsync<T>(OrganizationContext organization, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _chamadas) == chamada)
            {
                await antes();
            }

            return await inner.ExecuteAsync(organization, work, cancellationToken);
        }
    }

    [Fact]
    public async Task A_restored_month_asked_again_while_the_archiving_is_deleting_it_stops_the_deletion_and_comes_back_whole()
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
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            using (await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                await Restaurador(api, pasta).ProcessarAsync(org);
            }

            await RunAsync("UPDATE restauracoes_arquivo SET restaurada_em = now() - interval '31 days', expira_em = now() - interval '1 day'");

            // Calls: register, freeze, events, refunds... The owner asks right before the 5th: part of the month is already gone.
            var noMeio = new NoMeioDaRotina(
                api.Services.GetRequiredService<IUnitOfWork>(),
                5,
                async () =>
                {
                    using var pedido = await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro });
                    Assert.Equal("pedida", Assert.Single((await pedido.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos).Resultado);
                });
            var arquivador = new ArquivamentoMensal(
                noMeio,
                new CamadaFria(new ArmazenamentoFrioEmDisco(pasta), ChaveMestraDeTeste),
                ActivatorUtilities.CreateInstance<GarantidorDeAgregadosDoMes>(api.Services),
                api.Services.GetRequiredService<Flow4Tech.Kernel.Audit.IAuditLog>(),
                api.Services.GetRequiredService<IClock>(),
                true);
            Assert.Equal(ResultadoDoArquivamento.EmRestauracao, await arquivador.ArquivarMesAsync(org, Janeiro));
            var parcial = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.NotEqual(fotoA["outbox_eventos"], parcial["outbox_eventos"]);
            Assert.Equal(fotoA["comandas"], parcial["comandas"]);

            await Restaurador(api, pasta).ProcessarAsync(org);
            Assert.Equal("restaurada", Assert.Single(await MesesArquivadosAsync(client, t.Dono)).Situacao);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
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
    public async Task A_restored_month_keeps_a_row_that_changed_after_the_export_and_stayed_in_the_database()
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
            await RunAsync($"UPDATE outbox_eventos SET tentativas = 3 WHERE tipo = 'teste.arquivo' AND organizacao_id = '{OrgA:D}' AND ocorrido_em < '2026-01-15'");
            var fotoA = await FotoDoBancoAsync(OrgA, UnitA);
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));

            using (await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = SoJaneiro }))
            {
                await Restaurador(api, pasta).ProcessarAsync(org);
            }

            Assert.Equal("restaurada", Assert.Single(await MesesArquivadosAsync(client, t.Dono)).Situacao);
            AssertFoto(fotoA, await FotoDoBancoAsync(OrgA, UnitA));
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
    public async Task A_restored_month_request_of_several_months_audits_only_after_every_row_so_it_never_deadlocks_with_who_holds_one_of_them()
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
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro));
            Assert.Equal(ResultadoDoArquivamento.Apagado, await Arquivador(api, pasta, apagar: true).ArquivarMesAsync(org, Janeiro.AddMonths(1)));
            using (await SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = FevereiroEJaneiro }))
            {
                await RunAsync("UPDATE restauracoes_arquivo SET estado = 'falhou'");
            }

            // Someone holds the row of February and only then audits; the request (January free, February held) must be waiting WITHOUT the audit chain.
            var resposta = await IntercalacaoDeTravas.AuditarComRivalEsperandoAsync(
                api.Services,
                _ownerConnection,
                org,
                "SELECT 1 FROM restauracoes_arquivo WHERE mes = '2026-02-01' FOR UPDATE",
                () => SendAsync(client, HttpMethod.Post, "/dados/arquivos/restauracoes", t.Dono, new { meses = FevereiroEJaneiro }));
            using (resposta)
            {
                Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
                Assert.Equal([("2026-02", "pedida"), ("2026-01", "pedida")], (await resposta.Content.ReadFromJsonAsync<RestauracaoPedidosBody>())!.Pedidos.Select(p => (p.Mes, p.Resultado)));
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

    [Fact]
    public async Task A_restored_month_round_that_cannot_list_the_organizations_is_logged_and_does_not_throw()
    {
        await using var api = new Api(_appConnection);
        await using var semBanco = Npgsql.NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=x;Password=x;Database=x;Timeout=2");
        var rodada = new RodadaDeRestauracao(Restaurador(api, Path.GetTempPath()), new Flow4Tech.Infrastructure.Data.SalesUnitsDatabase(semBanco), api.Services.GetRequiredService<Flow4Tech.Kernel.Audit.ITechnicalLog>());

        Assert.Null(await Record.ExceptionAsync(() => rodada.RodarAsync(CancellationToken.None)));
    }
}
