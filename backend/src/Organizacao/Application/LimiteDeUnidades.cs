namespace Flow4Tech.Organizacao.Application;

/// <summary>The plan an organization is on, as the server of the app reads it (F4-0285). A null limit is "no limit". Whoever needs the plan of an organization (limits, the feature matrix) reads it by <see cref="IPlanoDaOrganizacao"/>.</summary>
public sealed record PlanoDaOrganizacao(Guid Id, string Nome, int? LimiteUsuarios, int? LimiteUnidades);

/// <summary>The plan of the organization of the unit of work in progress (RLS; the id is only a guard). Null when the organization is on no plan.</summary>
public interface IPlanoDaOrganizacao
{
    Task<PlanoDaOrganizacao?> LerAsync(Guid organizacaoId, CancellationToken cancellationToken);
}

/// <summary>
/// How many units an organization may have (F4-0277, F4-0285). The effective limit is the organization's own limit when the platform set one, else the limit of its plan; an organization on no plan has the default.
/// A null result is "no limit". Pure rule: the count and the limit come from the server, never from the client.
/// </summary>
public static class LimiteDeUnidades
{
    /// <summary>Units of an organization that has neither an own limit nor a plan.</summary>
    public const int Padrao = 1;

    public const int Maximo = 1000;

    public static int? Efetivo(int? proprio, PlanoDaOrganizacao? plano) => proprio ?? (plano is null ? Padrao : plano.LimiteUnidades);

    /// <summary>One more unit fits when the organization has fewer than its limit (no limit: always).</summary>
    public static bool Permite(int usadas, int? limite) => limite is null || usadas < limite;

    public static bool LimiteValido(int limite) => limite is >= 1 and <= Maximo;

    /// <summary>A limit the organization already exceeds is refused: the platform never leaves a house over its limit without noticing.</summary>
    public static bool LimiteAceitavel(int limite, int usadas) => LimiteValido(limite) && limite >= usadas;
}

/// <summary>How many active accounts an organization may have: the limit of its plan (null or no plan: no limit). The organizations have no own user limit. The app server applies it in Identidade (<c>ILimiteDeUsuarios</c>).</summary>
public static class LimiteDeUsuarios
{
    public const int Maximo = 100_000;

    public static bool LimiteValido(int limite) => limite is >= 1 and <= Maximo;

    /// <summary>A limit the organization already exceeds is refused (the same rule as <see cref="LimiteDeUnidades.LimiteAceitavel"/>).</summary>
    public static bool LimiteAceitavel(int limite, int ativos) => LimiteValido(limite) && limite >= ativos;
}
