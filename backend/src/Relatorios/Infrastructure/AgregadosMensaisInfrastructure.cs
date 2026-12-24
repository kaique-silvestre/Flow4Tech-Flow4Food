using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDeReceitaDoMes
{
    public int Comandas { get; set; }

    public long Bruta { get; set; }
}

internal sealed class LinhaDeEstoqueLida
{
    public Guid InsumoId { get; set; }

    public decimal EntradasQuantidade { get; set; }

    public long EntradasCentavos { get; set; }

    public decimal SaidasQuantidade { get; set; }

    public long SaidasCentavos { get; set; }
}

internal sealed class LinhaDeMes
{
    public DateOnly Mes { get; set; }

    public int Comandas { get; set; }

    public long Bruta { get; set; }

    public string Metodos { get; set; } = "";

    public string Produtos { get; set; } = "";

    public string Despesas { get; set; } = "";

    public string Estoque { get; set; } = "";
}

internal sealed class LinhaDeMesQuente
{
    public Guid UnidadeId { get; set; }

    public DateOnly Mes { get; set; }
}

internal sealed class LinhaDeDia
{
    public DateOnly? Dia { get; set; }
}

internal sealed class LinhaDeUnidade
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class LinhaDePedido
{
    public Guid Id { get; set; }

    public Guid UnidadeId { get; set; }

    public Guid UsuarioId { get; set; }

    public DateOnly De { get; set; }

    public DateOnly Ate { get; set; }

    public bool ComCustos { get; set; }

    public bool ComDespesas { get; set; }

    public string Estado { get; set; } = "";

    public int Progresso { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset? ProntoEm { get; set; }

    public DateTimeOffset? ExpiraEm { get; set; }

    public string? Resultado { get; set; }
}

/// <summary>
/// The monthly aggregates and the requests of long reports on PostgreSQL (tables of migration 0490). The daily figures come from the <c>relatorio_*</c> tables; the stock flows from the ledger, the one operational table
/// read here, and only by the job that closes a month or by a report over days no month covers. Joins the caller's unit of work: RLS filters by organization, nothing here names it.
/// </summary>
public sealed class PostgresAgregadosStore : IAgregadosStore
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public async Task<Agregado> DosDiasAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var receita = await context.Database.SqlQuery<LinhaDeReceitaDoMes>(
            $"""
            SELECT COUNT(*)::int AS "Comandas", COALESCE(SUM(total_centavos), 0)::bigint AS "Bruta"
            FROM relatorio_comandas WHERE unidade_id = {unitId} AND dia BETWEEN {de} AND {ate} AND estado = 'fechada'
            """).SingleAsync(cancellationToken);
        var metodos = await context.Database.SqlQuery<LinhaDeMetodo>(
            $"""
            SELECT metodo AS "Metodo", SUM(pagamentos)::int AS "Pagamentos", SUM(estornos)::int AS "Estornos", SUM(aplicado_centavos)::bigint AS "Aplicado", SUM(estornado_centavos)::bigint AS "Estornado", SUM(gorjeta_centavos)::bigint AS "Gorjeta"
            FROM relatorio_vendas_dia WHERE unidade_id = {unitId} AND dia BETWEEN {de} AND {ate}
            GROUP BY metodo ORDER BY metodo
            """).ToListAsync(cancellationToken);
        var produtos = await context.Database.SqlQuery<LinhaDeProdutoVendido>(
            $"""
            SELECT produto_id AS "ProdutoId", MAX(produto_nome) AS "ProdutoNome", SUM(quantidade)::bigint AS "Quantidade", SUM(receita_centavos)::bigint AS "Receita",
                   COALESCE(SUM(custo_centavos), 0)::bigint AS "Custo", BOOL_AND(custo_centavos IS NOT NULL AND custo_completo) AS "Completo"
            FROM relatorio_itens_vendidos WHERE unidade_id = {unitId} AND dia BETWEEN {de} AND {ate} AND tipo = 'normal'
            GROUP BY produto_id ORDER BY SUM(receita_centavos) DESC, produto_id
            """).ToListAsync(cancellationToken);
        var estoque = await context.Database.SqlQuery<LinhaDeEstoqueLida>(
            $"""
            SELECT insumo_id AS "InsumoId",
                   COALESCE(SUM(quantidade) FILTER (WHERE quantidade > 0), 0)::numeric AS "EntradasQuantidade", COALESCE(SUM(valor_centavos) FILTER (WHERE quantidade > 0), 0)::bigint AS "EntradasCentavos",
                   COALESCE(-SUM(quantidade) FILTER (WHERE quantidade < 0), 0)::numeric AS "SaidasQuantidade", COALESCE(-SUM(valor_centavos) FILTER (WHERE quantidade < 0), 0)::bigint AS "SaidasCentavos"
            FROM estoque_movimentos
            WHERE unidade_id = {unitId} AND criado_em >= ({de}::date)::timestamp AT TIME ZONE 'UTC' AND criado_em < (({ate}::date) + 1)::timestamp AT TIME ZONE 'UTC'
            GROUP BY insumo_id ORDER BY insumo_id
            """).ToListAsync(cancellationToken);
        return new Agregado(
            receita.Comandas,
            receita.Bruta,
            [.. metodos.Select(l => new MetodoAgregado(l.Metodo, l.Pagamentos, l.Estornos, l.Aplicado, l.Estornado, l.Gorjeta))],
            [.. produtos.Select(l => new ProdutoAgregado(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.Receita, l.Custo, l.Completo))],
            [],
            [.. estoque.Select(l => new EstoqueAgregado(l.InsumoId, l.EntradasQuantidade, l.EntradasCentavos, l.SaidasQuantidade, l.SaidasCentavos))]);
    }

    public async Task<IReadOnlyDictionary<DateOnly, Agregado>> MesesAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDeMes>(
            $"""
            SELECT mes AS "Mes", comandas AS "Comandas", bruta_centavos AS "Bruta", metodos::text AS "Metodos", produtos::text AS "Produtos", despesas::text AS "Despesas", estoque::text AS "Estoque"
            FROM relatorio_mes WHERE unidade_id = {unitId} AND mes BETWEEN {de} AND {ate} ORDER BY mes
            """).ToListAsync(cancellationToken);
        return linhas.ToDictionary(
            l => l.Mes,
            l => new Agregado(
                l.Comandas,
                l.Bruta,
                JsonSerializer.Deserialize<List<MetodoAgregado>>(l.Metodos, Json)!,
                JsonSerializer.Deserialize<List<ProdutoAgregado>>(l.Produtos, Json)!,
                JsonSerializer.Deserialize<List<DespesaAgregada>>(l.Despesas, Json)!,
                JsonSerializer.Deserialize<List<EstoqueAgregado>>(l.Estoque, Json)!));
    }

    public async Task<bool> GravarMesAsync(Guid organizationId, Guid unitId, DateOnly mes, Agregado agregado, DateTimeOffset geradoEm, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agregado);
        await using var context = Contexto(organizationId);
        var (metodos, produtos, despesas, estoque) = (JsonSerializer.Serialize(agregado.Metodos, Json), JsonSerializer.Serialize(agregado.Produtos, Json), JsonSerializer.Serialize(agregado.Despesas, Json), JsonSerializer.Serialize(agregado.Estoque, Json));
        return await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO relatorio_mes (organizacao_id, unidade_id, mes, gerado_em, comandas, bruta_centavos, metodos, produtos, despesas, estoque)
            VALUES ({organizationId}, {unitId}, {mes}, {geradoEm}, {agregado.Comandas}, {agregado.BrutaCentavos}, {metodos}::jsonb, {produtos}::jsonb, {despesas}::jsonb, {estoque}::jsonb)
            ON CONFLICT (organizacao_id, unidade_id, mes) DO UPDATE
              SET gerado_em = EXCLUDED.gerado_em, comandas = EXCLUDED.comandas, bruta_centavos = EXCLUDED.bruta_centavos, metodos = EXCLUDED.metodos, produtos = EXCLUDED.produtos, despesas = EXCLUDED.despesas, estoque = EXCLUDED.estoque
              WHERE NOT relatorio_mes.congelado
            """,
            cancellationToken) > 0;
    }

    public async Task<IReadOnlyCollection<DateOnly>> MesesGravadosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDeMesQuente>($"""SELECT unidade_id AS "UnidadeId", mes AS "Mes" FROM relatorio_mes WHERE unidade_id = {unitId}""").ToListAsync(cancellationToken)).Select(l => l.Mes)];
    }

    public async Task<IReadOnlyList<(Guid UnidadeId, DateOnly Mes)>> MesesQuentesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDeMesQuente>($"""SELECT unidade_id AS "UnidadeId", mes AS "Mes" FROM relatorio_mes WHERE NOT congelado ORDER BY unidade_id, mes""").ToListAsync(cancellationToken)).Select(l => (l.UnidadeId, l.Mes))];
    }

    public async Task<DateOnly?> PrimeiroDiaComVendasAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<LinhaDeDia>($"""SELECT MIN(dia) AS "Dia" FROM relatorio_vendas_dia WHERE unidade_id = {unitId}""").SingleAsync(cancellationToken)).Dia;
    }

    public async Task<IReadOnlyList<(Guid UnidadeId, string Nome)>> UnidadesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDeUnidade>($"""SELECT id AS "Id", nome AS "Nome" FROM unidades ORDER BY nome, id""").ToListAsync(cancellationToken)).Select(l => (l.Id, l.Nome))];
    }

    public async Task InserirPedidoAsync(Guid organizationId, PedidoDeRelatorio pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO relatorio_pedidos (organizacao_id, id, unidade_id, usuario_id, de, ate, com_custos, com_despesas, estado, progresso, criado_em)
            VALUES ({organizationId}, {pedido.Id}, {pedido.UnidadeId}, {pedido.UsuarioId}, {pedido.De}, {pedido.Ate}, {pedido.ComCustos}, {pedido.ComDespesas}, {EstadosDoPedido.Pendente}, 0, {pedido.CriadoEm})
            """,
            cancellationToken);
    }

    public async Task<PedidoDeRelatorio?> ObterPedidoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDePedido>($"""SELECT id AS "Id", unidade_id AS "UnidadeId", usuario_id AS "UsuarioId", de AS "De", ate AS "Ate", com_custos AS "ComCustos", com_despesas AS "ComDespesas", estado AS "Estado", progresso AS "Progresso", criado_em AS "CriadoEm", pronto_em AS "ProntoEm", expira_em AS "ExpiraEm", resultado::text AS "Resultado" FROM relatorio_pedidos WHERE id = {id}""").ToListAsync(cancellationToken);
        return linhas.Select(Mapa).SingleOrDefault();
    }

    public async Task<PedidoDeRelatorio?> AcharPedidoAsync(Guid organizationId, PedidoDeRelatorio igual, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(igual);
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDePedido>(
            $"""
            SELECT id AS "Id", unidade_id AS "UnidadeId", usuario_id AS "UsuarioId", de AS "De", ate AS "Ate", com_custos AS "ComCustos", com_despesas AS "ComDespesas", estado AS "Estado", progresso AS "Progresso", criado_em AS "CriadoEm", pronto_em AS "ProntoEm", expira_em AS "ExpiraEm", resultado::text AS "Resultado" FROM relatorio_pedidos WHERE unidade_id = {igual.UnidadeId} AND usuario_id = {igual.UsuarioId} AND de = {igual.De} AND ate = {igual.Ate} AND com_custos = {igual.ComCustos} AND com_despesas = {igual.ComDespesas}
              AND estado IN ('pendente', 'pronto') AND (expira_em IS NULL OR expira_em > {agora}) ORDER BY criado_em DESC LIMIT 1
            """).ToListAsync(cancellationToken);
        return linhas.Select(Mapa).SingleOrDefault();
    }

    public async Task<IReadOnlyList<PedidoDeRelatorio>> PedidosPendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return [.. (await context.Database.SqlQuery<LinhaDePedido>($"""SELECT id AS "Id", unidade_id AS "UnidadeId", usuario_id AS "UsuarioId", de AS "De", ate AS "Ate", com_custos AS "ComCustos", com_despesas AS "ComDespesas", estado AS "Estado", progresso AS "Progresso", criado_em AS "CriadoEm", pronto_em AS "ProntoEm", expira_em AS "ExpiraEm", resultado::text AS "Resultado" FROM relatorio_pedidos WHERE unidade_id = {unitId} AND estado = 'pendente' ORDER BY criado_em, id""").ToListAsync(cancellationToken)).Select(Mapa)];
    }

    public async Task AtualizarProgressoAsync(Guid organizationId, Guid id, int progresso, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_pedidos SET progresso = {progresso} WHERE id = {id} AND estado = 'pendente'", cancellationToken);
    }

    public async Task ConcluirPedidoAsync(Guid organizationId, Guid id, PeriodoLongo resultado, DateTimeOffset prontoEm, DateTimeOffset expiraEm, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var json = JsonSerializer.Serialize(resultado, Json);
        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE relatorio_pedidos SET estado = 'pronto', progresso = 100, pronto_em = {prontoEm}, expira_em = {expiraEm}, resultado = {json}::jsonb WHERE id = {id} AND estado = 'pendente'",
            cancellationToken);
    }

    public async Task FalharPedidoAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_pedidos SET estado = 'falhou' WHERE id = {id} AND estado = 'pendente'", cancellationToken);
    }

    public async Task<int> ExpirarPedidosAsync(Guid organizationId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return await context.Database.ExecuteSqlAsync($"UPDATE relatorio_pedidos SET estado = 'expirado', resultado = NULL WHERE estado = 'pronto' AND expira_em <= {agora}", cancellationToken);
    }

    private static PedidoDeRelatorio Mapa(LinhaDePedido l) =>
        new(l.Id, l.UnidadeId, l.UsuarioId, l.De, l.Ate, l.ComCustos, l.ComDespesas, l.Estado, l.Progresso, l.CriadoEm, l.ProntoEm, l.ExpiraEm, l.Resultado is null ? null : JsonSerializer.Deserialize<PeriodoLongo>(l.Resultado, Json));

    private static RelatoriosDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}
