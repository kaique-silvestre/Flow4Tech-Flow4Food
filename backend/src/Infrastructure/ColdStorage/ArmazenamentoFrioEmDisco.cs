namespace Flow4Tech.Infrastructure.ColdStorage;

/// <summary>Disk implementation (dev and tests).</summary>
public sealed class ArmazenamentoFrioEmDisco(string raiz) : IArmazenamentoFrio
{
    private readonly string _raiz = Path.GetFullPath(raiz);

    private string Caminho(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ChaveFria.Validar(chave);
        return Path.Combine(_raiz, chave.Replace('/', Path.DirectorySeparatorChar));
    }

    public async Task GravarAsync(string chave, byte[] conteudo, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        var temporario = caminho + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(temporario, conteudo, ct);
        File.Move(temporario, caminho, overwrite: true);
    }

    public async Task<byte[]?> LerAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        return File.Exists(caminho) ? await File.ReadAllBytesAsync(caminho, ct) : null;
    }

    public Task<IReadOnlyList<string>> ListarAsync(string prefixo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prefixo);
        IReadOnlyList<string> chaves = Directory.Exists(_raiz)
            ? [.. Directory.EnumerateFiles(_raiz, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(_raiz, f).Replace(Path.DirectorySeparatorChar, '/'))
                .Where(k => !k.EndsWith(".tmp", StringComparison.Ordinal) && k.StartsWith(prefixo, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)]
            : [];
        return Task.FromResult(chaves);
    }

    public Task ApagarAsync(string chave, CancellationToken ct = default)
    {
        File.Delete(Caminho(chave));
        return Task.CompletedTask;
    }
}
