using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Compras.Application;

public sealed record HistoricoDePrecos(IReadOnlyList<PrecoPago> Itens, IReadOnlyDictionary<Guid, string> Fornecedores, IReadOnlyDictionary<Guid, InsumoDoCatalogo> Insumos);

/// <summary>What happens to a purchase after it is registered. Each action locks the purchase first, so they wait for each other.</summary>
public sealed partial class GestaoDeCompras
{
    public const int MaximoDePrecos = 100;

    public Task<HistoricoDePrecos> PrecosAsync(IRequestContext request, Guid? insumoId, Guid? fornecedorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var linhas = await store.PrecosAsync(org, request.Organization.UnitId, insumoId, fornecedorId, MaximoDePrecos, ct);
                var nomes = (await fornecedores.ListarAsync(org, ct)).ToDictionary(f => f.Id, f => f.Nome);
                return new HistoricoDePrecos(linhas, nomes, await insumos.TodosAsync(request, ct));
            },
            cancellationToken);
    }

    /// <summary>Goods of a scheduled purchase came in, in whole or in part. An item deactivated meanwhile is still received: the goods are there.</summary>
    public async Task<RespostaDaCompra> ReceberAsync(IRequestContext request, Guid compraId, PedidoDeRecebimento pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        var itens = pedido.Itens ?? [];
        var observacao = string.IsNullOrWhiteSpace(pedido.Observacao) ? null : pedido.Observacao.Trim();
        if (pedido.Chave == Guid.Empty
            || (itens.Count == 0 && !pedido.Encerrar)
            || itens.Count > Compra.MaximoDeItens
            || itens.Any(i => i is null || i.ValorTotalCentavos is < 0 or > LivroDeEstoque.MaximoDeCentavos)
            || itens.Select(i => i.Linha).Distinct().Count() != itens.Count
            || observacao is { Length: < LivroDeEstoque.MinimoDoMotivo or > LivroDeEstoque.MaximoDoMotivo })
        {
            return new RespostaDaCompra(ResultadoDaCompra.Invalido);
        }

        Task<RespostaDaCompra> Gravar(CancellationToken ct) => ReceberTravadaAsync(request, compraId, pedido with { Itens = itens, Observacao = observacao }, ct);
        try
        {
            return await unitOfWork.ExecuteAsync(request, Gravar, cancellationToken);
        }
        catch (RegistroRepetidoException)
        {
            // The key was committed by a receipt of another purchase while this one ran.
            return new RespostaDaCompra(ResultadoDaCompra.ChaveReutilizada);
        }
    }

    public Task<RespostaDaCompra> CancelarAsync(IRequestContext request, Guid compraId, string? motivo, CancellationToken cancellationToken = default) =>
        EncerrarAsync(request, compraId, motivo, Compra.Cancelada, cancellationToken);

    /// <summary>Takes back every stock entry of the purchase, and with them its value in the average cost.</summary>
    public Task<RespostaDaCompra> EstornarAsync(IRequestContext request, Guid compraId, string? motivo, CancellationToken cancellationToken = default) =>
        EncerrarAsync(request, compraId, motivo, Compra.Estornada, cancellationToken);

    private async Task<CompraRegistrada?> DaUnidadeAsync(IRequestContext request, Guid compraId, CancellationToken ct) =>
        await store.TravarAsync(request.Organization.OrganizationId, compraId, ct) is { } compra && compra.UnidadeId == request.Organization.UnitId ? compra : null;

    private async Task<RespostaDaCompra> RespostaAsync(IRequestContext request, ResultadoDaCompra resultado, CompraRegistrada compra, CancellationToken ct) =>
        new(resultado, await ComNomesAsync(request, [compra], null, ct));

    private async Task<RespostaDaCompra> ReceberTravadaAsync(IRequestContext request, Guid compraId, PedidoDeRecebimento pedido, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        if (await DaUnidadeAsync(request, compraId, ct) is not { } compra)
        {
            return new RespostaDaCompra(ResultadoDaCompra.NaoEncontrado);
        }

        if (await store.CompraDoRecebimentoAsync(org, pedido.Chave, ct) is { } usada)
        {
            return usada == compraId && Mesmo(compra, compra.Recebimentos.Single(r => r.Chave == pedido.Chave), pedido)
                ? await RespostaAsync(request, ResultadoDaCompra.Repetida, compra, ct)
                : new RespostaDaCompra(ResultadoDaCompra.ChaveReutilizada);
        }

        if (compra.Situacao is not (Compra.Aguardando or Compra.Parcial))
        {
            return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
        }

        // Changed and sent again meanwhile: the line numbers may be of other items.
        if (pedido.Versao is { } lida && lida != compra.Versao)
        {
            return new RespostaDaCompra(ResultadoDaCompra.VersaoDesatualizada);
        }

        var linhas = compra.Itens.ToList();
        var recebidos = new List<ItemRecebido>(pedido.Itens!.Count);
        var aMais = false;
        foreach (var chegou in pedido.Itens)
        {
            var indice = linhas.FindIndex(l => l.Linha == chegou.Linha);
            if (indice < 0 || NaBase(linhas[indice], chegou.Quantidade) is not { } naBase)
            {
                return new RespostaDaCompra(ResultadoDaCompra.Invalido);
            }

            var linha = linhas[indice];
            if (chegou.ValorTotalCentavos is null && compra.SemPreco(linha))
            {
                return new RespostaDaCompra(ResultadoDaCompra.ValorNaoInformado);
            }

            var total = linha.QuantidadeRecebida + naBase;
            var valor = chegou.ValorTotalCentavos ?? Preco(linha, naBase);
            if (valor > LivroDeEstoque.MaximoDeCentavos)
            {
                return new RespostaDaCompra(ResultadoDaCompra.Invalido);
            }

            aMais |= total > linha.QuantidadeNaBase;
            linhas[indice] = linha with { QuantidadeRecebida = total, ValorRecebidoCentavos = linha.ValorRecebidoCentavos + valor };
            recebidos.Add(new ItemRecebido(linha.Linha, naBase, valor, null));
        }

        var falta = linhas.Any(l => l.QuantidadeRecebida < l.QuantidadeNaBase);
        // Closing with nothing ever received is a cancellation; a difference that stays needs its note.
        if (linhas.All(l => l.QuantidadeRecebida == 0) || ((aMais || (pedido.Encerrar && falta)) && pedido.Observacao is null))
        {
            return new RespostaDaCompra(ResultadoDaCompra.Invalido);
        }

        var catalogo = await insumos.TodosAsync(request, ct);
        var fornecedor = (await fornecedores.AcharAsync(org, compra.FornecedorId, ct))!;
        var motivo = $"Compra #{compra.Numero}, {fornecedor.Nome}";
        var entradas = Enumerable.Range(0, recebidos.Count).Where(i => catalogo[linhas.Single(l => l.Linha == recebidos[i].Linha).InsumoId].ControlaEstoque).ToList();
        var feitos = await livro.LancarAsync(
            request,
            [.. entradas.Select(i => recebidos[i]).Select(r => new LancamentoDeEntrada(compra.UnidadeId, linhas.Single(l => l.Linha == r.Linha).InsumoId, Compra.ChaveDoRecebimento(compra.Id, pedido.Chave, r.Linha), motivo, TiposDeMovimento.EntradaCompra, r.QuantidadeNaBase, r.ValorCentavos)
            {
                Origem = new OrigemDoMovimento(Compra.Origem, compra.Id),
            })],
            ct);
        for (var i = 0; i < feitos.Count; i++)
        {
            recebidos[entradas[i]] = recebidos[entradas[i]] with { MovimentoId = feitos[i].Movimento.Id };
        }

        var agora = clock.UtcNow;
        var recebimento = new Recebimento(EntityId.New().Value, pedido.Chave, request.UserId, agora, pedido.Observacao, pedido.Encerrar, recebidos);
        var depois = compra with
        {
            Itens = linhas,
            Situacao = pedido.Encerrar || !falta ? Compra.Recebida : Compra.Parcial,
            RecebidaEm = recebidos.Count > 0 ? agora : compra.RecebidaEm,
            Recebimentos = [.. compra.Recebimentos, recebimento],
        };
        await store.AtualizarAsync(org, depois, recebimento, ct);
        await audit.RecordAsync(
            request,
            new AuditEntry
            {
                Action = ComprasAuditActions.Receber,
                ObjectType = "compra",
                ObjectId = compra.Id.ToString("D"),
                Before = new JsonObject { ["situacao"] = compra.Situacao },
                After = new JsonObject
                {
                    ["situacao"] = depois.Situacao,
                    ["observacao"] = pedido.Observacao,
                    ["itens"] = new JsonArray([.. recebidos.Select(r => (JsonNode)new JsonObject { ["linha"] = r.Linha, ["quantidade"] = r.QuantidadeNaBase, ["valorCentavos"] = r.ValorCentavos })]),
                },
            },
            ct);
        if (recebidos.Count > 0)
        {
            await eventos.PublicarAsync(request.Organization, new CompraRecebida(EntityId.New().Value, compra.Id, compra.UnidadeId, compra.FornecedorId, compra.Tipo, recebidos.Sum(r => r.ValorCentavos), compra.VenceEm, compra.Numero), ct);
        }

        return await RespostaAsync(request, ResultadoDaCompra.Ok, depois, ct);
    }

    private Task<RespostaDaCompra> EncerrarAsync(IRequestContext request, Guid compraId, string? motivo, string destino, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (motivo?.Trim() is not { Length: >= LivroDeEstoque.MinimoDoMotivo and <= LivroDeEstoque.MaximoDoMotivo } texto)
        {
            return Task.FromResult(new RespostaDaCompra(ResultadoDaCompra.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await DaUnidadeAsync(request, compraId, ct) is not { } compra)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.NaoEncontrado);
                }

                if (compra.Situacao == destino)
                {
                    return await RespostaAsync(request, ResultadoDaCompra.Repetida, compra, ct);
                }

                var cancela = destino == Compra.Cancelada;
                var recebeu = compra.Situacao is Compra.Parcial or Compra.Recebida;
                if (cancela && recebeu)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.JaRecebida);
                }

                if (cancela ? compra.Situacao is not (Compra.Aguardando or Compra.Rascunho) : !recebeu)
                {
                    return new RespostaDaCompra(ResultadoDaCompra.SituacaoNaoPermite);
                }

                if (!cancela)
                {
                    // One call for all entries, the last one first: the book locks the balances in its stable order.
                    var motivoDoEstoque = $"Estorno da compra #{compra.Numero}";
                    await livro.LancarAsync(
                        request,
                        [.. compra.Movimentos.Reverse().Select(m => new LancamentoDeEstorno(compra.UnidadeId, compra.Itens.Single(i => i.Linha == m.Linha).InsumoId, Compra.ChaveDoEstorno(m.MovimentoId), motivoDoEstoque, m.MovimentoId)
                        {
                            Origem = new OrigemDoMovimento(Compra.Origem, compra.Id),
                        })],
                        ct);
                }

                var depois = compra with { Situacao = destino, Fim = new FimDaCompra(texto, request.UserId, clock.UtcNow) };
                await store.AtualizarAsync(request.Organization.OrganizationId, depois, null, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = cancela ? ComprasAuditActions.Cancelar : ComprasAuditActions.Estornar,
                        ObjectType = "compra",
                        ObjectId = compra.Id.ToString("D"),
                        Before = new JsonObject { ["situacao"] = compra.Situacao },
                        After = new JsonObject { ["situacao"] = destino, ["motivo"] = texto },
                    },
                    ct);
                if (!cancela)
                {
                    await eventos.PublicarAsync(request.Organization, new CompraEstornada(EntityId.New().Value, compra.Id, compra.UnidadeId, compra.FornecedorId, compra.Tipo, compra.RecebidoCentavos), ct);
                }

                return await RespostaAsync(request, ResultadoDaCompra.Ok, depois, ct);
            },
            cancellationToken);
    }

    /// <summary>The quantity typed in the line's measure, in the base unit, with the conversion frozen when it was bought.</summary>
    private static decimal? NaBase(LinhaDaCompra linha, decimal quantidade)
    {
        if (quantidade <= 0 || quantidade > 1_000_000 || decimal.Round(quantidade, 3) != quantidade)
        {
            return null;
        }

        var naBase = Math.Round(quantidade * linha.QuantidadeNaBase / linha.Quantidade, 6);
        return naBase > 0 && naBase <= LivroDeEstoque.MaximoPorMovimento ? naBase : null;
    }

    /// <summary>The ordered price of a quantity. The receipt that completes the line takes what is left of it, so the parts add up to the order.</summary>
    private static long Preco(LinhaDaCompra linha, decimal naBase) =>
        linha.QuantidadeRecebida + naBase == linha.QuantidadeNaBase
            ? Math.Max(0, linha.ValorTotalCentavos - linha.ValorRecebidoCentavos)
            : (long)Math.Round(linha.ValorTotalCentavos * naBase / linha.QuantidadeNaBase, MidpointRounding.AwayFromZero);

    private static bool Mesmo(CompraRegistrada compra, Recebimento gravado, PedidoDeRecebimento pedido) =>
        gravado.Encerrou == pedido.Encerrar
        && gravado.Observacao == pedido.Observacao
        && gravado.Itens.Count == pedido.Itens!.Count
        && pedido.Itens.All(p => gravado.Itens.Any(g =>
            g.Linha == p.Linha
            && g.QuantidadeNaBase == NaBase(compra.Itens.Single(l => l.Linha == g.Linha), p.Quantidade)
            && (p.ValorTotalCentavos is null || p.ValorTotalCentavos == g.ValorCentavos)));
}
