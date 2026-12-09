namespace Flow4Tech.Equipe.Domain;

/// <summary>
/// A person who works in the house. <paramref name="UsuarioId"/> is the account when the person has access to the system (the comanda's waiter is an account, so it reaches the
/// collaborator through it). <paramref name="ComissaoExcecaoPercentual"/> is this person's own commission percentage; null follows the layered rule.
/// </summary>
public sealed record Colaborador(
    Guid Id,
    string Nome,
    string Funcao,
    string? Telefone,
    Guid? UsuarioId,
    decimal? ComissaoExcecaoPercentual,
    bool Ativo,
    int Versao,
    IReadOnlyList<Guid> UnidadeIds);

public static class RegrasDeColaborador
{
    public const int MaximoDeUnidades = 100;

    public const string Garcom = "garcom";

    public static readonly IReadOnlyList<string> Funcoes = [Garcom, "caixa", "cozinha", "gerente", "outro"];

    public static string? Nome(string? nome) => nome?.Trim() is { Length: >= 2 and <= 80 } limpo ? limpo : null;

    /// <summary>One of <see cref="Funcoes"/>, ignoring case; null otherwise.</summary>
    public static string? Funcao(string? funcao) => Funcoes.FirstOrDefault(f => string.Equals(f, funcao?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A blank text is no value; otherwise at most <paramref name="maximo"/> characters.</summary>
    public static bool Opcional(string? entrada, int maximo, out string? texto)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        texto = limpo.Length > 0 && limpo.Length <= maximo ? limpo : null;
        return limpo.Length <= maximo;
    }
}

/// <summary>The commission rule: a percentage of a base. Pure, so the rule that is applied can be stored with each sale (spec decision 52).</summary>
public static class RegrasDeComissao
{
    public const decimal Maximo = 100m;

    /// <summary>0 to 100 with at most two decimals (what the database stores).</summary>
    public static bool PercentualValido(decimal percentual) => percentual is >= 0m and <= Maximo && decimal.Round(percentual, 2) == percentual;

    /// <summary>The waiter's own percentage wins over the layered one.</summary>
    public static decimal Aplicavel(decimal? excecao, decimal daRegra) => excecao ?? daRegra;
}
