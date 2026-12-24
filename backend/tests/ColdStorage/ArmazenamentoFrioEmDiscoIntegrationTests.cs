using Flow4Tech.Infrastructure.ColdStorage;

namespace Flow4Tech.ColdStorage.Tests;

public sealed class ArmazenamentoFrioEmDiscoIntegrationTests : ArmazenamentoFrioContrato, IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "f4-frio-" + Guid.NewGuid().ToString("N"));

    protected override IArmazenamentoFrio Criar() => new ArmazenamentoFrioEmDisco(_raiz);

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }
}
