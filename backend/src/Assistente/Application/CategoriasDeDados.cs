using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Assistente.Application;

/// <summary>A kind of data of the house that may go to the AI. <c>Opcao</c>: the setting that turns it on and off for the whole organization.</summary>
public sealed record CategoriaDeDados(string Id, SettingDefinition Opcao);

/// <summary>
/// What the AI may see is a category that is on AND something the person may see. Personal data of customers is no category: no tool returns it, so there is nothing to turn on.
/// </summary>
[SettingsCatalog]
public static class CategoriasDeDados
{
    public static readonly SettingDefinition OpcaoVendas = Opcao("vendas", "vendas e comandas");

    public static readonly SettingDefinition OpcaoCozinha = Opcao("cozinha", "fila da cozinha e do bar");

    public static readonly SettingDefinition OpcaoEstoque = Opcao("estoque", "estoque e compras");

    public static readonly SettingDefinition OpcaoCaixa = Opcao("caixa", "caixa");

    public static readonly SettingDefinition OpcaoFinanceiro = Opcao("financeiro", "contas a pagar, contas a receber, DRE e resultado de eventos");

    public static readonly SettingDefinition OpcaoCardapio = Opcao("cardapio", "preco, custo e lucro dos produtos do cardapio");

    public static CategoriaDeDados Vendas { get; } = new("vendas", OpcaoVendas);

    public static CategoriaDeDados Cozinha { get; } = new("cozinha", OpcaoCozinha);

    public static CategoriaDeDados Estoque { get; } = new("estoque", OpcaoEstoque);

    public static CategoriaDeDados Caixa { get; } = new("caixa", OpcaoCaixa);

    public static CategoriaDeDados Financeiro { get; } = new("financeiro", OpcaoFinanceiro);

    public static CategoriaDeDados Cardapio { get; } = new("cardapio", OpcaoCardapio);

    public static IReadOnlyList<CategoriaDeDados> Todas { get; } = [Vendas, Cozinha, Estoque, Caixa, Financeiro, Cardapio];

    private static SettingDefinition Opcao(string id, string oQue) => new(
        "assistente.dados-" + id,
        SettingType.Booleano,
        "true",
        SettingLayers.Organizacao,
        $"O assistente de IA pode consultar {oQue}, sempre dentro do que cada pessoa ja pode ver.")
    {
        Permissao = AssistentePermissions.ConfigurarDados,
    };
}
