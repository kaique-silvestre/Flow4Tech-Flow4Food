using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Identidade.Infrastructure;

internal sealed class RefreshTravadoRow
{
    public Guid Id { get; set; }

    public Guid SessaoId { get; set; }

    public DateTimeOffset? UsadoEm { get; set; }
}

/// <summary>
/// Sessions on PostgreSQL. Joins the caller's unit of work (<see cref="TenantUnitOfWork.Require"/>): the organization is the one the unit was opened with, RLS filters, nothing
/// here filters on <c>organizacao_id</c>. Writes are explicit interpolated SQL (the statement is visible); reads are EF with <c>AsNoTracking</c>.
/// </summary>
public sealed class PostgresSessaoStore : ISessaoStore, IRevogacaoDeSessoes
{
    public async Task InserirAsync(Guid organizacaoId, NovaSessao sessao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessao);
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO sessoes (id, organizacao_id, conta_id, unidade_ativa_id, familia_id, deve_trocar_senha, versao_credencial, criada_em, ultima_atividade_em, expira_inatividade_em, expira_em, ip, agente, impersonacao_id)
            VALUES ({sessao.Id}, {organizacaoId}, {sessao.ContaId}, {sessao.UnidadeAtivaId}, {sessao.FamiliaId}, {sessao.DeveTrocarSenha}, {sessao.VersaoCredencial}, {sessao.CriadaEm}, {sessao.CriadaEm}, {sessao.ExpiraInatividadeEm}, {sessao.ExpiraEm}, {sessao.Ip}, {sessao.Agente}, {sessao.ImpersonacaoId})
            """,
            cancellationToken);
    }

    public async Task InserirRefreshAsync(Guid organizacaoId, Guid id, Guid sessaoId, byte[] hash, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO sessao_refresh (id, organizacao_id, sessao_id, hash, criado_em) VALUES ({id}, {organizacaoId}, {sessaoId}, {hash}, {agora})",
            cancellationToken);
    }

    public async Task<SessaoParaRequisicao?> ObterParaRequisicaoAsync(Guid organizacaoId, Guid sessaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var row = await (from s in context.Sessoes.AsNoTracking()
                         where s.Id == sessaoId
                         join c in context.Contas.AsNoTracking() on s.ContaId equals c.Id
                         join o in context.Organizacoes.AsNoTracking() on s.OrganizacaoId equals o.Id
                         join i in context.Impersonacoes.AsNoTracking() on s.ImpersonacaoId equals i.Id into impersonacoes
                         from i in impersonacoes.DefaultIfEmpty()
                         select new { Session = s, c.Ativa, c.VersaoCredencial, Suspensa = o.SuspensaEm != null, Impersonacao = i, Org = o })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new SessaoParaRequisicao(
                row.Session.Id,
                row.Session.ContaId,
                row.Session.UnidadeAtivaId,
                row.Session.DeveTrocarSenha,
                row.Session.VersaoCredencial,
                row.VersaoCredencial,
                row.Ativa,
                row.Session.UltimaAtividadeEm,
                row.Session.ExpiraInatividadeEm,
                row.Session.ExpiraEm,
                row.Session.RevogadaEm,
                row.Suspensa,
                new AssinaturaDaOrganizacao(
                    row.Org.AssinaturaEstado, row.Org.AssinaturaModo, row.Org.AssinaturaDesde, row.Org.AssinaturaMotivo, row.Org.TesteFim, row.Org.PeriodoPagoAte, row.Org.ToleranciaDias, row.Org.ExcecaoAte, row.Org.LeituraAte),
                row.Impersonacao is null ? null : new ImpersonacaoDaRequisicao(row.Impersonacao.Id, row.Impersonacao.AdministradorId, row.Impersonacao.Modo));
    }

    public async Task<RefreshEncontrado?> ObterRefreshTravadoAsync(Guid organizacaoId, byte[] hash, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        // FOR UPDATE: a concurrent request with the same token waits here until this unit of work commits, then re-reads the row (READ COMMITTED) and sees usado_em set.
        var rows = await context.Database
            .SqlQuery<RefreshTravadoRow>($"SELECT id AS \"Id\", sessao_id AS \"SessaoId\", usado_em AS \"UsadoEm\" FROM sessao_refresh WHERE hash = {hash} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : new RefreshEncontrado(rows[0].Id, rows[0].SessaoId, rows[0].UsadoEm);
    }

    public async Task MarcarRefreshUsadoAsync(Guid organizacaoId, Guid refreshId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"UPDATE sessao_refresh SET usado_em = {agora} WHERE id = {refreshId}", cancellationToken);
    }

    public async Task PodarRefreshUsadosAsync(Guid organizacaoId, Guid sessaoId, DateTimeOffset usadosAntesDe, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"DELETE FROM sessao_refresh WHERE sessao_id = {sessaoId} AND usado_em < {usadosAntesDe}", cancellationToken);
    }

    public async Task TocarAtividadeAsync(Guid organizacaoId, Guid sessaoId, DateTimeOffset agora, DateTimeOffset expiraInatividadeEm, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET ultima_atividade_em = {agora}, expira_inatividade_em = {expiraInatividadeEm} WHERE id = {sessaoId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<bool> RevogarAsync(Guid organizacaoId, Guid sessaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE id = {sessaoId} AND revogada_em IS NULL",
            cancellationToken);
        return rows == 1;
    }

    public async Task RevogarOutrasDaContaAsync(Guid organizacaoId, Guid contaId, Guid exceto, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE conta_id = {contaId} AND id <> {exceto} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<int> RevogarVivasDaContaAsync(Guid organizacaoId, Guid contaId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE conta_id = {contaId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<int> RevogarVivasDaOrganizacaoAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<int> RevogarDaImpersonacaoAsync(Guid organizacaoId, Guid impersonacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE impersonacao_id = {impersonacaoId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task RevogarTodasDaContaAsync(Guid organizacaoId, Guid contaId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken) =>
        await RevogarOutrasDaContaAsync(organizacaoId, contaId, Guid.Empty, motivo, agora, cancellationToken);

    public async Task DefinirUnidadeAtivaAsync(Guid organizacaoId, Guid sessaoId, Guid unidadeId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"UPDATE sessoes SET unidade_ativa_id = {unidadeId} WHERE id = {sessaoId} AND revogada_em IS NULL", cancellationToken);
    }

    public async Task<SessaoParaListar?> ObterVivaAsync(Guid organizacaoId, Guid sessaoId, DateTimeOffset agora, CancellationToken cancellationToken) =>
        await ListarAsync(organizacaoId, sessaoId, null, agora, cancellationToken) is [var first, ..] ? first : null;

    public Task<IReadOnlyList<SessaoParaListar>> ListarVivasAsync(Guid organizacaoId, Guid? contaId, DateTimeOffset agora, CancellationToken cancellationToken) =>
        ListarAsync(organizacaoId, null, contaId, agora, cancellationToken);

    private static async Task<IReadOnlyList<SessaoParaListar>> ListarAsync(Guid organizacaoId, Guid? sessaoId, Guid? contaId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        // "Live" as the per-request check sees it: not revoked, inside both clocks, the account active and the credential version unchanged.
        var query = from s in context.Sessoes.AsNoTracking()
                    join c in context.Contas.AsNoTracking() on s.ContaId equals c.Id
                    where s.RevogadaEm == null && s.ExpiraEm > agora && s.ExpiraInatividadeEm > agora && c.Ativa && c.VersaoCredencial == s.VersaoCredencial
                    select s;
        if (sessaoId is { } id)
        {
            query = query.Where(s => s.Id == id);
        }

        if (contaId is { } conta)
        {
            query = query.Where(s => s.ContaId == conta);
        }

        var rows = await query.OrderBy(s => s.CriadaEm).ThenBy(s => s.Id).ToListAsync(cancellationToken);
        return [.. rows.Select(s => new SessaoParaListar(s.Id, s.ContaId, s.UnidadeAtivaId, s.CriadaEm, s.UltimaAtividadeEm, s.ExpiraEm, s.Ip, s.Agente))];
    }
}

/// <summary>Security events through the outbox, on the unit of work in progress (they commit or roll back with the revocation that raised them).</summary>
public sealed class OutboxEventosDeSeguranca(OutboxWriter outbox) : IEventosDeSeguranca
{
    public Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return outbox.AddAsync(TenantUnitOfWork.Require(organization.OrganizationId), organization, evento, cancellationToken);
    }
}

internal sealed class ImpersonacaoGuardadaRow
{
    public Guid Id { get; set; }

    public Guid ContaId { get; set; }

    public Guid AdministradorId { get; set; }

    public string AdministradorNome { get; set; } = "";

    public string Modo { get; set; } = "";

    public string? Motivo { get; set; }

    public int? Minutos { get; set; }

    public DateTimeOffset CodigoExpiraEm { get; set; }

    public DateTimeOffset? EntradaEm { get; set; }

    public DateTimeOffset? FimEm { get; set; }

    public DateTimeOffset? EncerradaEm { get; set; }
}

internal sealed class ImpersonacaoAbertaRow
{
    public Guid Id { get; set; }

    public Guid AdministradorId { get; set; }

    public string AdministradorNome { get; set; } = "";

    public Guid ContaId { get; set; }

    public string Modo { get; set; } = "";

    public DateTimeOffset? EntradaEm { get; set; }

    public DateTimeOffset? FimEm { get; set; }

    public DateTimeOffset CodigoExpiraEm { get; set; }

    public bool SemSessaoViva { get; set; }
}

internal sealed class FaixaRow
{
    public Guid Id { get; set; }

    public string AdministradorNome { get; set; } = "";

    public string OrganizacaoNome { get; set; } = "";

    public string UsuarioNome { get; set; } = "";

    public string Modo { get; set; } = "";

    public DateTimeOffset FimEm { get; set; }
}

internal sealed class NomesRow
{
    public string Usuario { get; set; } = "";

    public string Organizacao { get; set; } = "";
}

/// <summary>Impersonations on PostgreSQL (F4-0288). Joins the caller's unit of work; RLS filters, nothing filters on <c>organizacao_id</c> by hand.</summary>
public sealed class PostgresImpersonacaoStore : IImpersonacaoStore
{
    public async Task InserirAsync(Guid organizacaoId, NovaImpersonacao nova, byte[] codigoHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nova);
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO impersonacoes (id, organizacao_id, administrador_id, administrador_nome, conta_id, modo, motivo, minutos, codigo_hash, criada_em, codigo_expira_em)
            VALUES ({nova.Id}, {organizacaoId}, {nova.AdministradorId}, {nova.AdministradorNome}, {nova.ContaId}, {nova.Modo}, {nova.Motivo}, {nova.Minutos}, {codigoHash}, {nova.CriadaEm}, {nova.CodigoExpiraEm})
            """,
            cancellationToken);
    }

    public async Task<ImpersonacaoGuardada?> ObterPorCodigoTravadoAsync(Guid organizacaoId, byte[] codigoHash, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database.SqlQuery<ImpersonacaoGuardadaRow>($"SELECT id AS \"Id\", conta_id AS \"ContaId\", administrador_id AS \"AdministradorId\", administrador_nome AS \"AdministradorNome\", modo AS \"Modo\", motivo AS \"Motivo\", minutos AS \"Minutos\", codigo_expira_em AS \"CodigoExpiraEm\", entrada_em AS \"EntradaEm\", fim_em AS \"FimEm\", encerrada_em AS \"EncerradaEm\" FROM impersonacoes WHERE codigo_hash = {codigoHash} FOR UPDATE").ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : Guardada(rows[0]);
    }

    public async Task<ImpersonacaoGuardada?> ObterAsync(Guid organizacaoId, Guid impersonacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database.SqlQuery<ImpersonacaoGuardadaRow>($"SELECT id AS \"Id\", conta_id AS \"ContaId\", administrador_id AS \"AdministradorId\", administrador_nome AS \"AdministradorNome\", modo AS \"Modo\", motivo AS \"Motivo\", minutos AS \"Minutos\", codigo_expira_em AS \"CodigoExpiraEm\", entrada_em AS \"EntradaEm\", fim_em AS \"FimEm\", encerrada_em AS \"EncerradaEm\" FROM impersonacoes WHERE id = {impersonacaoId}").ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : Guardada(rows[0]);
    }

    public async Task MarcarEntradaAsync(Guid organizacaoId, Guid impersonacaoId, DateTimeOffset entradaEm, DateTimeOffset fimEm, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"UPDATE impersonacoes SET entrada_em = {entradaEm}, fim_em = {fimEm} WHERE id = {impersonacaoId} AND entrada_em IS NULL", cancellationToken);
    }

    public async Task<bool> EncerrarAsync(Guid organizacaoId, Guid impersonacaoId, string por, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        return await context.Database.ExecuteSqlAsync($"UPDATE impersonacoes SET encerrada_em = {agora}, encerrada_por = {por} WHERE id = {impersonacaoId} AND encerrada_em IS NULL", cancellationToken) == 1;
    }

    public async Task<IReadOnlyList<ImpersonacaoAberta>> ListarAbertasAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database
            .SqlQuery<ImpersonacaoAbertaRow>($"SELECT id AS \"Id\", administrador_id AS \"AdministradorId\", administrador_nome AS \"AdministradorNome\", conta_id AS \"ContaId\", modo AS \"Modo\", entrada_em AS \"EntradaEm\", fim_em AS \"FimEm\", codigo_expira_em AS \"CodigoExpiraEm\", (entrada_em IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sessoes s WHERE s.organizacao_id = impersonacoes.organizacao_id AND s.impersonacao_id = impersonacoes.id AND s.revogada_em IS NULL)) AS \"SemSessaoViva\" FROM impersonacoes WHERE encerrada_em IS NULL ORDER BY criada_em, id")
            .ToListAsync(cancellationToken);
        return [.. rows.Select(r => new ImpersonacaoAberta(r.Id, r.AdministradorId, r.AdministradorNome, r.ContaId, r.Modo, r.EntradaEm, r.FimEm, r.CodigoExpiraEm, r.SemSessaoViva))];
    }

    public async Task<ImpersonacaoParaOCliente?> ObterParaOClienteAsync(Guid organizacaoId, Guid impersonacaoId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database
            .SqlQuery<FaixaRow>($"SELECT i.id AS \"Id\", i.administrador_nome AS \"AdministradorNome\", o.nome AS \"OrganizacaoNome\", c.nome AS \"UsuarioNome\", i.modo AS \"Modo\", i.fim_em AS \"FimEm\" FROM impersonacoes i JOIN organizacoes o ON o.id = i.organizacao_id JOIN contas c ON c.organizacao_id = i.organizacao_id AND c.id = i.conta_id WHERE i.id = {impersonacaoId} AND i.fim_em IS NOT NULL")
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : new ImpersonacaoParaOCliente(rows[0].Id, rows[0].AdministradorNome, rows[0].OrganizacaoNome, rows[0].UsuarioNome, rows[0].Modo, rows[0].FimEm);
    }

    public async Task<(string Usuario, string Organizacao)?> NomesAsync(Guid organizacaoId, Guid contaId, CancellationToken cancellationToken)
    {
        await using var context = new IdentidadeDbContext(TenantUnitOfWork.Require(organizacaoId));
        var rows = await context.Database
            .SqlQuery<NomesRow>($"SELECT c.nome AS \"Usuario\", o.nome AS \"Organizacao\" FROM contas c JOIN organizacoes o ON o.id = c.organizacao_id WHERE c.id = {contaId}")
            .ToListAsync(cancellationToken);
        return rows.Count == 0 ? null : (rows[0].Usuario, rows[0].Organizacao);
    }

    private static ImpersonacaoGuardada Guardada(ImpersonacaoGuardadaRow r) => new(r.Id, r.ContaId, r.AdministradorId, r.AdministradorNome, r.Modo, r.Motivo, r.Minutos, r.CodigoExpiraEm, r.EntradaEm, r.FimEm, r.EncerradaEm);
}
