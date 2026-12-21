using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Organizacao.Application;
using Ato = (Flow4Tech.Plataforma.Application.StatusDaAcao Status, string? Codigo, Flow4Tech.Kernel.Audit.AuditEntry? Registro);

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for the acts on organizations (F4-0277). Stable names: never rename one once published.</summary>
[AuditCatalog]
public static class PlataformaOrganizacaoAuditActions
{
    public const string Criar = "organizacao:criar";
    public const string Editar = "organizacao:editar";
    public const string Suspender = "organizacao:suspender";
    public const string Reativar = "organizacao:reativar";
    public const string Encerrar = "organizacao:encerrar";
    public const string DefinirLimiteDeUnidades = "organizacao:definir-limite-de-unidades";
    public const string TrocarPlano = "organizacao:trocar-plano";
    public const string CriarUnidade = "organizacao:criar-unidade";

    /// <summary>Written FIRST, in its own transaction, before an act changes anything: an act never exists without a platform record, even if the process dies halfway (see docs/agents/plataforma.md).</summary>
    public const string Tentar = "organizacao:tentar";

    /// <summary>Written when the act threw after its attempt was recorded: says which act did not finish.</summary>
    public const string FalharAto = "organizacao:falhar-ato";
}

/// <summary>Audit actions written in the ORGANIZATION's own trail when the platform edits it (the owner sees them). Each carries the administrator in <c>depois.operador</c>.</summary>
[AuditCatalog]
public static class OperacaoOrganizacaoAuditActions
{
    public const string Editar = "operacao:editar-organizacao";
    public const string DefinirLimiteDeUnidades = "operacao:definir-limite-de-unidades";
    public const string Encerrar = "operacao:encerrar-organizacao";
    public const string TrocarPlano = "operacao:trocar-plano";
}

public static class SituacaoDaOrganizacao
{
    public const string Ativa = EstadosDaAssinatura.Ativa;
    public const string Suspensa = EstadosDaAssinatura.Suspensa;
    public const string Encerrada = EstadosDaAssinatura.Encerrada;

    /// <summary>The chip of the active subscriptions past their due date (inside the tolerance or an exception). It is a filter, not a state: those organizations are also counted as active.</summary>
    public const string EmAtraso = "em-atraso";

    /// <summary>The situations a screen can filter by: the five states of the subscription (F4-0286).</summary>
    public static IReadOnlyList<string> Todas { get; } = EstadosDaAssinatura.Todos;

    /// <summary>The situation of an organization that has no subscription read (only the old columns): kept for the callers that never read it.</summary>
    public static string De(DateTimeOffset? suspensaEm, DateTimeOffset? encerradaEm) => encerradaEm is not null ? Encerrada : suspensaEm is not null ? Suspensa : Ativa;

    public static bool Confere(ResumoDaOrganizacao o, string? situacao, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(o);
        return string.IsNullOrEmpty(situacao) || situacao == "todas" || (situacao == EmAtraso ? o.Assinatura?.EmAtraso(agora) == true : o.Situacao == situacao);
    }
}

public sealed record ResumoDaOrganizacao(
    Guid Id,
    string Nome,
    string? Documento,
    string? ContatoEmail,
    string? ContatoTelefone,
    DateTimeOffset? SuspensaEm,
    string? SuspensaoMotivo,
    DateTimeOffset? EncerradaEm,
    int? LimiteProprio,
    int Unidades,
    int Usuarios,
    DateTimeOffset? UltimoAcesso,
    string? DonoNome,
    string? DonoEmail,
    DateTimeOffset CriadaEm,
    PlanoDaOrganizacao? Plano = null,
    AssinaturaDaOrganizacao? Assinatura = null)
{
    public string Situacao => Assinatura?.Estado ?? SituacaoDaOrganizacao.De(SuspensaEm, EncerradaEm);

    /// <summary>The own limit when the platform set one, else the plan's, else the default; null = no limit (F4-0285).</summary>
    public int? LimiteEfetivoDeUnidades => LimiteDeUnidades.Efetivo(LimiteProprio, Plano);

    /// <summary>The plan's limit of active accounts; null = no limit (or no plan).</summary>
    public int? LimiteDeUsuarios => Plano?.LimiteUsuarios;
}

public sealed record UnidadeDaFicha(Guid Id, string Nome);

public sealed record UsuarioDaFicha(Guid Id, string Nome, string? Email, string? Usuario, bool Dono, bool Ativo, IReadOnlyList<string> Perfis, DateTimeOffset? UltimoAcesso);

public sealed record EventoDoHistorico(DateTimeOffset Em, string Por, string Acao, string? Motivo);

public sealed record FichaDaOrganizacao(ResumoDaOrganizacao Resumo, IReadOnlyList<UnidadeDaFicha> Unidades, IReadOnlyList<UsuarioDaFicha> Usuarios, IReadOnlyList<EventoDoHistorico> Historico);

/// <summary>One page of the list. <see cref="Contagens"/> counts what the administrator may see (scope applied) by situation, before the filter, for the chips.</summary>
public sealed record PaginaDeOrganizacoes(IReadOnlyList<ResumoDaOrganizacao> Itens, int Total, int Pagina, int Tamanho, IReadOnlyDictionary<string, int> Contagens);

/// <summary>What the platform edits of an organization, as stored (null = empty).</summary>
public sealed record DadosDaOrganizacao(string Nome, string? Documento, string? ContatoEmail, string? ContatoTelefone, int? LimiteProprio, int Unidades, DateTimeOffset? SuspensaEm, DateTimeOffset? EncerradaEm, int Usuarios = 0, PlanoDaOrganizacao? Plano = null);

public sealed record NovosDados(string? Nome, string? Documento, string? ContatoEmail, string? ContatoTelefone);

/// <summary>The organizations an administrator may act on. <see cref="Restrito"/> false: all of them. Restricted with none assigned: none.</summary>
public sealed record EscopoDoAdministrador(bool Restrito, IReadOnlySet<Guid> Organizacoes)
{
    public bool Permite(Guid organizacaoId) => !Restrito || Organizacoes.Contains(organizacaoId);
}

/// <summary>The organizations of the platform as the screens read them. Runs on the operator credential (see <see cref="IOperadorDaPlataforma"/>), never on the application's.</summary>
public interface IConsultaDeOrganizacoes
{
    /// <summary>Every organization (or the one named) with its counts; each is read under its OWN context, RLS on.</summary>
    Task<IReadOnlyList<ResumoDaOrganizacao>> ResumosAsync(Guid? organizacaoId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<UnidadeDaFicha> Unidades, IReadOnlyList<UsuarioDaFicha> Usuarios)> DetalheAsync(Guid organizacaoId, CancellationToken cancellationToken);
}

/// <summary>The data the platform edits, inside a unit of work of the organization (operator credential).</summary>
public interface IDadosDaOrganizacao
{
    Task<DadosDaOrganizacao?> LerAsync(Guid organizacaoId, CancellationToken cancellationToken);

    Task GravarAsync(Guid organizacaoId, string nome, string? documento, string? contatoEmail, string? contatoTelefone, CancellationToken cancellationToken);

    Task DefinirLimiteAsync(Guid organizacaoId, int? limite, CancellationToken cancellationToken);

    /// <summary>Moves the organization to the plan (one SECURITY DEFINER function that locks the row and refuses a limit below the use). The word of the answer: <c>feito</c>, <c>plano-inexistente</c>, <c>organizacao-inexistente</c>, <c>abaixo-do-uso-usuarios</c> or <c>abaixo-do-uso-unidades</c>.</summary>
    Task<string> DefinirPlanoAsync(Guid organizacaoId, Guid planoId, CancellationToken cancellationToken);

    /// <summary>Marks the organization as ended and suspends it (the access state proper arrives with the subscription). False when it already was.</summary>
    Task<bool> EncerrarAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Reads the platform trail about one organization. Runs INSIDE a platform unit of work.</summary>
public interface IHistoricoDaOrganizacao
{
    Task<IReadOnlyList<EventoDoHistorico>> ListarAsync(Guid organizacaoId, int maximo, CancellationToken cancellationToken);
}

/// <summary>The per-organization scope of the administrators (story 11). Runs INSIDE a platform unit of work.</summary>
public interface IEscopoDosAdministradores
{
    Task<EscopoDoAdministrador> LerAsync(Guid administradorId, CancellationToken cancellationToken);

    /// <summary>Assigns an organization to an administrator (a no-op when already assigned).</summary>
    Task AtribuirAsync(Guid administradorId, Guid organizacaoId, DateTimeOffset em, CancellationToken cancellationToken);
}

/// <summary>Runs work with the platform credential as the one the platform registry uses (the idempotency keys of the creation of an organization). Tenant data keeps the application credential.</summary>
public interface IOperadorDaPlataforma
{
    Task<T> ExecutarAsync<T>(Func<Task<T>> trabalho);
}

public enum StatusDaAcao
{
    Feito,

    /// <summary>Nothing to do: it already was as asked (a repeat is harmless).</summary>
    JaEstava,

    Invalida,

    /// <summary>The organization does not exist OR is outside the administrator's scope: the same answer for both, so scope never leaks which exist.</summary>
    NaoEncontrada,

    /// <summary>A business rule refused it; <see cref="ResultadoDaAcao{T}.Codigo"/> says which.</summary>
    Recusada,
}

public sealed record ResultadoDaAcao<T>(StatusDaAcao Status, T? Valor = default, string? Codigo = null, IReadOnlyDictionary<string, object?>? Detalhes = null);

public sealed record ComandoDeCriarOrganizacao(string? Chave, string? Nome, string? Unidade, string? DonoEmail, string? DonoNome);

/// <summary>The temporary credential is present ONLY when this very call made the owner; it is shown once by the caller and never stored.</summary>
public sealed record OrganizacaoCriada(Guid OrganizacaoId, Guid? UnidadeId, Guid? DonoId, string? CredencialTemporaria, bool JaExistia)
{
    public override string ToString() => "[organizacao criada]";
}

/// <summary>Who acts: the administrator behind the session and the address of the call (for the platform trail).</summary>
public sealed record AtorDaPlataforma(Guid AdministradorId, string? Ip);

/// <summary>
/// The acts of the Control Tower on organizations and their units (F4-0277). Every one: (1) applies the administrator's scope first (outside it the organization does not exist: 404), (2) reuses the services that
/// already do the work for the operator console (<see cref="OperacaoDePlataforma"/>, <see cref="CriacaoDeUnidades"/>), on the operator credential, (3) leaves the record in the ORGANIZATION's audit trail (written
/// by those services in the unit of work of the change) and (4) a record in the PLATFORM trail. The platform record is appended in the platform unit of work that wraps the act, after it succeeded, so a failed act leaves none.
/// The two trails live in two databases roles: the window between the organization's commit and the platform's commit is only the append and the commit of one row.
/// </summary>
public sealed class OrganizacoesDaPlataforma(
    OperacaoDePlataforma operacao,
    CriacaoDeUnidades criacaoDeUnidades,
    IConsultaDeOrganizacoes consulta,
    IDadosDaOrganizacao dados,
    IHistoricoDaOrganizacao historico,
    IEscopoDosAdministradores escopo,
    ICatalogoDePlanos catalogo,
    IAdministradores administradores,
    IOperadorDaPlataforma operador,
    IUnidadeDaPlataforma unidadeDaPlataforma,
    IAuditoriaDaPlataforma auditoria,
    IAuditLog auditLog,
    IClock clock)
{
    public const int TamanhoPadrao = 25;
    public const int TamanhoMaximo = 100;
    private const int MaximoMotivo = 500;
    private const int MaximoNome = 200;
    private const int HistoricoDaFicha = 50;

    // ---- reading ----

    public async Task<ResultadoDaAcao<PaginaDeOrganizacoes>> ListarAsync(Guid administradorId, string? busca, string? situacao, int pagina, int tamanho, CancellationToken cancellationToken)
    {
        var meu = await EscopoAsync(administradorId, cancellationToken);
        var todas = (await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken))).Where(o => meu.Permite(o.Id)).ToList();
        var agora = clock.UtcNow;
        var contagens = SituacaoDaOrganizacao.Todas.ToDictionary(s => s, s => todas.Count(o => o.Situacao == s), StringComparer.Ordinal);
        contagens[SituacaoDaOrganizacao.EmAtraso] = todas.Count(o => o.Assinatura?.EmAtraso(agora) == true);
        contagens["todas"] = todas.Count;
        var filtradas = Filtrar(todas, busca, situacao, agora);
        var tamanhoFinal = tamanho is < 1 or > TamanhoMaximo ? TamanhoPadrao : tamanho;
        var paginaFinal = Math.Max(1, pagina);
        var itens = filtradas.Skip((paginaFinal - 1) * tamanhoFinal).Take(tamanhoFinal).ToList();
        return new ResultadoDaAcao<PaginaDeOrganizacoes>(StatusDaAcao.Feito, new PaginaDeOrganizacoes(itens, filtradas.Count, paginaFinal, tamanhoFinal, contagens));
    }

    /// <summary>The pure part of the list: the situation chip and the search (name, document, owner), by name.</summary>
    public static IReadOnlyList<ResumoDaOrganizacao> Filtrar(IEnumerable<ResumoDaOrganizacao> origem, string? busca, string? situacao, DateTimeOffset? agora = null)
    {
        ArgumentNullException.ThrowIfNull(origem);
        var termo = busca?.Trim();
        return [.. origem
            .Where(o => SituacaoDaOrganizacao.Confere(o, situacao, agora ?? DateTimeOffset.MinValue)
                        && (string.IsNullOrEmpty(termo)
                            || Contem(o.Nome, termo) || Contem(o.Documento, termo) || Contem(o.DonoNome, termo) || Contem(o.DonoEmail, termo) || Contem(o.ContatoEmail, termo)))
            .OrderBy(o => o.Nome, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            .ThenBy(o => o.Id)];
    }

    private static bool Contem(string? texto, string termo) =>
        texto is not null && CultureInfo.InvariantCulture.CompareInfo.IndexOf(texto, termo, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    public async Task<ResultadoDaAcao<FichaDaOrganizacao>> FichaAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        if (!(await EscopoAsync(administradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<FichaDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var resumo = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault();
        if (resumo is null)
        {
            return new ResultadoDaAcao<FichaDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var (unidades, usuarios) = await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(organizacaoId, (_, ct) => consulta.DetalheAsync(organizacaoId, ct), cancellationToken));
        var eventos = await unidadeDaPlataforma.ExecutarAsync(ct => historico.ListarAsync(organizacaoId, HistoricoDaFicha, ct), cancellationToken);
        return new ResultadoDaAcao<FichaDaOrganizacao>(StatusDaAcao.Feito, new FichaDaOrganizacao(resumo, unidades, usuarios, eventos));
    }

    // ---- acts ----

    public async Task<ResultadoDaAcao<OrganizacaoCriada>> CriarAsync(AtorDaPlataforma ator, ComandoDeCriarOrganizacao comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(comando);
        var quem = await QuemAsync(ator, cancellationToken);
        var meu = await EscopoAsync(ator.AdministradorId, cancellationToken);
        var r = await operador.ExecutarAsync(() => operacao.CriarOrganizacaoAsync(
            new ComandoCriarOrganizacao(quem, comando.Chave ?? "", comando.Nome ?? "", comando.Unidade ?? "", comando.DonoEmail ?? "", comando.DonoNome ?? ""), cancellationToken));
        switch (r.Status)
        {
            case StatusDaOperacao.Feito:
                await unidadeDaPlataforma.ExecutarAsync(
                    async ct =>
                    {
                        await auditoria.RegistrarAsync(
                            Entrada(ator, PlataformaOrganizacaoAuditActions.Criar, r.OrganizacaoId!.Value, null, new JsonObject { ["nome"] = comando.Nome!.Trim(), ["unidade"] = comando.Unidade!.Trim(), ["donoEmail"] = comando.DonoEmail!.Trim() }),
                            ator.Ip,
                            ct);
                        if (meu.Restrito)
                        {
                            // A scoped administrator keeps access to what they made.
                            await escopo.AtribuirAsync(ator.AdministradorId, r.OrganizacaoId.Value, clock.UtcNow, ct);
                        }

                        return true;
                    },
                    cancellationToken);
                return new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Feito, new OrganizacaoCriada(r.OrganizacaoId!.Value, r.UnidadeId, r.DonoId, r.Credencial?.Valor, false));
            case StatusDaOperacao.JaEstava:
                // The key was used before. An administrator outside the scope of that organization is not told it exists.
                return meu.Permite(r.OrganizacaoId!.Value)
                    ? new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.JaEstava, new OrganizacaoCriada(r.OrganizacaoId.Value, r.UnidadeId, null, null, true))
                    : new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Recusada, Codigo: "chave-ja-usada");
            case StatusDaOperacao.ArgumentosDiferentes:
                return meu.Permite(r.OrganizacaoId!.Value)
                    ? new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Recusada, Codigo: "chave-ja-usada", Detalhes: new Dictionary<string, object?> { ["divergencias"] = r.Divergencias })
                    : new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Recusada, Codigo: "chave-ja-usada");
            case StatusDaOperacao.FalhaNoDono:
                return new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Recusada, Codigo: "dono-recusado");
            default:
                return new ResultadoDaAcao<OrganizacaoCriada>(StatusDaAcao.Invalida);
        }
    }

    public async Task<ResultadoDaAcao<ResumoDaOrganizacao>> EditarAsync(AtorDaPlataforma ator, Guid organizacaoId, NovosDados novos, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(novos);
        var porque = Motivo(motivo);
        var nome = novos.Nome?.Trim();
        var documento = Vazio(novos.Documento);
        var email = Vazio(novos.ContatoEmail);
        var telefone = Vazio(novos.ContatoTelefone);
        if (porque is null || string.IsNullOrEmpty(nome) || nome.Length > MaximoNome || documento?.Length > 30 || telefone?.Length > 30 || (email is not null && (email.Length > 254 || !GestaoDeContas.EmailEhValido(email))))
        {
            return new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.Invalida);
        }

        return await AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.Editar,
            async (quem, ct) =>
            {
                var antes = await LerDadosAsync(organizacaoId, ct);
                if (antes is null)
                {
                    return (StatusDaAcao.NaoEncontrada, null, null);
                }

                if (antes.Nome == nome && antes.Documento == documento && antes.ContatoEmail == email && antes.ContatoTelefone == telefone)
                {
                    return (StatusDaAcao.JaEstava, null, null);
                }

                var depois = new JsonObject { ["nome"] = nome, ["documento"] = documento, ["contatoEmail"] = email, ["contatoTelefone"] = telefone, ["operador"] = quem, ["motivo"] = porque };
                var anterior = new JsonObject { ["nome"] = antes.Nome, ["documento"] = antes.Documento, ["contatoEmail"] = antes.ContatoEmail, ["contatoTelefone"] = antes.ContatoTelefone };
                await operacao.NaOrganizacaoAsync(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        await dados.GravarAsync(organizacaoId, nome, documento, email, telefone, inner);
                        await auditLog.RecordAsync(contexto, new AuditEntry { Action = OperacaoOrganizacaoAuditActions.Editar, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), Before = anterior, After = depois }, inner);
                        return true;
                    },
                    ct);
                return (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.Editar, organizacaoId, anterior.DeepClone().AsObject(), (JsonObject)depois.DeepClone()));
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<ResumoDaOrganizacao>> SuspenderAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.Invalida));
        }

        return AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.Suspender,
            async (quem, ct) =>
            {
                var status = await operacao.SuspenderAsync(quem, organizacaoId, porque, ct);
                return status switch
                {
                    StatusDaOperacao.Feito => (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.Suspender, organizacaoId, null, new JsonObject { ["motivo"] = porque })),
                    StatusDaOperacao.JaEstava => (StatusDaAcao.JaEstava, null, null),
                    StatusDaOperacao.NaoEncontrada => (StatusDaAcao.NaoEncontrada, null, null),
                    _ => (StatusDaAcao.Invalida, null, null),
                };
            },
            cancellationToken);
    }

    public Task<ResultadoDaAcao<ResumoDaOrganizacao>> ReativarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.Reativar,
            async (quem, ct) =>
            {
                var atual = await LerDadosAsync(organizacaoId, ct);
                if (atual is null)
                {
                    return (StatusDaAcao.NaoEncontrada, null, null);
                }

                // An ended organization does not come back by this door: ending is the end of the contract (the access states arrive with the subscription).
                if (atual.EncerradaEm is not null)
                {
                    return (StatusDaAcao.Recusada, "organizacao-encerrada", null);
                }

                var status = await operacao.ReativarAsync(quem, organizacaoId, ct);
                return status switch
                {
                    StatusDaOperacao.Feito => (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.Reativar, organizacaoId, null, Vazio(motivo) is { } m ? new JsonObject { ["motivo"] = m } : null)),
                    StatusDaOperacao.JaEstava => (StatusDaAcao.JaEstava, null, null),
                    StatusDaOperacao.NaoEncontrada => (StatusDaAcao.NaoEncontrada, null, null),
                    _ => (StatusDaAcao.Invalida, null, null),
                };
            },
            cancellationToken);

    /// <summary>Ends the organization (story 24): it is marked as ended and suspended, the data stay. Needs the name typed as confirmation and a reason. The retention and the final anonymization arrive with the subscription states.</summary>
    public Task<ResultadoDaAcao<ResumoDaOrganizacao>> EncerrarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, string? confirmacao, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return Task.FromResult(new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.Invalida));
        }

        return AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.Encerrar,
            async (quem, ct) =>
            {
                var atual = await LerDadosAsync(organizacaoId, ct);
                if (atual is null)
                {
                    return (StatusDaAcao.NaoEncontrada, null, null);
                }

                if (!string.Equals(confirmacao?.Trim(), atual.Nome, StringComparison.Ordinal))
                {
                    return (StatusDaAcao.Recusada, "confirmacao-diferente", null);
                }

                var mudou = await operacao.NaOrganizacaoAsync(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        if (!await dados.EncerrarAsync(organizacaoId, porque, clock.UtcNow, inner))
                        {
                            return false;
                        }

                        await auditLog.RecordAsync(
                            contexto,
                            new AuditEntry { Action = OperacaoOrganizacaoAuditActions.Encerrar, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = new JsonObject { ["operador"] = quem, ["motivo"] = porque } },
                            inner);
                        return true;
                    },
                    ct);
                return mudou ? (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.Encerrar, organizacaoId, null, new JsonObject { ["motivo"] = porque })) : (StatusDaAcao.JaEstava, null, null);
            },
            cancellationToken);
    }

    /// <summary>Sets the own limit of units (null = back to the default), never below the units already in use.</summary>
    public Task<ResultadoDaAcao<ResumoDaOrganizacao>> DefinirLimiteDeUnidadesAsync(AtorDaPlataforma ator, Guid organizacaoId, int? limite, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null || (limite is { } l && !LimiteDeUnidades.LimiteValido(l)))
        {
            return Task.FromResult(new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.Invalida));
        }

        return AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.DefinirLimiteDeUnidades,
            async (quem, ct) =>
            {
                return await operacao.NaOrganizacaoAsync<Ato>(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        var atual = await dados.LerAsync(organizacaoId, inner);
                        if (atual is null)
                        {
                            return (StatusDaAcao.NaoEncontrada, null, null);
                        }

                        if (limite is { } novo && !LimiteDeUnidades.LimiteAceitavel(novo, atual.Unidades))
                        {
                            return (StatusDaAcao.Recusada, "limite-abaixo-do-uso", null);
                        }

                        if (atual.LimiteProprio == limite)
                        {
                            return (StatusDaAcao.JaEstava, null, null);
                        }

                        await dados.DefinirLimiteAsync(organizacaoId, limite, inner);
                        var antes = new JsonObject { ["limite"] = LimiteDeUnidades.Efetivo(atual.LimiteProprio, atual.Plano), ["proprio"] = atual.LimiteProprio };
                        var depois = new JsonObject { ["limite"] = LimiteDeUnidades.Efetivo(limite, atual.Plano), ["proprio"] = limite, ["motivo"] = porque };
                        await auditLog.RecordAsync(
                            contexto,
                            new AuditEntry
                            {
                                Action = OperacaoOrganizacaoAuditActions.DefinirLimiteDeUnidades,
                                ObjectType = "organizacao",
                                ObjectId = organizacaoId.ToString("D"),
                                Before = (JsonObject)antes.DeepClone(),
                                After = new JsonObject { ["limite"] = LimiteDeUnidades.Efetivo(limite, atual.Plano), ["proprio"] = limite, ["motivo"] = porque, ["operador"] = quem },
                            },
                            inner);
                        return (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.DefinirLimiteDeUnidades, organizacaoId, antes, depois));
                    },
                    ct);
            },
            cancellationToken);
    }

    /// <summary>
    /// Moves the organization to another plan, with a reason (story 28). The plan must be offered (not archived) and its limits must not be below what the organization already uses (the same rule is
    /// enforced in the database function, under the lock of the organization row, so a user created at the same moment cannot slip through). The platform trail and the organization's audit both keep the reason.
    /// </summary>
    public Task<ResultadoDaAcao<ResumoDaOrganizacao>> TrocarPlanoAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid planoId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null || planoId == Guid.Empty)
        {
            return Task.FromResult(new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.Invalida));
        }

        return AgirAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.TrocarPlano,
            async (quem, ct) =>
            {
                var plano = await unidadeDaPlataforma.ExecutarAsync(c => catalogo.ObterAsync(planoId, c), ct);
                if (plano is null)
                {
                    return (StatusDaAcao.Recusada, "plano-inexistente", null);
                }

                return await operacao.NaOrganizacaoAsync<Ato>(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        var atual = await dados.LerAsync(organizacaoId, inner);
                        if (atual is null)
                        {
                            return (StatusDaAcao.NaoEncontrada, null, null);
                        }

                        if (atual.EncerradaEm is not null)
                        {
                            return (StatusDaAcao.Recusada, "organizacao-encerrada", null);
                        }

                        if (atual.Plano?.Id == planoId)
                        {
                            return (StatusDaAcao.JaEstava, null, null);
                        }

                        if (!plano.Ativo)
                        {
                            return (StatusDaAcao.Recusada, "plano-arquivado", null);
                        }

                        var recusa = RegrasDePlanos.RecusaDaTroca(plano, atual.Usuarios, atual.Unidades, atual.LimiteProprio);
                        if (recusa is not null)
                        {
                            return (StatusDaAcao.Recusada, recusa, null);
                        }

                        var resposta = await dados.DefinirPlanoAsync(organizacaoId, planoId, inner);
                        if (resposta != "feito")
                        {
                            return resposta switch
                            {
                                "abaixo-do-uso-usuarios" => (StatusDaAcao.Recusada, RegrasDePlanos.UsuariosAbaixoDoUso, null),
                                "abaixo-do-uso-unidades" => (StatusDaAcao.Recusada, RegrasDePlanos.UnidadesAbaixoDoUso, null),
                                "organizacao-inexistente" => (StatusDaAcao.NaoEncontrada, null, null),
                                _ => (StatusDaAcao.Recusada, "plano-inexistente", null),
                            };
                        }

                        var antes = new JsonObject { ["plano"] = atual.Plano?.Nome, ["planoId"] = atual.Plano?.Id.ToString("D") };
                        var depois = new JsonObject { ["plano"] = plano.Nome, ["planoId"] = plano.Id.ToString("D"), ["motivo"] = porque };
                        await auditLog.RecordAsync(
                            contexto,
                            new AuditEntry
                            {
                                Action = OperacaoOrganizacaoAuditActions.TrocarPlano,
                                ObjectType = "organizacao",
                                ObjectId = organizacaoId.ToString("D"),
                                Before = (JsonObject)antes.DeepClone(),
                                After = new JsonObject { ["plano"] = plano.Nome, ["planoId"] = plano.Id.ToString("D"), ["motivo"] = porque, ["operador"] = quem },
                            },
                            inner);
                        return (StatusDaAcao.Feito, null, Entrada(ator, PlataformaOrganizacaoAuditActions.TrocarPlano, organizacaoId, antes, depois));
                    },
                    ct);
            },
            cancellationToken);
    }

    /// <summary>Creates a unit in the organization's name, up to its limit (the same rule the owner meets in the app).</summary>
    public async Task<ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>> CriarUnidadeAsync(AtorDaPlataforma ator, Guid organizacaoId, string? nome, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var porque = Motivo(motivo);
        if (porque is null || string.IsNullOrWhiteSpace(nome) || nome.Trim().Length > CriacaoDeUnidades.MaximoNome)
        {
            return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Invalida);
        }

        if (!(await EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.NaoEncontrada);
        }

        var quem = await QuemAsync(ator, cancellationToken);
        return await ComTentativaAsync(
            ator,
            organizacaoId,
            PlataformaOrganizacaoAuditActions.CriarUnidade,
            async ct =>
            {
                var atual = await LerDadosAsync(organizacaoId, ct);
                if (atual is null)
                {
                    return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.NaoEncontrada);
                }

                if (atual.EncerradaEm is not null)
                {
                    return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Recusada, Codigo: "organizacao-encerrada");
                }

                var r = await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(organizacaoId, (contexto, inner) => criacaoDeUnidades.CriarAsync(contexto, nome, null, quem, porque, inner), ct));
                switch (r.Status)
                {
                    case StatusDaCriacaoDeUnidade.Criada:
                        await unidadeDaPlataforma.ExecutarAsync(
                            async c =>
                            {
                                await auditoria.RegistrarAsync(
                                    Entrada(ator, PlataformaOrganizacaoAuditActions.CriarUnidade, organizacaoId, null, new JsonObject { ["unidade"] = nome.Trim(), ["usadas"] = r.Usadas, ["limite"] = r.Limite, ["motivo"] = porque }),
                                    ator.Ip,
                                    c);
                                return true;
                            },
                            ct);
                        return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Feito, r);
                    case StatusDaCriacaoDeUnidade.LimiteAtingido:
                        return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Recusada, r, "limite-de-unidades");
                    case StatusDaCriacaoDeUnidade.NomeEmUso:
                        return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Recusada, r, "nome-em-uso");
                    case StatusDaCriacaoDeUnidade.OrganizacaoNaoEncontrada:
                        return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.NaoEncontrada);
                    default:
                        return new ResultadoDaAcao<ResultadoDaCriacaoDeUnidade>(StatusDaAcao.Invalida);
                }
            },
            cancellationToken);
    }

    // ---- shared ----

    /// <summary>
    /// The shape of every act on ONE existing organization: scope, operator credential, then the act inside a platform unit of work. The act returns its status and, when it changed something, the record of the
    /// platform trail, which is appended here (so a refused or repeated act leaves none). On success the answer is the organization as it is now.
    /// </summary>
    private async Task<ResultadoDaAcao<ResumoDaOrganizacao>> AgirAsync(
        AtorDaPlataforma ator,
        Guid organizacaoId,
        string acao,
        Func<string, CancellationToken, Task<Ato>> ato,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (!(await EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<ResumoDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var quem = await QuemAsync(ator, cancellationToken);
        var (status, codigo, registro) = await ComTentativaAsync(ator, organizacaoId, acao, ct => operador.ExecutarAsync(() => ato(quem, ct)), cancellationToken);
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

        if (status is not (StatusDaAcao.Feito or StatusDaAcao.JaEstava))
        {
            return new ResultadoDaAcao<ResumoDaOrganizacao>(status, Codigo: codigo);
        }

        var agora = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault();
        return new ResultadoDaAcao<ResumoDaOrganizacao>(status, agora);
    }

    /// <summary>
    /// The order that leaves no act without a record. The platform trail and the organization's audit live in different database roles, so they cannot share one transaction without breaking the RLS: (1) the
    /// attempt is appended to the platform trail and COMMITTED first; (2) the work runs (the change, with the organization's audit); (3) if it throws, a failure record is appended and the exception goes on;
    /// (4) the caller appends the record of the finished act. A crash between 1 and 4 leaves the attempt, which says what was being done by whom.
    /// </summary>
    internal async Task<T> ComTentativaAsync<T>(AtorDaPlataforma ator, Guid organizacaoId, string acao, Func<CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken, Guid? conta = null)
    {
        await RegistrarNaPlataformaAsync(ator, PlataformaOrganizacaoAuditActions.Tentar, organizacaoId, acao, cancellationToken, conta);
        try
        {
            return await trabalho(cancellationToken);
        }
        catch (Exception)
        {
            await RegistrarNaPlataformaAsync(ator, PlataformaOrganizacaoAuditActions.FalharAto, organizacaoId, acao, CancellationToken.None, conta);
            throw;
        }
    }

    internal Task<bool> RegistrarNaPlataformaAsync(AtorDaPlataforma ator, string tipo, Guid organizacaoId, string acao, CancellationToken cancellationToken, Guid? conta = null) =>
        unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(Entrada(ator, tipo, organizacaoId, null, conta is { } c ? new JsonObject { ["acao"] = acao, ["conta"] = c.ToString("D") } : new JsonObject { ["acao"] = acao }), ator.Ip, ct);
                return true;
            },
            cancellationToken);

    internal Task<DadosDaOrganizacao?> LerDadosAsync(Guid organizacaoId, CancellationToken cancellationToken) =>
        operacao.NaOrganizacaoAsync(organizacaoId, (_, inner) => dados.LerAsync(organizacaoId, inner), cancellationToken);

    internal static AuditEntry Entrada(AtorDaPlataforma ator, string acao, Guid organizacaoId, JsonObject? antes, JsonObject? depois) => new()
    {
        Action = acao,
        UserId = ator.AdministradorId,
        ObjectType = "organizacao",
        ObjectId = organizacaoId.ToString("D"),
        Before = antes,
        After = depois,
    };

    internal Task<EscopoDoAdministrador> EscopoAsync(Guid administradorId, CancellationToken cancellationToken) =>
        unidadeDaPlataforma.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);

    /// <summary>The name that goes into the organization's own trail: the administrator's e-mail when it fits the operator-name rule, else a stable id.</summary>
    internal async Task<string> QuemAsync(AtorDaPlataforma ator, CancellationToken cancellationToken)
    {
        var administrador = await unidadeDaPlataforma.ExecutarAsync(ct => administradores.PorIdAsync(ator.AdministradorId, ct), cancellationToken);
        return administrador is not null && OperacaoDePlataforma.OperadorEhValido(administrador.Email) ? administrador.Email : $"admin-{ator.AdministradorId:N}";
    }

    internal static string? Motivo(string? motivo) => motivo?.Trim() is { Length: > 0 and <= MaximoMotivo } m ? m : null;

    private static string? Vazio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
