using System.Net;
using Amazon.S3;
using Amazon.S3.Model;

namespace Flow4Tech.Infrastructure.ColdStorage;

/// <summary>S3-compatible implementation (Cloudflare R2, MinIO). The bucket must already exist.</summary>
public sealed class ArmazenamentoFrioS3(IAmazonS3 s3, string bucket) : IArmazenamentoFrio, IDisposable
{
    public void Dispose() => s3.Dispose();

    public async Task GravarAsync(string chave, byte[] conteudo, CancellationToken ct = default)
    {
        ChaveFria.Validar(chave);
        using var corpo = new MemoryStream(conteudo);
        await s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = chave, InputStream = corpo, DisablePayloadSigning = false }, ct);
    }

    public async Task<byte[]?> LerAsync(string chave, CancellationToken ct = default)
    {
        ChaveFria.Validar(chave);
        try
        {
            using var resposta = await s3.GetObjectAsync(bucket, chave, ct);
            using var memoria = new MemoryStream();
            await resposta.ResponseStream.CopyToAsync(memoria, ct);
            return memoria.ToArray();
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<string>> ListarAsync(string prefixo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prefixo);
        var chaves = new List<string>();
        var pedido = new ListObjectsV2Request { BucketName = bucket, Prefix = prefixo };
        ListObjectsV2Response pagina;
        do
        {
            pagina = await s3.ListObjectsV2Async(pedido, ct);
            chaves.AddRange((pagina.S3Objects ?? []).Select(o => o.Key));
            pedido.ContinuationToken = pagina.NextContinuationToken;
        }
        while (pagina.IsTruncated == true);
        chaves.Sort(StringComparer.Ordinal);
        return chaves;
    }

    public async Task ApagarAsync(string chave, CancellationToken ct = default)
    {
        ChaveFria.Validar(chave);
        await s3.DeleteObjectAsync(bucket, chave, ct);
    }
}
