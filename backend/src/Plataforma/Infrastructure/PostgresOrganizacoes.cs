using System.Text.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>The platform credential's cross-organization door as the application layer sees it (see <see cref="CrossTenantDatabase"/>).</summary>
internal sealed class OperadorDaPlataforma(CrossTenantDatabase database) : IOperadorDaPlataforma
{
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

internal sealed class PlanoRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public int? LimiteUsuarios { get; set; }

    public int? LimiteUnidades { get; set; }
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

    public int Usuarios { get; set; }
}

/// <summary>Reads of the platform screens over the organizations. The list runs on the platform credential (a function that visits each organization under its own context); the units and users are read under the organization's own context with the application credential.</summary>
internal sealed class PostgresConsultaDeOrganizacoes(CrossTenantDatabase database) : IConsultaDeOrganizacoes
{
    public async Task<IReadOnlyList<ResumoDaOrganizacao>> ResumosAsync(Guid? organizacaoId, CancellationToken cancellationToken)
    {
        var assinaturas = (await database.AssinaturasAsync(organizacaoId, cancellationToken)).ToDictionary(a => a.Id);
        return [.. (await database.ResumosAsync(organizacaoId, cancellationToken)).Select(l => new ResumoDaOrganizacao(
            l.Id, l.Nome, l.Documento, l.ContatoEmail, l.ContatoTelefone, l.SuspensaEm, l.SuspensaoMotivo, l.EncerradaEm, l.LimiteUnidades, l.Unidades, l.Usuarios, l.UltimoAcesso, l.DonoNome, l.DonoEmail, l.CriadaEm,
            l.PlanoId is { } planoId ? new PlanoDaOrganizacao(planoId, l.PlanoNome ?? "", l.PlanoLimiteUsuarios, l.PlanoLimiteUnidades) : null,
            assinaturas.TryGetValue(l.Id, out var a) ? new AssinaturaDaOrganizacao(a.Estado, a.Modo, a.Desde, a.Motivo, a.TesteFim, a.PeriodoPagoAte, a.ToleranciaDias, a.ExcecaoAte, a.LeituraAte) : null))];
    }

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

/// <summary>
/// The rows the platform edits on an organization. The READ runs in the organization's own unit of work (application credential, RLS). The WRITES are one SECURITY DEFINER function each (migration 0361) on the
/// platform credential, in a transaction of their own: the application credential cannot update those columns and the platform credential holds no column of the organization.
/// </summary>
internal sealed class PostgresDadosDaOrganizacao(CrossTenantDatabase plataforma) : IDadosDaOrganizacao
{
    public async Task<DadosDaOrganizacao?> LerAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDoTenantDbContext(TenantUnitOfWork.Require(organizacaoId));
        var linhas = await context.Database.SqlQuery<DadosRow>(
            $"""
            SELECT nome AS "Nome", documento AS "Documento", contato_email AS "ContatoEmail", contato_telefone AS "ContatoTelefone", limite_unidades AS "LimiteProprio",
                   (SELECT count(*)::integer FROM unidades) AS "Unidades", suspensa_em AS "SuspensaEm", encerrada_em AS "EncerradaEm",
                   (SELECT count(*)::integer FROM contas WHERE ativa) AS "Usuarios"
              FROM organizacoes WHERE id = {organizacaoId}
            """).ToListAsync(cancellationToken);
        if (linhas.Count == 0)
        {
            return null;
        }

        var planos = await context.Database.SqlQuery<PlanoRow>(
            $"SELECT r_plano_id AS \"Id\", r_plano_nome AS \"Nome\", r_limite_usuarios AS \"LimiteUsuarios\", r_limite_unidades AS \"LimiteUnidades\" FROM app_plano_da_organizacao()").ToListAsync(cancellationToken);
        var plano = planos.Count == 0 ? null : new PlanoDaOrganizacao(planos[0].Id, planos[0].Nome, planos[0].LimiteUsuarios, planos[0].LimiteUnidades);
        var l = linhas[0];
        return new DadosDaOrganizacao(l.Nome, l.Documento, l.ContatoEmail, l.ContatoTelefone, l.LimiteProprio, l.Unidades, l.SuspensaEm, l.EncerradaEm, l.Usuarios, plano);
    }

    public async Task GravarAsync(Guid organizacaoId, string nome, string? documento, string? contatoEmail, string? contatoTelefone, CancellationToken cancellationToken) =>
        _ = await plataforma.EditarAsync(organizacaoId, nome, documento, contatoEmail, contatoTelefone, cancellationToken);

    public async Task DefinirLimiteAsync(Guid organizacaoId, int? limite, CancellationToken cancellationToken) =>
        _ = await plataforma.DefinirLimiteAsync(organizacaoId, limite, cancellationToken);

    public Task<string> DefinirPlanoAsync(Guid organizacaoId, Guid planoId, CancellationToken cancellationToken) => plataforma.DefinirPlanoAsync(organizacaoId, planoId, cancellationToken);

    // Ending suspends too (what is already suspended keeps its own date and reason): the access states of the subscription take over later.
    public Task<bool> EncerrarAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken) =>
        plataforma.EncerrarAsync(organizacaoId, agora, motivo, cancellationToken);
}

/// <summary>
/// The organization port of the console's service (<see cref="OperacaoDePlataforma"/>) for the WEB host: everything is the original, except that suspending and reactivating go through the platform role's
/// functions (the application credential has no UPDATE on those columns, and the operator credential is never in this host). The audit record of the organization is still written by the service in its
/// own unit of work.
/// </summary>
internal sealed class OrganizacoesDaPlataformaPelaCredencialDaPlataforma(IOrganizacoesDaPlataforma original, CrossTenantDatabase plataforma) : IOrganizacoesDaPlataforma
{
    public Task<bool> CriarSeAusenteAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken) => original.CriarSeAusenteAsync(organizacaoId, nome, cancellationToken);

    public Task<Guid> GarantirUnidadeAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken) => original.GarantirUnidadeAsync(organizacaoId, nome, cancellationToken);

    public Task VincularAsync(Guid organizacaoId, Guid contaId, Guid unidadeId, CancellationToken cancellationToken) => original.VincularAsync(organizacaoId, contaId, unidadeId, cancellationToken);

    public Task ReporVinculoDoDonoUnicoAsync(Guid organizacaoId, Guid unidadeId, CancellationToken cancellationToken) => original.ReporVinculoDoDonoUnicoAsync(organizacaoId, unidadeId, cancellationToken);

    public Task<CadastroDaOrganizacao> ObterCadastroAsync(Guid organizacaoId, CancellationToken cancellationToken) => original.ObterCadastroAsync(organizacaoId, cancellationToken);

    public Task<EstadoDaOrganizacao?> ObterAsync(Guid organizacaoId, CancellationToken cancellationToken) => original.ObterAsync(organizacaoId, cancellationToken);

    public Task<bool> SuspenderAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken) =>
        plataforma.Configured ? plataforma.SuspenderAsync(organizacaoId, agora, motivo, cancellationToken) : original.SuspenderAsync(organizacaoId, motivo, agora, cancellationToken);

    public Task<bool> ReativarAsync(Guid organizacaoId, CancellationToken cancellationToken) =>
        plataforma.Configured ? plataforma.ReativarAsync(organizacaoId, cancellationToken) : original.ReativarAsync(organizacaoId, cancellationToken);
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
             WHERE a.objeto_tipo = 'organizacao' AND a.objeto_id = {id} AND a.acao <> 'organizacao:tentar'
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
