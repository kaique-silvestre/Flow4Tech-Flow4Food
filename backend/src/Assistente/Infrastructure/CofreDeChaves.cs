using System.Security.Cryptography;
using System.Text;
using Flow4Tech.Assistente.Application;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// AES-256-GCM. Envelope: [version(1)][nonce(12)][ciphertext][tag(16)]. The key is per organization, derived (HKDF-SHA256) from <c>ASSISTENTE_MASTER_KEY</c> (base64, 32 bytes); the version, the organization
/// and the unit are authenticated with it, so a row copied to another organization or unit does not open.
/// </summary>
internal sealed class CofreDeChaves : ICofreDeChaves
{
    private const byte Versao = 1;
    private const int Nonce = 12;
    private const int Tag = 16;
    private const int Cabecalho = 1 + Nonce;

    private readonly byte[]? _mestra;

    public CofreDeChaves(string? mestraEmBase64)
    {
        var bytes = new byte[32];
        _mestra = mestraEmBase64 is not null && Convert.TryFromBase64String(mestraEmBase64.Trim(), bytes, out var escritos) && escritos == bytes.Length ? bytes : null;
    }

    public bool Disponivel => _mestra is not null;

    public byte[] Guardar(Guid organizationId, Guid? unitId, string chave)
    {
        ArgumentException.ThrowIfNullOrEmpty(chave);
        var claro = Encoding.UTF8.GetBytes(chave);
        var envelope = new byte[Cabecalho + claro.Length + Tag];
        envelope[0] = Versao;
        RandomNumberGenerator.Fill(envelope.AsSpan(1, Nonce));
        using var aes = new AesGcm(Derivar(organizationId), Tag);
        aes.Encrypt(envelope.AsSpan(1, Nonce), claro, envelope.AsSpan(Cabecalho, claro.Length), envelope.AsSpan(Cabecalho + claro.Length), Contexto(organizationId, unitId));
        return envelope;
    }

    public string? Abrir(Guid organizationId, Guid? unitId, ReadOnlyMemory<byte> cifrada)
    {
        var envelope = cifrada.Span;
        if (_mestra is null || envelope.Length <= Cabecalho + Tag || envelope[0] != Versao)
        {
            return null;
        }

        var claro = new byte[envelope.Length - Cabecalho - Tag];
        using var aes = new AesGcm(Derivar(organizationId), Tag);
        try
        {
            aes.Decrypt(envelope.Slice(1, Nonce), envelope.Slice(Cabecalho, claro.Length), envelope[^Tag..], claro, Contexto(organizationId, unitId));
            return Encoding.UTF8.GetString(claro);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }

    private byte[] Derivar(Guid organizationId) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, _mestra ?? throw new InvalidOperationException("ASSISTENTE_MASTER_KEY is not set."), 32, salt: null, info: Encoding.UTF8.GetBytes($"flow4tech-assistente-v1|{organizationId:N}"));

    private static byte[] Contexto(Guid organizationId, Guid? unitId) => Encoding.UTF8.GetBytes($"{Versao}|{organizationId:N}|{unitId:N}");
}
