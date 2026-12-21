using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class ContaRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public string? Email { get; set; }

    public string? Usuario { get; set; }

    public bool Dono { get; set; }

    public bool Ativo { get; set; }

    public bool DeveTrocarSenha { get; set; }

    public DateTimeOffset? CredencialExpiraEm { get; set; }

    public DateTimeOffset? UltimoAcesso { get; set; }
}

internal sealed class PerfilDaContaRow
{
    public Guid UsuarioId { get; set; }

    public Guid PerfilId { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class UnidadeDaContaRow
{
    public Guid UsuarioId { get; set; }

    public Guid UnidadeId { get; set; }

    public string Nome { get; set; } = "";
}

/// <summary>The people of an organization under its own context (application credential, RLS filters; nothing here filters by organization). Never reads a credential hash.</summary>
internal sealed class PostgresUsuariosDaOrganizacao : IUsuariosDaOrganizacao
{
    public async Task<IReadOnlyList<UsuarioDaOrganizacao>> ListarAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var contas = await context.Database.SqlQuery<ContaRow>(
            $"""
            SELECT c.id AS "Id", c.nome AS "Nome", c.email AS "Email", c.usuario AS "Usuario", c.dono AS "Dono", c.ativa AS "Ativo",
                   COALESCE(k.deve_trocar_senha, false) AS "DeveTrocarSenha", k.temporaria_expira_em AS "CredencialExpiraEm",
                   (SELECT max(s.ultima_atividade_em) FROM sessoes s WHERE s.conta_id = c.id) AS "UltimoAcesso"
              FROM contas c LEFT JOIN credenciais k ON k.conta_id = c.id
             ORDER BY c.dono DESC, c.nome, c.id
            """).ToListAsync(cancellationToken);
        var perfis = await context.Database.SqlQuery<PerfilDaContaRow>(
            $"SELECT up.usuario_id AS \"UsuarioId\", p.id AS \"PerfilId\", p.nome AS \"Nome\" FROM usuario_perfis up JOIN perfis p ON p.id = up.perfil_id ORDER BY p.nome").ToListAsync(cancellationToken);
        var unidades = await context.Database.SqlQuery<UnidadeDaContaRow>(
            $"SELECT uu.usuario_id AS \"UsuarioId\", u.id AS \"UnidadeId\", u.nome AS \"Nome\" FROM usuario_unidades uu JOIN unidades u ON u.id = uu.unidade_id ORDER BY u.nome").ToListAsync(cancellationToken);
        return
        [
            .. contas.Select(c => new UsuarioDaOrganizacao(
                c.Id,
                c.Nome,
                c.Email,
                c.Usuario,
                c.Dono,
                c.Ativo,
                c.DeveTrocarSenha,
                c.CredencialExpiraEm,
                c.UltimoAcesso,
                [.. perfis.Where(p => p.UsuarioId == c.Id).Select(p => new PerfilDoUsuarioDaOrganizacao(p.PerfilId, p.Nome))],
                [.. unidades.Where(u => u.UsuarioId == c.Id).Select(u => new UnidadeDaFicha(u.UnidadeId, u.Nome))])),
        ];
    }

    public async Task<string?> RenomearAsync(Guid organizacaoId, Guid contaId, string nome, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var antes = await context.Database.SqlQuery<string>($"SELECT nome AS \"Value\" FROM contas WHERE id = {contaId}").ToListAsync(cancellationToken);
        if (antes.Count == 0)
        {
            return null;
        }

        _ = await context.Database.ExecuteSqlAsync($"UPDATE contas SET nome = {nome} WHERE id = {contaId}", cancellationToken);
        return antes[0];
    }
}
