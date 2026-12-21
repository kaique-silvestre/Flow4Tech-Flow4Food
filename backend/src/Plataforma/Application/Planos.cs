using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for the plan catalog (F4-0285). Stable names: never rename one once published.</summary>
[AuditCatalog]
public static class PlataformaPlanoAuditActions
{
    public const string Criar = "plano:criar";
    public const string Editar = "plano:editar";
}

/// <summary>A plan of the catalog. A null limit is "no limit"; a null price is "no price" (the pilot). <see cref="Ativo"/> false: no longer offered, the organizations on it stay on it.</summary>
public sealed record PlanoDaPlataforma(Guid Id, string Nome, Money? PrecoMensal, int? LimiteUsuarios, int? LimiteUnidades, bool Ativo, DateTimeOffset CriadoEm, DateTimeOffset AtualizadoEm);

/// <summary>A plan with what the organizations on it use now (for the screen and for the rule "no limit below the use").</summary>
public sealed record PlanoComUso(PlanoDaPlataforma Plano, int Organizacoes, int MaiorUsoDeUsuarios, int MaiorUsoDeUnidades);

/// <summary>What the screen sends. <see cref="PrecoMensalEmCentavos"/> is integer cents of <see cref="RegrasDePlanos.Moeda"/>.</summary>
public sealed record ComandoDePlano(string? Nome, long? PrecoMensalEmCentavos, int? LimiteUsuarios, int? LimiteUnidades, bool Ativo, string? Motivo);

/// <summary>The catalog on the platform tables. Runs INSIDE a platform unit of work.</summary>
public interface ICatalogoDePlanos
{
    Task<IReadOnlyList<PlanoDaPlataforma>> ListarAsync(CancellationToken cancellationToken);

    Task<PlanoDaPlataforma?> ObterAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> NomeEmUsoAsync(string nome, Guid? exceto, CancellationToken cancellationToken);

    Task InserirAsync(PlanoDaPlataforma plano, CancellationToken cancellationToken);

    /// <summary>Writes the plan through <c>plataforma_atualizar_plano</c>, which locks the organizations of the plan before checking the use: <c>feito</c>, <c>plano-inexistente</c>, <c>abaixo-do-uso-usuarios</c> or <c>abaixo-do-uso-unidades</c>.</summary>
    Task<string> AtualizarAsync(PlanoDaPlataforma plano, CancellationToken cancellationToken);
}

/// <summary>The pure rules of the plans: what a plan may hold and when a limit would leave an organization over it.</summary>
public static class RegrasDePlanos
{
    public const string Moeda = "BRL";
    public const int MaximoNome = 80;
    public const long MaximoPrecoEmCentavos = 100_000_000_000;
    public const string UsuariosAbaixoDoUso = "limite-de-usuarios-abaixo-do-uso";
    public const string UnidadesAbaixoDoUso = "limite-de-unidades-abaixo-do-uso";

    public static bool Valido(string? nome, long? precoEmCentavos, int? limiteUsuarios, int? limiteUnidades) =>
        nome?.Trim() is { Length: > 0 and <= MaximoNome }
        && (precoEmCentavos is null || precoEmCentavos is >= 0 and <= MaximoPrecoEmCentavos)
        && (limiteUsuarios is not { } u || LimiteDeUsuarios.LimiteValido(u))
        && (limiteUnidades is not { } n || LimiteDeUnidades.LimiteValido(n));

    /// <summary>
    /// The refusal of a plan whose limits would be below what the organizations on it use, or null. The users count for every organization; the units only for an organization with no own limit (the own
    /// limit wins over the plan's, so the plan's does not apply to it).
    /// </summary>
    public static string? RecusaDosLimites(int? limiteUsuarios, int? limiteUnidades, IEnumerable<ResumoDaOrganizacao> organizacoes)
    {
        ArgumentNullException.ThrowIfNull(organizacoes);
        var lista = organizacoes.ToList();
        if (limiteUsuarios is { } u && lista.Any(o => !LimiteDeUsuarios.LimiteAceitavel(u, o.Usuarios)))
        {
            return UsuariosAbaixoDoUso;
        }

        return limiteUnidades is { } n && lista.Any(o => o.LimiteProprio is null && !LimiteDeUnidades.LimiteAceitavel(n, o.Unidades)) ? UnidadesAbaixoDoUso : null;
    }

    /// <summary>The refusal of moving ONE organization to <paramref name="plano"/>, or null: its use must fit the plan's limits (units only when it has no own limit).</summary>
    public static string? RecusaDaTroca(PlanoDaPlataforma plano, int usuarios, int unidades, int? limiteProprioDeUnidades)
    {
        ArgumentNullException.ThrowIfNull(plano);
        if (plano.LimiteUsuarios is { } u && !LimiteDeUsuarios.LimiteAceitavel(u, usuarios))
        {
            return UsuariosAbaixoDoUso;
        }

        return plano.LimiteUnidades is { } n && limiteProprioDeUnidades is null && !LimiteDeUnidades.LimiteAceitavel(n, unidades) ? UnidadesAbaixoDoUso : null;
    }
}

/// <summary>
/// The plan catalog of the Control Tower (F4-0285, stories 25 and 26): the platform creates and edits plans (price, limit of users, limit of units) with a reason, and never a limit below what an organization of the
/// plan already uses. Plans are never deleted: an archived plan is no longer offered. The plan and its platform-trail record are written in ONE platform unit of work (nothing crosses to an organization here).
/// </summary>
public sealed class PlanosDaPlataforma(ICatalogoDePlanos catalogo, IConsultaDeOrganizacoes consulta, IOperadorDaPlataforma operador, IUnidadeDaPlataforma unidade, IAuditoriaDaPlataforma auditoria, IClock clock)
{
    public async Task<IReadOnlyList<PlanoComUso>> ListarAsync(CancellationToken cancellationToken)
    {
        var planos = await unidade.ExecutarAsync(ct => catalogo.ListarAsync(ct), cancellationToken);
        var organizacoes = await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken));
        return [.. planos.Select(p => ComUso(p, organizacoes))];
    }

    public async Task<ResultadoDaAcao<PlanoComUso>> CriarAsync(AtorDaPlataforma ator, ComandoDePlano comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(comando);
        var porque = OrganizacoesDaPlataforma.Motivo(comando.Motivo);
        if (porque is null || !RegrasDePlanos.Valido(comando.Nome, comando.PrecoMensalEmCentavos, comando.LimiteUsuarios, comando.LimiteUnidades))
        {
            return new ResultadoDaAcao<PlanoComUso>(StatusDaAcao.Invalida);
        }

        var agora = clock.UtcNow;
        var plano = Montar(EntityId.New().Value, comando, agora, agora);
        var criado = await unidade.ExecutarAsync(
            async ct =>
            {
                if (await catalogo.NomeEmUsoAsync(plano.Nome, null, ct))
                {
                    return false;
                }

                await catalogo.InserirAsync(plano, ct);
                await auditoria.RegistrarAsync(Entrada(ator, PlataformaPlanoAuditActions.Criar, plano.Id, null, Documento(plano, porque)), ator.Ip, ct);
                return true;
            },
            cancellationToken);
        return criado
            ? new ResultadoDaAcao<PlanoComUso>(StatusDaAcao.Feito, new PlanoComUso(plano, 0, 0, 0))
            : new ResultadoDaAcao<PlanoComUso>(StatusDaAcao.Recusada, Codigo: "nome-em-uso");
    }

    public async Task<ResultadoDaAcao<PlanoComUso>> EditarAsync(AtorDaPlataforma ator, Guid id, ComandoDePlano comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(comando);
        var porque = OrganizacoesDaPlataforma.Motivo(comando.Motivo);
        if (porque is null || !RegrasDePlanos.Valido(comando.Nome, comando.PrecoMensalEmCentavos, comando.LimiteUsuarios, comando.LimiteUnidades))
        {
            return new ResultadoDaAcao<PlanoComUso>(StatusDaAcao.Invalida);
        }

        var organizacoes = await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken));
        var doPlano = organizacoes.Where(o => o.Plano?.Id == id).ToList();
        var recusa = RegrasDePlanos.RecusaDosLimites(comando.LimiteUsuarios, comando.LimiteUnidades, doPlano);
        if (recusa is not null)
        {
            var (uso, limite) = recusa == RegrasDePlanos.UsuariosAbaixoDoUso
                ? (doPlano.Max(o => o.Usuarios), comando.LimiteUsuarios)
                : (doPlano.Where(o => o.LimiteProprio is null).Max(o => o.Unidades), comando.LimiteUnidades);
            return new ResultadoDaAcao<PlanoComUso>(StatusDaAcao.Recusada, Codigo: recusa, Detalhes: new Dictionary<string, object?> { ["usadas"] = uso, ["limite"] = limite });
        }

        var (status, codigo, plano) = await unidade.ExecutarAsync<(StatusDaAcao Status, string? Codigo, PlanoDaPlataforma? Plano)>(
            async ct =>
            {
                var antes = await catalogo.ObterAsync(id, ct);
                if (antes is null)
                {
                    return (StatusDaAcao.NaoEncontrada, null, null);
                }

                var novo = Montar(id, comando, antes.CriadoEm, clock.UtcNow);
                if (await catalogo.NomeEmUsoAsync(novo.Nome, id, ct))
                {
                    return (StatusDaAcao.Recusada, "nome-em-uso", null);
                }

                if (SemMudanca(antes, novo))
                {
                    return (StatusDaAcao.JaEstava, null, antes);
                }

                var gravado = await catalogo.AtualizarAsync(novo, ct);
                if (gravado != "feito")
                {
                    // A user or unit was created after the first reading: the locked check is the one that counts.
                    return (StatusDaAcao.Recusada, gravado == "abaixo-do-uso-usuarios" ? RegrasDePlanos.UsuariosAbaixoDoUso : gravado == "abaixo-do-uso-unidades" ? RegrasDePlanos.UnidadesAbaixoDoUso : "plano-inexistente", null);
                }

                await auditoria.RegistrarAsync(Entrada(ator, PlataformaPlanoAuditActions.Editar, id, Documento(antes, null), Documento(novo, porque)), ator.Ip, ct);
                return (StatusDaAcao.Feito, null, novo);
            },
            cancellationToken);
        return plano is null
            ? new ResultadoDaAcao<PlanoComUso>(status, Codigo: codigo)
            : new ResultadoDaAcao<PlanoComUso>(status, ComUso(plano, organizacoes));
    }

    private static PlanoComUso ComUso(PlanoDaPlataforma plano, IReadOnlyList<ResumoDaOrganizacao> organizacoes)
    {
        var dele = organizacoes.Where(o => o.Plano?.Id == plano.Id).ToList();
        return new PlanoComUso(plano, dele.Count, dele.Count == 0 ? 0 : dele.Max(o => o.Usuarios), dele.Where(o => o.LimiteProprio is null).Select(o => o.Unidades).DefaultIfEmpty(0).Max());
    }

    private static PlanoDaPlataforma Montar(Guid id, ComandoDePlano c, DateTimeOffset criadoEm, DateTimeOffset agora) =>
        new(id, c.Nome!.Trim(), c.PrecoMensalEmCentavos is { } centavos ? new Money(centavos, RegrasDePlanos.Moeda) : null, c.LimiteUsuarios, c.LimiteUnidades, c.Ativo, criadoEm, agora);

    private static bool SemMudanca(PlanoDaPlataforma a, PlanoDaPlataforma b) =>
        a.Nome == b.Nome && a.PrecoMensal == b.PrecoMensal && a.LimiteUsuarios == b.LimiteUsuarios && a.LimiteUnidades == b.LimiteUnidades && a.Ativo == b.Ativo;

    private static JsonObject Documento(PlanoDaPlataforma p, string? motivo)
    {
        var o = new JsonObject
        {
            ["nome"] = p.Nome,
            ["precoMensalEmCentavos"] = p.PrecoMensal?.Cents,
            ["limiteUsuarios"] = p.LimiteUsuarios,
            ["limiteUnidades"] = p.LimiteUnidades,
            ["ativo"] = p.Ativo,
        };
        if (motivo is not null)
        {
            o["motivo"] = motivo;
        }

        return o;
    }

    private static AuditEntry Entrada(AtorDaPlataforma ator, string acao, Guid id, JsonObject? antes, JsonObject depois) => new()
    {
        Action = acao,
        UserId = ator.AdministradorId,
        ObjectType = "plano",
        ObjectId = id.ToString("D"),
        Before = antes,
        After = depois,
    };
}
