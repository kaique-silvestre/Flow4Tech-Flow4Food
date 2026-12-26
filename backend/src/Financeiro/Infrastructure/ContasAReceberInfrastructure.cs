using System.Text.Json;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Pagamentos.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Financeiro.Infrastructure;

/// <summary>The columns of a receivable as the raw queries return them (aliases are the property names).</summary>
internal sealed class ContaReceberRow
{
    public Guid Id { get; set; }

    public Guid UnidadeId { get; set; }

    public string Origem { get; set; } = "";

    public Guid? PagamentoId { get; set; }

    public string? Operadora { get; set; }

    public string? MetodoNome { get; set; }

    public long BrutoCentavos { get; set; }

    public long AbatidoCentavos { get; set; }

    public int TaxaBp { get; set; }

    public long TaxaFixaCentavos { get; set; }

    public long TaxaCentavos { get; set; }

    public long LiquidoCentavos { get; set; }

    public int PrazoDias { get; set; }

    public bool PrazoUtil { get; set; }

    public DateOnly PrevistoEm { get; set; }

    public string Situacao { get; set; } = "";

    public DateTimeOffset CriadaEm { get; set; }

    public string? Descricao { get; set; }

    public Guid? CategoriaId { get; set; }

    public long RecebidoCentavos { get; set; }

    public string? CanceladaMotivo { get; set; }

    public Guid? CriadaPor { get; set; }
}

internal sealed class RepasseAgrupadoRow
{
    public string Operadora { get; set; } = "";

    public DateOnly PrevistoEm { get; set; }

    public int Quantidade { get; set; }

    public long BrutoCentavos { get; set; }

    public long TaxaCentavos { get; set; }

    public long LiquidoCentavos { get; set; }
}

/// <summary>The receivables on PostgreSQL. Joins the caller's unit of work; RLS filters by organization. Raw SQL on purpose: the statements stay visible next to the migration.</summary>
public sealed class PostgresContaReceberStore : IContaReceberStore
{
    public async Task<bool> InserirAsync(Guid organizationId, ContaReceber conta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conta);
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO contas_receber (id, organizacao_id, unidade_id, origem, pagamento_id, operadora, metodo_nome, bruto_centavos, abatido_centavos, taxa_bp, taxa_fixa_centavos, taxa_centavos, liquido_centavos,
                                        prazo_dias, prazo_util, previsto_em, situacao, criada_em, atualizada_em, descricao, categoria_id, recebido_centavos, criada_por)
            VALUES ({conta.Id}, {organizationId}, {conta.UnidadeId}, {conta.Origem}, {conta.PagamentoId}, {conta.Operadora}, {conta.MetodoNome}, {conta.BrutoCentavos}, {conta.AbatidoCentavos}, {conta.TaxaBp},
                    {conta.TaxaFixaCentavos}, {conta.TaxaCentavos}, {conta.LiquidoCentavos}, {conta.PrazoDias}, {conta.PrazoUtil}, {conta.PrevistoEm}, {conta.Situacao}, {conta.CriadaEm}, {conta.CriadaEm}, {conta.Descricao}, {conta.CategoriaId}, {conta.RecebidoCentavos}, {conta.CriadaPor})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<ContaReceber>> ListarAsync(Guid organizationId, Guid unitId, string? situacao, string? operadora, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<ContaReceberRow>(
            $"""
            SELECT id AS "Id", unidade_id AS "UnidadeId", origem AS "Origem", pagamento_id AS "PagamentoId", operadora AS "Operadora", metodo_nome AS "MetodoNome", bruto_centavos AS "BrutoCentavos",
                   abatido_centavos AS "AbatidoCentavos", taxa_bp AS "TaxaBp", taxa_fixa_centavos AS "TaxaFixaCentavos", taxa_centavos AS "TaxaCentavos", liquido_centavos AS "LiquidoCentavos",
                   prazo_dias AS "PrazoDias", prazo_util AS "PrazoUtil", previsto_em AS "PrevistoEm", situacao AS "Situacao", criada_em AS "CriadaEm", descricao AS "Descricao", categoria_id AS "CategoriaId", recebido_centavos AS "RecebidoCentavos", cancelada_motivo AS "CanceladaMotivo", criada_por AS "CriadaPor" FROM contas_receber
             WHERE unidade_id = {unitId}
               AND ({situacao}::text IS NULL OR situacao = {situacao}::text)
               AND ({operadora}::text IS NULL OR COALESCE(operadora, '') = {operadora}::text)
               AND ({de}::date IS NULL OR previsto_em >= {de}::date)
               AND ({ate}::date IS NULL OR previsto_em <= {ate}::date)
             ORDER BY previsto_em, criada_em, id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<IReadOnlyList<ContaReceber>> ListarEncerradasAsync(Guid organizationId, Guid unitId, string? situacao, string? origem, DateOnly? de, DateOnly? ate, int limite, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<ContaReceberRow>(
            $"""
            SELECT id AS "Id", unidade_id AS "UnidadeId", origem AS "Origem", pagamento_id AS "PagamentoId", operadora AS "Operadora", metodo_nome AS "MetodoNome", bruto_centavos AS "BrutoCentavos",
                   abatido_centavos AS "AbatidoCentavos", taxa_bp AS "TaxaBp", taxa_fixa_centavos AS "TaxaFixaCentavos", taxa_centavos AS "TaxaCentavos", liquido_centavos AS "LiquidoCentavos",
                   prazo_dias AS "PrazoDias", prazo_util AS "PrazoUtil", previsto_em AS "PrevistoEm", situacao AS "Situacao", criada_em AS "CriadaEm", descricao AS "Descricao", categoria_id AS "CategoriaId", recebido_centavos AS "RecebidoCentavos", cancelada_motivo AS "CanceladaMotivo", criada_por AS "CriadaPor" FROM contas_receber
             WHERE unidade_id = {unitId}
               AND situacao IN ('baixada', 'cancelada')
               AND ({situacao}::text IS NULL OR situacao = {situacao}::text)
               AND ({origem}::text IS NULL OR origem = {origem}::text)
               AND ({de}::date IS NULL OR previsto_em >= {de}::date)
               AND ({ate}::date IS NULL OR previsto_em <= {ate}::date)
             ORDER BY previsto_em DESC, id DESC
             LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<IReadOnlyList<ContaReceber>> RepassesBaixadosPorDiaAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<ContaReceberRow>(
            $"""
            SELECT DISTINCT ON (previsto_em, COALESCE(operadora, metodo_nome)) id AS "Id", unidade_id AS "UnidadeId", origem AS "Origem", pagamento_id AS "PagamentoId", operadora AS "Operadora", metodo_nome AS "MetodoNome", bruto_centavos AS "BrutoCentavos",
                   abatido_centavos AS "AbatidoCentavos", taxa_bp AS "TaxaBp", taxa_fixa_centavos AS "TaxaFixaCentavos", taxa_centavos AS "TaxaCentavos", liquido_centavos AS "LiquidoCentavos",
                   prazo_dias AS "PrazoDias", prazo_util AS "PrazoUtil", previsto_em AS "PrevistoEm", situacao AS "Situacao", criada_em AS "CriadaEm", descricao AS "Descricao", categoria_id AS "CategoriaId", recebido_centavos AS "RecebidoCentavos", cancelada_motivo AS "CanceladaMotivo", criada_por AS "CriadaPor" FROM contas_receber
             WHERE unidade_id = {unitId}
               AND situacao = 'baixada'
               AND origem = 'repasse'
               AND previsto_em BETWEEN {de} AND {ate}
             ORDER BY previsto_em, COALESCE(operadora, metodo_nome), id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<IReadOnlyList<TotalPorSituacao>> TotaisEncerradasAsync(Guid organizationId, Guid unitId, string? situacao, string? origem, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.SqlQuery<TotalPorSituacao>(
            $"""
            SELECT situacao AS "Situacao", COUNT(*)::int AS "Quantidade", SUM(CASE WHEN origem = 'avulsa' THEN bruto_centavos ELSE liquido_centavos END)::bigint AS "ValorCentavos", 0::bigint AS "SaldoCentavos" FROM contas_receber
             WHERE unidade_id = {unitId}
               AND situacao IN ('baixada', 'cancelada')
               AND ({situacao}::text IS NULL OR situacao = {situacao}::text)
               AND ({origem}::text IS NULL OR origem = {origem}::text)
               AND ({de}::date IS NULL OR previsto_em >= {de}::date)
               AND ({ate}::date IS NULL OR previsto_em <= {ate}::date)
             GROUP BY situacao
            """).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RepasseAgrupado>> AgruparAsync(Guid organizationId, Guid unitId, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<RepasseAgrupadoRow>(
            $"""
            SELECT COALESCE(operadora, '') AS "Operadora", previsto_em AS "PrevistoEm", count(*)::int AS "Quantidade",
                   sum(bruto_centavos)::bigint AS "BrutoCentavos", sum(taxa_centavos)::bigint AS "TaxaCentavos", sum(liquido_centavos)::bigint AS "LiquidoCentavos"
              FROM contas_receber
             WHERE unidade_id = {unitId} AND situacao = 'aberta'
               AND ({de}::date IS NULL OR previsto_em >= {de}::date)
               AND ({ate}::date IS NULL OR previsto_em <= {ate}::date)
             GROUP BY COALESCE(operadora, ''), previsto_em
             ORDER BY previsto_em, COALESCE(operadora, '')
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new RepasseAgrupado(l.Operadora, l.PrevistoEm, l.Quantidade, l.BrutoCentavos, l.TaxaCentavos, l.LiquidoCentavos))];
    }

    public async Task<IReadOnlyList<ContaReceber>> TravarAsync(Guid organizationId, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var ordenados = ids.Distinct().Order().ToArray();

        // Lock first, read second: a read in the same statement as FOR UPDATE keeps the snapshot from before the wait.
        _ = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM contas_receber WHERE id = ANY({ordenados}) ORDER BY id FOR UPDATE
            """).ToListAsync(cancellationToken);
        var linhas = await context.Database.SqlQuery<ContaReceberRow>(
            $"""
            SELECT id AS "Id", unidade_id AS "UnidadeId", origem AS "Origem", pagamento_id AS "PagamentoId", operadora AS "Operadora", metodo_nome AS "MetodoNome", bruto_centavos AS "BrutoCentavos",
                   abatido_centavos AS "AbatidoCentavos", taxa_bp AS "TaxaBp", taxa_fixa_centavos AS "TaxaFixaCentavos", taxa_centavos AS "TaxaCentavos", liquido_centavos AS "LiquidoCentavos",
                   prazo_dias AS "PrazoDias", prazo_util AS "PrazoUtil", previsto_em AS "PrevistoEm", situacao AS "Situacao", criada_em AS "CriadaEm", descricao AS "Descricao", categoria_id AS "CategoriaId", recebido_centavos AS "RecebidoCentavos", cancelada_motivo AS "CanceladaMotivo", criada_por AS "CriadaPor" FROM contas_receber WHERE id = ANY({ordenados}) ORDER BY id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<ContaReceber?> TravarDoPagamentoAsync(Guid organizationId, Guid pagamentoId, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM contas_receber WHERE pagamento_id = {pagamentoId} FOR UPDATE
            """).ToListAsync(cancellationToken);
        var linha = await context.Database.SqlQuery<ContaReceberRow>(
            $"""
            SELECT id AS "Id", unidade_id AS "UnidadeId", origem AS "Origem", pagamento_id AS "PagamentoId", operadora AS "Operadora", metodo_nome AS "MetodoNome", bruto_centavos AS "BrutoCentavos",
                   abatido_centavos AS "AbatidoCentavos", taxa_bp AS "TaxaBp", taxa_fixa_centavos AS "TaxaFixaCentavos", taxa_centavos AS "TaxaCentavos", liquido_centavos AS "LiquidoCentavos",
                   prazo_dias AS "PrazoDias", prazo_util AS "PrazoUtil", previsto_em AS "PrevistoEm", situacao AS "Situacao", criada_em AS "CriadaEm", descricao AS "Descricao", categoria_id AS "CategoriaId", recebido_centavos AS "RecebidoCentavos", cancelada_motivo AS "CanceladaMotivo", criada_por AS "CriadaPor" FROM contas_receber WHERE pagamento_id = {pagamentoId}
            """).ToListAsync(cancellationToken);
        return linha.Count == 1 ? Mapa(linha[0]) : null;
    }

    public async Task<bool> AbaterAsync(Guid organizationId, Guid estornoId, ContaReceber depois, long valorCentavos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(depois);
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        var novo = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO contas_receber_abatimentos (organizacao_id, estorno_id, conta_receber_id, valor_centavos, bruto_apos_centavos, criado_em) VALUES ({organizationId}, {estornoId}, {depois.Id}, {valorCentavos}, {depois.BrutoCentavos}, {agora}) ON CONFLICT DO NOTHING",
            cancellationToken);
        if (novo == 0)
        {
            return false;
        }

        _ = await context.Database.ExecuteSqlAsync(
            $"UPDATE contas_receber SET bruto_centavos = {depois.BrutoCentavos}, abatido_centavos = {depois.AbatidoCentavos}, taxa_centavos = {depois.TaxaCentavos}, liquido_centavos = {depois.LiquidoCentavos}, situacao = {depois.Situacao}, atualizada_em = {agora} WHERE id = {depois.Id}",
            cancellationToken);
        return true;
    }

    public async Task BaixarAsync(Guid organizationId, ContaReceber conta, Guid loteId, DateOnly recebidoEm, Guid contaFinanceiraId, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conta);
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO contas_receber_baixas (id, organizacao_id, conta_receber_id, lote_id, liquido_centavos, recebido_em, conta_financeira_id, usuario_id, criada_em) VALUES ({Guid.CreateVersion7()}, {organizationId}, {conta.Id}, {loteId}, {conta.LiquidoCentavos}, {recebidoEm}, {contaFinanceiraId}, {usuarioId}, {agora})",
            cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE contas_receber SET situacao = 'baixada', atualizada_em = {agora} WHERE id = {conta.Id}", cancellationToken);
    }

    public async Task ReceberAsync(Guid organizationId, ContaReceber depois, Guid recebimentoId, long valorCentavos, DateOnly recebidoEm, Guid contaFinanceiraId, Guid usuarioId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(depois);
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync(
            $"INSERT INTO contas_receber_recebimentos (id, organizacao_id, conta_receber_id, valor_centavos, recebido_em, conta_financeira_id, usuario_id, criada_em) VALUES ({recebimentoId}, {organizationId}, {depois.Id}, {valorCentavos}, {recebidoEm}, {contaFinanceiraId}, {usuarioId}, {agora})",
            cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE contas_receber SET recebido_centavos = {depois.RecebidoCentavos}, situacao = {depois.Situacao}, atualizada_em = {agora} WHERE id = {depois.Id}", cancellationToken);
    }

    public async Task CancelarAsync(Guid organizationId, Guid id, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new FinanceiroDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"UPDATE contas_receber SET situacao = 'cancelada', cancelada_motivo = {motivo}, atualizada_em = {agora} WHERE id = {id}", cancellationToken);
    }

    private static ContaReceber Mapa(ContaReceberRow r) =>
        new(r.Id, r.UnidadeId, r.Origem, r.PagamentoId, r.Operadora, r.MetodoNome, r.BrutoCentavos, r.AbatidoCentavos, r.TaxaBp, r.TaxaFixaCentavos, r.TaxaCentavos, r.LiquidoCentavos, r.PrazoDias, r.PrazoUtil, r.PrevistoEm, r.Situacao, r.CriadaEm, r.Descricao, r.CategoriaId, r.RecebidoCentavos, r.CanceladaMotivo, r.CriadaPor);
}

/// <summary>Turns <c>pagamento.registrado</c> of a card or voucher method into the receivable of the operator. Redelivery is harmless (one receivable per payment).</summary>
internal sealed class ContaDoPagamentoRegistrado(GestaoDeContasAReceber contas) : IOutboxConsumer
{
    public string Name => "financeiro.conta-a-receber-do-pagamento";

    public string EventType => PagamentoRegistrado.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<PagamentoRegistrado>(message.Payload)!;
        return contas.GerarDeRepasseAsync(new OrganizationContext(message.Organization.OrganizationId, evento.UnidadeId), evento, message.OccurredAt);
    }
}

/// <summary>Turns <c>pagamento.estornado</c> into the cut (or the cancellation) of the receivable not yet settled.</summary>
internal sealed class ContaDoPagamentoEstornado(GestaoDeContasAReceber contas) : IOutboxConsumer
{
    public string Name => "financeiro.conta-a-receber-do-estorno";

    public string EventType => PagamentoEstornado.Type;

    public Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var evento = JsonSerializer.Deserialize<PagamentoEstornado>(message.Payload)!;
        return contas.AbaterDeEstornoAsync(new OrganizationContext(message.Organization.OrganizationId, evento.UnidadeId), evento);
    }
}
