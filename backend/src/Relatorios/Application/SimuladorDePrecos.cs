using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary><paramref name="Dias"/>: how many operating days of sales, today included (null: 30). <paramref name="QuedaPercentual"/>: the sales the person expects to lose.</summary>
public sealed record PedidoDeSimulacao(PedidoDePrecos Precos, decimal? QuedaPercentual, int? Dias);

/// <summary>The sales of the period at the two prices. <paramref name="QuedaMaximaPercentual"/>: see <see cref="RegrasDoSimulador.QuedaMaxima"/>.</summary>
public sealed record EfeitoNoPeriodo(long Quantidade, ResultadoSimulado Antes, ResultadoSimulado Depois, decimal? QuedaMaximaPercentual);

/// <summary><paramref name="Efeito"/> is null when the product sold nothing in the period or its cost is not known in full: no profit is made up.</summary>
public sealed record ProdutoSimulado(PrecoSimulado Preco, long Quantidade, EfeitoNoPeriodo? Efeito);

/// <summary><paramref name="Total"/> adds up only the products with an effect; null when none has.</summary>
public sealed record SimulacaoDoPeriodo(DateOnly De, DateOnly Ate, string Terminacao, string TerminacaoDaCasa, IReadOnlyList<ProdutoSimulado> Produtos, EfeitoNoPeriodo? Total, OrigemDoPeriodo Origem);

public sealed record RespostaDaSimulacao(ResultadoDaSimulacao Resultado, SimulacaoDoPeriodo? Simulacao = null);

/// <summary>
/// "What if" of the menu prices (F4-0358, ADR-040): the prices and margins come from the stock module, the volume from the read model of the active unit (sold at its price: courtesies and gifts apart). Changes nothing.
/// </summary>
public sealed class SimuladorDePrecos(IUnitOfWork unitOfWork, SimulacaoDePrecos precos, IRelatoriosStore store, IHistoricoLegadoStore legado, IDiaDoRelatorio dias, IClock clock)
{
    public Task<RespostaDaSimulacao> SimularAsync(IRequestContext request, PedidoDeSimulacao pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (queda, janela) = (pedido.QuedaPercentual ?? 0, pedido.Dias ?? RegrasDoSimulador.DiasPadrao);
                if (!RegrasDoSimulador.QuedaValida(queda) || !RegrasDoSimulador.DiasValidos(janela))
                {
                    return new RespostaDaSimulacao(ResultadoDaSimulacao.Invalido);
                }

                var simulados = await precos.SimularAsync(request.Organization, pedido.Precos, ct);
                if (simulados.Resultado != ResultadoDaSimulacao.Ok)
                {
                    return new RespostaDaSimulacao(simulados.Resultado);
                }

                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var ate = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var de = ate.AddDays(1 - janela);
                var vendidos = (await store.CmvAsync(org, new FiltroDePeriodo(de, ate, unidade, null), ct)).ToDictionary(l => l.ProdutoId, l => l.Quantidade);
                var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(org, unidade, de, ate, ct), MotivosDeLegado.SemDados);

                var vendas = new List<VendaSimulada>();
                var produtos = simulados.Produtos.Select(DoProduto).ToList();
                return new RespostaDaSimulacao(
                    ResultadoDaSimulacao.Ok,
                    new SimulacaoDoPeriodo(de, ate, simulados.Terminacao, simulados.TerminacaoDaCasa, produtos, vendas.Count == 0 ? null : Efeito(vendas, queda), origem));

                ProdutoSimulado DoProduto(PrecoSimulado p)
                {
                    var quantidade = vendidos.GetValueOrDefault(p.ProdutoId);
                    if (quantidade <= 0 || p.CustoCentavos is not { } custo)
                    {
                        return new ProdutoSimulado(p, quantidade, null);
                    }

                    var venda = new VendaSimulada(p.PrecoAntesCentavos, p.PrecoDepoisCentavos, custo, quantidade);
                    vendas.Add(venda);
                    return new ProdutoSimulado(p, quantidade, Efeito([venda], queda));
                }
            },
            cancellationToken);
    }

    private static EfeitoNoPeriodo Efeito(IReadOnlyList<VendaSimulada> vendas, decimal queda) => new(
        vendas.Sum(v => v.Quantidade),
        ResultadoSimulado.Somar(vendas.Select(RegrasDoSimulador.Antes)),
        ResultadoSimulado.Somar(vendas.Select(v => RegrasDoSimulador.Depois(v, queda))),
        RegrasDoSimulador.QuedaMaxima(vendas));
}
