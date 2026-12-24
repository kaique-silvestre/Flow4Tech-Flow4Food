using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Infrastructure.ColdStorage;

public static class ArmazenamentoFrioExtensions
{
    private static readonly string[] VariaveisS3 = ["ENDPOINT", "BUCKET", "ACCESS_KEY", "SECRET_KEY"];

    /// <summary>
    /// Variables: COLD_STORAGE_MASTER_KEY (base64, 32 bytes, required); S3: COLD_STORAGE_S3_ENDPOINT, _BUCKET, _ACCESS_KEY, _SECRET_KEY
    /// (all or none; none = disk under COLD_STORAGE_DIR, default ./cold-storage, dev only).
    /// </summary>
    public static IServiceCollection AddArmazenamentoFrio(this IServiceCollection services, IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuracao);
        var mestra = Convert.FromBase64String(configuracao["COLD_STORAGE_MASTER_KEY"] ?? throw new InvalidOperationException("COLD_STORAGE_MASTER_KEY is required."));
        if (mestra.Length != 32)
        {
            throw new InvalidOperationException("COLD_STORAGE_MASTER_KEY must be 32 bytes (base64).");
        }

        IArmazenamentoFrio armazenamento = CriarArmazenamento(configuracao);
        return services.AddSingleton(armazenamento).AddSingleton(new CamadaFria(armazenamento, mestra));
    }

    public static IArmazenamentoFrio CriarArmazenamento(IConfiguration configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        string?[] s3 = [.. VariaveisS3.Select(n => configuracao["COLD_STORAGE_S3_" + n])];
        if (s3.All(string.IsNullOrWhiteSpace))
        {
            return new ArmazenamentoFrioEmDisco(configuracao["COLD_STORAGE_DIR"] ?? "cold-storage");
        }

        if (s3.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException("S3 cold storage needs COLD_STORAGE_S3_ENDPOINT, _BUCKET, _ACCESS_KEY and _SECRET_KEY together.");
        }

        var cliente = new AmazonS3Client(
            new BasicAWSCredentials(s3[2]!, s3[3]!),
            new AmazonS3Config
            {
                ServiceURL = s3[0]!,
                ForcePathStyle = true,
                AuthenticationRegion = "auto",
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            });
        return new ArmazenamentoFrioS3(cliente, s3[1]!);
    }
}
