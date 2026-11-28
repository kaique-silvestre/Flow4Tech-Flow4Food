using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Authorization.Tests;

/// <summary>
/// F4-0149: the cashier and the manager models sell on credit; only the manager sets a customer's limit and issues vouchers; the waiter holds none of it (the owner is the factory profile, covered by
/// <see cref="PoliticaDeFabricaTests"/>). The models are data: nothing reads a profile name.
/// </summary>
public sealed class ModelosDeFiadoTests
{
    [Theory]
    [InlineData("fiado:vender", true, true)]
    [InlineData("fiado:ver", true, true)]
    [InlineData("fiado:receber", true, true)]
    [InlineData("voucher:ver", true, true)]
    [InlineData("fiado:definir-limite", false, true)]
    [InlineData("voucher:emitir", false, true)]
    public void The_cashier_sells_and_receives_credit_and_only_the_manager_sets_limits_and_issues_vouchers(string permissao, bool caixa, bool gerente)
    {
        bool Tem(string chave) => ModelosDePerfil.Todos.Single(m => m.Chave == chave).Permissoes.Contains(permissao);

        Assert.Equal((false, caixa, gerente), (Tem("garcom"), Tem("caixa"), Tem("gerente")));
    }

    [Fact]
    public void None_of_them_has_a_default_limit()
    {
        var limitadas = ModelosDePerfil.Todos.SelectMany(m => m.Limites).Select(l => l.Permission);

        Assert.DoesNotContain(limitadas, p => p.StartsWith("fiado:", StringComparison.Ordinal) || p.StartsWith("voucher:", StringComparison.Ordinal));
    }
}
