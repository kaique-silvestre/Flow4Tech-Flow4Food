using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Permissoes.Application;
using Ato = (Flow4Tech.Plataforma.Application.StatusDaAcao Status, string? Codigo, object? Valor, Flow4Tech.Kernel.Audit.AuditEntry? Registro);

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for the acts on the users and profiles of an organization (F4-0278). Stable names: never rename one once published.</summary>
[AuditCatalog]
public static class PlataformaUsuarioAuditActions
{
    public const string Criar = "usuario-organizacao:criar";
    public const string Renomear = "usuario-organizacao:renomear";
    public const string RedefinirAcesso = "usuario-organizacao:redefinir-acesso";
    public const string Desativar = "usuario-organizacao:desativar";
    public const string DefinirDono = "usuario-organizacao:definir-dono";
    public const string AtribuirPerfil = "usuario-organizacao:atribuir-perfil";
    public const string RemoverPerfil = "usuario-organizacao:remover-perfil";
    public const string AplicarModelo = "perfil-organizacao:aplicar-modelo";
}

/// <summary>Audit action written in the ORGANIZATION's own trail when the platform renames a person (carries the administrator in <c>depois.operador</c>).</summary>
[AuditCatalog]
public static class OperacaoUsuarioAuditActions
{
    public const string Renomear = "operacao:renomear-usuario";
}

public sealed record PerfilDoUsuarioDaOrganizacao(Guid Id, string Nome);

public sealed record UsuarioDaOrganizacao(
    Guid Id,
    string Nome,
    string? Email,
    string? Usuario,
    bool Dono,
    bool Ativo,
    bool DeveTrocarSenha,
    DateTimeOffset? CredencialExpiraEm,
    DateTimeOffset? UltimoAcesso,
    IReadOnlyList<PerfilDoUsuarioDaOrganizacao> Perfis,
    IReadOnlyList<UnidadeDaFicha> Unidades);

public sealed record UsuariosDaOrganizacao(IReadOnlyList<UsuarioDaOrganizacao> Usuarios, IReadOnlyList<UnidadeDaFicha> Unidades);

/// <summary>The credential is present once, in the answer of the call that made it; it is never stored nor written to any trail.</summary>
public sealed record CredencialEmitida(Guid? ContaId, string Credencial, DateTimeOffset ExpiraEm)
{
    public override string ToString() => "[credencial emitida]";
}

/// <summary>The people of an organization as the platform reads and edits them. Every member runs INSIDE a unit of work of the organization (application credential, RLS filters).</summary>
public interface IUsuariosDaOrganizacao
{
    Task<IReadOnlyList<UsuarioDaOrganizacao>> ListarAsync(Guid organizacaoId, CancellationToken cancellationToken);

    /// <summary>Changes the display name and answers the previous one; null when the account does not exist.</summary>
    Task<string?> RenomearAsync(Guid organizacaoId, Guid contaId, string nome, CancellationToken cancellationToken);
}

/// <summary>
/// The acts of the Control Tower on the users and profiles of an organization (F4-0278). Same shape as <see cref="OrganizacoesDaPlataforma"/>: scope first (outside it the organization does not exist), the attempt
/// recorded in the platform trail BEFORE the change, the change through the services of the app that hold the account protection (<see cref="GestaoDeContas"/>, <see cref="PerfisPelaPlataforma"/>) on the
/// application credential in the organization's own context, the organization's audit written by them in the same unit of work (administrator in <c>depois.operador</c>) and the platform record at the end.
/// </summary>
public sealed class UsuariosDasOrganizacoes(
    OrganizacoesDaPlataforma organizacoes,
    OperacaoDePlataforma operacao,
    GestaoDeContas contas,
    PerfisPelaPlataforma perfis,
    IUsuariosDaOrganizacao usuarios,
    IConsultaDeOrganizacoes consulta,
    IOrganizacoesDaPlataforma vinculos,
    IOperadorDaPlataforma operador,
    IUnidadeDaPlataforma unidadeDaPlataforma,
    IAuditoriaDaPlataforma auditoria,
    IAuditLog auditLog)
{
    private const int MaximoNome = 200;

    // ---- reading ----

    public async Task<ResultadoDaAcao<UsuariosDaOrganizacao>> ListarAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        if (!(await organizacoes.EscopoAsync(administradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<UsuariosDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var existe = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).Count > 0;
        if (!existe)
        {
            return new ResultadoDaAcao<UsuariosDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var lista = await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(
            organizacaoId,
            async (_, ct) =>
            {
                var (unidades, _) = await consulta.DetalheAsync(organizacaoId, ct);
                return new UsuariosDaOrganizacao(await usuarios.ListarAsync(organizacaoId, ct), unidades);
            },
            cancellationToken));
        return new ResultadoDaAcao<UsuariosDaOrganizacao>(StatusDaAcao.Feito, lista);
    }

    public async Task<ResultadoDaAcao<PerfisDaOrganizacao>> PerfisAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        if (!(await organizacoes.EscopoAsync(administradorId, cancellationToken)).Permite(organizacaoId)
            || (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).Count == 0)
        {
            return new ResultadoDaAcao<PerfisDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        return new ResultadoDaAcao<PerfisDaOrganizacao>(StatusDaAcao.Feito, await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(organizacaoId, (contexto, ct) => perfis.ListarAsync(contexto, ct), cancellationToken)));
    }

    // ---- acts on people ----

    public Task<ResultadoDaAcao<CredencialEmitida>> CriarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? usuario, string? nome, IReadOnlyCollection<Guid>? unidadeIds, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        var ids = unidadeIds?.Distinct().ToList() ?? [];
        if (porque is null || string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > MaximoNome || ids.Count == 0)
        {
            return Task.FromResult(new ResultadoDaAcao<CredencialEmitida>(StatusDaAcao.Invalida));
        }

        return AgirAsync<CredencialEmitida>(
            ator,
            organizacaoId,
            null,
            PlataformaUsuarioAuditActions.Criar,
            async (quem, ct) =>
            {
                var unidades = await operacao.NaOrganizacaoAsync(organizacaoId, async (_, inner) => (await consulta.DetalheAsync(organizacaoId, inner)).Unidades, ct);
                if (ids.Any(id => unidades.All(u => u.Id != id)))
                {
                    return (StatusDaAcao.Invalida, null, null, null);
                }

                var r = await contas.CriarOperacionalPelaPlataformaAsync(
                    organizacaoId,
                    usuario,
                    nome,
                    quem,
                    porque,
                    async (contaId, inner) =>
                    {
                        foreach (var id in ids)
                        {
                            await vinculos.VincularAsync(organizacaoId, contaId, id, inner);
                        }
                    },
                    ct);
                return r.Status switch
                {
                    StatusCriacao.Criada => (StatusDaAcao.Feito, null, new CredencialEmitida(r.ContaId, r.Credencial!.Valor, r.ExpiraEm!.Value),
                        Entrada(ator, PlataformaUsuarioAuditActions.Criar, organizacaoId, r.ContaId, new JsonObject { ["usuario"] = usuario.Trim(), ["unidades"] = ids.Count, ["motivo"] = porque })),
                    StatusCriacao.Indisponivel => (StatusDaAcao.Recusada, "usuario-em-uso", null, null),
                    StatusCriacao.LimiteDeUsuarios => (StatusDaAcao.Recusada, "limite-de-usuarios", null, null),
                    _ => (StatusDaAcao.Invalida, null, null, null),
                };
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<string>> RenomearAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, string? nome, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        var novo = nome?.Trim();
        if (porque is null || string.IsNullOrEmpty(novo) || novo.Length > MaximoNome)
        {
            return Task.FromResult(new ResultadoDaAcao<string>(StatusDaAcao.Invalida));
        }

        return AgirAsync<string>(
            ator,
            organizacaoId,
            contaId,
            PlataformaUsuarioAuditActions.Renomear,
            async (quem, ct) => await operacao.NaOrganizacaoAsync<Ato>(
                organizacaoId,
                async (contexto, inner) =>
                {
                    var antes = await usuarios.RenomearAsync(organizacaoId, contaId, novo, inner);
                    if (antes is null)
                    {
                        return (StatusDaAcao.NaoEncontrada, null, null, null);
                    }

                    if (antes == novo)
                    {
                        return (StatusDaAcao.JaEstava, null, null, null);
                    }

                    await auditLog.RecordAsync(
                        contexto,
                        new AuditEntry
                        {
                            Action = OperacaoUsuarioAuditActions.Renomear,
                            ObjectType = "conta",
                            ObjectId = contaId.ToString("D"),
                            Before = new JsonObject { ["nome"] = antes },
                            After = new JsonObject { ["nome"] = novo, ["operador"] = quem, ["motivo"] = porque },
                        },
                        inner);
                    return (StatusDaAcao.Feito, null, null, Entrada(ator, PlataformaUsuarioAuditActions.Renomear, organizacaoId, contaId, new JsonObject { ["motivo"] = porque }));
                },
                ct),
            cancellationToken);
    }

    public Task<ResultadoDaAcao<CredencialEmitida>> RedefinirAcessoAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<CredencialEmitida>(StatusDaAcao.Invalida));
        }

        return AgirAsync<CredencialEmitida>(
            ator,
            organizacaoId,
            contaId,
            PlataformaUsuarioAuditActions.RedefinirAcesso,
            async (quem, ct) =>
            {
                var d = await contas.RedefinirAcessoPelaPlataformaAsync(organizacaoId, contaId, quem, porque, ct);
                return d.Status switch
                {
                    StatusRedefinicao.Redefinida => (StatusDaAcao.Feito, null, new CredencialEmitida(contaId, d.Credencial!.Valor, d.ExpiraEm!.Value),
                        Entrada(ator, PlataformaUsuarioAuditActions.RedefinirAcesso, organizacaoId, contaId, new JsonObject { ["motivo"] = porque })),
                    StatusRedefinicao.ContaComEmail => (StatusDaAcao.Recusada, "conta-com-email", null, null),
                    _ => (StatusDaAcao.NaoEncontrada, null, null, null),
                };
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<string>> DesativarAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<string>(StatusDaAcao.Invalida));
        }

        return AgirAsync<string>(
            ator,
            organizacaoId,
            contaId,
            PlataformaUsuarioAuditActions.Desativar,
            async (quem, ct) =>
            {
                var r = await operacao.DesativarContaAsync(quem, organizacaoId, contaId, porque, ct);
                return r.Status switch
                {
                    StatusDaOperacao.Feito => (StatusDaAcao.Feito, null, null, Entrada(ator, PlataformaUsuarioAuditActions.Desativar, organizacaoId, contaId, new JsonObject { ["motivo"] = porque, ["sessoes"] = r.Sessoes })),
                    StatusDaOperacao.JaEstava => (StatusDaAcao.JaEstava, null, null, null),
                    StatusDaOperacao.Recusada => (StatusDaAcao.Recusada, "ultimo-dono", null, null),
                    StatusDaOperacao.DadosInvalidos => (StatusDaAcao.Invalida, null, null, null),
                    _ => (StatusDaAcao.NaoEncontrada, null, null, null),
                };
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<string>> DefinirDonoAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, bool dono, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<string>(StatusDaAcao.Invalida));
        }

        return AgirAsync<string>(
            ator,
            organizacaoId,
            contaId,
            PlataformaUsuarioAuditActions.DefinirDono,
            async (quem, ct) =>
            {
                var r = await contas.DefinirDonoPelaPlataformaAsync(organizacaoId, contaId, dono, quem, porque, ct);
                return r switch
                {
                    ResultadoDoDono.Feito => (StatusDaAcao.Feito, null, null, Entrada(ator, PlataformaUsuarioAuditActions.DefinirDono, organizacaoId, contaId, new JsonObject { ["dono"] = dono, ["motivo"] = porque })),
                    ResultadoDoDono.SemMudanca => (StatusDaAcao.JaEstava, null, null, null),
                    ResultadoDoDono.UltimoDono => (StatusDaAcao.Recusada, "ultimo-dono", null, null),
                    ResultadoDoDono.ContaInativa => (StatusDaAcao.Recusada, "conta-inativa", null, null),
                    ResultadoDoDono.DonoPrecisaDeEmail => (StatusDaAcao.Recusada, "dono-precisa-de-email", null, null),
                    _ => (StatusDaAcao.NaoEncontrada, null, null, null),
                };
            },
            cancellationToken);
    }

    // ---- acts on profiles ----

    public Task<ResultadoDaAcao<Guid?>> AplicarModeloAsync(AtorDaPlataforma ator, Guid organizacaoId, string? chave, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null || string.IsNullOrWhiteSpace(chave))
        {
            return Task.FromResult(new ResultadoDaAcao<Guid?>(StatusDaAcao.Invalida));
        }

        return AgirAsync<Guid?>(
            ator,
            organizacaoId,
            null,
            PlataformaUsuarioAuditActions.AplicarModelo,
            async (quem, ct) =>
            {
                var r = await operacao.NaOrganizacaoAsync(organizacaoId, (contexto, inner) => perfis.AplicarModeloAsync(contexto, chave, quem, porque, inner), ct);
                return r.Resultado switch
                {
                    ResultadoPelaPlataforma.Ok => (StatusDaAcao.Feito, null, r.PerfilId, Entrada(ator, PlataformaUsuarioAuditActions.AplicarModelo, organizacaoId, null, new JsonObject { ["modelo"] = chave, ["motivo"] = porque })),
                    ResultadoPelaPlataforma.JaEstava => (StatusDaAcao.JaEstava, null, r.PerfilId, null),
                    _ => (StatusDaAcao.NaoEncontrada, null, null, null),
                };
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<string>> AtribuirPerfilAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid contaId, Guid perfilId, bool atribuir, string? motivo, CancellationToken cancellationToken)
    {
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<string>(StatusDaAcao.Invalida));
        }

        var acao = atribuir ? PlataformaUsuarioAuditActions.AtribuirPerfil : PlataformaUsuarioAuditActions.RemoverPerfil;
        return AgirAsync<string>(
            ator,
            organizacaoId,
            contaId,
            acao,
            async (quem, ct) =>
            {
                var r = await operacao.NaOrganizacaoAsync(organizacaoId, (contexto, inner) => perfis.AtribuirAsync(contexto, contaId, perfilId, atribuir, quem, porque, inner), ct);
                return r switch
                {
                    ResultadoPelaPlataforma.Ok => (StatusDaAcao.Feito, null, null, Entrada(ator, acao, organizacaoId, contaId, new JsonObject { ["perfil"] = perfilId.ToString("D"), ["motivo"] = porque })),
                    ResultadoPelaPlataforma.JaEstava => (StatusDaAcao.JaEstava, null, null, null),
                    ResultadoPelaPlataforma.PerfilInativo => (StatusDaAcao.Recusada, "perfil-inativo", null, null),
                    ResultadoPelaPlataforma.DonoIntocavel => (StatusDaAcao.Recusada, "dono-intocavel", null, null),
                    _ => (StatusDaAcao.NaoEncontrada, null, null, null),
                };
            },
            cancellationToken);
    }

    // ---- shared ----

    private static AuditEntry Entrada(AtorDaPlataforma ator, string acao, Guid organizacaoId, Guid? contaId, JsonObject depois)
    {
        if (contaId is { } c)
        {
            depois["conta"] = c.ToString("D");
        }

        return OrganizacoesDaPlataforma.Entrada(ator, acao, organizacaoId, null, depois);
    }

    /// <summary>Scope, existence and the ended organization first (nothing written); then the attempt, the act on the operator-style door and the platform record only when something changed.</summary>
    private async Task<ResultadoDaAcao<T>> AgirAsync<T>(AtorDaPlataforma ator, Guid organizacaoId, Guid? contaId, string acao, Func<string, CancellationToken, Task<Ato>> ato, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<T>(StatusDaAcao.NaoEncontrada);
        }

        var dados = await organizacoes.LerDadosAsync(organizacaoId, cancellationToken);
        if (dados is null)
        {
            return new ResultadoDaAcao<T>(StatusDaAcao.NaoEncontrada);
        }

        if (dados.EncerradaEm is not null)
        {
            return new ResultadoDaAcao<T>(StatusDaAcao.Recusada, Codigo: "organizacao-encerrada");
        }

        var quem = await organizacoes.QuemAsync(ator, cancellationToken);
        var (status, codigo, valor, registro) = await organizacoes.ComTentativaAsync(ator, organizacaoId, acao, ct => operador.ExecutarAsync(() => ato(quem, ct)), cancellationToken, contaId);
        if (status == StatusDaAcao.Feito && registro is not null)
        {
            await unidadeDaPlataforma.ExecutarAsync(
                async ct =>
                {
                    await auditoria.RegistrarAsync(registro, ator.Ip, ct);
                    return true;
                },
                cancellationToken);
        }

        return new ResultadoDaAcao<T>(status, valor is T t ? t : default, codigo);
    }
}
