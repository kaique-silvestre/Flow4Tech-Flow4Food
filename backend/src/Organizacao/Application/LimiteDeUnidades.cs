namespace Flow4Tech.Organizacao.Application;

/// <summary>
/// How many units an organization may have (F4-0277). The platform sets an own limit per organization; without one the default applies (the plan limit arrives with the plans). Pure rule: the count
/// and the limit come from the server, never from the client.
/// </summary>
public static class LimiteDeUnidades
{
    /// <summary>Units of an organization that has no own limit.</summary>
    public const int Padrao = 1;

    public const int Maximo = 1000;

    public static int Efetivo(int? proprio) => proprio ?? Padrao;

    /// <summary>One more unit fits when the organization has fewer than its limit.</summary>
    public static bool Permite(int usadas, int? proprio) => usadas < Efetivo(proprio);

    public static bool LimiteValido(int limite) => limite is >= 1 and <= Maximo;

    /// <summary>A limit the organization already exceeds is refused: the platform never leaves a house over its limit without noticing.</summary>
    public static bool LimiteAceitavel(int limite, int usadas) => LimiteValido(limite) && limite >= usadas;
}
