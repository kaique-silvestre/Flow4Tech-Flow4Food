using System.Text.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Cozinha.Infrastructure;

internal sealed class NaCozinhaRow
{
    public Guid Id { get; set; }

    public Guid? RodadaId { get; set; }

    public Guid ComandaId { get; set; }

    public string Etapa { get; set; } = "";

    public int Quantidade { get; set; }

    public string? Observacao { get; set; }

    public bool Iniciado { get; set; }
}

internal sealed class PedidoRow
{
    public Guid Id { get; set; }

    public long Versao { get; set; }

    public Guid ComandaId { get; set; }

    public Guid RodadaId { get; set; }

    public Guid? PracaId { get; set; }

    public DateTimeOffset EnviadoEm { get; set; }

    public DateTimeOffset? ReenviadoEm { get; set; }
}

internal sealed class TransicaoRow
{
    public string Acao { get; set; } = "";

    public Guid AlvoId { get; set; }

    public Guid PedidoId { get; set; }

    public Guid ItemId { get; set; }

    public string De { get; set; } = "";

    public string Para { get; set; } = "";

    public Guid UsuarioId { get; set; }

    public DateTimeOffset Em { get; set; }
}

internal sealed class EtapaNoResumoRow
{
    public Guid ItemId { get; set; }

    public Guid ComandaId { get; set; }

    public Guid PedidoId { get; set; }

    public DateTimeOffset EnviadoEm { get; set; }

    public string Etapa { get; set; } = "";
}

internal sealed class ItemNaFilaRow
{
    public Guid ItemId { get; set; }

    public Guid PedidoId { get; set; }

    public Guid ProdutoId { get; set; }

    public string ProdutoNome { get; set; } = "";

    public int Quantidade { get; set; }

    public string[] Opcoes { get; set; } = [];

    public string? Observacao { get; set; }

    public int? Assento { get; set; }

    public string Etapa { get; set; } = "";

    public DateTimeOffset EtapaEm { get; set; }

    public bool Alterado { get; set; }

    public bool? Ciente { get; set; }

    public string? Motivo { get; set; }

    public string? Texto { get; set; }
}

/// <summary>The kitchen queue on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresFilaDePreparoStore : IFilaDePreparoStore
{
    public async Task<long> VersaoAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<long>($"""SELECT versao AS "Value" FROM filas_de_preparo WHERE unidade_id = {unitId}""").ToListAsync(cancellationToken)).SingleOrDefault();
    }

    public async Task<long> TravarAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"INSERT INTO filas_de_preparo (organizacao_id, unidade_id, versao) VALUES ({organizationId}, {unitId}, 1) ON CONFLICT DO NOTHING", cancellationToken);
        return (await context.Database.SqlQuery<long>($"""SELECT versao AS "Value" FROM filas_de_preparo WHERE unidade_id = {unitId} FOR UPDATE""").ToListAsync(cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<ItemNaCozinha>> NaCozinhaAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        await using var context = Contexto(organizationId);
        var ids = itemIds.ToArray();
        var rows = await context.Database.SqlQuery<NaCozinhaRow>(
            $"""
            SELECT i.item_id AS "Id", p.rodada_id AS "RodadaId", i.comanda_id AS "ComandaId", i.etapa AS "Etapa", i.quantidade AS "Quantidade", i.observacao AS "Observacao", i.iniciado_em IS NOT NULL OR i.pronto_em IS NOT NULL AS "Iniciado"
            FROM itens_de_preparo i LEFT JOIN pedidos_de_preparo p ON p.organizacao_id = i.organizacao_id AND p.id = i.pedido_id
            WHERE i.item_id = ANY({ids}) OR i.pedido_id IN (
              SELECT irmao.id FROM itens_de_preparo meu
              JOIN pedidos_de_preparo dele ON dele.organizacao_id = meu.organizacao_id AND dele.id = meu.pedido_id
              JOIN pedidos_de_preparo irmao ON irmao.organizacao_id = dele.organizacao_id AND irmao.rodada_id = dele.rodada_id
              WHERE meu.item_id = ANY({ids}))
            """).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ItemNaCozinha(r.Id, r.RodadaId, r.ComandaId, EtapaEmTexto.De(r.Etapa), r.Quantidade, r.Observacao, r.Iniciado))];
    }

    public async Task LevarPedidosAsync(Guid organizationId, Guid rodadaId, Guid paraRodadaId, Guid comandaId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE itens_de_preparo SET comanda_id = {comandaId} WHERE pedido_id IN (SELECT id FROM pedidos_de_preparo WHERE rodada_id = {rodadaId})", cancellationToken);
        await context.Database.ExecuteSqlAsync($"UPDATE pedidos_de_preparo SET rodada_id = {paraRodadaId}, comanda_id = {comandaId}, versao = {versao} WHERE rodada_id = {rodadaId}", cancellationToken);
    }

    public async Task LevarItemAsync(Guid organizationId, Guid unitId, Guid itemId, Guid rodadaId, Guid comandaId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO pedidos_de_preparo (id, organizacao_id, unidade_id, comanda_id, rodada_id, praca_id, enviado_em, versao)
            SELECT {EntityId.New().Value}, organizacao_id, unidade_id, {comandaId}, {rodadaId}, praca_id, enviado_em, {versao} FROM pedidos_de_preparo
            WHERE id = (SELECT pedido_id FROM itens_de_preparo WHERE item_id = {itemId})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE itens_de_preparo SET comanda_id = {comandaId}, pedido_id = (
              SELECT novo.id FROM pedidos_de_preparo novo
              JOIN pedidos_de_preparo velho ON velho.organizacao_id = novo.organizacao_id AND velho.praca_id IS NOT DISTINCT FROM novo.praca_id
              WHERE velho.id = itens_de_preparo.pedido_id AND novo.rodada_id = {rodadaId})
            WHERE item_id = {itemId}
            """,
            cancellationToken);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
    }

    public async Task InserirAsync(Guid organizationId, Guid unitId, Guid comandaId, NovoItemDePreparo novo, long versao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(novo);
        await using var context = Contexto(organizationId);
        var i = novo.Item;
        Guid? pedido = null;
        if (novo.Passa)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO pedidos_de_preparo (id, organizacao_id, unidade_id, comanda_id, rodada_id, praca_id, enviado_em, versao)
                VALUES ({EntityId.New().Value}, {organizationId}, {unitId}, {comandaId}, {i.RodadaId}, {novo.PracaId}::uuid, {i.EnviadaEm}, {versao}) ON CONFLICT DO NOTHING
                """,
                cancellationToken);
            pedido = (await context.Database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM pedidos_de_preparo WHERE rodada_id = {i.RodadaId} AND praca_id IS NOT DISTINCT FROM {novo.PracaId}::uuid""").ToListAsync(cancellationToken)).Single();
        }

        var (etapa, entregueEm, opcoes) = (EtapaEmTexto.Para(novo.Passa ? EtapaDoItem.Novo : EtapaDoItem.Entregue), novo.Passa ? (DateTimeOffset?)null : i.EnviadaEm, i.Opcoes.ToArray());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO itens_de_preparo (item_id, organizacao_id, unidade_id, comanda_id, pedido_id, produto_id, produto_nome, posicao, quantidade, opcoes, observacao, assento, enviado_em, etapa, etapa_em, entregue_em)
            VALUES ({i.Id}, {organizationId}, {unitId}, {comandaId}, {pedido}::uuid, {i.ProdutoId}, {i.ProdutoNome}, {i.Posicao}, {i.Quantidade}, {opcoes}, {i.Observacao}::text, {i.Assento}::integer, {i.EnviadaEm}, {etapa}, {i.EnviadaEm}, {entregueEm}::timestamptz)
            """,
            cancellationToken);
        await TocarPedidoDoItemAsync(context, i.Id, versao, cancellationToken);
    }

    public async Task AlterarConteudoAsync(Guid organizationId, Guid itemId, int quantidade, string? observacao, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE itens_de_preparo SET quantidade = {quantidade}, observacao = {observacao}::text, alterado = true WHERE item_id = {itemId}", cancellationToken);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
    }

    public async Task CancelarAsync(Guid organizationId, Guid itemId, DateTimeOffset now, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE itens_de_preparo SET ciente = (pedido_id IS NULL OR etapa IN ('entregue', 'recusado')), etapa = 'cancelado', etapa_em = {now} WHERE item_id = {itemId}", cancellationToken);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
    }

    public async Task MarcarCienteAsync(Guid organizationId, Guid itemId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE itens_de_preparo SET ciente = true WHERE item_id = {itemId} AND etapa = 'cancelado'", cancellationToken);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
    }

    public async Task RetirarAsync(Guid organizationId, Guid itemId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await TocarPedidoDoItemAsync(context, itemId, versao, cancellationToken);
        await context.Database.ExecuteSqlAsync($"DELETE FROM itens_de_preparo WHERE item_id = {itemId}", cancellationToken);
    }

    public async Task<int> TocarAsync(Guid organizationId, Guid comandaId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"UPDATE pedidos_de_preparo SET versao = {versao} WHERE comanda_id = {comandaId}", cancellationToken);
    }

    public async Task GravarVersaoAsync(Guid organizationId, Guid unitId, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE filas_de_preparo SET versao = {versao} WHERE unidade_id = {unitId}", cancellationToken);
    }

    public async Task<IReadOnlyList<PedidoNaFila>> NaFilaAsync(Guid organizationId, Guid unitId, Guid? pracaId, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var pedidos = await PedidosNaFila(context, unitId, pracaId, limite).ToListAsync(cancellationToken);
        return await ComItensAsync(context, pedidos, cancellationToken);
    }

    public async Task<PedidoNaFila?> AcharPedidoAsync(Guid organizationId, Guid unitId, Guid? pedidoId, Guid? itemId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var pedidos = await context.Database.SqlQuery<PedidoRow>(
            $"""
            SELECT id AS "Id", versao AS "Versao", comanda_id AS "ComandaId", rodada_id AS "RodadaId", praca_id AS "PracaId", enviado_em AS "EnviadoEm", reenviado_em AS "ReenviadoEm" FROM pedidos_de_preparo
            WHERE unidade_id = {unitId} AND id = COALESCE({pedidoId}::uuid, (SELECT pedido_id FROM itens_de_preparo WHERE item_id = {itemId}::uuid))
            """).ToListAsync(cancellationToken);
        return (await ComItensAsync(context, pedidos, cancellationToken)).SingleOrDefault();
    }

    public async Task<TransicaoDePreparo?> AcharAcaoAsync(Guid organizationId, Guid acaoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var r = (await context.Database.SqlQuery<TransicaoRow>(
            $"""
            SELECT acao AS "Acao", alvo_id AS "AlvoId", pedido_id AS "PedidoId", item_id AS "ItemId", de AS "De", para AS "Para", usuario_id AS "UsuarioId", em AS "Em"
            FROM transicoes_de_preparo WHERE acao_id = {acaoId} LIMIT 1
            """).ToListAsync(cancellationToken)).SingleOrDefault();
        return r is null ? null : new TransicaoDePreparo(acaoId, AcaoEmTexto.De(r.Acao), r.AlvoId, r.PedidoId, r.ItemId, EtapaEmTexto.De(r.De), EtapaEmTexto.De(r.Para), r.UsuarioId, r.Em);
    }

    public async Task<Guid?> AcharReenvioAsync(Guid organizationId, Guid acaoId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<Guid?>($"""SELECT pedido_id AS "Value" FROM reenvios_de_preparo WHERE acao_id = {acaoId}""").ToListAsync(cancellationToken)).SingleOrDefault();
    }

    public async Task ReenviarAsync(Guid organizationId, Guid unitId, Guid pedidoId, Guid acaoId, Guid usuarioId, DateTimeOffset em, long versao, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"INSERT INTO reenvios_de_preparo (organizacao_id, acao_id, unidade_id, pedido_id, usuario_id, em) VALUES ({organizationId}, {acaoId}, {unitId}, {pedidoId}, {usuarioId}, {em})", cancellationToken);
        await context.Database.ExecuteSqlAsync($"UPDATE pedidos_de_preparo SET reenviado_em = {em}, versao = {versao} WHERE id = {pedidoId}", cancellationToken);
    }

    public async Task TransitarAsync(Guid organizationId, Guid unitId, IReadOnlyList<TransicaoDePreparo> transicoes, long versao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transicoes);
        await using var context = Contexto(organizationId);
        foreach (var t in transicoes)
        {
            var (acao, de, para) = (AcaoEmTexto.Para(t.Acao), EtapaEmTexto.Para(t.De), EtapaEmTexto.Para(t.Para));
            var (motivo, texto) = (t.Recusa?.Motivo, t.Recusa?.Texto);
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO transicoes_de_preparo (id, organizacao_id, unidade_id, acao_id, acao, alvo_id, pedido_id, item_id, de, para, usuario_id, em, motivo, texto)
                VALUES ({EntityId.New().Value}, {organizationId}, {unitId}, {t.AcaoId}, {acao}, {t.AlvoId}, {t.PedidoId}, {t.ItemId}, {de}, {para}, {t.UsuarioId}, {t.Em}, {motivo}::text, {texto}::text)
                """,
                cancellationToken);

            // The instants say when the item last reached each step it is at or past; going back clears the ones it is no longer past.
            await context.Database.ExecuteSqlAsync(
                $"""
                UPDATE itens_de_preparo SET etapa = {para}, etapa_em = {t.Em},
                  iniciado_em = CASE WHEN {para} = 'novo' THEN NULL WHEN {para} = 'em-preparo' THEN COALESCE(iniciado_em, {t.Em}) ELSE iniciado_em END,
                  pronto_em = CASE WHEN {para} IN ('novo', 'em-preparo') THEN NULL WHEN {para} = 'pronto' THEN COALESCE(pronto_em, {t.Em}) ELSE pronto_em END,
                  entregue_em = CASE WHEN {para} = 'entregue' THEN {t.Em} ELSE NULL END
                WHERE item_id = {t.ItemId}
                """,
                cancellationToken);
        }

        var pedido = transicoes[0].PedidoId;
        await context.Database.ExecuteSqlAsync($"UPDATE pedidos_de_preparo SET versao = {versao} WHERE id = {pedido}", cancellationToken);
    }

    public async Task<IReadOnlyList<VersaoDoPedido>> VersoesNaFilaAsync(Guid organizationId, Guid unitId, Guid? pracaId, int limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await PedidosNaFila(context, unitId, pracaId, limite).ToListAsync(cancellationToken)).Select(p => new VersaoDoPedido(p.Id, p.Versao, p.ComandaId))];
    }

    public async Task<IReadOnlyList<VersaoDoPedido>> MudadosAsync(Guid organizationId, Guid unitId, Guid? pracaId, long depoisDe, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.SqlQuery<VersaoDoPedido>(
            $"""
            SELECT id AS "PedidoId", versao AS "Versao", comanda_id AS "ComandaId" FROM pedidos_de_preparo
            WHERE unidade_id = {unitId} AND versao > {depoisDe} AND ({pracaId}::uuid IS NULL OR praca_id = {pracaId}::uuid) ORDER BY versao, id
            """).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EtapaNoResumo>> EtapasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> comandaIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comandaIds);
        await using var context = Contexto(organizationId);
        var ids = comandaIds.ToArray();
        var rows = await context.Database.SqlQuery<EtapaNoResumoRow>(
            $"""
            SELECT i.item_id AS "ItemId", i.comanda_id AS "ComandaId", p.id AS "PedidoId", p.enviado_em AS "EnviadoEm", i.etapa AS "Etapa"
            FROM pedidos_de_preparo p JOIN itens_de_preparo i ON i.organizacao_id = p.organizacao_id AND i.pedido_id = p.id
            WHERE p.unidade_id = {unitId} AND p.id IN (
              SELECT id FROM pedidos_de_preparo WHERE comanda_id = ANY({ids})
              UNION
              SELECT pedido_id FROM itens_de_preparo WHERE unidade_id = {unitId} AND pedido_id IS NOT NULL AND (etapa IN ('novo', 'em-preparo', 'pronto', 'recusado') OR ciente = false))
            ORDER BY p.enviado_em, p.id, i.posicao, i.item_id
            """).ToListAsync(cancellationToken);
        return [.. rows.Select(r => new EtapaNoResumo(r.ItemId, r.ComandaId, r.PedidoId, r.EnviadoEm, EtapaEmTexto.De(r.Etapa)))];
    }

    private static async Task<IReadOnlyList<PedidoNaFila>> ComItensAsync(CozinhaDbContext context, IReadOnlyList<PedidoRow> pedidos, CancellationToken cancellationToken)
    {
        var ids = pedidos.Select(p => p.Id).ToArray();
        var itens = (await context.Database.SqlQuery<ItemNaFilaRow>(
            $"""
            SELECT i.item_id AS "ItemId", i.pedido_id AS "PedidoId", produto_id AS "ProdutoId", produto_nome AS "ProdutoNome", quantidade AS "Quantidade", opcoes AS "Opcoes", observacao AS "Observacao", assento AS "Assento",
                   etapa AS "Etapa", etapa_em AS "EtapaEm", alterado AS "Alterado", ciente AS "Ciente", recusa.motivo AS "Motivo", recusa.texto AS "Texto"
            FROM itens_de_preparo i
            LEFT JOIN LATERAL (SELECT motivo, texto FROM transicoes_de_preparo t WHERE i.etapa = 'recusado' AND t.item_id = i.item_id AND t.acao = 'recusar' ORDER BY t.em DESC, t.id DESC LIMIT 1) recusa ON true
            WHERE i.pedido_id = ANY({ids}) ORDER BY posicao, i.item_id
            """).ToListAsync(cancellationToken)).ToLookup(i => i.PedidoId);
        return [.. pedidos.Select(p => new PedidoNaFila(
            p.Id,
            p.Versao,
            p.ComandaId,
            p.RodadaId,
            p.PracaId,
            p.EnviadoEm,
            p.ReenviadoEm,
            [.. itens[p.Id].Select(i => new ItemNaFila(i.ItemId, i.PedidoId, i.ProdutoId, i.ProdutoNome, i.Quantidade, i.Opcoes, i.Observacao, i.Assento, EtapaEmTexto.De(i.Etapa), i.EtapaEm, i.Alterado, i.Ciente, i.Motivo is null ? null : new Recusa(i.Motivo, i.Texto)))]))];
    }

    private static IQueryable<PedidoRow> PedidosNaFila(CozinhaDbContext context, Guid unitId, Guid? pracaId, int limite) => context.Database.SqlQuery<PedidoRow>(
        $"""
        SELECT id AS "Id", versao AS "Versao", comanda_id AS "ComandaId", rodada_id AS "RodadaId", praca_id AS "PracaId", enviado_em AS "EnviadoEm", reenviado_em AS "ReenviadoEm" FROM pedidos_de_preparo
        WHERE unidade_id = {unitId} AND ({pracaId}::uuid IS NULL OR praca_id = {pracaId}::uuid)
          AND id IN (SELECT pedido_id FROM itens_de_preparo WHERE unidade_id = {unitId} AND pedido_id IS NOT NULL AND (etapa IN ('novo', 'em-preparo', 'pronto', 'recusado') OR ciente = false))
        ORDER BY reenviado_em IS NULL, enviado_em, id LIMIT {limite}
        """);

    private static Task<int> TocarPedidoDoItemAsync(CozinhaDbContext context, Guid itemId, long versao, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"UPDATE pedidos_de_preparo SET versao = {versao} WHERE id = (SELECT pedido_id FROM itens_de_preparo WHERE item_id = {itemId})", cancellationToken);

    private static CozinhaDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

/// <summary>
/// One event of the comanda, delivered by the outbox: reconciles the comanda it names inside the dispatcher's transaction. No inbox: repeating it changes nothing.
/// </summary>
internal sealed class ConsumidorDaCozinha(string eventType, FilaDePreparo fila) : IOutboxConsumer
{
    public string Name => "cozinha." + eventType;

    public string EventType => eventType;

    public async Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var alvo = JsonSerializer.Deserialize<Alvo>(message.Payload)!;
        var org = message.Organization.OrganizationId;
        using var unidadeDeTrabalho = TenantUnitOfWork.Adopt(transaction, org);

        // Items that changed comanda are looked for where they are now; a comanda that changed table has the same items somewhere else.
        await fila.ReconciliarAsync(message.Organization with { UnitId = alvo.UnidadeId }, alvo.DestinoId ?? alvo.ComandaId!.Value, alvo.MesaParaId is not null, cancellationToken);
    }

    /// <summary>The fields these events share. The events of a transfer and of a merge name <c>DestinoId</c>, the others <c>ComandaId</c>; only a table move has <c>MesaParaId</c>.</summary>
    private sealed record Alvo(Guid UnidadeId, Guid? ComandaId, Guid? DestinoId, Guid? MesaParaId);
}

internal static class PreparoServices
{
    private static readonly string[] Eventos =
        [RodadaEnviada.Type, RodadaDesfeita.Type, ItemAlterado.Type, ItemCancelado.Type, ComandaCancelada.Type, ComandaTransferida.Type, ComandaJuntada.Type];

    public static void AddPreparo(this IServiceCollection services)
    {
        services.AddSingleton<IFilaDePreparoStore, PostgresFilaDePreparoStore>();
        services.AddSingleton<FilaDePreparo>();
        services.AddSingleton<AvisosDaCozinha>();
        services.AddSingleton<GestaoDoPreparo>();
        services.AddSingleton<ResumoDaCozinha>();
        foreach (var evento in Eventos)
        {
            services.AddSingleton<IOutboxConsumer>(p => new ConsumidorDaCozinha(evento, p.GetRequiredService<FilaDePreparo>()));
        }
    }
}
