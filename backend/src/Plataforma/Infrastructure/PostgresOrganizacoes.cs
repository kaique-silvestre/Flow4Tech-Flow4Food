using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>The operator credential as the application layer sees it (see <see cref="OperatorDatabase"/>).</summary>
internal sealed class OperadorDaPlataforma(OperatorDatabase database) : IOperadorDaPlataforma
{
    public bool Configurado => database.Configured;

    public Task<T> ExecutarAsync<T>(Func<Task<T>> trabalho) => database.RunAsync(trabalho);
}

/// <summary>EF context for reading and writing the organization's own rows from the platform screens. One instance per unit of work of an organization (RLS filters; nothing filters by organization here).</summary>
internal sealed class PlataformaDoTenantDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class UnidadeRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class UsuarioRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public string? Email { get; set; }

    public string? Usuario { get; set; }

    public bool Dono { get; set; }

    public bool Ativo { get; set; }

    public DateTimeOffset? UltimoAcesso { get; set; }
}

internal sealed class PerfilDoUsuarioRow
{
    public Guid UsuarioId { get; set; }

    public string Nome { get; set; } = "";
}

internal sealed class DadosRow
{
    public string Nome { get; set; } = "";

    public string? Documento { get; set; }

    public string? ContatoEmail { get; set; }

    public string? ContatoTelefone { get; set; }

    public int? LimiteProprio { get; set; }

    public int Unidades { get; set; }

    public DateTimeOffset? SuspensaEm { get; set; }

    public DateTimeOffset? EncerradaEm { get; set; }
}

/// <summary>Reads of the platform screens over the organizations. Runs on the operator credential; the units and users are read under the organization's own context.</summary>
internal sealed class PostgresConsultaDeOrganizacoes(OperatorDatabase database) : IConsultaDeOrganizacoes
{
    public async Task<IReadOnlyList<ResumoDaOrganizacao>> ResumosAsync(Guid? organizacaoId, CancellationToken cancellationToken) =>
        [.. (await database.ResumosAsync(organizacaoId, cancellationToken)).Select(l => new ResumoDaOrganizacao(
            l.Id, l.Nome, l.Documento, l.ContatoEmail, l.ContatoTelefone, l.SuspensaEm, l.SuspensaoMotivo, l.EncerradaEm, l.LimiteUnidades, l.Unidades, l.Usuarios, l.UltimoAcesso, l.DonoNome, l.DonoEmail, l.CriadaEm))];

    /// <summary>Inside a unit of work of the organization (opened by the caller): the units and the people of that organization, under its own context.</summary>
    public async Task<(IReadOnlyList<UnidadeDaFicha> Unidades, IReadOnlyList<UsuarioDaFicha> Usuarios)> DetalheAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var unidades = await context.Database.SqlQuery<UnidadeRow>($"SELECT id AS \"Id\", nome AS \"Nome\" FROM unidades ORDER BY nome, id").ToListAsync(cancellationToken);
        var usuarios = await context.Database.SqlQuery<UsuarioRow>(
            $"""
            SELECT c.id AS "Id", c.nome AS "Nome", c.email AS "Email", c.usuario AS "Usuario", c.dono AS "Dono", c.ativa AS "Ativo",
                   (SELECT max(s.ultima_atividade_em) FROM sessoes s WHERE s.conta_id = c.id) AS "UltimoAcesso"
              FROM contas c ORDER BY c.dono DESC, c.nome, c.id
            """).ToListAsync(cancellationToken);
        var perfis = await context.Database.SqlQuery<PerfilDoUsuarioRow>(
            $"SELECT up.usuario_id AS \"UsuarioId\", p.nome AS \"Nome\" FROM usuario_perfis up JOIN perfis p ON p.id = up.perfil_id ORDER BY p.nome").ToListAsync(cancellationToken);
        IReadOnlyList<UnidadeDaFicha> us = [.. unidades.Select(u => new UnidadeDaFicha(u.Id, u.Nome))];
        IReadOnlyList<UsuarioDaFicha> xs = [.. usuarios.Select(u => new UsuarioDaFicha(u.Id, u.Nome, u.Email, u.Usuario, u.Dono, u.Ativo, [.. perfis.Where(p => p.UsuarioId == u.Id).Select(p => p.Nome)], u.UltimoAcesso))];
        return (us, xs);
    }
}

/// <summary>The rows the platform edits on an organization, inside a unit of work of that organization on the operator credential (the columns are granted to that role only, migrations 0270 and 0360).</summary>
internal sealed class PostgresDadosDaOrganizacao : IDadosDaOrganizacao
{
    public async Task<DadosDaOrganizacao?> LerAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var linhas = await context.Database.SqlQuery<DadosRow>(
            $"""
            SELECT nome AS "Nome", documento AS "Documento", contato_email AS "ContatoEmail", contato_telefone AS "ContatoTelefone", limite_unidades AS "LimiteProprio",
                   (SELECT count(*)::integer FROM unidades) AS "Unidades", suspensa_em AS "SuspensaEm", encerrada_em AS "EncerradaEm"
              FROM organizacoes WHERE id = {organizacaoId}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : new DadosDaOrganizacao(linhas[0].Nome, linhas[0].Documento, linhas[0].ContatoEmail, linhas[0].ContatoTelefone, linhas[0].LimiteProprio, linhas[0].Unidades, linhas[0].SuspensaEm, linhas[0].EncerradaEm);
    }

    public async Task GravarAsync(Guid organizacaoId, string nome, string? documento, string? contatoEmail, string? contatoTelefone, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync(
            $"UPDATE organizacoes SET nome = {nome}, documento = {documento}, contato_email = {contatoEmail}, contato_telefone = {contatoTelefone} WHERE id = {organizacaoId}",
            cancellationToken);
    }

    public async Task DefinirLimiteAsync(Guid organizacaoId, int? limite, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        await context.Database.ExecuteSqlAsync($"UPDATE organizacoes SET limite_unidades = {limite} WHERE id = {organizacaoId}", cancellationToken);
    }

    public async Task<bool> EncerrarAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        // Ending suspends too (what is already suspended keeps its own date and reason): the access states of the subscription take over later.
        return await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE organizacoes
               SET encerrada_em = {agora}, encerramento_motivo = {motivo},
                   suspensa_em = COALESCE(suspensa_em, {agora}), suspensao_motivo = COALESCE(suspensao_motivo, 'Organizacao encerrada')
             WHERE id = {organizacaoId} AND encerrada_em IS NULL
            """,
            cancellationToken) == 1;
    }
}

internal sealed class HistoricoRow
{
    public DateTimeOffset Em { get; set; }

    public string Por { get; set; } = "";

    public string Acao { get; set; } = "";

    public string? Depois { get; set; }
}

/// <summary>The platform trail about one organization, newest first (platform role, inside a platform unit of work).</summary>
internal sealed class PostgresHistoricoDaOrganizacao : IHistoricoDaOrganizacao
{
    public async Task<IReadOnlyList<EventoDoHistorico>> ListarAsync(Guid organizacaoId, int maximo, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var id = organizacaoId.ToString("D");
        var linhas = await context.Database.SqlQuery<HistoricoRow>(
            $"""
            SELECT a.em AS "Em", COALESCE(d.nome, '') AS "Por", a.acao AS "Acao", a.depois AS "Depois"
              FROM plataforma_auditoria a LEFT JOIN plataforma_administradores d ON d.id = a.administrador_id
             WHERE a.objeto_tipo = 'organizacao' AND a.objeto_id = {id}
             ORDER BY a.sequencia DESC LIMIT {maximo}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new EventoDoHistorico(l.Em, l.Por, l.Acao, MotivoDe(l.Depois)))];
    }

    private static string? MotivoDe(string? depois)
    {
        if (depois is null)
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(depois);
            return documento.RootElement.ValueKind == JsonValueKind.Object && documento.RootElement.TryGetProperty("motivo", out var motivo) && motivo.ValueKind == JsonValueKind.String ? motivo.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed class EscopoRow
{
    public bool Restrito { get; set; }
}

/// <summary>The scope of the administrators on the platform tables (migration 0360). An administrator that does not exist is restricted to nothing.</summary>
internal sealed class PostgresEscopoDosAdministradores : IEscopoDosAdministradores
{
    public async Task<EscopoDoAdministrador> LerAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<EscopoRow>($"SELECT escopo_restrito AS \"Restrito\" FROM plataforma_administradores WHERE id = {administradorId}").ToListAsync(cancellationToken);
        if (linhas.Count == 0)
        {
            return new EscopoDoAdministrador(true, new HashSet<Guid>());
        }

        if (!linhas[0].Restrito)
        {
            return new EscopoDoAdministrador(false, new HashSet<Guid>());
        }

        var ids = await context.Database.SqlQuery<Guid>($"SELECT organizacao_id AS \"Value\" FROM plataforma_escopo_organizacoes WHERE administrador_id = {administradorId}").ToListAsync(cancellationToken);
        return new EscopoDoAdministrador(true, ids.ToHashSet());
    }

    public async Task AtribuirAsync(Guid administradorId, Guid organizacaoId, DateTimeOffset em, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO plataforma_escopo_organizacoes (administrador_id, organizacao_id, atribuida_em) VALUES ({administradorId}, {organizacaoId}, {em}) ON CONFLICT DO NOTHING",
            cancellationToken);
    }
}
