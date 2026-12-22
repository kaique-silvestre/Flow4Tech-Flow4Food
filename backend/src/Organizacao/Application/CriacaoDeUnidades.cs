using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Organizacao.Application;

[AuditCatalog]
public static class UnidadeAuditActions
{
    public const string Criar = "unidade:criar";
}

public enum StatusDaCriacaoDeUnidade
{
    Criada,

    /// <summary>The organization already has as many units as its limit allows.</summary>
    LimiteAtingido,

    NomeInvalido,

    /// <summary>Another unit of the organization has this name.</summary>
    NomeEmUso,

    OrganizacaoNaoEncontrada,
}

/// <summary><see cref="Usadas"/> and <see cref="Limite"/> are what the server found (the screens show them as the reason of a refusal).</summary>
public sealed record ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade Status, Guid? UnidadeId, int Usadas, int? Limite);

/// <summary>The units of the organization and its limit. Every member runs INSIDE a unit of work of that organization (RLS filters; nothing filters by organization here).</summary>
public interface IUnidadesDaOrganizacao
{
    /// <summary>Locks the organization row (two creations of one organization serialize here) and reads its own limit, its plan and how many units it has. Null when the organization does not exist.</summary>
    Task<(int? LimiteProprio, PlanoDaOrganizacao? Plano, int Usadas)?> TravarAsync(Guid organizacaoId, CancellationToken cancellationToken);

    Task<bool> NomeEmUsoAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizacaoId, Guid id, string nome, CancellationToken cancellationToken);

    Task VincularAsync(Guid organizacaoId, Guid usuarioId, Guid unidadeId, CancellationToken cancellationToken);
}

/// <summary>
/// Creates a unit of an organization, checking the limit in the SAME unit of work that locks the organization row and inserts (two creations at once cannot both take the last place). The owner (app route)
/// and the platform (Control Tower, in the organization's name) use this one rule. The audit record joins the unit of work.
/// </summary>
public sealed class CriacaoDeUnidades(IUnitOfWork unitOfWork, IUnidadesDaOrganizacao unidades, IAuditLog audit)
{
    public const int MaximoNome = 120;

    /// <summary>Creates a unit under the organization's row lock: the limit is checked first, then the name, and the audit record joins the unit of work.</summary>
    /// <param name="organizacao">The organization (from the session for the owner, chosen by the platform for an administrator).</param>
    /// <param name="vincular">The account that gets access to the new unit (the owner who created it); null for the platform.</param>
    /// <param name="operador">Who acts on the platform side; null when the owner acts (the audit record then names the account).</param>
    public Task<ResultadoDaCriacaoDeUnidade> CriarAsync(OrganizationContext organizacao, string? nome, Guid? vincular, string? operador, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        var limpo = nome?.Trim();
        if (string.IsNullOrEmpty(limpo) || limpo.Length > MaximoNome)
        {
            return Task.FromResult(new ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade.NomeInvalido, null, 0, 0));
        }

        return unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                var lido = await unidades.TravarAsync(organizacao.OrganizationId, ct);
                if (lido is null)
                {
                    return new ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade.OrganizacaoNaoEncontrada, null, 0, 0);
                }

                var (proprio, plano, usadas) = lido.Value;

                var limite = LimiteDeUnidades.Efetivo(proprio, plano);
                if (!LimiteDeUnidades.Permite(usadas, limite))
                {
                    return new ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade.LimiteAtingido, null, usadas, limite);
                }

                if (await unidades.NomeEmUsoAsync(organizacao.OrganizationId, limpo, ct))
                {
                    return new ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade.NomeEmUso, null, usadas, limite);
                }

                var id = EntityId.New().Value;
                await unidades.InserirAsync(organizacao.OrganizationId, id, limpo, ct);
                if (vincular is { } conta)
                {
                    await unidades.VincularAsync(organizacao.OrganizationId, conta, id, ct);
                }

                var depois = new JsonObject { ["nome"] = limpo, ["usadas"] = usadas + 1, ["limite"] = limite };
                if (operador is not null)
                {
                    depois["operador"] = operador;
                }

                if (motivo is not null)
                {
                    depois["motivo"] = motivo;
                }

                await audit.RecordAsync(
                    organizacao,
                    new AuditEntry { Action = UnidadeAuditActions.Criar, UserId = vincular, ObjectType = "unidade", ObjectId = id.ToString("D"), After = depois },
                    ct);
                return new ResultadoDaCriacaoDeUnidade(StatusDaCriacaoDeUnidade.Criada, id, usadas + 1, limite);
            },
            cancellationToken);
    }
}
