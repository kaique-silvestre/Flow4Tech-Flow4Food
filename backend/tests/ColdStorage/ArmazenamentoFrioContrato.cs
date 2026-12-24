using System.Text;
using Flow4Tech.Infrastructure.ColdStorage;

namespace Flow4Tech.ColdStorage.Tests;

/// <summary>Contract every <see cref="IArmazenamentoFrio"/> implementation must satisfy; run on disk and on MinIO.</summary>
public abstract class ArmazenamentoFrioContrato
{
    protected abstract IArmazenamentoFrio Criar();

    private static string Prefixo() => "teste-" + Guid.NewGuid().ToString("N") + "/";

    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public async Task Write_then_read_returns_the_same_bytes_and_overwrite_wins()
    {
        var s = Criar();
        var chave = Prefixo() + "a.bin";
        byte[] binario = [0, 1, 2, 255, 254];
        await s.GravarAsync(chave, binario);
        Assert.Equal(binario, await s.LerAsync(chave));
        await s.GravarAsync(chave, Bytes("novo"));
        Assert.Equal(Bytes("novo"), await s.LerAsync(chave));
    }

    [Fact]
    public async Task Reading_a_missing_key_returns_null()
    {
        Assert.Null(await Criar().LerAsync(Prefixo() + "nao-existe"));
    }

    [Fact]
    public async Task List_returns_only_the_prefix_in_order_and_delete_is_idempotent()
    {
        var s = Criar();
        var p = Prefixo();
        await s.GravarAsync(p + "2026-02.bin", Bytes("b"));
        await s.GravarAsync(p + "2026-01.bin", Bytes("a"));
        await s.GravarAsync(Prefixo() + "outra.bin", Bytes("c"));

        Assert.Equal([p + "2026-01.bin", p + "2026-02.bin"], await s.ListarAsync(p));

        await s.ApagarAsync(p + "2026-01.bin");
        await s.ApagarAsync(p + "2026-01.bin");
        Assert.Equal([p + "2026-02.bin"], await s.ListarAsync(p));
        Assert.Null(await s.LerAsync(p + "2026-01.bin"));
    }

    [Theory]
    [InlineData("../fora")]
    [InlineData("/absoluta")]
    [InlineData("com espaco")]
    public async Task Unsafe_keys_are_refused(string chave)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Criar().GravarAsync(chave, Bytes("x")));
    }

    [Fact]
    public async Task Archive_round_trips_with_manifest_and_survives_listing()
    {
        var s = Criar();
        var camada = new CamadaFria(s, new byte[32]);
        var org = Guid.NewGuid();
        var chave = Prefixo() + "org/2026-01.jsonl.gz.enc";
        (string, string)[] registros = [("001", "{\"id\":\"001\",\"v\":1}"), ("002", "{\"id\":\"002\",\"v\":2}"), ("003", "{\"id\":\"003\",\"v\":3}")];

        var manifesto = await camada.ArquivarAsync(org, chave, registros);

        Assert.Equal(3, manifesto.Contagem);
        Assert.Equal(("001", "003"), (manifesto.IdMinimo, manifesto.IdMaximo));
        Assert.Equal(registros.Select(r => r.Item2), await camada.LerAsync(org, chave));
        Assert.Contains(CamadaFria.ChaveDoManifesto(chave), await s.ListarAsync(chave));
    }

    [Fact]
    public async Task Another_organization_key_cannot_open_the_archive()
    {
        var s = Criar();
        var camada = new CamadaFria(s, new byte[32]);
        var chave = Prefixo() + "a.enc";
        await camada.ArquivarAsync(Guid.NewGuid(), chave, [("1", "{}")]);

        await Assert.ThrowsAsync<ArquivoFrioInvalidoException>(() => camada.LerAsync(Guid.NewGuid(), chave));
    }

    [Fact]
    public async Task Tampered_archive_is_refused()
    {
        var s = Criar();
        var camada = new CamadaFria(s, new byte[32]);
        var org = Guid.NewGuid();
        var chave = Prefixo() + "a.enc";
        await camada.ArquivarAsync(org, chave, [("1", "{\"x\":1}")]);

        var cifrado = (await s.LerAsync(chave))!;
        cifrado[^20] ^= 1;
        await s.GravarAsync(chave, cifrado);

        await Assert.ThrowsAsync<ArquivoFrioInvalidoException>(() => camada.LerAsync(org, chave));
    }
}
