namespace Flow4Tech.Compras.Domain;

/// <summary>A supplier of the organization. <paramref name="Cnpj"/> is stored without punctuation.</summary>
public sealed record Fornecedor(
    Guid Id,
    string Nome,
    string? Cnpj,
    string? Contato,
    string? Telefone,
    string? Email,
    bool Ativo,
    int Versao,
    IReadOnlyList<Guid> InsumoIds)
{
    public RotinaDoFornecedor Rotina { get; init; } = RotinaDoFornecedor.Vazia;

    /// <summary>The items this supplier was chosen for, always some of <see cref="InsumoIds"/>.</summary>
    public IReadOnlyList<Guid> PreferidoDe { get; init; } = [];
}

public static class RegrasDeFornecedor
{
    public const int MaximoDeInsumos = 500;

    public static string? Nome(string? nome) => nome?.Trim() is { Length: >= 2 and <= 80 } limpo ? limpo : null;

    /// <summary>A blank text is no value; otherwise at most <paramref name="maximo"/> characters.</summary>
    public static bool Opcional(string? entrada, int maximo, out string? texto)
    {
        var limpo = entrada?.Trim() ?? string.Empty;
        texto = limpo.Length > 0 && limpo.Length <= maximo ? limpo : null;
        return limpo.Length <= maximo;
    }

    /// <summary>
    /// Optional. The CNPJ with or without punctuation: 12 digits or letters (the alphanumeric format of 2026) and 2 check digits, each character worth its ASCII code minus 48.
    /// </summary>
    public static bool Cnpj(string? entrada, out string? cnpj)
    {
        cnpj = null;
        if (string.IsNullOrWhiteSpace(entrada))
        {
            return true;
        }

        var limpo = new string([.. entrada.Where(c => c is not ('.' or '/' or '-' or ' ')).Select(char.ToUpperInvariant)]);
        var valido = limpo.Length == 14
            && limpo.Take(12).All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c))
            && limpo.Distinct().Count() > 1
            && limpo[12] == Digito(limpo, 12)
            && limpo[13] == Digito(limpo, 13);
        cnpj = valido ? limpo : null;
        return valido;
    }

    private static char Digito(string cnpj, int quantos)
    {
        var soma = 0;
        for (var i = 0; i < quantos; i++)
        {
            // Weights 2 to 9, from the right.
            soma += (cnpj[i] - '0') * (2 + ((quantos - 1 - i) % 8));
        }

        var resto = soma % 11;
        return (char)('0' + (resto < 2 ? 0 : 11 - resto));
    }
}
