using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>What one record of the platform trail says, as it is stored (text for before/after, so the hash covers the exact bytes).</summary>
public sealed record RegistroDeAuditoriaDaPlataforma(
    Guid Id,
    long Sequencia,
    Guid? AdministradorId,
    string Acao,
    string Resultado,
    string? ObjetoTipo,
    string? ObjetoId,
    string? Antes,
    string? Depois,
    string? Ip,
    string? Correlacao,
    DateTimeOffset Em,
    string HashAnterior,
    string Hash);

public enum ViolacaoDaCadeia
{
    /// <summary>The stored hash is not the hash of the stored content: the record was altered.</summary>
    Alterado,

    /// <summary>The sequence skips a number: a record was removed.</summary>
    Removido,

    /// <summary>The link to the previous record is not the previous record's hash.</summary>
    Religado,
}

/// <summary>The first broken record of a verification (null when the chain is whole).</summary>
public sealed record ResultadoDaVerificacao(long Registros, long? PrimeiraSequenciaViolada, ViolacaoDaCadeia? Tipo)
{
    public bool Integra => PrimeiraSequenciaViolada is null;
}

/// <summary>
/// The hash chain of the platform trail (the platform's own, apart from the organizations'). SHA-256 over a canonical text: version, then every column except the hash itself, each as
/// <c>length:value</c> (so no value can shift into its neighbour), the instant as UTC with exactly 6 fractional digits (the precision of <c>timestamptz</c>) and the link to the previous hash.
/// Sequence 1 links to the empty text. Changing, removing or re-linking any record changes the verification.
/// </summary>
public static class CadeiaDeAuditoria
{
    public const string Genesis = "";

    public static string CalcularHash(RegistroDeAuditoriaDaPlataforma registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        var texto = new StringBuilder("v1");
        Campo(texto, registro.Id.ToString("D", CultureInfo.InvariantCulture));
        Campo(texto, registro.Sequencia.ToString(CultureInfo.InvariantCulture));
        Campo(texto, registro.AdministradorId?.ToString("D", CultureInfo.InvariantCulture));
        Campo(texto, registro.Acao);
        Campo(texto, registro.Resultado);
        Campo(texto, registro.ObjetoTipo);
        Campo(texto, registro.ObjetoId);
        Campo(texto, registro.Antes);
        Campo(texto, registro.Depois);
        Campo(texto, registro.Ip);
        Campo(texto, registro.Correlacao);
        Campo(texto, registro.Em.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture));
        Campo(texto, registro.HashAnterior);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }

    /// <summary>Walks the records in sequence order and reports the first one that does not hold.</summary>
    public static ResultadoDaVerificacao Verificar(IEnumerable<RegistroDeAuditoriaDaPlataforma> registros)
    {
        ArgumentNullException.ThrowIfNull(registros);
        var esperada = 1L;
        var anterior = Genesis;
        long total = 0;
        foreach (var registro in registros.OrderBy(r => r.Sequencia))
        {
            total++;
            if (registro.Sequencia != esperada)
            {
                return new ResultadoDaVerificacao(total, registro.Sequencia, ViolacaoDaCadeia.Removido);
            }

            if (!string.Equals(registro.HashAnterior, anterior, StringComparison.Ordinal))
            {
                return new ResultadoDaVerificacao(total, registro.Sequencia, ViolacaoDaCadeia.Religado);
            }

            if (!string.Equals(registro.Hash, CalcularHash(registro), StringComparison.Ordinal))
            {
                return new ResultadoDaVerificacao(total, registro.Sequencia, ViolacaoDaCadeia.Alterado);
            }

            anterior = registro.Hash;
            esperada++;
        }

        return new ResultadoDaVerificacao(total, null, null);
    }

    private static void Campo(StringBuilder texto, string? valor) =>
        texto.Append('|').Append(valor is null ? "-" : valor.Length.ToString(CultureInfo.InvariantCulture) + ":" + valor);
}
