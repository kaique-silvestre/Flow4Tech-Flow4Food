using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Assistente.Infrastructure;

internal sealed class LimitesRow
{
    public int MensagensPorDia { get; set; }

    public long? TetoMensal { get; set; }
}

internal sealed class ConsumoRow
{
    public Guid UnidadeId { get; set; }

    public Guid ContaId { get; set; }

    public int Mensagens { get; set; }

    public long Tokens { get; set; }
}

/// <summary>The limits and the use on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
internal sealed class PostgresConsumoStore : IConsumoStore
{
    public async Task TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var trava = "assistente-consumo:" + organizationId.ToString("D");
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({trava}, 0))", cancellationToken);
    }

    public async Task<LimitesDeUso?> LimitesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LimitesRow>($"""SELECT mensagens_por_dia AS "MensagensPorDia", teto_mensal AS "TetoMensal" FROM assistente_limites""").ToListAsync(cancellationToken);
        return linhas.SingleOrDefault() is { } l ? new LimitesDeUso(l.MensagensPorDia, l.TetoMensal) : null;
    }

    public async Task GravarLimitesAsync(Guid organizationId, LimitesDeUso limites, Guid por, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limites);
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assistente_limites (organizacao_id, mensagens_por_dia, teto_mensal, alterado_por, alterado_em)
            VALUES ({organizationId}, {limites.MensagensPorDia}, {limites.TetoMensal}::bigint, {por}, {agora})
            ON CONFLICT (organizacao_id) DO UPDATE SET
              mensagens_por_dia = EXCLUDED.mensagens_por_dia, teto_mensal = EXCLUDED.teto_mensal, alterado_por = EXCLUDED.alterado_por, alterado_em = EXCLUDED.alterado_em
            """,
            cancellationToken);
    }

    public async Task<int> MensagensDoDiaAsync(Guid organizationId, Guid contaId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<int>($"""SELECT coalesce(sum(mensagens), 0)::integer AS "Value" FROM assistente_consumo WHERE dia = {dia} AND conta_id = {contaId}""").ToListAsync(cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<ConsumoDaPessoa>> DoMesAsync(Guid organizationId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var (de, ate) = Mes(dia);
        var linhas = await context.Database.SqlQuery<ConsumoRow>(
            $"""
            SELECT unidade_id AS "UnidadeId", conta_id AS "ContaId", sum(mensagens)::integer AS "Mensagens", sum(tokens)::bigint AS "Tokens"
              FROM assistente_consumo WHERE dia >= {de} AND dia < {ate} GROUP BY unidade_id, conta_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new ConsumoDaPessoa(l.UnidadeId, l.ContaId, l.Mensagens, l.Tokens))];
    }

    public async Task<long> TokensDoMesAsync(Guid organizationId, DateOnly dia, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var (de, ate) = Mes(dia);
        return (await context.Database.SqlQuery<long>($"""SELECT coalesce(sum(tokens), 0)::bigint AS "Value" FROM assistente_consumo WHERE dia >= {de} AND dia < {ate}""").ToListAsync(cancellationToken)).Single();
    }

    public async Task<long> ReservadoAsync(Guid organizationId, DateTimeOffset vivasDesde, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"DELETE FROM assistente_reservas WHERE criada_em < {vivasDesde}", cancellationToken);
        return (await context.Database.SqlQuery<long>($"""SELECT coalesce(sum(tokens), 0)::bigint AS "Value" FROM assistente_reservas""").ToListAsync(cancellationToken)).Single();
    }

    public async Task ReservarAsync(Guid organizationId, Guid reservaId, long tokens, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"INSERT INTO assistente_reservas (id, organizacao_id, tokens, criada_em) VALUES ({reservaId}, {organizationId}, {tokens}, {agora})", cancellationToken);
    }

    public async Task SoltarAsync(Guid organizationId, Guid reservaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"DELETE FROM assistente_reservas WHERE id = {reservaId}", cancellationToken);
    }

    public async Task SomarAsync(DonoDaConversa dono, DateOnly dia, int mensagens, long tokens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dono);
        await using var context = Contexto(dono.OrganizationId);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assistente_consumo (organizacao_id, dia, conta_id, unidade_id, mensagens, tokens)
            VALUES ({dono.OrganizationId}, {dia}, {dono.ContaId}, {dono.UnitId}, greatest({mensagens}, 0), {tokens})
            ON CONFLICT (organizacao_id, dia, conta_id, unidade_id) DO UPDATE SET
              mensagens = greatest(assistente_consumo.mensagens + {mensagens}, 0), tokens = assistente_consumo.tokens + EXCLUDED.tokens
            """,
            cancellationToken);
    }

    private static (DateOnly De, DateOnly Ate) Mes(DateOnly dia)
    {
        var de = new DateOnly(dia.Year, dia.Month, 1);
        return (de, de.AddMonths(1));
    }

    private static AssistenteDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}
