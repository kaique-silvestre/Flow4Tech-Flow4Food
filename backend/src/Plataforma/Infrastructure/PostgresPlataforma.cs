using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>
/// EF context over the platform tables (schema owned by <c>0350_plataforma_entrada.sql</c>). It maps no entity: every statement is explicit interpolated SQL (visible, parameterized), run on the
/// transaction of the platform unit of work. There is no organization context and no row filter here: these tables belong to no organization.
/// </summary>
internal sealed class PlataformaDbContext(PlatformTransaction transaction) : PlatformDbContext(transaction);

internal sealed class AdministradorRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public string Email { get; set; } = "";

    public string Perfil { get; set; } = "";

    public bool SuperAdmin { get; set; }

    public bool Ativo { get; set; }

    public string SenhaHash { get; set; } = "";

    public bool DeveTrocarSenha { get; set; }

    public DateTimeOffset? TemporariaExpiraEm { get; set; }

    public int VersaoCredencial { get; set; }
}

internal class ResumoRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public string Email { get; set; } = "";

    public string Perfil { get; set; } = "";

    public bool SuperAdmin { get; set; }

    public bool Ativo { get; set; }

    public bool Pendente { get; set; }

    public DateTimeOffset? UltimoLoginEm { get; set; }

    public string? UltimoIp { get; set; }
}

internal sealed class FichaRow : ResumoRow
{
    public DateTimeOffset CriadoEm { get; set; }

    public string? CriadoPor { get; set; }

    public int SessoesAtivas { get; set; }

    public DateTimeOffset? DesativadoEm { get; set; }

    public string? DesativadoPor { get; set; }
}

/// <summary>The platform unit of work of the application layer, over <see cref="PlatformUnitOfWork"/>.</summary>
internal sealed class UnidadeDaPlataforma(PlatformUnitOfWork unidade) : IUnidadeDaPlataforma
{
    public Task<T> ExecutarAsync<T>(Func<CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken = default) => unidade.ExecuteAsync(trabalho, cancellationToken);
}

/// <summary>Administrators on PostgreSQL, on the transaction of the unit of work in progress (never one of its own).</summary>
internal sealed class PostgresAdministradores : IAdministradores
{
    public async Task<Administrador?> PorEmailAsync(string emailNormalizado, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AdministradorRow>($"""
            SELECT id AS "Id", nome AS "Nome", email AS "Email", perfil AS "Perfil", super_admin AS "SuperAdmin", ativo AS "Ativo", senha_hash AS "SenhaHash", deve_trocar_senha AS "DeveTrocarSenha", temporaria_expira_em AS "TemporariaExpiraEm", versao_credencial AS "VersaoCredencial"
              FROM plataforma_administradores WHERE email = {emailNormalizado}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<Administrador?> PorIdAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AdministradorRow>($"""
            SELECT id AS "Id", nome AS "Nome", email AS "Email", perfil AS "Perfil", super_admin AS "SuperAdmin", ativo AS "Ativo", senha_hash AS "SenhaHash", deve_trocar_senha AS "DeveTrocarSenha", temporaria_expira_em AS "TemporariaExpiraEm", versao_credencial AS "VersaoCredencial"
              FROM plataforma_administradores WHERE id = {id}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<Administrador?> ObterSuperAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AdministradorRow>($"""
            SELECT id AS "Id", nome AS "Nome", email AS "Email", perfil AS "Perfil", super_admin AS "SuperAdmin", ativo AS "Ativo", senha_hash AS "SenhaHash", deve_trocar_senha AS "DeveTrocarSenha", temporaria_expira_em AS "TemporariaExpiraEm", versao_credencial AS "VersaoCredencial"
              FROM plataforma_administradores WHERE super_admin
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<bool> InserirAsync(NovoAdministrador administrador, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(administrador);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        // ON CONFLICT DO NOTHING without a target covers the e-mail and the single-super-admin indexes: a second creation writes nothing.
        var escritas = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_administradores (id, nome, email, perfil, super_admin, ativo, senha_hash, deve_trocar_senha, temporaria_expira_em, versao_credencial, criado_em, criado_por)
            VALUES ({administrador.Id}, {administrador.Nome}, {administrador.Email}, {administrador.Perfil}, {administrador.SuperAdmin}, true, {administrador.SenhaHash}, true, {administrador.TemporariaExpiraEm}, 1, {administrador.CriadoEm}, {administrador.CriadoPor})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        return escritas == 1;
    }

    public async Task<bool> TrocarSenhaAsync(Guid id, string novoHash, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var escritas = await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_administradores SET senha_hash = {novoHash}, deve_trocar_senha = false, temporaria_expira_em = NULL, versao_credencial = versao_credencial + 1 WHERE id = {id} AND ativo",
            cancellationToken);
        return escritas == 1;
    }

    public async Task<IReadOnlyList<ResumoDeAdministrador>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<ResumoRow>($"""
            SELECT a.id AS "Id", a.nome AS "Nome", a.email AS "Email", a.perfil AS "Perfil", a.super_admin AS "SuperAdmin", a.ativo AS "Ativo", (a.ativo AND a.deve_trocar_senha) AS "Pendente",
                   l.criada_em AS "UltimoLoginEm", l.ip AS "UltimoIp"
              FROM plataforma_administradores a
              LEFT JOIN LATERAL (SELECT s.criada_em, s.ip FROM plataforma_sessoes s WHERE s.administrador_id = a.id ORDER BY s.criada_em DESC LIMIT 1) l ON true
             ORDER BY a.super_admin DESC, a.nome, a.id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Resumir)];
    }

    public async Task<FichaDeAdministrador?> ObterFichaAsync(Guid id, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<FichaRow>($"""
            SELECT a.id AS "Id", a.nome AS "Nome", a.email AS "Email", a.perfil AS "Perfil", a.super_admin AS "SuperAdmin", a.ativo AS "Ativo", (a.ativo AND a.deve_trocar_senha) AS "Pendente",
                   l.criada_em AS "UltimoLoginEm", l.ip AS "UltimoIp", a.criado_em AS "CriadoEm", c.nome AS "CriadoPor", a.desativado_em AS "DesativadoEm", d.nome AS "DesativadoPor",
                   (SELECT count(*)::int FROM plataforma_sessoes v WHERE v.administrador_id = a.id AND v.revogada_em IS NULL AND v.expira_em > {agora} AND v.expira_inatividade_em > {agora}) AS "SessoesAtivas"
              FROM plataforma_administradores a
              LEFT JOIN LATERAL (SELECT s.criada_em, s.ip FROM plataforma_sessoes s WHERE s.administrador_id = a.id ORDER BY s.criada_em DESC LIMIT 1) l ON true
              LEFT JOIN plataforma_administradores c ON c.id = a.criado_por
              LEFT JOIN plataforma_administradores d ON d.id = a.desativado_por
             WHERE a.id = {id}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : new FichaDeAdministrador(Resumir(linhas[0]), linhas[0].CriadoEm, linhas[0].CriadoPor, linhas[0].SessoesAtivas, linhas[0].DesativadoEm, linhas[0].DesativadoPor);
    }

    public async Task<bool> DesativarAsync(Guid id, Guid por, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        // The super admin is excluded here too (the trigger of 0350 is the last line, this is the first): zero rows, nothing thrown.
        var escritas = await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_administradores SET ativo = false, desativado_em = {agora}, desativado_por = {por}, versao_credencial = versao_credencial + 1 WHERE id = {id} AND ativo AND NOT super_admin",
            cancellationToken);
        return escritas == 1;
    }

    public async Task<bool> MudarPerfilAsync(Guid id, string perfil, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var escritas = await context.Database.ExecuteSqlAsync($"UPDATE plataforma_administradores SET perfil = {perfil} WHERE id = {id} AND ativo AND NOT super_admin", cancellationToken);
        return escritas == 1;
    }

    private static ResumoDeAdministrador Resumir(ResumoRow r) => new(r.Id, r.Nome, r.Email, r.Perfil, r.SuperAdmin, r.Ativo, r.Pendente, r.UltimoLoginEm, r.UltimoIp);

    private static Administrador Mapear(AdministradorRow r) => new(r.Id, r.Nome, r.Email, r.Perfil, r.SuperAdmin, r.Ativo, r.SenhaHash, r.DeveTrocarSenha, r.TemporariaExpiraEm, r.VersaoCredencial);
}

internal sealed class SessaoDoControlRow
{
    public Guid Id { get; set; }

    public Guid AdministradorId { get; set; }

    public bool DeveTrocarSenha { get; set; }

    public int VersaoDaSessao { get; set; }

    public int VersaoDoAdministrador { get; set; }

    public bool AdministradorAtivo { get; set; }

    public DateTimeOffset UltimaAtividadeEm { get; set; }

    public DateTimeOffset ExpiraInatividadeEm { get; set; }

    public DateTimeOffset ExpiraEm { get; set; }

    public DateTimeOffset? RevogadaEm { get; set; }

    public bool Reutilizado { get; set; }
}

/// <summary>Administrator sessions on PostgreSQL (migration 0350), on the transaction of the unit of work in progress.</summary>
internal sealed class PostgresSessoesDoControl : ISessoesDoControl
{
    public async Task InserirAsync(NovaSessaoDoControl sessao, byte[] refreshHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessao);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_sessoes (id, administrador_id, versao_credencial, deve_trocar_senha, refresh_hash, criada_em, ultima_atividade_em, expira_inatividade_em, expira_em, ip, agente)
            VALUES ({sessao.Id}, {sessao.AdministradorId}, {sessao.VersaoCredencial}, {sessao.DeveTrocarSenha}, {refreshHash}, {sessao.CriadaEm}, {sessao.CriadaEm}, {sessao.ExpiraInatividadeEm}, {sessao.ExpiraEm}, {sessao.Ip}, {sessao.Agente})
            """,
            cancellationToken);
    }

    public async Task<SessaoDoControlParaRequisicao?> ObterParaRequisicaoAsync(Guid sessaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<SessaoDoControlRow>(
            $"""
            SELECT s.id AS "Id", s.administrador_id AS "AdministradorId", s.deve_trocar_senha AS "DeveTrocarSenha", s.versao_credencial AS "VersaoDaSessao", a.versao_credencial AS "VersaoDoAdministrador",
                   a.ativo AS "AdministradorAtivo", s.ultima_atividade_em AS "UltimaAtividadeEm", s.expira_inatividade_em AS "ExpiraInatividadeEm", s.expira_em AS "ExpiraEm", s.revogada_em AS "RevogadaEm", false AS "Reutilizado"
              FROM plataforma_sessoes s JOIN plataforma_administradores a ON a.id = s.administrador_id
             WHERE s.id = {sessaoId}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<RefreshDoControl?> ObterPorRefreshTravadoAsync(byte[] hash, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        // FOR UPDATE OF s: a concurrent request with the same token waits here until this unit ends, then re-reads the rotated row and sees its token as the PREVIOUS one (a reuse).
        var linhas = await context.Database.SqlQuery<SessaoDoControlRow>(
            $"""
            SELECT s.id AS "Id", s.administrador_id AS "AdministradorId", s.deve_trocar_senha AS "DeveTrocarSenha", s.versao_credencial AS "VersaoDaSessao", a.versao_credencial AS "VersaoDoAdministrador",
                   a.ativo AS "AdministradorAtivo", s.ultima_atividade_em AS "UltimaAtividadeEm", s.expira_inatividade_em AS "ExpiraInatividadeEm", s.expira_em AS "ExpiraEm", s.revogada_em AS "RevogadaEm",
                   (s.refresh_hash <> {hash}) AS "Reutilizado"
              FROM plataforma_sessoes s JOIN plataforma_administradores a ON a.id = s.administrador_id
             WHERE s.refresh_hash = {hash} OR s.refresh_anterior_hash = {hash}
             FOR UPDATE OF s
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : new RefreshDoControl(Mapear(linhas[0]), linhas[0].Reutilizado);
    }

    public async Task GirarRefreshAsync(Guid sessaoId, byte[] novoHash, DateTimeOffset agora, DateTimeOffset expiraInatividadeEm, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_sessoes SET refresh_anterior_hash = refresh_hash, refresh_hash = {novoHash}, ultima_atividade_em = {agora}, expira_inatividade_em = {expiraInatividadeEm} WHERE id = {sessaoId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task TocarAtividadeAsync(Guid sessaoId, DateTimeOffset agora, DateTimeOffset expiraInatividadeEm, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_sessoes SET ultima_atividade_em = {agora}, expira_inatividade_em = {expiraInatividadeEm} WHERE id = {sessaoId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<bool> RevogarAsync(Guid sessaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var escritas = await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE id = {sessaoId} AND revogada_em IS NULL",
            cancellationToken);
        return escritas == 1;
    }

    public async Task<int> RevogarDoAdministradorAsync(Guid administradorId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE administrador_id = {administradorId} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task<int> RevogarTodasExcetoAsync(Guid exceto, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        return await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_sessoes SET revogada_em = {agora}, revogada_motivo = {motivo} WHERE id <> {exceto} AND revogada_em IS NULL",
            cancellationToken);
    }

    public async Task MarcarReautenticacaoAsync(Guid sessaoId, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync($"UPDATE plataforma_sessoes SET reautenticada_em = {agora} WHERE id = {sessaoId} AND revogada_em IS NULL", cancellationToken);
    }

    public async Task<DateTimeOffset?> ObterReautenticacaoAsync(Guid sessaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<DateTimeOffset?>($"SELECT reautenticada_em AS \"Value\" FROM plataforma_sessoes WHERE id = {sessaoId} AND revogada_em IS NULL").ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : linhas[0];
    }

    private static SessaoDoControlParaRequisicao Mapear(SessaoDoControlRow r) =>
        new(r.Id, r.AdministradorId, r.DeveTrocarSenha, r.VersaoDaSessao, r.VersaoDoAdministrador, r.AdministradorAtivo, r.UltimaAtividadeEm, r.ExpiraInatividadeEm, r.ExpiraEm, r.RevogadaEm);
}
