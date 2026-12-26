using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Flow4Tech.Infrastructure.ColdStorage;

/// <summary>What was archived, stored next to the file. Hashes are lowercase hex.</summary>
public sealed record ManifestoFrio(int Versao, Guid OrganizacaoId, int Contagem, string IdMinimo, string IdMaximo, string Sha256Puro, string Sha256Cifrado);

public sealed class ArquivoFrioInvalidoException : Exception
{
    public ArquivoFrioInvalidoException()
    {
    }

    public ArquivoFrioInvalidoException(string message)
        : base(message)
    {
    }

    public ArquivoFrioInvalidoException(string message, Exception? inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Archive format: JSON Lines (UTF-8, one line per record) -> gzip -> AES-256-GCM envelope
/// [version(1)][nonce(12)][ciphertext][tag(16)]. The key is per organization, derived (HKDF-SHA256) from the master key.
/// The organization id is the associated data, so a file moved to another organization does not open either.
/// </summary>
public sealed class CamadaFria(IArmazenamentoFrio armazenamento, byte[] chaveMestra)
{
    public const byte VersaoDoEnvelope = 1;
    private const int Nonce = 12;
    private const int Tag = 16;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string ChaveDoManifesto(string chave) => chave + ".manifesto.json";

    /// <summary>Seals, writes the file and its manifest, reads both back and verifies; returns the manifest. Lines are (id, jsonLine) in id order.</summary>
    public async Task<ManifestoFrio> ArquivarAsync(Guid organizacaoId, string chave, IReadOnlyList<(string Id, string Linha)> registros, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(registros);
        ArgumentOutOfRangeException.ThrowIfZero(registros.Count);
        var puro = Encoding.UTF8.GetBytes(string.Concat(registros.Select(r => r.Linha + "\n")));
        var cifrado = Cifrar(organizacaoId, Comprimir(puro));
        var manifesto = new ManifestoFrio(VersaoDoEnvelope, organizacaoId, registros.Count, registros[0].Id, registros[^1].Id, Hex(puro), Hex(cifrado));

        await armazenamento.GravarAsync(chave, cifrado, ct);
        await armazenamento.GravarAsync(ChaveDoManifesto(chave), JsonSerializer.SerializeToUtf8Bytes(manifesto, Json), ct);
        _ = await LerAsync(organizacaoId, chave, ct); // read back: nothing is removed from the database before this passes
        return manifesto;
    }

    /// <summary>Reads, checks hashes and count against the manifest, decrypts. Any mismatch throws <see cref="ArquivoFrioInvalidoException"/>.</summary>
    public async Task<IReadOnlyList<string>> LerAsync(Guid organizacaoId, string chave, CancellationToken ct = default)
    {
        var cifrado = await armazenamento.LerAsync(chave, ct) ?? throw new ArquivoFrioInvalidoException("Cold archive not found.");
        var bruto = await armazenamento.LerAsync(ChaveDoManifesto(chave), ct) ?? throw new ArquivoFrioInvalidoException("Cold manifest not found.");
        ManifestoFrio manifesto;
        try
        {
            manifesto = JsonSerializer.Deserialize<ManifestoFrio>(bruto, Json) ?? throw new ArquivoFrioInvalidoException("Cold manifest is empty.");
        }
        catch (JsonException e)
        {
            throw new ArquivoFrioInvalidoException("Cold manifest is unreadable.", e);
        }

        if (manifesto.OrganizacaoId != organizacaoId || manifesto.Sha256Cifrado != Hex(cifrado))
        {
            throw new ArquivoFrioInvalidoException("Cold archive does not match its manifest.");
        }

        var puro = Descomprimir(Decifrar(organizacaoId, cifrado));
        var linhas = Encoding.UTF8.GetString(puro).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (manifesto.Sha256Puro != Hex(puro) || linhas.Length != manifesto.Contagem)
        {
            throw new ArquivoFrioInvalidoException("Cold archive content does not match its manifest.");
        }

        return linhas;
    }

    /// <summary>Seals ONE opaque file (already compressed, like a ZIP) with the organization's key and writes it. No manifest: the caller keeps the hash it checks after reading.</summary>
    public Task GravarBlocoAsync(Guid organizacaoId, string chave, byte[] conteudo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        return armazenamento.GravarAsync(chave, Cifrar(organizacaoId, conteudo), ct);
    }

    /// <summary>Null when the key does not exist; a file that does not open for this organization (wrong key or tampered) throws <see cref="ArquivoFrioInvalidoException"/>.</summary>
    public async Task<byte[]?> LerBlocoAsync(Guid organizacaoId, string chave, CancellationToken ct = default) =>
        await armazenamento.LerAsync(chave, ct) is { } cifrado ? Decifrar(organizacaoId, cifrado) : null;

    public Task ApagarBlocoAsync(string chave, CancellationToken ct = default) => armazenamento.ApagarAsync(chave, ct);

    private byte[] ChaveDaOrganizacao(Guid organizacaoId) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, chaveMestra, 32, salt: null, info: Encoding.UTF8.GetBytes("flow4tech-cold-v1|" + organizacaoId.ToString("N")));

    private byte[] Cifrar(Guid organizacaoId, byte[] aberto)
    {
        var envelope = new byte[1 + Nonce + aberto.Length + Tag];
        envelope[0] = VersaoDoEnvelope;
        RandomNumberGenerator.Fill(envelope.AsSpan(1, Nonce));
        using var aes = new AesGcm(ChaveDaOrganizacao(organizacaoId), Tag);
        aes.Encrypt(envelope.AsSpan(1, Nonce), aberto, envelope.AsSpan(1 + Nonce, aberto.Length), envelope.AsSpan(1 + Nonce + aberto.Length, Tag), Dados(organizacaoId));
        return envelope;
    }

    private byte[] Decifrar(Guid organizacaoId, byte[] envelope)
    {
        if (envelope.Length < 1 + Nonce + Tag || envelope[0] != VersaoDoEnvelope)
        {
            throw new ArquivoFrioInvalidoException("Unknown cold envelope version.");
        }

        var tamanho = envelope.Length - 1 - Nonce - Tag;
        var aberto = new byte[tamanho];
        try
        {
            using var aes = new AesGcm(ChaveDaOrganizacao(organizacaoId), Tag);
            aes.Decrypt(envelope.AsSpan(1, Nonce), envelope.AsSpan(1 + Nonce, tamanho), envelope.AsSpan(1 + Nonce + tamanho, Tag), aberto, Dados(organizacaoId));
        }
        catch (CryptographicException e)
        {
            throw new ArquivoFrioInvalidoException("Cold archive failed authentication (wrong key or tampered).", e);
        }

        return aberto;
    }

    private static byte[] Dados(Guid organizacaoId) => [VersaoDoEnvelope, .. organizacaoId.ToByteArray()];

    private static byte[] Comprimir(byte[] puro)
    {
        using var saida = new MemoryStream();
        using (var gz = new GZipStream(saida, CompressionLevel.Optimal, leaveOpen: true))
        {
            gz.Write(puro);
        }

        return saida.ToArray();
    }

    private static byte[] Descomprimir(byte[] comprimido)
    {
        try
        {
            using var entrada = new MemoryStream(comprimido);
            using var gz = new GZipStream(entrada, CompressionMode.Decompress);
            using var saida = new MemoryStream();
            gz.CopyTo(saida);
            return saida.ToArray();
        }
        catch (InvalidDataException e)
        {
            throw new ArquivoFrioInvalidoException("Cold archive is not valid gzip.", e);
        }
    }

    private static string Hex(byte[] dados) => Convert.ToHexStringLower(SHA256.HashData(dados));
}
