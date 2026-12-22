using System.Globalization;
using System.Text;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>E-mail of an administrator: trimmed and lower case, the key of the login and of the unique index. The same rule on every path (login, creation).</summary>
public static class EmailDeAdministrador
{
    public static bool TryNormalize(string? entrada, out string normalizado)
    {
        normalizado = string.Empty;
        var texto = entrada is null ? null : Minusculas(entrada.Trim());
        if (texto is null or { Length: < 3 or > 254 } || texto.Contains(' ', StringComparison.Ordinal))
        {
            return false;
        }

        var arroba = texto.IndexOf('@', StringComparison.Ordinal);
        if (arroba < 1 || arroba != texto.LastIndexOf('@') || arroba == texto.Length - 1)
        {
            return false;
        }

        normalizado = texto;
        return true;
    }

    /// <summary>A key for an e-mail that does not even parse: still bounded, so spraying malformed names is held too.</summary>
    public static string Chave(string? entrada)
    {
        if (TryNormalize(entrada, out var normalizado))
        {
            return normalizado;
        }

        var bruto = (entrada ?? string.Empty).Trim().ToUpperInvariant();
        return "?" + (bruto.Length <= 80 ? bruto : bruto[..80]);
    }

    /// <summary>The canonical case is lower, culture-invariant. Not <c>ToLowerInvariant</c>: CA1308 wants the upper form, which would change every stored key.</summary>
    private static string Minusculas(string texto) => CultureInfo.InvariantCulture.TextInfo.ToLower(texto);
}

/// <summary>The password rule of an administrator (the same shape as the application's: at least 10, at most 256 characters, NFKC, no symbol rules).</summary>
public static class SenhaDeAdministrador
{
    public const int Minimo = 10;
    public const int Maximo = 256;

    /// <summary>Raw input above this is refused BEFORE normalization and hashing (login and change).</summary>
    public const int LimiteDeEntrada = 1024;

    public static string Normalizar(string senha)
    {
        ArgumentNullException.ThrowIfNull(senha);
        return senha.Normalize(NormalizationForm.FormKC);
    }

    public static bool Valida(string? senha) =>
        senha is { Length: <= LimiteDeEntrada } && Normalizar(senha) is { } normalizada && new StringInfo(normalizada).LengthInTextElements is >= Minimo and <= Maximo;
}

/// <summary>Who may be created or changed through the screen: a delegated administrator has one of the four factory profiles. The super admin profile is never offered (the only one comes from the console).</summary>
public static class PerfilDeDelegado
{
    public static bool Oferecido(string? perfil) => perfil is not null && PerfisDaPlataforma.Delegados.Contains(perfil);

    public static bool NomeValido(string? nome, out string limpo)
    {
        limpo = nome?.Trim() ?? string.Empty;
        return limpo.Length is >= 1 and <= 120;
    }
}
