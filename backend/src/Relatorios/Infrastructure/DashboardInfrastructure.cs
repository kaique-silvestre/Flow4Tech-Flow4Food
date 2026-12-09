using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDeLiquido
{
    public DateOnly Dia { get; set; }

    public long Liquido { get; set; }
}

internal sealed class LinhaDeAberta
{
    public Guid ComandaId { get; set; }

    public int Numero { get; set; }

    public Guid? GarcomId { get; set; }

    public DateTimeOffset AbertaEm { get; set; }
}

internal sealed class LinhaDeHora
{
    public int Dow { get; set; }

    public int Hora { get; set; }

    public int Comandas { get; set; }

    public long Total { get; set; }
}

internal sealed class LinhaDeGarcomDoDashboard
{
    public Guid GarcomId { get; set; }

    public int Comandas { get; set; }

    public long Total { get; set; }
}

internal sealed class LinhaDeCaixaAberto
{
    public Guid TurnoId { get; set; }

    public Guid OperadorId { get; set; }

    public DateTimeOffset AbertoEm { get; set; }
}

internal sealed class LinhaDeDivergencia
{
    public int Quantidade { get; set; }

    public long Diferenca { get; set; }

    public DateTimeOffset? Desde { get; set; }
}

internal sealed class LinhaDeWidgets
{
    public Guid PerfilId { get; set; }

    public string Widgets { get; set; } = "";

    public DateTimeOffset AtualizadoEm { get; set; }
}

/// <summary>
/// The dashboard reads that need SQL of their own (F4-0231), still from the read model only, plus the widget choice per profile (table <c>dashboard_widgets_perfil</c>, migration 0231). Joins the caller's unit of
/// work; RLS filters by organization and nothing here names it.
/// </summary>
public sealed class PostgresDashboardStore : IDashboardStore
{
    public async Task<IReadOnlyList<LiquidoDoDia>> LiquidoPorDiaAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeLiquido>(
            $"""
            SELECT dia AS "Dia", (SUM(aplicado_centavos) - SUM(estornado_centavos))::bigint AS "Liquido"
            FROM relatorio_vendas_dia
            WHERE unidade_id = {unitId} AND dia BETWEEN {de} AND {ate}
            GROUP BY dia ORDER BY dia
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new LiquidoDoDia(l.Dia, l.Liquido))];
    }

    public async Task<(int Total, IReadOnlyList<LinhaDeComandaAberta> Linhas)> ComandasAbertasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var total = (await context.Database.SqlQuery<Contagem>(
            $"""SELECT COUNT(*)::int AS "Total" FROM relatorio_comandas WHERE unidade_id = {unitId} AND estado = 'aberta'""").ToListAsync(cancellationToken)).Single().Total;
        var linhas = await context.Database.SqlQuery<LinhaDeAberta>(
            $"""
            SELECT comanda_id AS "ComandaId", numero AS "Numero", garcom_id AS "GarcomId", aberta_em AS "AbertaEm"
            FROM relatorio_comandas
            WHERE unidade_id = {unitId} AND estado = 'aberta' AND aberta_em IS NOT NULL
            ORDER BY aberta_em, comanda_id LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return (total, [.. linhas.Select(l => new LinhaDeComandaAberta(l.ComandaId, l.Numero, l.GarcomId, l.AbertaEm))]);
    }

    public async Task<IReadOnlyList<FechadasPorHora>> FechadasPorHoraAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, TimeSpan deslocamento, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeHora>(
            $"""
            SELECT EXTRACT(dow FROM local_em)::int AS "Dow", EXTRACT(hour FROM local_em)::int AS "Hora", COUNT(*)::int AS "Comandas", COALESCE(SUM(total_centavos), 0)::bigint AS "Total"
            FROM (
              SELECT total_centavos, (encerrada_em AT TIME ZONE 'UTC') + {deslocamento}::interval AS local_em
              FROM relatorio_comandas
              WHERE unidade_id = {unitId} AND estado = 'fechada' AND encerrada_em IS NOT NULL AND dia BETWEEN {de} AND {ate}
            ) f
            GROUP BY 1, 2 ORDER BY 1, 2
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new FechadasPorHora(l.Dow, l.Hora, l.Comandas, l.Total))];
    }

    public async Task<IReadOnlyList<TotalDoGarcom>> FechadasPorGarcomAsync(Guid organizationId, Guid unitId, DateOnly de, DateOnly ate, int limite, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeGarcomDoDashboard>(
            $"""
            SELECT garcom_id AS "GarcomId", COUNT(*)::int AS "Comandas", COALESCE(SUM(total_centavos), 0)::bigint AS "Total"
            FROM relatorio_comandas
            WHERE unidade_id = {unitId} AND estado = 'fechada' AND garcom_id IS NOT NULL AND dia BETWEEN {de} AND {ate}
            GROUP BY garcom_id ORDER BY SUM(total_centavos) DESC NULLS LAST, garcom_id LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new TotalDoGarcom(l.GarcomId, l.Comandas, l.Total))];
    }

    public async Task<IReadOnlyList<CaixaAbertoNoRelatorio>> CaixasAbertosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linhas = await context.Database.SqlQuery<LinhaDeCaixaAberto>(
            $"""
            SELECT turno_id AS "TurnoId", operador_id AS "OperadorId", aberto_em AS "AbertoEm"
            FROM relatorio_turnos_caixa
            WHERE unidade_id = {unitId} AND fechado_em IS NULL AND aberto_em IS NOT NULL
            ORDER BY aberto_em, turno_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new CaixaAbertoNoRelatorio(l.TurnoId, l.OperadorId, l.AbertoEm))];
    }

    public async Task<DivergenciasPendentes> DivergenciasPendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var linha = (await context.Database.SqlQuery<LinhaDeDivergencia>(
            $"""
            SELECT COUNT(*)::int AS "Quantidade", COALESCE(SUM(ABS(diferenca_centavos)), 0)::bigint AS "Diferenca", MIN(fechado_em) AS "Desde"
            FROM relatorio_turnos_caixa
            WHERE unidade_id = {unitId} AND fechado_em IS NOT NULL AND situacao = 'pendente'
            """).ToListAsync(cancellationToken)).Single();
        return new DivergenciasPendentes(linha.Quantidade, linha.Diferenca, linha.Desde);
    }

    // The widget choices are read inside the unit of work that may write them next (the audit "before"), so these reads must not turn the transaction read-only.
    public async Task<IReadOnlyList<ConfiguracaoDeWidgets>> ConfiguracoesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<LinhaDeWidgets>(
            $"""SELECT perfil_id AS "PerfilId", widgets AS "Widgets", atualizado_em AS "AtualizadoEm" FROM dashboard_widgets_perfil ORDER BY atualizado_em, perfil_id""").ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task<IReadOnlyList<ConfiguracaoDeWidgets>> ConfiguracoesDosPerfisAsync(Guid organizationId, IReadOnlyCollection<Guid> perfis, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(perfis);
        if (perfis.Count == 0)
        {
            return [];
        }

        var ids = perfis.ToArray();
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<LinhaDeWidgets>(
            $"""SELECT perfil_id AS "PerfilId", widgets AS "Widgets", atualizado_em AS "AtualizadoEm" FROM dashboard_widgets_perfil WHERE perfil_id = ANY({ids}) ORDER BY perfil_id""").ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapa)];
    }

    public async Task DefinirAsync(Guid organizationId, Guid perfilId, IReadOnlyList<string> widgets, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(widgets);
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        var texto = string.Join(',', widgets);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO dashboard_widgets_perfil (organizacao_id, perfil_id, widgets, atualizado_por, atualizado_em)
            VALUES ({organizationId}, {perfilId}, {texto}, {usuarioId}, {now})
            ON CONFLICT (organizacao_id, perfil_id) DO UPDATE SET widgets = EXCLUDED.widgets, atualizado_por = EXCLUDED.atualizado_por, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
    }

    public async Task<bool> RestaurarAsync(Guid organizationId, Guid perfilId, CancellationToken cancellationToken)
    {
        await using var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.ExecuteSqlAsync($"DELETE FROM dashboard_widgets_perfil WHERE perfil_id = {perfilId}", cancellationToken) > 0;
    }

    private static ConfiguracaoDeWidgets Mapa(LinhaDeWidgets l) => new(l.PerfilId, l.Widgets.Length == 0 ? [] : l.Widgets.Split(','), l.AtualizadoEm);

    private static async Task<RelatoriosDbContext> SomenteLeituraAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on; SET LOCAL statement_timeout = '15s'", cancellationToken);
        return context;
    }
}
