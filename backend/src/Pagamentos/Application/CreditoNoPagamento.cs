using Flow4Tech.Clientes.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>
/// The balance side of a payment line, always inside the payment's own unit of work. The balances are locked and changed BEFORE anything else of the payment takes a lock (the shift row, the audit chain),
/// always credit accounts first and then vouchers, each in the order of their ids, so receipts, refunds and settlements never wait on each other in a circle.
/// </summary>
public sealed class CreditoNoPagamento(ICreditoStore store, IConsultaDeVinculo clientes, IConsultaDeNomes nomes, IDecisaoDeFiado decisao, IDiaDeValidade dia, ISettings settings, IClock clock)
{
    /// <summary>The name of the customer of each credit sale of the comanda, keyed by payment id (name only, ADR-017: never masked, no contact). Inside the caller's unit of work.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> NomesDaComandaAsync(Guid organizationId, Guid comandaId, CancellationToken cancellationToken)
    {
        var vendas = await store.ListarVendasDaComandaAsync(organizationId, comandaId, cancellationToken);
        if (vendas.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var porCliente = await nomes.NomesAsync(organizationId, [.. vendas.Select(v => v.ClienteId).Distinct()], cancellationToken);
        return vendas.Where(v => v.PagamentoId is not null && porCliente.ContainsKey(v.ClienteId)).ToDictionary(v => v.PagamentoId!.Value, v => porCliente[v.ClienteId]);
    }

    /// <summary>
    /// Takes the credit and voucher lines of a receipt from the balances; the result is keyed by payment id. The engine is asked ONCE, with the total sold on credit, before anything about a customer is
    /// looked at. Throws <see cref="CreditoRecusadoException"/> when any line is refused.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, MovimentoDeCredito>> DebitarAsync(IRequestContext request, IReadOnlyList<LinhaPlanejada> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(linhas);
        var movimentos = new Dictionary<Guid, MovimentoDeCredito>();
        var fiado = linhas.Where(l => l.Metodo.Chave == RegrasDeCredito.Fiado).OrderBy(l => l.Pedido.ClienteId).ToList();
        var vales = linhas.Where(l => l.Metodo.Chave == RegrasDeCredito.Voucher).OrderBy(l => l.Pedido.VoucherId).ToList();
        if (fiado.Count > 0 && !await decisao.PodeVenderAsync(request, fiado.Sum(l => l.AplicadoCentavos), cancellationToken))
        {
            throw new CreditoRecusadoException(RecusaDeCredito.Negado);
        }

        var org = request.Organization.OrganizationId;
        foreach (var linha in fiado)
        {
            var clienteId = linha.Pedido.ClienteId!.Value;

            // The account is locked BEFORE the customer is looked at: an anonymization holds the same row, so a sale that waited for it reads the customer erased (and one that came first is seen as debt).
            var conta = await store.TravarContaAsync(org, clienteId, cancellationToken) ?? ContaDeFiado.SemLimite(clienteId);
            await ExigirClienteAsync(org, clienteId, cancellationToken);
            var depois = conta.Vender(linha.AplicadoCentavos) ?? throw new CreditoRecusadoException(RecusaDeCredito.LimiteExcedido);
            await store.SalvarContaAsync(org, depois, cancellationToken);
            movimentos[linha.Pedido.PagamentoId] = new MovimentoDeCredito(clienteId, null, linha.AplicadoCentavos, depois.DividaCentavos, depois.PrazoDias);
        }

        foreach (var linha in vales)
        {
            var voucher = await store.TravarVoucherAsync(org, linha.Pedido.VoucherId!.Value, cancellationToken) ?? throw new CreditoRecusadoException(RecusaDeCredito.VoucherNaoEncontrado);
            await ExigirClienteAsync(org, voucher.ClienteId, cancellationToken);
            var hoje = await dia.HojeAsync(request.Organization, cancellationToken);
            var depois = voucher.Usar(linha.AplicadoCentavos, hoje)
                ?? throw new CreditoRecusadoException(voucher.Vencido(hoje) ? RecusaDeCredito.VoucherVencido : RecusaDeCredito.VoucherSemSaldo);
            await store.SalvarSaldoDoVoucherAsync(org, depois, cancellationToken);
            movimentos[linha.Pedido.PagamentoId] = new MovimentoDeCredito(voucher.ClienteId, voucher.Id, linha.AplicadoCentavos, depois.SaldoCentavos);
        }

        return movimentos;
    }

    /// <summary>Writes the history row of a line that spent a balance, once its payment row exists.</summary>
    public async Task LancarVendaAsync(IRequestContext request, MovimentoDeCredito movimento, Pagamento pagamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(movimento);
        ArgumentNullException.ThrowIfNull(pagamento);
        var org = request.Organization.OrganizationId;
        var agora = RegrasDoInstante.Microssegundos(clock.UtcNow);
        // The history ids of a sale are generated here: the insert cannot find them taken.
        if (movimento.VoucherId is { } voucherId)
        {
            await store.InserirLancamentoDeVoucherAsync(org, new LancamentoDeVoucher(EntityId.New().Value, pagamento.UnidadeId, voucherId, LancamentoDeVoucher.Uso, -movimento.ValorCentavos, movimento.SaldoAposCentavos, pagamento.ComandaId, pagamento.Id, null, request.UserId, agora), cancellationToken);
            return;
        }

        // The due date is fixed here, from the customer's own term or else the organization's (a later change of the term never moves a sale already made).
        var prazo = movimento.PrazoDias ?? (int)(await settings.ResolveAsync(FiadoSettings.PrazoDias, org, null, agora, cancellationToken)).AsInteger();
        var vencimento = RegrasDeVencimentoDoFiado.Vencimento(await dia.HojeAsync(request.Organization, cancellationToken), prazo);
        await store.InserirLancamentoAsync(org, new LancamentoDeFiado(EntityId.New().Value, pagamento.UnidadeId, movimento.ClienteId, LancamentoDeFiado.Venda, movimento.ValorCentavos, movimento.SaldoAposCentavos, pagamento.ComandaId, pagamento.Id, null, null, null, null, request.UserId, agora, vencimento), cancellationToken);
    }

    /// <summary>
    /// Gives back to the balances what is being refunded of credit and voucher payments (the others are ignored); the result is keyed by payment id. The customer's state does not matter: money going
    /// back is always accepted, and an expired voucher takes its cents back without becoming usable. Throws <see cref="EstornoRecusadoException"/> when a refund of a credit sale passes what the customer
    /// still owes (the debt never goes negative).
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, MovimentoDeCredito>> DevolverAsync(IRequestContext request, IReadOnlyList<(Pagamento Pagamento, long ValorCentavos)> estornos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(estornos);
        var org = request.Organization.OrganizationId;
        var fiado = new List<(Guid PagamentoId, Guid ClienteId, long Valor)>();
        var vales = new List<(Guid PagamentoId, Guid VoucherId, long Valor)>();
        foreach (var (pagamento, valor) in estornos)
        {
            if (pagamento.Metodo == RegrasDeCredito.Fiado)
            {
                var venda = await store.AcharVendaDoPagamentoAsync(org, pagamento.Id, cancellationToken) ?? throw new InvalidOperationException("Pagamento fiado sem lancamento.");
                fiado.Add((pagamento.Id, venda.ClienteId, valor));
            }
            else if (pagamento.Metodo == RegrasDeCredito.Voucher)
            {
                var uso = await store.AcharUsoDoPagamentoAsync(org, pagamento.Id, cancellationToken) ?? throw new InvalidOperationException("Pagamento com voucher sem lancamento.");
                vales.Add((pagamento.Id, uso.VoucherId, valor));
            }
        }

        var movimentos = new Dictionary<Guid, MovimentoDeCredito>();
        foreach (var (pagamentoId, clienteId, valor) in fiado.OrderBy(f => f.ClienteId))
        {
            var conta = await store.TravarContaAsync(org, clienteId, cancellationToken) ?? throw new InvalidOperationException("Conta de fiado inexistente.");
            var depois = conta.Abater(valor) ?? throw new EstornoRecusadoException(ResultadoDoEstorno.DividaMenorQueEstorno);
            await store.SalvarContaAsync(org, depois, cancellationToken);
            movimentos[pagamentoId] = new MovimentoDeCredito(clienteId, null, valor, depois.DividaCentavos);
        }

        foreach (var (pagamentoId, voucherId, valor) in vales.OrderBy(v => v.VoucherId))
        {
            var voucher = await store.TravarVoucherAsync(org, voucherId, cancellationToken) ?? throw new InvalidOperationException("Voucher inexistente.");
            var depois = voucher.Devolver(valor) ?? throw new InvalidOperationException("O estorno passaria o valor emitido do voucher.");
            await store.SalvarSaldoDoVoucherAsync(org, depois, cancellationToken);
            movimentos[pagamentoId] = new MovimentoDeCredito(voucher.ClienteId, voucher.Id, valor, depois.SaldoCentavos);
        }

        return movimentos;
    }

    /// <summary>Writes the history row of a refund that gave a balance back, once its refund row exists.</summary>
    public Task LancarDevolucaoAsync(IRequestContext request, MovimentoDeCredito movimento, Estorno estorno, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(movimento);
        ArgumentNullException.ThrowIfNull(estorno);
        var org = request.Organization.OrganizationId;
        return movimento.VoucherId is { } voucherId
            ? store.InserirLancamentoDeVoucherAsync(org, new LancamentoDeVoucher(EntityId.New().Value, estorno.UnidadeId, voucherId, LancamentoDeVoucher.Estorno, movimento.ValorCentavos, movimento.SaldoAposCentavos, estorno.ComandaId, estorno.PagamentoId, estorno.Id, request.UserId, estorno.RegistradoEm), cancellationToken)
            : store.InserirLancamentoAsync(org, new LancamentoDeFiado(EntityId.New().Value, estorno.UnidadeId, movimento.ClienteId, LancamentoDeFiado.Estorno, -movimento.ValorCentavos, movimento.SaldoAposCentavos, estorno.ComandaId, estorno.PagamentoId, estorno.Id, null, null, null, request.UserId, estorno.RegistradoEm), cancellationToken);
    }

    private async Task ExigirClienteAsync(Guid organizationId, Guid clienteId, CancellationToken cancellationToken)
    {
        var situacao = await clientes.SituacaoAsync(organizationId, clienteId, cancellationToken);
        if (situacao != SituacaoParaVinculo.Disponivel)
        {
            throw new CreditoRecusadoException(situacao == SituacaoParaVinculo.NaoEncontrado ? RecusaDeCredito.ClienteNaoEncontrado : RecusaDeCredito.ClienteIndisponivel);
        }
    }
}
