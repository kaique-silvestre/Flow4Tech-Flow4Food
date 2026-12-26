using Flow4Tech.Infrastructure.Archive;

namespace Flow4Tech.Tests;

public sealed class ArquivamentoMensalRulesTests
{
    [Theory]
    [InlineData(6, 6, 9, true)]
    [InlineData(8, 6, 9, true)]
    [InlineData(9, 6, 9, false)]
    [InlineData(5, 6, 9, false)]
    [InlineData(22, 22, 3, true)]
    [InlineData(2, 22, 3, true)]
    [InlineData(3, 22, 3, false)]
    [InlineData(12, 22, 3, false)]
    public void The_window_includes_its_start_excludes_its_end_and_may_cross_midnight(int hora, int inicio, int fim, bool dentro) =>
        Assert.Equal(dentro, RodadaDeArquivamento.NaJanela(hora, inicio, fim));
}
