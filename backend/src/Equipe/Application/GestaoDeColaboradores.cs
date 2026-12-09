using System.Text.Json.Nodes;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Equipe.Application;

[PermissionCatalog]
public static class EquipePermissions
{
    /// <summary>See the collaborators.</summary>
    public const string Ver = "equipe:ver";

    /// <summary>Register, edit, link to units and deactivate collaborators.</summary>
    public const string Gerenciar = "equipe:gerenciar";

    /// <summary>Set the commission rule of the organization or the unit and the waiter exceptions.</summary>
    public const string ConfigurarComissao = "comissao:configurar";

    /// <summary>See the commission entries and the statistics of every waiter.</summary>
    public const string VerComissoes = "comissao:ver";

    /// <summary>See only the own commission entries and figures (the waiter).</summary>
    public const string VerComissoesProprias = "comissao:ver-proprias";

    /// <summary>Adjust the value of an entry or delete it, with a reason. LIMITED by the amount it moves: asked of the engine in the handler with the cents the server measured.</summary>
    public const string AjustarComissao = "comissao:ajustar";

    /// <summary>Send the open commissions of a waiter to the bills to pay.</summary>
    public const string PagarComissao = "comissao:pagar";

    /// <summary>Import the open commissions of the old system from a spreadsheet (preview, apply and undo): books money owed to the staff, so it is its own permission.</summary>
    public const string ImportarComissoes = "comissao:importar";
}

[AuditCatalog]
public static class EquipeAuditActions
{
    public const string ColaboradorCriar = "colaborador:criar";

    public const string ColaboradorAlterar = "colaborador:alterar";

    public const string ColaboradorDesativar = "colaborador:desativar";

    public const string ColaboradorReativar = "colaborador:reativar";

    public const string ComissaoExcecao = "comissao:excecao";

    public const string ComissaoAjustar = "comissao:ajustar";

    public const string ComissaoExcluir = "comissao:excluir";

    public const string ComissaoPagar = "comissao:pagar";

    /// <summary>The entry born from a closed comanda (a system action: no user).</summary>
    public const string ComissaoLancar = "comissao:lancar";

    /// <summary>A refund or a cancellation took money off an entry (a system action: no user).</summary>
    public const string ComissaoReverter = "comissao:reverter";

    public const string ComissaoImportar = "comissao:importar";

    public const string ComissaoDesfazerImportacao = "comissao:desfazer-importacao";
}

/// <summary>
/// The commission rule as layered options (ADR-013): organization, then unit, with the lock of the organization. The percentage is of the base the other two options shape; the waiter's own
/// exception (<see cref="Colaborador.ComissaoExcecaoPercentual"/>) wins over all of them.
/// </summary>
[SettingsCatalog]
public static class EquipeSettings
{
    public static readonly SettingDefinition ComissaoPercentual = new(
        "comissao.percentual",
        SettingType.Numero,
        "0",
        SettingLayers.OrganizacaoEUnidade,
        "Percentual de comissao do garcom sobre a base de calculo (0 a 100).")
    {
        Minimum = 0,
        Maximum = RegrasDeComissao.Maximo,
        Validator = texto => decimal.TryParse(texto, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var valor) && RegrasDeComissao.PercentualValido(valor),
    };

    public static readonly SettingDefinition IncluirTaxaDeServico = new(
        "comissao.incluir-taxa-servico",
        SettingType.Booleano,
        "false",
        SettingLayers.OrganizacaoEUnidade,
        "A base da comissao inclui a taxa de servico.");

    public static readonly SettingDefinition AbaterDescontos = new(
        "comissao.abater-descontos",
        SettingType.Booleano,
        "true",
        SettingLayers.OrganizacaoEUnidade,
        "A base da comissao desconta os descontos concedidos na comanda.");
}

/// <summary>Port: the collaborators of the current organization. Runs inside a unit of work.</summary>
public interface IColaboradorStore
{
    /// <summary>All of them, active or not, by name.</summary>
    Task<IReadOnlyList<Colaborador>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<Colaborador?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Ignores case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid? exceto, CancellationToken cancellationToken);

    /// <summary>Another collaborator already holds the account.</summary>
    Task<bool> UsuarioEmUsoAsync(Guid organizationId, Guid usuarioId, Guid? exceto, CancellationToken cancellationToken);

    Task<bool> UsuarioExisteAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken);

    /// <summary>How many of the units exist in the organization.</summary>
    Task<int> UnidadesExistentesAsync(Guid organizationId, IReadOnlyCollection<Guid> unidadeIds, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, Colaborador colaborador, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Optimistic update of everything but the commission exception: false when the stored version is not <paramref name="versaoEsperada"/>.</summary>
    Task<bool> AlterarAsync(Guid organizationId, Colaborador novo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task DefinirExcecaoAsync(Guid organizationId, Guid id, decimal? percentual, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The store's refusal of a value another write took after the lookup. It aborts the unit of work.</summary>
public sealed class ColaboradorRepetidoException : Exception
{
    public ColaboradorRepetidoException()
    {
    }

    public ColaboradorRepetidoException(string message)
        : base(message)
    {
    }

    public ColaboradorRepetidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public enum ResultadoDoColaborador
{
    Ok,

    /// <summary>Unknown id, or one of another organization (RLS makes both the same).</summary>
    NaoEncontrado,

    Invalido,

    NomeEmUso,

    UsuarioEmUso,

    VersaoDesatualizada,
}

public sealed record RespostaDoColaborador(ResultadoDoColaborador Resultado, Colaborador? Colaborador = null);

public sealed record DadosDoColaborador(string? Nome, string? Funcao, string? Telefone, Guid? UsuarioId, bool Ativo, IReadOnlyList<Guid>? UnidadeIds);

/// <summary>Registering and changing collaborators. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeColaboradores(IUnitOfWork unitOfWork, IColaboradorStore store, IAuditLog audit, IClock clock)
{
    public Task<IReadOnlyList<Colaborador>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.ListarAsync(request.Organization.OrganizationId, ct), cancellationToken);
    }

    public Task<RespostaDoColaborador> CriarAsync(IRequestContext request, DadosDoColaborador dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return Montar(EntityId.New().Value, 1, dados with { Ativo = true }) is { } novo
            ? GravarAsync(request, novo, null, cancellationToken)
            : Task.FromResult(new RespostaDoColaborador(ResultadoDoColaborador.Invalido));
    }

    public Task<RespostaDoColaborador> AlterarAsync(IRequestContext request, Guid id, DadosDoColaborador dados, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return Montar(id, versao + 1, dados) is { } novo
            ? GravarAsync(request, novo, versao, cancellationToken)
            : Task.FromResult(new RespostaDoColaborador(ResultadoDoColaborador.Invalido));
    }

    private static Colaborador? Montar(Guid id, int versao, DadosDoColaborador dados)
    {
        var unidadeIds = (dados.UnidadeIds ?? []).Distinct().ToList();
        return RegrasDeColaborador.Nome(dados.Nome) is { } nome
            && RegrasDeColaborador.Funcao(dados.Funcao) is { } funcao
            && RegrasDeColaborador.Opcional(dados.Telefone, 30, out var telefone)
            && unidadeIds.Count is >= 1 and <= RegrasDeColaborador.MaximoDeUnidades
                ? new Colaborador(id, nome, funcao, telefone, dados.UsuarioId, null, dados.Ativo, versao, unidadeIds)
                : null;
    }

    private async Task<RespostaDoColaborador> GravarAsync(IRequestContext request, Colaborador novo, int? versaoEsperada, CancellationToken cancellationToken)
    {
        var org = request.Organization.OrganizationId;
        var exceto = versaoEsperada is null ? (Guid?)null : novo.Id;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    Colaborador? antes = null;
                    if (versaoEsperada is not null && (antes = await store.AcharAsync(org, novo.Id, ct)) is null)
                    {
                        return new RespostaDoColaborador(ResultadoDoColaborador.NaoEncontrado);
                    }

                    if (await store.UnidadesExistentesAsync(org, [.. novo.UnidadeIds], ct) != novo.UnidadeIds.Count
                        || (novo.UsuarioId is { } usuario && !await store.UsuarioExisteAsync(org, usuario, ct)))
                    {
                        return new RespostaDoColaborador(ResultadoDoColaborador.Invalido);
                    }

                    if (await RepetidoAsync(org, novo, exceto, ct) is { } repetido)
                    {
                        return new RespostaDoColaborador(repetido);
                    }

                    // The commission exception is not part of this edit: it keeps what it was.
                    var gravar = novo with { ComissaoExcecaoPercentual = antes?.ComissaoExcecaoPercentual };
                    if (versaoEsperada is { } versao)
                    {
                        if (!await store.AlterarAsync(org, gravar, versao, clock.UtcNow, ct))
                        {
                            return new RespostaDoColaborador(ResultadoDoColaborador.VersaoDesatualizada);
                        }
                    }
                    else
                    {
                        await store.InserirAsync(org, gravar, clock.UtcNow, ct);
                    }

                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = Acao(antes, gravar),
                            ObjectType = "colaborador",
                            ObjectId = gravar.Id.ToString("D"),
                            Before = antes is null ? null : Retrato(antes),
                            After = Retrato(gravar),
                        },
                        ct);
                    return new RespostaDoColaborador(ResultadoDoColaborador.Ok, gravar);
                },
                cancellationToken);
        }
        catch (ColaboradorRepetidoException)
        {
            var repetido = await unitOfWork.ExecuteAsync(request, ct => RepetidoAsync(org, novo, exceto, ct), cancellationToken);
            return new RespostaDoColaborador(repetido ?? ResultadoDoColaborador.VersaoDesatualizada);
        }
    }

    private static string Acao(Colaborador? antes, Colaborador depois) => (antes, depois.Ativo) switch
    {
        (null, _) => EquipeAuditActions.ColaboradorCriar,
        ({ Ativo: true }, false) => EquipeAuditActions.ColaboradorDesativar,
        ({ Ativo: false }, true) => EquipeAuditActions.ColaboradorReativar,
        _ => EquipeAuditActions.ColaboradorAlterar,
    };

    private async Task<ResultadoDoColaborador?> RepetidoAsync(Guid org, Colaborador colaborador, Guid? exceto, CancellationToken ct)
    {
        if (await store.NomeEmUsoAsync(org, colaborador.Nome, exceto, ct))
        {
            return ResultadoDoColaborador.NomeEmUso;
        }

        return colaborador.UsuarioId is { } usuario && await store.UsuarioEmUsoAsync(org, usuario, exceto, ct) ? ResultadoDoColaborador.UsuarioEmUso : null;
    }

    // The phone of a person stays out of the audit trail (it cannot be erased from there): only whether there is one.
    private static JsonObject Retrato(Colaborador c) => new()
    {
        ["nome"] = c.Nome,
        ["funcao"] = c.Funcao,
        ["temTelefone"] = c.Telefone is not null,
        ["usuarioId"] = c.UsuarioId?.ToString("D"),
        ["ativo"] = c.Ativo,
        ["versao"] = c.Versao,
        ["unidadeIds"] = new JsonArray([.. c.UnidadeIds.Order().Select(i => (JsonNode)i.ToString("D"))]),
    };
}
