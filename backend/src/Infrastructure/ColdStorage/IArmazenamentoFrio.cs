namespace Flow4Tech.Infrastructure.ColdStorage;

/// <summary>Cold layer port (F4-0315): opaque bytes by key. Encryption and the manifest live in <see cref="CamadaFria"/>, not here.</summary>
public interface IArmazenamentoFrio
{
    Task GravarAsync(string chave, byte[] conteudo, CancellationToken ct = default);

    /// <summary>Null when the key does not exist.</summary>
    Task<byte[]?> LerAsync(string chave, CancellationToken ct = default);

    /// <summary>Keys that start with the prefix, ordinal order.</summary>
    Task<IReadOnlyList<string>> ListarAsync(string prefixo, CancellationToken ct = default);

    /// <summary>Idempotent: deleting a missing key is not an error.</summary>
    Task ApagarAsync(string chave, CancellationToken ct = default);
}

public static class ChaveFria
{
    public static void Validar(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ArgumentException.ThrowIfNullOrEmpty(chave);
        var ok = chave.Length <= 512 && chave[0] != '/' && !chave.Contains("..", StringComparison.Ordinal)
            && chave.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-' or '.');
        if (!ok)
        {
            throw new ArgumentException("Invalid cold storage key.", nameof(chave));
        }
    }
}
