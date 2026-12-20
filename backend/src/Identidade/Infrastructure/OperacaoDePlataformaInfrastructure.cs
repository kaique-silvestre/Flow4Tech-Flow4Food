using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Identidade.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Identidade.Infrastructure;

internal sealed class EstadoDaOrganizacaoRow
{
    public string Nome { get; set; } = "";

    public DateTimeOffset? SuspensaEm { get; set; }
}

/// <summary>
/// The organization row, its first unit and the suspension on PostgreSQL (F4-0250). Joins the caller's unit of work, so the context is the one of the organization being operated on; RLS
/// shows only that row. Writing the suspension needs the console credential (migration 0270 revoked it from the application role).
/// </summary>
public sealed class PostgresOrganizacoesDaPlataforma : IOrganizacoesDaPlataforma
{
    public async Task<bool> CriarSeAusenteAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync($"INSERT INTO organizacoes (id, nome) VALUES ({organizacaoId}, {nome}) ON CONFLICT (id) DO NOTHING", cancellationToken) == 1;
    }

    public async Task<Guid> GarantirUnidadeAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        // Two creations with the same key serialize on the organization row, so only one of them makes the unit.
        await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM organizacoes WHERE id = {organizacaoId} FOR NO KEY UPDATE").ToListAsync(cancellationToken);
        var novo = EntityId.New().Value;
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO unidades (id, organizacao_id, nome) SELECT {novo}, {organizacaoId}, {nome} WHERE NOT EXISTS (SELECT 1 FROM unidades)",
            cancellationToken);
        return (await context.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM unidades ORDER BY id LIMIT 1").ToListAsync(cancellationToken)).Single();
    }

    public async Task VincularAsync(Guid organizacaoId, Guid contaId, Guid unidadeId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES ({organizacaoId}, {contaId}, {unidadeId}) ON CONFLICT DO NOTHING",
            cancellationToken);
    }

    public async Task ReporVinculoDoDonoUnicoAsync(Guid organizacaoId, Guid unidadeId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id)
            SELECT organizacao_id, id, {unidadeId} FROM contas
             WHERE dono AND (SELECT count(*) FROM contas) = 1 AND NOT EXISTS (SELECT 1 FROM usuario_unidades)
            """,
            cancellationToken);
    }

    public async Task<CadastroDaOrganizacao> ObterCadastroAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var nome = await context.Database.SqlQuery<string>($"SELECT nome AS \"Value\" FROM organizacoes WHERE id = {organizacaoId}").ToListAsync(cancellationToken);
        var unidade = await context.Database.SqlQuery<string>($"SELECT nome AS \"Value\" FROM unidades ORDER BY id LIMIT 1").ToListAsync(cancellationToken);
        var email = await context.Database.SqlQuery<string>($"SELECT email AS \"Value\" FROM contas WHERE dono AND email IS NOT NULL ORDER BY criada_em, id LIMIT 1").ToListAsync(cancellationToken);
        return new CadastroDaOrganizacao(nome.SingleOrDefault(), unidade.SingleOrDefault(), email.SingleOrDefault());
    }

    public async Task<EstadoDaOrganizacao?> ObterAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database
            .SqlQuery<EstadoDaOrganizacaoRow>($"SELECT nome AS \"Nome\", suspensa_em AS \"SuspensaEm\" FROM organizacoes WHERE id = {organizacaoId}")
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : new EstadoDaOrganizacao(rows[0].Nome, rows[0].SuspensaEm);
    }

    public async Task<bool> SuspenderAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE organizacoes SET suspensa_em = {agora}, suspensao_motivo = {motivo} WHERE id = {organizacaoId} AND suspensa_em IS NULL",
            cancellationToken) == 1;
    }

    public async Task<bool> ReativarAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE organizacoes SET suspensa_em = NULL, suspensao_motivo = NULL WHERE id = {organizacaoId} AND suspensa_em IS NOT NULL",
            cancellationToken) == 1;
    }
}

/// <summary>The platform registry (no organization context, console credential only) behind the application port.</summary>
public sealed class PostgresRegistroDePlataforma(PlatformRegistryDatabase database) : IRegistroDePlataforma
{
    public async Task<(Guid OrganizationId, bool Reservada)> ReservarAsync(string chave, Guid candidata, CancellationToken cancellationToken)
    {
        var (id, reserved) = await database.ReserveAsync(chave, candidata, cancellationToken);
        return (id, reserved);
    }

    public Task<IReadOnlyList<Guid>> ListarAsync(CancellationToken cancellationToken) => database.ListAsync(cancellationToken);
}
