using System.Text.Json.Nodes;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Compras.Application;

/// <summary>The new contents of an order. <paramref name="Versao"/> is the one they were changed from.</summary>
public sealed record AlteracaoDoPedido(int Versao, IReadOnlyList<LinhaPedida>? Itens, DateTimeOffset? PrevistoPara = null, DateOnly? VenceEm = null, string? Observacao = null);

/// <summary>The order to the supplier (F4-0368, ADR-042): a scheduled purchase that is written, sent and confirmed before it is received. Each action locks the purchase first, like the receipt.</summary>
public sealed partial class GestaoDeCompras
{
    /// <summary>A new draft. The same key again answers the first one.</summary>
    public Task<RespostaDaCompra> CriarPedidoAsync(IRequestContext request, Guid fornecedorId, IReadOnlyList<LinhaPedida>? itens, Guid chave, DateTimeOffset? previstoPara = null, DateOnly? venceEm = null, string? observacao = null, CancellationToken cancellationToken = default) =>
        RegistrarAsync(request, new PedidoDeCompra(fornecedorId, itens, chave, Compra.Agendada, previstoPara, venceEm) { Rascunho = true, Observacao = observacao }, cancellationToken);

    /// <summary>Changes the contents while nothing arrived; an order already sent goes back to draft. The same contents again write nothing.</summary>
    public Task<RespostaDaCompra> AlterarPedidoAsync(IRequestContext request, Guid compraId, AlteracaoDoPedido alteracao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alteracao);
        if (alteracao.Itens is not { Count: > 0 and <= Compra.MaximoDeItens }
            || alteracao.Itens.Any(i => i is null || i.ValorTotalCentavos is < 0 or > LivroDeEstoque.MaximoDeCentavos)
            || !AnoValido(alteracao.PrevistoPara, alteracao.VenceEm)
            || !RegrasDeFornecedor.Opcional(alteracao.Observacao, Compra.MaximoDaObservacao, out var observacao))
        {
            return Task.FromResult(new RespostaDaCompra(ResultadoDaCompra.Invalido));
        }

        return NoPedidoAsync(
            request,
            compraId,
            async (compra, ct) =>
            {
                if (compra.Situacao is not (Compra.Rascunho or Compra.Aguardando))
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                var (recusa, itens) = await LinhasAsync(request, compra.FornecedorId, alteracao.Itens, await insumos.TodosAsync(request, ct), compra.Itens, ct);
                if (recusa != ResultadoDaCompra.Ok)
                {
                    return new RespostaDaCompra(recusa);
                }

                var previsto = EmSegundos(alteracao.PrevistoPara);
                if (compra.Itens.SequenceEqual(itens) && compra.PrevistoPara == previsto && compra.VenceEm == alteracao.VenceEm && compra.Observacao == observacao)
                {
                    return await RespostaAsync(request, ResultadoDaCompra.Repetida, compra, ct);
                }

                if (compra.Versao != alteracao.Versao)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.VersaoDesatualizada);
                }

                var depois = compra with
                {
                    Itens = itens,
                    PrevistoPara = previsto,
                    VenceEm = alteracao.VenceEm,
                    Observacao = observacao,
                    Situacao = Compra.Rascunho,
                    Pedido = EstadoDoPedido.Rascunho,
                    Versao = compra.Versao + 1,
                };
                return await GravarPedidoAsync(request, ComprasAuditActions.PedidoAlterar, compra, depois, trocaItens: true, ct);
            },
            cancellationToken);
    }

    /// <summary>The draft of <paramref name="versao"/> went to the supplier: from now on it is expected.</summary>
    public Task<RespostaDaCompra> EnviarPedidoAsync(IRequestContext request, Guid compraId, int versao, CancellationToken cancellationToken = default) =>
        MudarPedidoAsync(request, compraId, versao, EstadoDoPedido.Rascunho, EstadoDoPedido.Enviado, ComprasAuditActions.PedidoEnviar, cancellationToken);

    /// <summary>The supplier said yes to the order of <paramref name="versao"/>.</summary>
    public Task<RespostaDaCompra> ConfirmarPedidoAsync(IRequestContext request, Guid compraId, int versao, CancellationToken cancellationToken = default) =>
        MudarPedidoAsync(request, compraId, versao, EstadoDoPedido.Enviado, EstadoDoPedido.Confirmado, ComprasAuditActions.PedidoConfirmar, cancellationToken);

    /// <summary>Throws away a draft that was never sent. One the supplier has a version of is cancelled, with a reason and its own permission.</summary>
    public Task<RespostaDaCompra> DescartarPedidoAsync(IRequestContext request, Guid compraId, int versao, CancellationToken cancellationToken = default) =>
        NoPedidoAsync(
            request,
            compraId,
            async (compra, ct) =>
            {
                if (compra.EnviadoEm is not null || compra.Pedido != EstadoDoPedido.Rascunho)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                if (compra.Situacao == Compra.Cancelada)
                {
                    return await RespostaAsync(request, ResultadoDaCompra.Repetida, compra, ct);
                }

                if (compra.Versao != versao)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.VersaoDesatualizada);
                }

                var depois = compra with { Situacao = Compra.Cancelada, Fim = new FimDaCompra("Rascunho descartado", request.UserId, clock.UtcNow) };
                await store.AtualizarAsync(request.Organization.OrganizationId, depois, null, ct);
                await AuditarPedidoAsync(request, ComprasAuditActions.PedidoDescartar, compra, depois, ct);
                return await RespostaAsync(request, ResultadoDaCompra.Ok, depois, ct);
            },
            cancellationToken);

    /// <summary>The order as the supplier may read it: prices only when the supplier's record allows them and the caller sees them. One cancelled is no longer sent.</summary>
    public Task<RespostaDaCompra> ParaOFornecedorAsync(IRequestContext request, Guid compraId, CancellationToken cancellationToken = default) =>
        NoPedidoAsync(
            request,
            compraId,
            async (compra, ct) =>
            {
                if (compra.Situacao == Compra.Cancelada)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                var mostra = (await fornecedores.AcharAsync(request.Organization.OrganizationId, compra.FornecedorId, ct))!.Rotina.MostraPrecosNoPedido;
                var lida = await ComNomesAsync(request, [compra], null, ct);
                return new RespostaDaCompra(ResultadoDaCompra.Ok, lida with { VePrecos = lida.VePrecos && mostra });
            },
            cancellationToken);

    private Task<RespostaDaCompra> MudarPedidoAsync(IRequestContext request, Guid compraId, int versao, string de, string para, string acao, CancellationToken cancellationToken) =>
        NoPedidoAsync(
            request,
            compraId,
            async (compra, ct) =>
            {
                if (compra.Situacao is not (Compra.Rascunho or Compra.Aguardando))
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                if (compra.Versao != versao)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.VersaoDesatualizada);
                }

                if (compra.Pedido == para)
                {
                    return await RespostaAsync(request, ResultadoDaCompra.Repetida, compra, ct);
                }

                if (compra.Pedido != de)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                var envia = para == EstadoDoPedido.Enviado;
                if (envia && await fornecedores.AcharAsync(request.Organization.OrganizationId, compra.FornecedorId, ct) is not { Ativo: true })
                {
                    return new RespostaDaCompra(ResultadoDaCompra.FornecedorInativo);
                }

                var depois = compra with { Situacao = Compra.Aguardando, Pedido = para, EnviadoEm = envia ? EmSegundos(clock.UtcNow) : compra.EnviadoEm };
                return await GravarPedidoAsync(request, acao, compra, depois, trocaItens: false, ct);
            },
            cancellationToken);

    /// <summary>Runs on the locked order; a purchase that is not an order does not accept it.</summary>
    private Task<RespostaDaCompra> NoPedidoAsync(IRequestContext request, Guid compraId, Func<CompraRegistrada, CancellationToken, Task<RespostaDaCompra>> agir, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await DaUnidadeAsync(request, compraId, ct) switch
            {
                null => new RespostaDaCompra(ResultadoDaCompra.NaoEncontrado),
                { Pedido: null } => new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite),
                { } compra => await agir(compra, ct),
            },
            cancellationToken);
    }

    private async Task<RespostaDaCompra> GravarPedidoAsync(IRequestContext request, string acao, CompraRegistrada antes, CompraRegistrada depois, bool trocaItens, CancellationToken ct)
    {
        await store.AtualizarPedidoAsync(request.Organization.OrganizationId, depois, trocaItens, ct);
        await AuditarPedidoAsync(request, acao, antes, depois, ct);
        return await RespostaAsync(request, ResultadoDaCompra.Ok, depois, ct);
    }

    private Task AuditarPedidoAsync(IRequestContext request, string acao, CompraRegistrada antes, CompraRegistrada depois, CancellationToken ct)
    {
        JsonObject Estado(CompraRegistrada c)
        {
            var retrato = acao == ComprasAuditActions.PedidoAlterar ? Retrato(c) : [];
            retrato["situacao"] = c.Situacao;
            retrato["pedido"] = c.Pedido;
            retrato["versao"] = c.Versao;
            return retrato;
        }

        return audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "compra", ObjectId = depois.Id.ToString("D"), Before = Estado(antes), After = Estado(depois) }, ct);
    }

    /// <summary>
    /// The lines as they are stored. One without a value takes the price of the same item in <paramref name="anteriores"/>, else the last price paid (this supplier first), else zero: no price yet.
    /// </summary>
    private async Task<(ResultadoDaCompra Recusa, List<LinhaDaCompra> Linhas)> LinhasAsync(IRequestContext request, Guid fornecedorId, IReadOnlyList<LinhaPedida> pedidas, IReadOnlyDictionary<Guid, InsumoDoCatalogo> catalogo, IReadOnlyList<LinhaDaCompra> anteriores, CancellationToken ct)
    {
        var linhas = new List<LinhaDaCompra>(pedidas.Count);
        var semValor = pedidas.Where(p => p.ValorTotalCentavos is null).Select(p => p.InsumoId).Distinct().ToList();
        var precos = semValor.Count == 0
            ? new Dictionary<Guid, PrecoDeReferencia>()
            : new Dictionary<Guid, PrecoDeReferencia>(await store.UltimosPrecosAsync(request.Organization.OrganizationId, request.Organization.UnitId, fornecedorId, semValor, ct));
        foreach (var anterior in anteriores.Where(a => a.ValorTotalCentavos > 0))
        {
            precos[anterior.InsumoId] = new PrecoDeReferencia(anterior.ValorTotalCentavos, anterior.QuantidadeNaBase);
        }

        foreach (var pedida in pedidas)
        {
            if (!catalogo.TryGetValue(pedida.InsumoId, out var insumo) || insumo.NaBase(pedida.Quantidade, pedida.Medida) is not { } naBase)
            {
                return (ResultadoDaCompra.Invalido, linhas);
            }

            if (!insumo.Ativo)
            {
                return (ResultadoDaCompra.InsumoInativo, linhas);
            }

            var valor = pedida.ValorTotalCentavos
                ?? (precos.TryGetValue(pedida.InsumoId, out var preco) ? RegrasDeReposicao.ValorEstimado(preco.ValorCentavos, preco.QuantidadeNaBase, naBase) : 0);
            if (valor > LivroDeEstoque.MaximoDeCentavos)
            {
                return (ResultadoDaCompra.Invalido, linhas);
            }

            linhas.Add(new LinhaDaCompra(linhas.Count + 1, pedida.InsumoId, pedida.Quantidade, Medida(pedida.Medida), naBase, valor, null));
        }

        return (ResultadoDaCompra.Ok, linhas);
    }
}
