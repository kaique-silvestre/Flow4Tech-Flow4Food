using Amazon.Runtime;
using Amazon.S3;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using FsCheck;
using FsCheck.Xunit;
using Flow4Tech.Infrastructure.ColdStorage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.ColdStorage.Tests;

/// <summary>One MinIO container for the whole class; the same contract as disk.</summary>
public sealed class MinioFixture : IAsyncLifetime
{
    private const string Usuario = "f4minio";
    private const string Senha = "f4minio-secret";
    private IContainer? _minio;

    public IArmazenamentoFrio Armazenamento { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _minio = new ContainerBuilder("pgsty/minio:latest")
            .WithCommand("server", "/data")
            .WithEnvironment("MINIO_ROOT_USER", Usuario)
            .WithEnvironment("MINIO_ROOT_PASSWORD", Senha)
            .WithPortBinding(9000, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/minio/health/live").ForPort(9000)))
            .Build();
        await _minio.StartAsync();

        var endpoint = $"http://127.0.0.1:{_minio.GetMappedPublicPort(9000)}";
        using var admin = new AmazonS3Client(new BasicAWSCredentials(Usuario, Senha), new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true });
        await admin.PutBucketAsync("frio-teste");
        Armazenamento = ArmazenamentoFrioExtensions.CriarArmazenamento(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["COLD_STORAGE_S3_ENDPOINT"] = endpoint,
                ["COLD_STORAGE_S3_BUCKET"] = "frio-teste",
                ["COLD_STORAGE_S3_ACCESS_KEY"] = Usuario,
                ["COLD_STORAGE_S3_SECRET_KEY"] = Senha,
            }).Build());
    }

    public async Task DisposeAsync()
    {
        if (_minio is not null)
        {
            await _minio.DisposeAsync();
        }
    }
}

public sealed class ArmazenamentoFrioS3IntegrationTests(MinioFixture minio) : ArmazenamentoFrioContrato, IClassFixture<MinioFixture>
{
    protected override IArmazenamentoFrio Criar() => minio.Armazenamento;
}

public sealed class ArmazenamentoFrioConfiguracaoTests
{
    private static IConfiguration Config(params (string, string)[] v) =>
        new ConfigurationBuilder().AddInMemoryCollection(v.ToDictionary(x => x.Item1, x => (string?)x.Item2)).Build();

    [Fact]
    public void Without_credentials_dev_uses_disk()
    {
        Assert.IsType<ArmazenamentoFrioEmDisco>(ArmazenamentoFrioExtensions.CriarArmazenamento(Config()));
    }

    [Fact]
    public void Partial_s3_credentials_do_not_start()
    {
        Assert.Throws<InvalidOperationException>(() => ArmazenamentoFrioExtensions.CriarArmazenamento(Config(("COLD_STORAGE_S3_BUCKET", "b"))));
    }

    [Fact]
    public void Full_s3_credentials_select_s3()
    {
        var s = ArmazenamentoFrioExtensions.CriarArmazenamento(Config(
            ("COLD_STORAGE_S3_ENDPOINT", "http://localhost:9"), ("COLD_STORAGE_S3_BUCKET", "b"), ("COLD_STORAGE_S3_ACCESS_KEY", "k"), ("COLD_STORAGE_S3_SECRET_KEY", "s")));
        Assert.IsType<ArmazenamentoFrioS3>(s);
    }

    [Fact]
    public void Master_key_is_required_and_must_be_32_bytes()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddArmazenamentoFrio(Config()));
        Assert.Throws<InvalidOperationException>(() => services.AddArmazenamentoFrio(Config(("COLD_STORAGE_MASTER_KEY", Convert.ToBase64String(new byte[16])))));
    }
}

public sealed class CamadaFriaPropriedadesTests
{
    [Property]
    public bool Any_records_round_trip_and_a_flipped_byte_never_opens(NonEmptyArray<NonEmptyString> textos, byte posicao)
    {
        ArgumentNullException.ThrowIfNull(textos);
        var armazenamento = new ArmazenamentoFrioEmDisco(Path.Combine(Path.GetTempPath(), "f4-frio-p-" + Guid.NewGuid().ToString("N")));
        var camada = new CamadaFria(armazenamento, new byte[32]);
        var org = Guid.NewGuid();
        var registros = textos.Get.Select((t, i) => (i.ToString("D6", System.Globalization.CultureInfo.InvariantCulture), System.Text.Json.JsonSerializer.Serialize(new { v = t.Get }))).ToArray();
        camada.ArquivarAsync(org, "k.enc", registros).GetAwaiter().GetResult();
        var ok = camada.LerAsync(org, "k.enc").GetAwaiter().GetResult().SequenceEqual(registros.Select(r => r.Item2));

        var cifrado = armazenamento.LerAsync("k.enc").GetAwaiter().GetResult()!;
        cifrado[posicao % cifrado.Length] ^= 1;
        armazenamento.GravarAsync("k.enc", cifrado).GetAwaiter().GetResult();
        try
        {
            camada.LerAsync(org, "k.enc").GetAwaiter().GetResult();
            return false;
        }
        catch (ArquivoFrioInvalidoException)
        {
            return ok;
        }
    }
}
