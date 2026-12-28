using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Api;

/// <summary>A commission is a bill named after a person of the staff: it goes without the name.</summary>
internal sealed class ConsultarContasAPagar(PecasDaConsulta pecas, GestaoDeContasAPagar contas) : ConsultaDaCasa(pecas)
{
    private const string Comissao = "Comissao ";

    public override string Nome => "consultar_contas_a_pagar";

    public override IReadOnlyList<string> Permissoes { get; } = [FinanceiroPermissions.VerContas];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Financeiro;

    public override IReadOnlyList<string> Rotas { get; } = ["/financeiro/contas-a-pagar"];

    public override string Caminho => "/gestao/financeiro";

    protected override string Descricao => "As contas a pagar da unidade. As datas filtram pelo vencimento; sem datas, vêm todas. Sem situação, vêm as atrasadas e as que ainda vão vencer.";

    protected override IReadOnlyList<CampoDaConsulta> Campos { get; } = [.. Periodo, new("situacao", "Só as contas nesta situação. 'aberta' é a que ainda vai vencer.", ["atrasada", "aberta", "paga"])];

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var resposta = new JsonObject { ["vencimento"] = pedido is { De: { } de, Ate: { } ate } ? EmTexto.Periodo(de, ate) : "qualquer data" };
        foreach (var situacao in pedido.Escolha("situacao") is { } uma ? [uma] : new[] { "atrasada", "aberta" })
        {
            var lista = await contas.ListarAsync(request, new FiltroDeContas(situacao, pedido.De, pedido.Ate), cancellationToken);
            resposta[situacao] = new JsonObject
            {
                ["quantas"] = lista.Totais.Quantidade,
                ["total"] = EmTexto.Dinheiro(situacao == ContaAPagar.Paga ? lista.Totais.PagoCentavos : lista.Totais.SaldoCentavos),
                ["primeirasPeloVencimento"] = new JsonArray([.. lista.Contas.Take(MaximoDeLinhas).Select(c => new JsonObject
                {
                    ["conta"] = c.Conta.Descricao.StartsWith(Comissao, StringComparison.Ordinal) ? "Comissão da equipe" : c.Conta.Descricao,
                    ["vence"] = EmTexto.Dia(c.Conta.VenceEm),
                    ["valor"] = EmTexto.Dinheiro(situacao == ContaAPagar.Paga ? c.Conta.PagoCentavos : c.Conta.SaldoCentavos),
                })]),
            };
        }

        return resposta;
    }
}

/// <summary>What a customer owes is a receivable with the customer's name: here it is only a kind, a day and a value.</summary>
internal sealed class ConsultarContasAReceber(PecasDaConsulta pecas, GestaoDeContasAReceber contas) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_contas_a_receber";

    public override IReadOnlyList<string> Permissoes { get; } = [FinanceiroPermissions.VerContasAReceber];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Financeiro;

    public override IReadOnlyList<string> Rotas { get; } = ["/financeiro/contas-a-receber/todas"];

    public override string Caminho => "/gestao/financeiro?aba=receber";

    protected override string Descricao => "O que a unidade ainda tem a receber: repasses de cartão, fiado e contas avulsas, somados por vencimento, e o que está atrasado. As datas filtram pelo vencimento. Não diz quem deve.";

    protected override IReadOnlyList<CampoDaConsulta> Campos => Periodo;

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var resposta = new JsonObject { ["vencimento"] = pedido is { De: { } de, Ate: { } ate } ? EmTexto.Periodo(de, ate) : "qualquer data" };
        foreach (var situacao in new[] { RegrasDeContaAReceber.Atrasada, RegrasDeContaAReceber.Prevista })
        {
            var lista = await contas.ListarTodasAsync(request, situacao, null, pedido.De, pedido.Ate, cancellationToken);
            resposta[situacao] = new JsonObject
            {
                ["quantas"] = lista.Totais.Sum(t => t.Quantidade),
                ["total"] = EmTexto.Dinheiro(lista.Totais.Sum(t => t.SaldoCentavos)),
                ["primeirosVencimentos"] = new JsonArray([.. lista.Itens.GroupBy(i => (i.VenceEm, i.Origem)).OrderBy(g => g.Key.VenceEm).Take(MaximoDeLinhas).Select(g => new JsonObject
                {
                    ["vence"] = EmTexto.Dia(g.Key.VenceEm),
                    ["tipo"] = g.Key.Origem switch { RegrasDeContaAReceber.Fiado => "fiado", RegrasDeContaAReceber.Avulsa => "conta avulsa", _ => "repasse de cartão" },
                    ["valor"] = EmTexto.Dinheiro(g.Sum(i => i.SaldoCentavos)),
                })]),
                ["aviso"] = lista.ItensCortados ? "O total conta tudo; a lista por vencimento, só uma parte." : null,
            };
        }

        return resposta;
    }
}

/// <summary>The screen's own DRE of the unit (by accrual). Cost, margin and result are only there for who may see costs.</summary>
internal sealed class ConsultarDre(PecasDaConsulta pecas, GestaoDeRelatorios relatorios) : ConsultaDaCasa(pecas)
{
    public override string Nome => "consultar_dre";

    public override IReadOnlyList<string> Permissoes { get; } = [FinanceiroPermissions.VerDre];

    public override CategoriaDeDados Categoria => CategoriasDeDados.Financeiro;

    public override IReadOnlyList<string> Rotas { get; } = ["/relatorios/dre"];

    public override string Caminho => "/gestao/relatorios?aba=dre";

    protected override string Descricao => "O resultado da casa (DRE) em um período: receita, custo, despesas e lucro ou prejuízo, com o período anterior. Sem datas, é o mês atual até hoje.";

    protected override IReadOnlyList<CampoDaConsulta> Campos => Periodo;

    protected override async Task<JsonObject?> ConsultarAsync(IRequestContext request, PedidoDaConsulta pedido, CancellationToken cancellationToken)
    {
        var (de, ate) = (pedido.De ?? new DateOnly(pedido.Hoje.Year, pedido.Hoje.Month, 1), pedido.Ate ?? pedido.Hoje);
        var r = await relatorios.DreAsync(request, de, ate, new ConsultaDoDre(RegrasDeDre.Competencia, null), cancellationToken);
        if (r.Dre is not { } dre)
        {
            return null;
        }

        var resposta = Linhas(dre.Atual);
        resposta["regime"] = "competência";
        resposta["periodoAnterior"] = Linhas(dre.Anterior);
        resposta["aviso"] = dre.Atual.CustoCompleto switch
        {
            null => "Esta pessoa não pode ver custos: por isso não há custo, margem nem resultado.",
            false => "Falta o custo de algum produto vendido: o custo está incompleto e por isso não há margem nem resultado.",
            _ => ate >= pedido.Hoje ? "O período ainda não terminou: os valores vão mudar." : ConsultasDoAssistente.Aviso(dre.Atual.Origem),
        };
        return resposta;
    }

    private static JsonObject Linhas(PeriodoDoDre periodo)
    {
        var plano = periodo.Plano;
        return new JsonObject
        {
            ["periodo"] = EmTexto.Periodo(periodo.De, periodo.Ate),
            ["receitaBruta"] = EmTexto.Dinheiro(plano.ReceitaBrutaCentavos),
            ["deducoes"] = EmTexto.Dinheiro(plano.DeducoesCentavos),
            ["receitaLiquida"] = EmTexto.Dinheiro(plano.ReceitaLiquidaCentavos),
            ["custoDoQueFoiVendido"] = EmTexto.Dinheiro(plano.CmvCentavos),
            ["margemDeContribuicao"] = EmTexto.Dinheiro(plano.MargemDeContribuicaoCentavos),
            ["despesas"] = EmTexto.Dinheiro(plano.DespesasCentavos),
            ["despesasPorGrupo"] = new JsonArray([.. plano.Grupos.Select(g => new JsonObject { ["grupo"] = g.Grupo, ["valor"] = EmTexto.Dinheiro(g.TotalCentavos) })]),
            ["resultado"] = EmTexto.Dinheiro(plano.ResultadoCentavos),
        };
    }
}
