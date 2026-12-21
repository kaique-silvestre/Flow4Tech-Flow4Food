using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for impersonation (F4-0288). Stable names. The organization's own trail carries <c>impersonacao:conceder|entrar|encerrar</c> (Identidade).</summary>
[AuditCatalog]
public static class PlataformaImpersonacaoAuditActions
{
    public const string Pedir = "impersonacao:pedir";
    public const string Negar = "impersonacao:negar";
    public const string Entrada = "impersonacao:entrada";
    public const string Saida = "impersonacao:saida";
    public const string DefinirPolitica = "administrador:politica-impersonacao";
}

/// <summary>Storage of the policy of each administrator. Every member runs INSIDE a platform unit of work.</summary>
public interface IPoliticasDeImpersonacao
{
    Task<PoliticaDeImpersonacao?> LerAsync(Guid administradorId, CancellationToken cancellationToken);

    Task SalvarAsync(Guid administradorId, PoliticaDeImpersonacao politica, Guid por, DateTimeOffset em, CancellationToken cancellationToken);
}

/// <summary>What the screen needs to enable or disable the button and to limit its form: the answer of the server, never a rule of the front.</summary>
public sealed record SituacaoDaImpersonacao(bool Permitido, string? Razao, bool Livre, bool PermiteEscrita, int? MinutosMaximos, bool MotivoObrigatorio, bool Desligada);

/// <summary>The policy of an administrator for the file: <see cref="Livre"/> is the super admin (no policy, D15); <see cref="Padrao"/> says nothing was saved yet.</summary>
public sealed record PoliticaDoAdministrador(bool Livre, bool Padrao, bool PermiteEscrita, int MinutosMaximos, bool MotivoObrigatorio);

/// <summary>The one-time code is a secret: it prints as a placeholder and exists only in the answer of the request that made it.</summary>
public sealed record ImpersonacaoPedida(Guid ImpersonacaoId, string Codigo, DateTimeOffset ExpiraEm, string UsuarioNome, string Modo, int? Minutos)
{
    public override string ToString() => "[impersonacao pedida]";
}

/// <summary>
/// Impersonation by the Control Tower (F4-0288, S13, D15). The administrator asks on the organization's file; the server applies the scope, the global switch and the policy (<see cref="RegrasDeImpersonacao"/>),
/// then the organization hands over a one-time code (<see cref="Sessoes.ConcederImpersonacaoAsync"/>). Same order as every act on an organization: the attempt is committed on the platform trail first, the act runs
/// (the organization's own audit is written in the same unit of work), a failure is recorded, and the finished act is recorded at the end. It works in ANY state of the organization, suspended included.
/// </summary>
public sealed class ImpersonacaoDaPlataforma(
    OrganizacoesDaPlataforma organizacoes,
    Sessoes sessoes,
    IAdministradores administradores,
    IPoliticasDeImpersonacao politicas,
    IChavesGlobais chaves,
    IOperadorDaPlataforma operador,
    IUnidadeDaPlataforma unidadeDaPlataforma,
    IAuditoriaDaPlataforma auditoria,
    IClock clock)
{
    // ---- the situation, to draw the button ----

    public async Task<ResultadoDaAcao<SituacaoDaImpersonacao>> SituacaoAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        if (!(await organizacoes.EscopoAsync(administradorId, cancellationToken)).Permite(organizacaoId) || await organizacoes.LerDadosAsync(organizacaoId, cancellationToken) is null)
        {
            return new ResultadoDaAcao<SituacaoDaImpersonacao>(StatusDaAcao.NaoEncontrada);
        }

        var (administrador, politica, desligada) = await LerContextoAsync(administradorId, cancellationToken);
        if (administrador is null)
        {
            return new ResultadoDaAcao<SituacaoDaImpersonacao>(StatusDaAcao.NaoEncontrada);
        }

        var livre = administrador.SuperAdmin;
        return new ResultadoDaAcao<SituacaoDaImpersonacao>(
            StatusDaAcao.Feito,
            new SituacaoDaImpersonacao(!desligada, desligada ? RegrasDeImpersonacao.Codigo(RecusaDeImpersonacao.Desligada) : null, livre, livre || politica.PermiteEscrita, RegrasDeImpersonacao.TetoDeMinutos(livre, politica), livre ? false : politica.MotivoObrigatorio, desligada));
    }

    // ---- the request ----

    public async Task<ResultadoDaAcao<ImpersonacaoPedida>> PedirAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid? contaId, string? modo, int? minutos, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId) || await organizacoes.LerDadosAsync(organizacaoId, cancellationToken) is null)
        {
            return new ResultadoDaAcao<ImpersonacaoPedida>(StatusDaAcao.NaoEncontrada);
        }

        var (administrador, politica, desligada) = await LerContextoAsync(ator.AdministradorId, cancellationToken);
        if (administrador is null || contaId is null)
        {
            return new ResultadoDaAcao<ImpersonacaoPedida>(contaId is null ? StatusDaAcao.Invalida : StatusDaAcao.NaoEncontrada);
        }

        var porque = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        var recusa = RegrasDeImpersonacao.Avaliar(administrador.SuperAdmin, politica, desligada, modo, minutos, porque);
        if (recusa != RecusaDeImpersonacao.Nenhuma)
        {
            await RegistrarNegadoAsync(ator, organizacaoId, contaId.Value, modo, minutos, recusa, cancellationToken);
            return new ResultadoDaAcao<ImpersonacaoPedida>(recusa == RecusaDeImpersonacao.Invalido ? StatusDaAcao.Invalida : StatusDaAcao.Recusada, Codigo: RegrasDeImpersonacao.Codigo(recusa));
        }

        var r = await organizacoes.ComTentativaAsync(
            ator,
            organizacaoId,
            PlataformaImpersonacaoAuditActions.Pedir,
            ct => operador.ExecutarAsync(() => sessoes.ConcederImpersonacaoAsync(new PedidoDeImpersonacao(organizacaoId, contaId.Value, administrador.Id, administrador.Nome, modo!, minutos, porque), ct)),
            cancellationToken,
            contaId);
        if (r.Status != StatusDaConcessao.Concedida)
        {
            return r.Status == StatusDaConcessao.ContaNaoEncontrada
                ? new ResultadoDaAcao<ImpersonacaoPedida>(StatusDaAcao.NaoEncontrada)
                : new ResultadoDaAcao<ImpersonacaoPedida>(StatusDaAcao.Recusada, Codigo: "conta-inativa");
        }

        await unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(
                    Registro(ator.AdministradorId, PlataformaImpersonacaoAuditActions.Pedir, organizacaoId, contaId.Value, new JsonObject { ["modo"] = modo, ["minutos"] = minutos, ["motivo"] = porque, ["impersonacao"] = r.ImpersonacaoId!.Value.ToString("D") }),
                    ator.Ip,
                    ct);
                return true;
            },
            cancellationToken);
        return new ResultadoDaAcao<ImpersonacaoPedida>(StatusDaAcao.Feito, new ImpersonacaoPedida(r.ImpersonacaoId!.Value, r.Codigo!, r.CodigoExpiraEm!.Value, r.UsuarioNome ?? "", modo!, minutos));
    }

    // ---- the policy of each administrator ----

    public async Task<ResultadoDaAcao<PoliticaDoAdministrador>> LerPoliticaAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var (administrador, politica, _) = await LerContextoAsync(administradorId, cancellationToken);
        if (administrador is null)
        {
            return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.NaoEncontrada);
        }

        var salva = await unidadeDaPlataforma.ExecutarAsync(ct => politicas.LerAsync(administradorId, ct), cancellationToken);
        return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.Feito, new PoliticaDoAdministrador(administrador.SuperAdmin, salva is null, politica.PermiteEscrita, politica.MinutosMaximos, politica.MotivoObrigatorio));
    }

    /// <summary>The super admin sets the policy of a delegated administrator. The super admin has none (D15: free): asking for it is a conflict, not a silent no-op.</summary>
    public async Task<ResultadoDaAcao<PoliticaDoAdministrador>> DefinirPoliticaAsync(AtorDaPlataforma ator, Guid administradorId, bool? permiteEscrita, int? minutosMaximos, bool? motivoObrigatorio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var nova = new PoliticaDeImpersonacao(permiteEscrita ?? false, minutosMaximos ?? 0, motivoObrigatorio ?? true);
        if (permiteEscrita is null || motivoObrigatorio is null || !nova.Valida)
        {
            return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.Invalida);
        }

        var agora = clock.UtcNow;
        var resultado = await unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                var alvo = await administradores.PorIdAsync(administradorId, ct);
                if (alvo is null)
                {
                    return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.NaoEncontrada);
                }

                if (alvo.SuperAdmin)
                {
                    return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.Recusada, Codigo: "super-protegido");
                }

                var antes = await politicas.LerAsync(administradorId, ct) ?? PoliticaDeImpersonacao.Padrao;
                await politicas.SalvarAsync(administradorId, nova, ator.AdministradorId, agora, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaImpersonacaoAuditActions.DefinirPolitica,
                        UserId = ator.AdministradorId,
                        ObjectType = "administrador",
                        ObjectId = administradorId.ToString("D"),
                        Before = Json(antes),
                        After = Json(nova),
                    },
                    ator.Ip,
                    ct);
                return new ResultadoDaAcao<PoliticaDoAdministrador>(StatusDaAcao.Feito, new PoliticaDoAdministrador(false, false, nova.PermiteEscrita, nova.MinutosMaximos, nova.MotivoObrigatorio));
            },
            cancellationToken);
        return resultado;
    }

    // ---- internals ----

    private async Task<(Administrador? Administrador, PoliticaDeImpersonacao Politica, bool Desligada)> LerContextoAsync(Guid administradorId, CancellationToken cancellationToken) =>
        await unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                var administrador = await administradores.PorIdAsync(administradorId, ct);
                var salva = administrador is { SuperAdmin: false } ? await politicas.LerAsync(administradorId, ct) : null;
                var chave = await chaves.ImpersonacaoDesligadaAsync(ct);
                return (administrador is { Ativo: true } ? administrador : null, salva ?? PoliticaDeImpersonacao.Padrao, chave.Valor);
            },
            cancellationToken);

    private Task<bool> RegistrarNegadoAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, string? modo, int? minutos, RecusaDeImpersonacao recusa, CancellationToken cancellationToken) =>
        unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                var entrada = Registro(ator.AdministradorId, PlataformaImpersonacaoAuditActions.Negar, organizacaoId, contaId, new JsonObject { ["modo"] = modo, ["minutos"] = minutos, ["codigo"] = RegrasDeImpersonacao.Codigo(recusa) });
                await auditoria.RegistrarAsync(entrada with { Result = AuditResult.Negado }, ator.Ip, ct);
                return true;
            },
            cancellationToken);

    private static AuditEntry Registro(Guid administradorId, string acao, Guid organizacaoId, Guid contaId, JsonObject depois)
    {
        depois["conta"] = contaId.ToString("D");
        return new AuditEntry { Action = acao, UserId = administradorId, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = depois };
    }

    private static JsonObject Json(PoliticaDeImpersonacao p) => new() { ["permiteEscrita"] = p.PermiteEscrita, ["minutosMaximos"] = p.MinutosMaximos, ["motivoObrigatorio"] = p.MotivoObrigatorio };
}

/// <summary>
/// The platform side of <see cref="IRastroDaImpersonacao"/>: <c>organizacao:tentar</c> / <c>organizacao:falhar-ato</c> (the same pair of every act on an organization, F4-0277) and the finished
/// <c>impersonacao:entrada</c> / <c>impersonacao:saida</c>. It talks to the platform trail directly (not through <see cref="OrganizacoesDaPlataforma"/>, which sits above the session service).
/// </summary>
public sealed class RastroDaImpersonacao(IUnidadeDaPlataforma unidadeDaPlataforma, IAuditoriaDaPlataforma auditoria) : IRastroDaImpersonacao
{
    public Task TentarAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, string? ip, CancellationToken cancellationToken) =>
        Gravar(PlataformaOrganizacaoAuditActions.Tentar, administradorId, organizacaoId, new JsonObject { ["acao"] = acao, ["conta"] = contaId.ToString("D") }, ip, cancellationToken);

    public Task FalharAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, string? ip, CancellationToken cancellationToken) =>
        Gravar(PlataformaOrganizacaoAuditActions.FalharAto, administradorId, organizacaoId, new JsonObject { ["acao"] = acao, ["conta"] = contaId.ToString("D") }, ip, cancellationToken);

    public Task ConcluirAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, Guid impersonacaoId, string? ip, CancellationToken cancellationToken) =>
        Gravar(acao, administradorId, organizacaoId, new JsonObject { ["conta"] = contaId.ToString("D"), ["impersonacao"] = impersonacaoId.ToString("D") }, ip, cancellationToken);

    private Task<bool> Gravar(string acao, Guid administradorId, Guid organizacaoId, JsonObject depois, string? ip, CancellationToken cancellationToken) =>
        unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(new AuditEntry { Action = acao, UserId = administradorId, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = depois }, ip, ct);
                return true;
            },
            cancellationToken);
}
