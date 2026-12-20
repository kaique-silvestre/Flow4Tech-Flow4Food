using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDeDiaLegado
{
    public DateOnly Dia { get; set; }

    public long Total { get; set; }

    public int? Comandas { get; set; }
}

internal sealed class LinhaDeLegado
{
    public DateOnly Dia { get; set; }

    public string Dimensao { get; set; } = "";

    public string Nome { get; set; } = "";

    public string NomeChave { get; set; } = "";

    public Guid? ReferenciaId { get; set; }

    public string? MetodoChave { get; set; }

    public long Quantidade { get; set; }

    public long Valor { get; set; }
}

internal sealed class NomeDeUnidadeLido
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = string.Empty;
}

internal sealed class DiaDoPeriodoLido
{
    public DateOnly Dia { get; set; }

    public long Total { get; set; }

    public int? Comandas { get; set; }

    public bool EmConflito { get; set; }

    public bool TemProdutos { get; set; }

    public bool TemMetodos { get; set; }

    public bool TemGarcons { get; set; }

    public bool GarconsSemComandas { get; set; }
}

internal sealed class DiaSimples
{
    public DateOnly Dia { get; set; }
}

/// <summary>
/// The history imported from the old system (F4-0254) on PostgreSQL: its OWN tables <c>relatorio_legado_dias</c> and <c>relatorio_legado_linhas</c>, which the read model's rebuild does not delete. The reads for the
/// reports run in a read-only transaction with a timeout; the reads the importer needs do not (the apply writes in the same unit of work). RLS filters by organization; no query names it.
/// </summary>
public sealed class PostgresHistoricoLegadoStore : IHistoricoLegadoStore
{
    public async Task<IReadOnlyList<DiaLegado>> DiasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0)
        {
            return [];
        }

        var datas = dias.ToArray();
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var cabecalhos = await context.Database.SqlQuery<LinhaDeDiaLegado>(
            $"""SELECT dia AS "Dia", total_centavos AS "Total", comandas AS "Comandas" FROM relatorio_legado_dias WHERE unidade_id = {unitId} AND dia = ANY({datas}) ORDER BY dia""").ToListAsync(cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeLegado>(
            $"""
            SELECT dia AS "Dia", dimensao AS "Dimensao", nome AS "Nome", nome_chave AS "NomeChave", referencia_id AS "ReferenciaId", metodo_chave AS "MetodoChave", quantidade AS "Quantidade", valor_centavos AS "Valor"
            FROM relatorio_legado_linhas WHERE unidade_id = {unitId} AND dia = ANY({datas}) ORDER BY dia, dimensao, nome_chave
            """).ToListAsync(cancellationToken);
        return [.. cabecalhos.Select(c => new DiaLegado(c.Dia, c.Total, c.Comandas, [.. linhas.Where(l => l.Dia == c.Dia).Select(Mapa)]))];
    }

    public async Task<IReadOnlySet<DateOnly>> DiasComVendaNovaAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0)
        {
            return new HashSet<DateOnly>();
        }

        var datas = dias.ToArray();
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var achados = await context.Database.SqlQuery<DiaSimples>(
            $"""
            SELECT dia AS "Dia" FROM relatorio_comandas WHERE unidade_id = {unitId} AND dia = ANY({datas})
            UNION
            SELECT dia AS "Dia" FROM relatorio_vendas_dia WHERE unidade_id = {unitId} AND dia = ANY({datas})
            """).ToListAsync(cancellationToken);
        return achados.Select(a => a.Dia).ToHashSet();
    }

    public async Task<bool> GravarDiaAsync(Guid organizationId, Guid unitId, DiaLegado dia, Guid usuarioId, DateTimeOffset quando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dia);
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var gravados = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO relatorio_legado_dias (organizacao_id, unidade_id, dia, total_centavos, comandas, importado_por, importado_em)
            VALUES ({organizationId}, {unitId}, {dia.Dia}, {dia.TotalCentavos}, {dia.Comandas}, {usuarioId}, {quando})
            ON CONFLICT (organizacao_id, unidade_id, dia) DO NOTHING
            """,
            cancellationToken);
        if (gravados == 0)
        {
            return false;
        }

        foreach (var l in dia.Linhas)
        {
            _ = await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO relatorio_legado_linhas (organizacao_id, unidade_id, dia, dimensao, nome_chave, nome, referencia_id, metodo_chave, quantidade, valor_centavos)
                VALUES ({organizationId}, {unitId}, {dia.Dia}, {l.Dimensao}, {l.NomeChave}, {l.Nome}, {l.ReferenciaId}, {l.MetodoChave}, {l.Quantidade}, {l.ValorCentavos})
                """,
                cancellationToken);
        }

        return true;
    }

    public async Task<int> ExcluirDiasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<DateOnly> dias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dias);
        if (dias.Count == 0)
        {
            return 0;
        }

        var datas = dias.ToArray();
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_legado_linhas WHERE unidade_id = {unitId} AND dia = ANY({datas})", cancellationToken);
        return await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_legado_dias WHERE unidade_id = {unitId} AND dia = ANY({datas})", cancellationToken);
    }

    public async Task<IReadOnlyList<DiaLegadoDoPeriodo>> DiasDoPeriodoAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<DiaDoPeriodoLido>(
            $"""
            SELECT d.dia AS "Dia", d.total_centavos AS "Total", d.comandas AS "Comandas",
                   (EXISTS (SELECT 1 FROM relatorio_comandas c WHERE c.unidade_id = d.unidade_id AND c.dia = d.dia)
                    OR EXISTS (SELECT 1 FROM relatorio_vendas_dia v WHERE v.unidade_id = d.unidade_id AND v.dia = d.dia)) AS "EmConflito",
                   EXISTS (SELECT 1 FROM relatorio_legado_linhas l WHERE l.unidade_id = d.unidade_id AND l.dia = d.dia AND l.dimensao = 'produto') AS "TemProdutos",
                   EXISTS (SELECT 1 FROM relatorio_legado_linhas l WHERE l.unidade_id = d.unidade_id AND l.dia = d.dia AND l.dimensao = 'metodo') AS "TemMetodos",
                   EXISTS (SELECT 1 FROM relatorio_legado_linhas l WHERE l.unidade_id = d.unidade_id AND l.dia = d.dia AND l.dimensao = 'garcom') AS "TemGarcons",
                   EXISTS (SELECT 1 FROM relatorio_legado_linhas l WHERE l.unidade_id = d.unidade_id AND l.dia = d.dia AND l.dimensao = 'garcom' AND l.quantidade = 0 AND l.valor_centavos > 0) AS "GarconsSemComandas"
            FROM relatorio_legado_dias d
            WHERE d.unidade_id = {unitId} AND d.dia BETWEEN {de} AND {ate}
            ORDER BY d.dia
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new DiaLegadoDoPeriodo(l.Dia, l.Total, l.Comandas, l.EmConflito, l.TemProdutos, l.TemMetodos, l.TemGarcons, l.GarconsSemComandas))];
    }

    public async Task<DiaLegado?> DiaAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var cabecalho = (await context.Database.SqlQuery<LinhaDeDiaLegado>(
            $"""SELECT dia AS "Dia", total_centavos AS "Total", comandas AS "Comandas" FROM relatorio_legado_dias WHERE unidade_id = {unitId} AND dia = {dia}""").ToListAsync(cancellationToken)).SingleOrDefault();
        if (cabecalho is null)
        {
            return null;
        }

        var linhas = await context.Database.SqlQuery<LinhaDeLegado>(
            $"""
            SELECT dia AS "Dia", dimensao AS "Dimensao", nome AS "Nome", nome_chave AS "NomeChave", referencia_id AS "ReferenciaId", metodo_chave AS "MetodoChave", quantidade AS "Quantidade", valor_centavos AS "Valor"
            FROM relatorio_legado_linhas WHERE unidade_id = {unitId} AND dia = {dia} ORDER BY dimensao, nome_chave
            """).ToListAsync(cancellationToken);
        return new DiaLegado(cabecalho.Dia, cabecalho.Total, cabecalho.Comandas, [.. linhas.Select(Mapa)]);
    }

    public async Task<IReadOnlyList<LinhaLegada>> SomaPorDimensaoAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, string dimensao, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeLegado>(
            $"""
            SELECT MIN(dia) AS "Dia", dimensao AS "Dimensao", MIN(nome) AS "Nome", MIN(nome_chave) AS "NomeChave", referencia_id AS "ReferenciaId", MIN(metodo_chave) AS "MetodoChave",
                   SUM(quantidade)::bigint AS "Quantidade", SUM(valor_centavos)::bigint AS "Valor"
            FROM relatorio_legado_linhas
            WHERE unidade_id = {unitId} AND dia BETWEEN {de} AND {ate} AND dimensao = {dimensao}
              AND NOT EXISTS (SELECT 1 FROM relatorio_comandas c WHERE c.unidade_id = relatorio_legado_linhas.unidade_id AND c.dia = relatorio_legado_linhas.dia)
              AND NOT EXISTS (SELECT 1 FROM relatorio_vendas_dia v WHERE v.unidade_id = relatorio_legado_linhas.unidade_id AND v.dia = relatorio_legado_linhas.dia)
            GROUP BY dimensao, referencia_id, CASE WHEN referencia_id IS NULL THEN nome_chave END
            ORDER BY SUM(valor_centavos) DESC, MIN(nome_chave)
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NomesDeUnidadesAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var lista = ids.ToArray();
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<NomeDeUnidadeLido>($"SELECT id AS \"Id\", nome AS \"Nome\" FROM unidades WHERE id = ANY({lista})").ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.Id, l => l.Nome);
    }

    private static LinhaLegada Mapa(LinhaDeLegado l) => new(l.Dimensao, l.Nome, l.NomeChave, l.ReferenciaId, l.MetodoChave, l.Quantidade, l.Valor);

    private static async Task<RelatoriosDbContext> SomenteLeituraAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL statement_timeout = '15s'", cancellationToken);
        return context;
    }
}
