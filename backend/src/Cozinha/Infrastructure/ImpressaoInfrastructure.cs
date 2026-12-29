using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Cozinha.Infrastructure;

internal sealed class ImpressoraRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public int Largura { get; set; }

    public bool Ativa { get; set; }

    public Guid[] Pracas { get; set; } = [];

    public DateTimeOffset? EstacaoVistaEm { get; set; }

    public DateTimeOffset? UltimaImpressaoEm { get; set; }
}

internal sealed class ItemDoPapelRow
{
    public Guid PedidoId { get; set; }

    public Guid ComandaId { get; set; }

    public Guid? PracaId { get; set; }

    public DateTimeOffset EnviadoEm { get; set; }

    public string? Nome { get; set; }

    public int? Quantidade { get; set; }

    public string[]? Opcoes { get; set; }

    public string? Observacao { get; set; }

    public int? Assento { get; set; }
}

internal sealed class TrabalhoRow
{
    public Guid Id { get; set; }

    public Guid ImpressoraId { get; set; }

    public Guid PedidoId { get; set; }

    public string Tipo { get; set; } = "";

    public string Conteudo { get; set; } = "";

    public int Largura { get; set; }

    public string Estado { get; set; } = "";

    public int Tentativa { get; set; }

    public Guid? EstacaoId { get; set; }

    public TrabalhoDeImpressao Trabalho() => new(Id, ImpressoraId, PedidoId, ImpressaoEmTexto.Tipo(Tipo), Conteudo, Largura, ImpressaoEmTexto.Estado(Estado), Tentativa, EstacaoId);
}

/// <summary>Printers and papers on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresImpressaoStore : IImpressaoStore
{
    public async Task TravarImpressorasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var chave = "cozinha-impressoras:" + unitId.ToString("D");
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<IReadOnlyList<ImpressoraDaUnidade>> ListarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<ImpressoraRow>(
            $"""
            SELECT i.id AS "Id", i.nome AS "Nome", i.largura AS "Largura", i.ativa AS "Ativa", i.estacao_vista_em AS "EstacaoVistaEm",
                   ARRAY(SELECT p.praca_id FROM impressoras_pracas p WHERE p.organizacao_id = i.organizacao_id AND p.impressora_id = i.id) AS "Pracas",
                   (SELECT max(t.confirmado_em) FROM trabalhos_de_impressao t WHERE t.organizacao_id = i.organizacao_id AND t.impressora_id = i.id AND t.estado = 'confirmado') AS "UltimaImpressaoEm"
            FROM impressoras i WHERE i.unidade_id = {unitId} ORDER BY lower(i.nome), i.id
            """).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ImpressoraDaUnidade(new Impressora(r.Id, r.Nome, r.Largura, r.Ativa, r.Pracas.ToHashSet()), r.EstacaoVistaEm, r.UltimaImpressaoEm))];
    }

    public async Task GravarAsync(Guid organizationId, Guid unitId, Impressora impressora, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(impressora);
        await using var context = Contexto(organizationId);
        var pracas = impressora.Pracas.ToArray();
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO impressoras (id, organizacao_id, unidade_id, nome, largura, ativa, criada_em)
            VALUES ({impressora.Id}, {organizationId}, {unitId}, {impressora.Nome}, {impressora.Largura}, {impressora.Ativa}, {now})
            ON CONFLICT (id) DO UPDATE SET nome = excluded.nome, largura = excluded.largura, ativa = excluded.ativa
            """,
            cancellationToken);
        await context.Database.ExecuteSqlAsync($"DELETE FROM impressoras_pracas WHERE impressora_id = {impressora.Id}", cancellationToken);
        await context.Database.ExecuteSqlAsync($"INSERT INTO impressoras_pracas (organizacao_id, impressora_id, praca_id) SELECT {organizationId}, {impressora.Id}, p FROM unnest({pracas}) AS p", cancellationToken);
    }

    public async Task MarcarPresencaAsync(Guid organizationId, Guid impressoraId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE impressoras SET estacao_vista_em = {now} WHERE id = {impressoraId}", cancellationToken);
    }

    public async Task<IReadOnlyList<PedidoParaPapel>> DosItensAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        await using var context = Contexto(organizationId);
        var ids = itemIds.ToArray();
        var rows = await context.Database.SqlQuery<ItemDoPapelRow>(
            $"""
            SELECT p.id AS "PedidoId", p.comanda_id AS "ComandaId", p.praca_id AS "PracaId", p.enviado_em AS "EnviadoEm",
                   i.produto_nome AS "Nome", i.quantidade AS "Quantidade", i.opcoes AS "Opcoes", i.observacao AS "Observacao", i.assento AS "Assento"
            FROM itens_de_preparo i JOIN pedidos_de_preparo p ON p.organizacao_id = i.organizacao_id AND p.id = i.pedido_id
            WHERE i.item_id = ANY({ids}) ORDER BY i.enviado_em, i.posicao, i.item_id
            """).ToListAsync(cancellationToken);
        return Pedidos(rows);
    }

    public async Task<PedidoParaPapel?> DoPedidoAsync(Guid organizationId, Guid unitId, Guid pedidoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<ItemDoPapelRow>(
            $"""
            SELECT p.id AS "PedidoId", p.comanda_id AS "ComandaId", p.praca_id AS "PracaId", p.enviado_em AS "EnviadoEm",
                   i.produto_nome AS "Nome", i.quantidade AS "Quantidade", i.opcoes AS "Opcoes", i.observacao AS "Observacao", i.assento AS "Assento"
            FROM pedidos_de_preparo p LEFT JOIN itens_de_preparo i ON i.organizacao_id = p.organizacao_id AND i.pedido_id = p.id AND i.etapa NOT IN ('cancelado', 'recusado')
            WHERE p.id = {pedidoId} AND p.unidade_id = {unitId} ORDER BY i.posicao, i.item_id
            """).ToListAsync(cancellationToken);
        return Pedidos(rows).SingleOrDefault();
    }

    public async Task<IReadOnlyList<TrabalhoDeImpressao>> DoPedidoTravandoAsync(Guid organizationId, Guid pedidoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<TrabalhoRow>(
            $"""
            SELECT id AS "Id", impressora_id AS "ImpressoraId", pedido_id AS "PedidoId", tipo AS "Tipo", conteudo AS "Conteudo", largura AS "Largura", estado AS "Estado", tentativa AS "Tentativa", estacao_id AS "EstacaoId"
            FROM trabalhos_de_impressao WHERE pedido_id = {pedidoId} ORDER BY id FOR UPDATE
            """).ToListAsync(cancellationToken);
        return [.. rows.Select(r => r.Trabalho())];
    }

    public async Task ReenfileirarAsync(Guid organizationId, Guid trabalhoId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync(
            $"UPDATE trabalhos_de_impressao SET estado = 'pendente', tentativa = tentativa + 1, estacao_id = NULL, entregue_em = NULL, enfileirado_em = {now} WHERE id = {trabalhoId}",
            cancellationToken);
    }

    public async Task<IReadOnlyList<TrabalhoNaEstacao>> ParaEstacaoAsync(Guid organizationId, Guid unitId, Guid impressoraId, Guid estacaoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.SqlQuery<TrabalhoNaEstacao>(
            $"""
            SELECT id AS "Id", tentativa AS "Tentativa" FROM trabalhos_de_impressao
            WHERE unidade_id = {unitId} AND impressora_id = {impressoraId} AND estado IN ('pendente', 'entregue') AND (estado = 'pendente' OR estacao_id = {estacaoId})
            ORDER BY enfileirado_em, id
            """).ToListAsync(cancellationToken);
    }

    public async Task<TrabalhoDeImpressao?> AcharTravandoAsync(Guid organizationId, Guid unitId, Guid trabalhoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<TrabalhoRow>(
            $"""
            SELECT id AS "Id", impressora_id AS "ImpressoraId", pedido_id AS "PedidoId", tipo AS "Tipo", conteudo AS "Conteudo", largura AS "Largura", estado AS "Estado", tentativa AS "Tentativa", estacao_id AS "EstacaoId"
            FROM trabalhos_de_impressao WHERE id = {trabalhoId} AND unidade_id = {unitId} FOR UPDATE
            """).ToListAsync(cancellationToken);
        return rows.SingleOrDefault()?.Trabalho();
    }

    public async Task EntregarAsync(Guid organizationId, Guid trabalhoId, Guid estacaoId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE trabalhos_de_impressao SET estado = 'entregue', estacao_id = {estacaoId}, entregue_em = {now} WHERE id = {trabalhoId}", cancellationToken);
    }

    public async Task ConfirmarAsync(Guid organizationId, Guid trabalhoId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE trabalhos_de_impressao SET estado = 'confirmado', confirmado_em = {now} WHERE id = {trabalhoId}", cancellationToken);
    }

    public async Task<IReadOnlyList<TrabalhoDeImpressao>> VencerAsync(Guid organizationId, Guid unitId, DateTimeOffset limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);

        // A paper being taken or confirmed right now is locked: it is left for the next round.
        var rows = await context.Database.SqlQuery<TrabalhoRow>(
            $"""
            SELECT id AS "Id", impressora_id AS "ImpressoraId", pedido_id AS "PedidoId", tipo AS "Tipo", conteudo AS "Conteudo", largura AS "Largura", estado AS "Estado", tentativa AS "Tentativa", estacao_id AS "EstacaoId"
            FROM trabalhos_de_impressao WHERE unidade_id = {unitId} AND estado IN ('pendente', 'entregue') AND enfileirado_em <= {limite}
            ORDER BY enfileirado_em, id FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.Id).ToArray();
        if (ids.Length > 0)
        {
            await context.Database.ExecuteSqlAsync($"UPDATE trabalhos_de_impressao SET estado = 'falhou' WHERE id = ANY({ids})", cancellationToken);
        }

        return [.. rows.Select(r => r.Trabalho())];
    }

    public async Task<bool> AbrirAlertaAsync(Guid organizationId, Guid impressoraId, Guid trabalhoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"UPDATE impressoras SET alerta_id = {trabalhoId} WHERE id = {impressoraId} AND ativa AND alerta_id IS NULL", cancellationToken) == 1;
    }

    public async Task<Guid?> FecharAlertaAsync(Guid organizationId, Guid impressoraId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var alerta = await context.Database.SqlQuery<Guid>($"""SELECT alerta_id AS "Value" FROM impressoras WHERE id = {impressoraId} AND alerta_id IS NOT NULL FOR UPDATE""").ToListAsync(cancellationToken);
        if (alerta.Count == 0)
        {
            return null;
        }

        await context.Database.ExecuteSqlAsync($"UPDATE impressoras SET alerta_id = NULL WHERE id = {impressoraId}", cancellationToken);
        return alerta[0];
    }

    public async Task<IReadOnlyList<PapelQueFalhou>> FalhasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.SqlQuery<PapelQueFalhou>(
            $"""
            SELECT t.id AS "TrabalhoId", t.pedido_id AS "PedidoId", p.comanda_id AS "ComandaId", t.impressora_id AS "ImpressoraId", p.praca_id AS "PracaId", t.enfileirado_em AS "EnfileiradoEm"
            FROM trabalhos_de_impressao t
            JOIN pedidos_de_preparo p ON p.organizacao_id = t.organizacao_id AND p.id = t.pedido_id
            JOIN impressoras i ON i.organizacao_id = t.organizacao_id AND i.id = t.impressora_id AND i.ativa
            WHERE t.unidade_id = {unitId} AND t.estado = 'falhou'
              AND EXISTS (SELECT 1 FROM itens_de_preparo x WHERE x.organizacao_id = p.organizacao_id AND x.pedido_id = p.id AND x.etapa IN ('novo', 'em-preparo'))
            ORDER BY t.enfileirado_em, t.id LIMIT {limite}
            """).ToListAsync(cancellationToken);
    }

    private static List<PedidoParaPapel> Pedidos(IEnumerable<ItemDoPapelRow> rows) =>
        [.. rows.GroupBy(r => r.PedidoId).Select(g => new PedidoParaPapel(
            g.Key,
            g.First().ComandaId,
            g.First().PracaId,
            g.First().EnviadoEm,
            [.. g.Where(r => r.Nome is not null).Select(r => new ItemDoPapel(r.Nome!, r.Quantidade!.Value, r.Opcoes!, r.Observacao, r.Assento))]))];

    private static CozinhaDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

/// <summary>The printing station as a printer: the paper stays on the list of the unit until a station takes it.</summary>
public sealed class EstacaoDeImpressao : IImpressoraDePreparo
{
    public async Task EnviarAsync(Guid organizationId, Guid unitId, NovoTrabalho trabalho, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trabalho);
        await using var context = new CozinhaDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO trabalhos_de_impressao (id, organizacao_id, unidade_id, impressora_id, pedido_id, tipo, conteudo, largura, estado, criado_em, enfileirado_em)
            VALUES ({trabalho.Id}, {organizationId}, {unitId}, {trabalho.ImpressoraId}, {trabalho.PedidoId}, {ImpressaoEmTexto.Para(trabalho.Tipo)}, {trabalho.Conteudo}, {trabalho.Largura}, 'pendente', {now}, {now})
            """,
            cancellationToken);
    }
}

internal sealed class UnidadesComImpressora(PrinterUnitsDatabase unidades) : IUnidadesComImpressora
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Runs the round of the late papers while the host is up; one at a time, and a failed one is logged and tried again by the next.</summary>
internal sealed class RodadaDeImpressao(Func<ImpressaoDePreparo> impressao, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : BackgroundService
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next one tries again.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (intervalo() is not { } cada)
        {
            return;
        }

        using var relogio = new PeriodicTimer(cada);
        while (await relogio.WaitForNextTickAsync(stoppingToken))
        {
            if (emRepouso())
            {
                continue;
            }

            try
            {
                await impressao().VencerAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // The host is stopping.
            }
            catch (Exception ex)
            {
                log.Write(LogSeverity.Error, "cozinha.impressao.rodada-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
            }
        }
    }
}

public static class ImpressaoServices
{
    /// <summary>The round that finds the papers nobody confirmed; <paramref name="intervalo"/> null turns it off.</summary>
    public static IServiceCollection AddRodadaDeImpressao(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(intervalo);
        services.AddHostedService(provider => new RodadaDeImpressao(provider.GetRequiredService<ImpressaoDePreparo>, provider.GetRequiredService<ITechnicalLog>(), () => intervalo(provider), provider.EmRepouso));
        return services;
    }

    internal static void AddImpressao(this IServiceCollection services)
    {
        services.TryAddSingleton<PrinterUnitsDatabase>();
        services.AddSingleton<IUnidadesComImpressora, UnidadesComImpressora>();
        services.AddSingleton<IImpressaoStore, PostgresImpressaoStore>();
        services.AddSingleton<IImpressoraDePreparo, EstacaoDeImpressao>();
        services.AddSingleton<GestaoDeImpressoras>();
        services.AddSingleton<ImpressaoDePreparo>();
    }
}
