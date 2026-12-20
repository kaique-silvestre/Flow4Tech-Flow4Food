using System.Globalization;
using System.Text;

namespace Flow4Tech.Legado;

/// <summary>
/// Text and number rules shared by every sheet. They mirror what the product's importers accept, so a value that would be refused is caught here and goes to the pending list with its reason
/// instead of refusing a whole sheet. Money is integer cents and nothing is ever rounded: a value that does not fit comes back as <see langword="null"/>.
/// </summary>
internal static class Texto
{
    /// <summary>The comparison key of a name: no accents, upper case, single spaces. Same rule as the product's importers.</summary>
    public static string Chave(string? texto)
    {
        var decomposto = (texto ?? string.Empty).Normalize(NormalizationForm.FormD);
        var limpo = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            limpo.Append(c);
        }

        return string.Join(' ', limpo.ToString().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The trimmed text when it has between <paramref name="minimo"/> and <paramref name="maximo"/> characters, no control character and does not start with "=" (a formula, refused by the reader).</summary>
    public static string? Nome(string? texto, int minimo, int maximo, out string motivo)
    {
        var limpo = texto?.Trim() ?? string.Empty;
        motivo = string.Empty;
        if (limpo.Length == 0)
        {
            motivo = "sem nome";
        }
        else if (limpo.Length < minimo || limpo.Length > maximo)
        {
            motivo = $"nome com {limpo.Length} letras (o novo aceita de {minimo} a {maximo})";
        }
        else if (limpo.Any(char.IsControl))
        {
            motivo = "nome com caractere de controle";
        }
        else if (limpo[0] == '=')
        {
            motivo = "nome começa com \"=\" (o importador recusa como fórmula)";
        }

        return motivo.Length == 0 ? limpo : null;
    }

    /// <summary>Texto livre opcional: o texto limpo, ou nulo quando está em branco; <paramref name="valido"/> é falso quando não cabe (nada é cortado).</summary>
    public static string? Opcional(string? texto, int maximo, out bool valido)
    {
        var limpo = texto?.Trim() ?? string.Empty;
        valido = limpo.Length <= maximo && !limpo.Any(char.IsControl) && (limpo.Length == 0 || limpo[0] != '=');
        return valido && limpo.Length > 0 ? limpo : null;
    }

    /// <summary>"12,5" for 12.5 and "3" for 3.000: invariant digits, comma as the separator, no trailing zeros. Never a thousands separator.</summary>
    public static string Numero(decimal valor) => valor.ToString("0.############################", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>Integer cents as "85,00".</summary>
    public static string Reais(long centavos)
    {
        var sinal = centavos < 0 ? "-" : string.Empty;
        var absoluto = Math.Abs(centavos);
        return string.Create(CultureInfo.InvariantCulture, $"{sinal}{absoluto / 100},{absoluto % 100:00}");
    }

    /// <summary>The cents of an amount in reais, or null when the amount is not an exact number of cents (nothing is rounded) or does not fit.</summary>
    public static long? Centavos(decimal reais)
    {
        var centavos = reais * 100m;
        return centavos != decimal.Truncate(centavos) || Math.Abs(centavos) > long.MaxValue / 2 ? null : (long)centavos;
    }

    /// <summary>Cents of an amount in reais rounded to the nearest cent, half away from zero (the rule the product uses in Estoque/Domain/Insumo.cs). Only for the opening balances, which are declared in arredondamentos.csv; null when it does not fit.</summary>
    public static long? CentavosArredondados(decimal reais) =>
        Math.Abs(reais) > long.MaxValue / 400m ? null : (long)decimal.Round(reais * 100m, 0, MidpointRounding.AwayFromZero);

    public static string Data(DateOnly dia) => dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>The old system's unit (stored as the enum name, "GRAMA", or its value, "g") as the new base unit plus the factor that converts a quantity: kg becomes g (x1000), L becomes ml (x1000). Null when the new system has no such unit.</summary>
    public static (string Base, decimal Fator)? Unidade(string? antiga) => Chave(antiga) switch
    {
        "UNIDADE" or "UN" => ("un", 1m),
        "GRAMA" or "G" => ("g", 1m),
        "QUILOGRAMA" or "KG" => ("g", 1000m),
        "MILILITRO" or "ML" => ("ml", 1m),
        "LITRO" or "L" => ("ml", 1000m),
        _ => null,
    };

    /// <summary>CNPJ with 14 digits and valid check digits (the same weights as the product), as digits only; null otherwise.</summary>
    public static string? Cnpj(string? entrada)
    {
        var limpo = new string((entrada ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (limpo.Length != 14 || limpo.Distinct().Count() == 1)
        {
            return null;
        }

        return limpo[12] == Digito(limpo, 12) && limpo[13] == Digito(limpo, 13) ? limpo : null;
    }

    private static char Digito(string cnpj, int quantos)
    {
        var soma = 0;
        for (var i = 0; i < quantos; i++)
        {
            soma += (cnpj[i] - '0') * (2 + ((quantos - 1 - i) % 8));
        }

        var resto = soma % 11;
        return (char)('0' + (resto < 2 ? 0 : 11 - resto));
    }

    /// <summary>A cell for a file a person opens in a spreadsheet: a text that starts like a formula gets a leading apostrophe.</summary>
    public static string Segura(string? texto)
    {
        var valor = texto ?? string.Empty;
        if (valor.Length > 1 && valor[0] == '-' && valor.Skip(1).All(c => char.IsAsciiDigit(c) || c is ',' or '.'))
        {
            return valor; // a negative number is a number, not a formula
        }

        return valor.Length > 0 && valor[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + valor : valor;
    }

    /// <summary>The inverse of <see cref="Segura"/>: drops the apostrophe it put in front of a cell that looks like a formula.</summary>
    public static string Desfazer(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return texto.Length > 1 && texto[0] == '\'' && texto[1] is '=' or '+' or '-' or '@' or '\t' or '\r' ? texto[1..] : texto;
    }
}
