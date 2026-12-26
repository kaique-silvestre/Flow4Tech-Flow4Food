using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Pagamentos.Application;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// Receivables of the card and voucher operators (F4-0301, ADR-030). A payment becomes a receivable and a refund lowers it through the outbox (no person: the system acts); a person settles it with the amount and the date the
/// operator paid and the account that received, and the difference to the expected becomes an adjustment entry in the ledger. The route has already asked for <c>conta-receber:ver</c> or <c>conta-receber:baixar</c>. Lock
/// order: receivables by id, then the account, then the audit. Each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDeContasAReceber(IUnitOfWork unitOfWork, IContaReceberStore store, IContaFinanceiraStore contas, ICategoriaDeDespesaStore categorias, IConsultaDeFiado fiado, IAvisos avisos, IAuditLog audit, IClock clock)
{
    public const int MaximoPorBaixa = 200;

    /// <summary>Longest list of receivables the screen gets; the totals always cover everything.</summary>
    public const int MaximoDeItens = 500;

    public Task<IReadOnlyList<ContaReceber>> ListarAsync(IRequestContext request, string? situacao, string? operadora, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync<IReadOnlyList<ContaReceber>>(request, async ct => [.. (await store.ListarAsync(org.OrganizationId, org.UnitId, situacao, operadora, de, ate, ct)).Where(c => c.Origem == RegrasDeRepasse.Repasse)], cancellationToken);
    }

    /// <summary>
    /// Every receivable of the unit in one list: operator payouts, hand-entered receivables and credit sales (read from Pagamentos by its contract). Each filter is optional; the totals are those of the whole filtered set.
    /// The list is cut at <see cref="MaximoDeItens"/>: what is still to come in goes first, then the settled and cancelled ones from the latest due date back. The database sums the settled ones, since a large house has
    /// hundreds of thousands of them. A credit sale is received through the customer's settlement (<c>fiado:receber</c>), never here.
    /// </summary>
    public Task<ListaDeContasAReceber> ListarTodasAsync(IRequestContext request, string? situacao, string? origem, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                bool Serve(ItemAReceber i) => (situacao is null || i.Situacao == situacao) && (origem is null || i.Origem == origem) && (de is null || i.VenceEm >= de) && (ate is null || i.VenceEm <= ate);

                var vivas = (await AbertasEFiadoAsync(org, hoje, ate, ct)).Where(Serve).ToList();
                IReadOnlyList<ContaReceber> encerradas = [];
                IReadOnlyList<TotalPorSituacao> totaisEncerradas = [];
                if (situacao is null or RegrasDeContaAReceber.Recebida or RegrasDeContaAReceber.CanceladaNaLista)
                {
                    var gravada = situacao switch { RegrasDeContaAReceber.Recebida => RegrasDeRepasse.Baixada, RegrasDeContaAReceber.CanceladaNaLista => RegrasDeRepasse.Cancelada, _ => null };
                    totaisEncerradas = await store.TotaisEncerradasAsync(org.OrganizationId, org.UnitId, gravada, origem, de, ate, ct);
                    encerradas = await store.ListarEncerradasAsync(org.OrganizationId, org.UnitId, gravada, origem, de, ate, MaximoDeItens, ct);
                }

                var totais = RegrasDeContaAReceber.Somar(RegrasDeContaAReceber.Totais(vivas), totaisEncerradas);
                var itens = vivas
                    .OrderBy(i => i.SaldoCentavos > 0 ? 0 : 1)
                    .ThenBy(i => i.VenceEm)
                    .Concat(encerradas.Select(c => Item(c, hoje)))
                    .Take(MaximoDeItens)
                    .OrderBy(i => i.VenceEm)
                    .ThenBy(i => i.Origem, StringComparer.Ordinal)
                    .ThenBy(i => i.Id)
                    .ToList();
                return new ListaDeContasAReceber(itens, totais, totais.Sum(t => t.Quantidade) > itens.Count);
            },
            cancellationToken);
    }

    /// <summary>
    /// What the calendar marks between the two days: each hand-entered receivable and credit sale, and ONE payout per operator, day and situation (a large house has hundreds of card payments falling due on the same day).
    /// Cancelled ones stay out.
    /// </summary>
    public Task<IReadOnlyList<ItemAReceber>> DoCalendarioAsync(IRequestContext request, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ItemAReceber>>(
            request,
            async ct =>
            {
                var itens = (await AbertasEFiadoAsync(org, hoje, ate, ct)).Where(i => i.VenceEm >= de && i.VenceEm <= ate).ToList();
                itens.AddRange((await store.ListarEncerradasAsync(org.OrganizationId, org.UnitId, RegrasDeRepasse.Baixada, RegrasDeContaAReceber.Avulsa, de, ate, MaximoDeItens, ct)).Select(c => Item(c, hoje)));
                itens.AddRange((await store.RepassesBaixadosPorDiaAsync(org.OrganizationId, org.UnitId, de, ate, ct)).Select(c => Item(c, hoje)));
                return
                [
                    .. itens.Where(i => i.Origem != RegrasDeRepasse.Repasse),
                    .. itens.Where(i => i.Origem == RegrasDeRepasse.Repasse).OrderBy(i => i.Id).DistinctBy(i => (i.Descricao, i.VenceEm, i.Situacao)),
                ];
            },
            cancellationToken);
    }

    /// <summary>
    /// What the unit may still receive as list items: the open receivables (operator payouts and hand-entered) due up to <paramref name="ate"/> and the credit sales, the settled ones among these included. Runs inside the
    /// caller's unit of work.
    /// </summary>
    public async Task<List<ItemAReceber>> AbertasEFiadoAsync(OrganizationContext org, DateOnly hoje, DateOnly? ate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(org);
        var itens = (await store.ListarAsync(org.OrganizationId, org.UnitId, RegrasDeRepasse.Aberta, null, null, ate, ct)).Select(c => Item(c, hoje)).ToList();
        foreach (var f in await fiado.ListarAsync(org, ct))
        {
            var s = RegrasDeContaAReceber.Situacao(RegrasDeRepasse.Aberta, f.EmAbertoCentavos, f.VencimentoEm, hoje);
            itens.Add(new ItemAReceber(RegrasDeContaAReceber.Fiado, f.VendaId, $"Fiado de {f.ClienteNome}".Trim(), f.VencimentoEm, f.ValorCentavos, f.ValorCentavos - f.EmAbertoCentavos, f.EmAbertoCentavos, s, RegrasDeContaAReceber.DiasDeAtraso(s, f.VencimentoEm, hoje), f.ClienteId, f.ClienteNome));
        }

        return itens;
    }

    private static ItemAReceber Item(ContaReceber c, DateOnly hoje)
    {
        var avulsa = c.Origem == RegrasDeContaAReceber.Avulsa;
        var saldo = c.Situacao == RegrasDeRepasse.Aberta ? (avulsa ? RegrasDeContaAReceber.Saldo(c.BrutoCentavos, c.RecebidoCentavos) : c.LiquidoCentavos) : 0;
        var valor = avulsa ? c.BrutoCentavos : c.LiquidoCentavos;
        var recebido = avulsa ? c.RecebidoCentavos : (c.Situacao == RegrasDeRepasse.Baixada ? c.LiquidoCentavos : 0);
        var s = RegrasDeContaAReceber.Situacao(c.Situacao, saldo, c.PrevistoEm, hoje);
        var descricao = avulsa ? c.Descricao ?? "" : $"Repasse {c.Operadora ?? c.MetodoNome}".Trim();
        return new ItemAReceber(c.Origem, c.Id, descricao, c.PrevistoEm, valor, recebido, saldo, s, RegrasDeContaAReceber.DiasDeAtraso(s, c.PrevistoEm, hoje), null, null);
    }

    /// <summary>Enters a receivable by hand: an amount, a due date, a description and a revenue category of the chart. Nothing is posted to an account until money comes in.</summary>
    public Task<RespostaDaAvulsa> CriarAvulsaAsync(IRequestContext request, long valorCentavos, DateOnly venceEm, string? descricao, Guid categoriaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var agora = clock.UtcNow;
        if (valorCentavos is < 1 or > RegrasDeContaFinanceira.ValorMaximo || !RegrasDeContaAReceber.DescricaoValida(descricao) || org.UnitId == Guid.Empty)
        {
            return Task.FromResult(new RespostaDaAvulsa(ResultadoDaContaAReceber.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await categorias.AcharAsync(org.OrganizationId, categoriaId, ct) is not { Ativo: true } categoria)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (categoria.Tipo != PlanoDeContas.Receita)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.Invalido);
                }

                var conta = new ContaReceber(EntityId.New().Value, org.UnitId, RegrasDeContaAReceber.Avulsa, null, null, null, valorCentavos, 0, 0, 0, 0, valorCentavos, 0, false, venceEm, RegrasDeRepasse.Aberta, agora, descricao, categoriaId, CriadaPor: request.UserId);
                await store.InserirAsync(org.OrganizationId, conta, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.CriarContaAReceber,
                        ObjectType = "conta-receber",
                        ObjectId = conta.Id.ToString("D"),
                        After = new JsonObject { ["valorCentavos"] = valorCentavos, ["venceEm"] = venceEm.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["descricao"] = descricao, ["categoriaId"] = categoriaId.ToString("D") },
                    },
                    ct);
                return new RespostaDaAvulsa(ResultadoDaContaAReceber.Ok, conta);
            },
            cancellationToken);
    }

    /// <summary>
    /// A (partial) receipt of a hand-entered receivable: from one cent up to what is still owed, into an account of the unit. The ledger gets the entry in the receivable's revenue category; the receivable is settled when
    /// nothing is left. Lock order: the receivable, then the account, then the audit.
    /// </summary>
    public async Task<RespostaDaAvulsa> ReceberAvulsaAsync(IRequestContext request, Guid id, long valorCentavos, DateOnly? recebidoEm, Guid contaFinanceiraId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var agora = clock.UtcNow;
        var hoje = RegrasDeContaAPagar.Hoje(agora);
        var data = recebidoEm ?? hoje;
        if (valorCentavos is < 1 or > RegrasDeContaFinanceira.ValorMaximo || data > hoje || org.UnitId == Guid.Empty)
        {
            return new RespostaDaAvulsa(ResultadoDaContaAReceber.Invalido);
        }

        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.TravarAsync(org.OrganizationId, [id], ct) is not [{ Origem: RegrasDeContaAReceber.Avulsa } avulsa] || avulsa.UnidadeId != org.UnitId)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (await contas.AcharAsync(org.OrganizationId, contaFinanceiraId, ct) is not { } visivel || (visivel.UnidadeId is not null && visivel.UnidadeId != org.UnitId)
                    || await contas.TravarUmaAsync(org.OrganizationId, contaFinanceiraId, ct) is not { } conta)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (!conta.Ativa)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.ContaInativa);
                }

                if (avulsa.Situacao != RegrasDeRepasse.Aberta)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoAberta);
                }

                var saldo = RegrasDeContaAReceber.Saldo(avulsa.BrutoCentavos, avulsa.RecebidoCentavos);
                if (!RegrasDeContaAReceber.RecebimentoValido(valorCentavos, saldo))
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.ExcedeSaldo);
                }

                var recebimento = EntityId.New().Value;
                var recebido = avulsa.RecebidoCentavos + valorCentavos;
                var depois = avulsa with { RecebidoCentavos = recebido, Situacao = recebido == avulsa.BrutoCentavos ? RegrasDeRepasse.Baixada : RegrasDeRepasse.Aberta };
                await store.ReceberAsync(org.OrganizationId, depois, recebimento, valorCentavos, data, contaFinanceiraId, request.UserId, agora, ct);
                await contas.LancarAsync(org.OrganizationId, new LancamentoFinanceiro(EntityId.New().Value, contaFinanceiraId, valorCentavos, data, data, avulsa.CategoriaId, org.UnitId, RegrasDeContaAReceber.OrigemLancamento, avulsa.Id, null, $"conta-receber:{recebimento:N}", avulsa.Descricao, request.UserId, agora), ct);
                if (depois.Situacao == RegrasDeRepasse.Baixada && avulsa.CriadaPor is { } quem && quem != request.UserId)
                {
                    await avisos.PublicarAsync(org, new PedidoDeAviso(TiposDoAviso.ContaRecebida, $"conta-recebida:{avulsa.Id:D}", org.UnitId, "Conta a receber recebida", $"{avulsa.Descricao} foi recebida por completo.", AvisosDeVencimento.LinkDoReceber, quem), ct);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.ReceberContaAReceber,
                        ObjectType = "conta-receber",
                        ObjectId = avulsa.Id.ToString("D"),
                        Before = new JsonObject { ["recebidoCentavos"] = avulsa.RecebidoCentavos, ["situacao"] = avulsa.Situacao, ["saldoDaContaCentavos"] = conta.SaldoCentavos },
                        After = new JsonObject
                        {
                            ["recebimentoId"] = recebimento.ToString("D"),
                            ["valorCentavos"] = valorCentavos,
                            ["contaFinanceiraId"] = contaFinanceiraId.ToString("D"),
                            ["recebidoEm"] = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            ["recebidoCentavos"] = recebido,
                            ["situacao"] = depois.Situacao,
                            ["saldoDaContaCentavos"] = conta.SaldoCentavos + valorCentavos,
                        },
                    },
                    ct);
                return new RespostaDaAvulsa(ResultadoDaContaAReceber.Ok, depois, conta with { SaldoCentavos = conta.SaldoCentavos + valorCentavos });
            },
            cancellationToken);
    }

    /// <summary>Cancels an open hand-entered receivable with a reason. Once part of it came in it stays: there is money in the ledger that a cancellation would not explain.</summary>
    public async Task<RespostaDaAvulsa> CancelarAvulsaAsync(IRequestContext request, Guid id, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var agora = clock.UtcNow;
        if (!RegrasDeContaAReceber.MotivoValido(motivo) || org.UnitId == Guid.Empty)
        {
            return new RespostaDaAvulsa(ResultadoDaContaAReceber.Invalido);
        }

        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.TravarAsync(org.OrganizationId, [id], ct) is not [{ Origem: RegrasDeContaAReceber.Avulsa } avulsa] || avulsa.UnidadeId != org.UnitId)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (avulsa.Situacao != RegrasDeRepasse.Aberta)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.NaoAberta);
                }

                if (avulsa.RecebidoCentavos > 0)
                {
                    return new RespostaDaAvulsa(ResultadoDaContaAReceber.ComRecebimento);
                }

                await store.CancelarAsync(org.OrganizationId, id, motivo!, agora, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.CancelarContaAReceber,
                        ObjectType = "conta-receber",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["situacao"] = avulsa.Situacao },
                        After = new JsonObject { ["situacao"] = RegrasDeRepasse.Cancelada, ["motivo"] = motivo },
                    },
                    ct);
                return new RespostaDaAvulsa(ResultadoDaContaAReceber.Ok, avulsa with { Situacao = RegrasDeRepasse.Cancelada, CanceladaMotivo = motivo });
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<RepasseAgrupado>> AgruparAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync(request, ct => store.AgruparAsync(org.OrganizationId, org.UnitId, de, ate, ct), cancellationToken);
    }

    /// <summary>The receivable a payment generates, when its method asked for one. A redelivery finds the receivable already there and does nothing.</summary>
    public Task GerarDeRepasseAsync(OrganizationContext organization, PagamentoRegistrado evento, DateTimeOffset ocorridoEm)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        if (!evento.GeraRepasse || evento.RecebidoCentavos <= 0)
        {
            return Task.CompletedTask;
        }

        var agora = clock.UtcNow;
        var taxa = RegrasDeRepasse.Taxa(evento.RecebidoCentavos, evento.TaxaBp, evento.TaxaFixaCentavos);
        var previsto = RegrasDeRepasse.Vencimento(RegrasDeContaAPagar.Hoje(ocorridoEm), evento.PrazoDias, evento.PrazoUtil);
        var conta = new ContaReceber(
            EntityId.New().Value,
            evento.UnidadeId,
            RegrasDeRepasse.Repasse,
            evento.PagamentoId,
            evento.Operadora,
            evento.Metodo,
            evento.RecebidoCentavos,
            0,
            evento.TaxaBp,
            evento.TaxaFixaCentavos,
            taxa,
            evento.RecebidoCentavos - taxa,
            evento.PrazoDias,
            evento.PrazoUtil,
            previsto,
            RegrasDeRepasse.Aberta,
            agora);
        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                if (!await store.InserirAsync(organization.OrganizationId, conta, ct))
                {
                    return;
                }

                await audit.RecordAsync(
                    organization,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.GerarContaDeRepasse,
                        UnitId = evento.UnidadeId,
                        ObjectType = "conta-receber",
                        ObjectId = conta.Id.ToString("D"),
                        After = new JsonObject
                        {
                            ["pagamentoId"] = evento.PagamentoId.ToString("D"),
                            ["operadora"] = evento.Operadora,
                            ["brutoCentavos"] = conta.BrutoCentavos,
                            ["taxaCentavos"] = taxa,
                            ["liquidoCentavos"] = conta.LiquidoCentavos,
                            ["previstoEm"] = previsto.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        },
                    },
                    ct);
            },
            CancellationToken.None);
    }

    /// <summary>A refund takes the receivable down in proportion (fee rates frozen at the payment) or cancels it when nothing is left to charge; a receivable already settled is left alone. A redelivery changes nothing.</summary>
    public Task AbaterDeEstornoAsync(OrganizationContext organization, PagamentoEstornado evento)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(evento);
        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                if (await store.TravarDoPagamentoAsync(organization.OrganizationId, evento.PagamentoId, ct) is not { Situacao: RegrasDeRepasse.Aberta } antes)
                {
                    return;
                }

                var bruto = RegrasDeRepasse.BrutoApos(antes.BrutoCentavos, evento.ValorCentavos);
                var taxa = RegrasDeRepasse.Taxa(bruto, antes.TaxaBp, antes.TaxaFixaCentavos);
                var depois = antes with
                {
                    BrutoCentavos = bruto,
                    AbatidoCentavos = antes.AbatidoCentavos + (antes.BrutoCentavos - bruto),
                    TaxaCentavos = taxa,
                    LiquidoCentavos = bruto - taxa,
                    Situacao = bruto == 0 ? RegrasDeRepasse.Cancelada : RegrasDeRepasse.Aberta,
                };
                if (!await store.AbaterAsync(organization.OrganizationId, evento.EstornoId, depois, antes.BrutoCentavos - bruto, clock.UtcNow, ct))
                {
                    return;
                }

                if (depois.Situacao == RegrasDeRepasse.Cancelada)
                {
                    await avisos.ResolverAsync(organization, AvisosDeVencimento.FatoDoRepasse(antes.Id), ct);
                }

                await audit.RecordAsync(
                    organization,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.AbaterContaDeRepasse,
                        UnitId = antes.UnidadeId,
                        ObjectType = "conta-receber",
                        ObjectId = antes.Id.ToString("D"),
                        Before = new JsonObject { ["brutoCentavos"] = antes.BrutoCentavos, ["liquidoCentavos"] = antes.LiquidoCentavos, ["situacao"] = antes.Situacao },
                        After = new JsonObject { ["estornoId"] = evento.EstornoId.ToString("D"), ["brutoCentavos"] = depois.BrutoCentavos, ["liquidoCentavos"] = depois.LiquidoCentavos, ["situacao"] = depois.Situacao },
                    },
                    ct);
            },
            CancellationToken.None);
    }

    /// <summary>
    /// Settles the receivables with what the operator paid (<paramref name="recebidoCentavos"/>, one total for the whole list), the date and the account. The ledger gets the expected net as a <c>repasse</c> entry and the
    /// difference, when there is one, as a <c>repasse-ajuste</c> entry in the category the caller names: the balance rises by exactly what came in.
    /// </summary>
    public async Task<RespostaDaBaixa> BaixarAsync(IRequestContext request, IReadOnlyList<Guid> ids, long recebidoCentavos, DateOnly? recebidoEm, Guid contaFinanceiraId, Guid? categoriaDoAjusteId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ids);
        var org = request.Organization;
        var agora = clock.UtcNow;
        var hoje = RegrasDeContaAPagar.Hoje(agora);
        var data = recebidoEm ?? hoje;
        if (ids is not { Count: >= 1 and <= MaximoPorBaixa } || ids.Distinct().Count() != ids.Count || recebidoCentavos is < 0 or > RegrasDeContaFinanceira.ValorMaximo || data > hoje || org.UnitId == Guid.Empty)
        {
            return new RespostaDaBaixa(ResultadoDaContaAReceber.Invalido);
        }

        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var travadas = await store.TravarAsync(org.OrganizationId, ids, ct);
                if (travadas.Count != ids.Count || travadas.Any(c => c.UnidadeId != org.UnitId || c.Origem != RegrasDeRepasse.Repasse))
                {
                    return new RespostaDaBaixa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (await contas.AcharAsync(org.OrganizationId, contaFinanceiraId, ct) is not { } visivel || (visivel.UnidadeId is not null && visivel.UnidadeId != org.UnitId)
                    || await contas.TravarUmaAsync(org.OrganizationId, contaFinanceiraId, ct) is not { } conta)
                {
                    return new RespostaDaBaixa(ResultadoDaContaAReceber.NaoEncontrada);
                }

                if (!conta.Ativa)
                {
                    return new RespostaDaBaixa(ResultadoDaContaAReceber.ContaInativa);
                }

                var previsto = travadas.Sum(c => c.LiquidoCentavos);
                var diferenca = RegrasDeRepasse.Diferenca(recebidoCentavos, previsto);
                if (diferenca != 0 && (categoriaDoAjusteId is not { } categoria || await categorias.AcharAsync(org.OrganizationId, categoria, ct) is not { Ativo: true }))
                {
                    return new RespostaDaBaixa(ResultadoDaContaAReceber.Invalido);
                }

                // Last, so every reference is looked up (and refused) before the state of the receivables answers.
                if (travadas.Any(c => c.Situacao != RegrasDeRepasse.Aberta))
                {
                    return new RespostaDaBaixa(ResultadoDaContaAReceber.NaoAberta);
                }

                var lote = EntityId.New().Value;
                foreach (var devida in travadas.OrderBy(c => c.Id))
                {
                    await store.BaixarAsync(org.OrganizationId, devida, lote, data, contaFinanceiraId, request.UserId, agora, ct);
                    await avisos.ResolverAsync(org, AvisosDeVencimento.FatoDoRepasse(devida.Id), ct);
                }

                if (previsto > 0)
                {
                    await contas.LancarAsync(org.OrganizationId, new LancamentoFinanceiro(EntityId.New().Value, contaFinanceiraId, previsto, data, data, null, org.UnitId, RegrasDeRepasse.OrigemLancamento, lote, null, $"repasse:{lote:N}", "Repasse da operadora", request.UserId, agora), ct);
                }

                if (diferenca != 0)
                {
                    await contas.LancarAsync(org.OrganizationId, new LancamentoFinanceiro(EntityId.New().Value, contaFinanceiraId, diferenca, data, data, categoriaDoAjusteId, org.UnitId, RegrasDeRepasse.OrigemLancamentoDoAjuste, lote, null, $"repasse-ajuste:{lote:N}", "Diferença do repasse", request.UserId, agora), ct);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.BaixarContaAReceber,
                        ObjectType = "conta-receber",
                        ObjectId = lote.ToString("D"),
                        Before = new JsonObject { ["saldoCentavos"] = conta.SaldoCentavos },
                        After = new JsonObject
                        {
                            ["contaFinanceiraId"] = contaFinanceiraId.ToString("D"),
                            ["contasReceber"] = new JsonArray([.. travadas.OrderBy(c => c.Id).Select(c => (JsonNode?)c.Id.ToString("D"))]),
                            ["previstoCentavos"] = previsto,
                            ["recebidoCentavos"] = recebidoCentavos,
                            ["diferencaCentavos"] = diferenca,
                            ["recebidoEm"] = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            ["saldoCentavos"] = conta.SaldoCentavos + recebidoCentavos,
                        },
                    },
                    ct);
                return new RespostaDaBaixa(ResultadoDaContaAReceber.Ok, lote, previsto, recebidoCentavos, diferenca, conta with { SaldoCentavos = conta.SaldoCentavos + recebidoCentavos });
            },
            cancellationToken);
    }
}
