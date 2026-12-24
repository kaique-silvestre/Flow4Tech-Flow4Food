using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// Monthly aggregates, the long report and the comparison between units (F4-0307, ADR-025). A closed month stores what its days add up to; a period longer than <see cref="RegrasDeAgregados.LimiteSincronoEmDias"/>
/// days reads the closed months it contains from the aggregates and the days around them from the daily model, so the answer is the same as summing every day. The long report is a REQUEST: the route answers
/// at once with the request, the job prepares the result (kept until it expires), tells the person in the center of notices, and only that person reads it.
/// </summary>
public sealed class GestaoDeAgregadosMensais(
    IUnitOfWork unitOfWork,
    IAgregadosStore store,
    IDespesasPagasStore despesas,
    IHistoricoLegadoStore legado,
    IDiaDoRelatorio dias,
    IPermissaoDeRelatorios permissoes,
    IUnidadesDoResumo unidades,
    IAvisos avisos,
    IAuditLog audit,
    ITechnicalLog log,
    IClock clock)
{
    /// <summary>How long a prepared report stays readable.</summary>
    public static readonly TimeSpan Validade = TimeSpan.FromHours(24);

    private readonly record struct Parte(DateOnly De, DateOnly Ate, bool Mes);

    // ----- reading -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The long report of the active unit: the figure itself for a short period, a request (202) for a long one.</summary>
    public Task<RespostaDoPeriodo> PeriodoAsync(IRequestContext request, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!RegrasDeAgregados.PeriodoLongoValido(de, ate))
                {
                    return new RespostaDoPeriodo(ResultadoDoPeriodo.Invalido);
                }

                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var custos = await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct);
                var comDespesas = await permissoes.PodeAsync(request, FinanceiroPermissions.VerDre, ct);
                if (!RegrasDeAgregados.ExigePedido(de, ate))
                {
                    var plano = new PlanoDoPeriodo([], [(de, ate)]);
                    return new RespostaDoPeriodo(ResultadoDoPeriodo.Ok, await MontarAsync(request.Organization, de, ate, plano, custos, comDespesas, ct));
                }

                var agora = clock.UtcNow;
                var novo = new PedidoDeRelatorio(EntityId.New().Value, unidade, request.UserId, de, ate, custos, comDespesas, EstadosDoPedido.Pendente, 0, agora, null, null, null);
                if (await store.AcharPedidoAsync(org, novo, agora, ct) is { } igual)
                {
                    return new RespostaDoPeriodo(ResultadoDoPeriodo.Pedido, Pedido: igual);
                }

                await store.InserirPedidoAsync(org, novo, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.PedirPeriodo, ObjectType = "relatorio-pedido", ObjectId = novo.Id.ToString("D"), After = new JsonObject { ["de"] = de.ToString("O", CultureInfo.InvariantCulture), ["ate"] = ate.ToString("O", CultureInfo.InvariantCulture) } }, ct);
                return new RespostaDoPeriodo(ResultadoDoPeriodo.Pedido, Pedido: novo);
            },
            cancellationToken);
    }

    /// <summary>A request as its owner sees it (state, progress and, when ready and not expired, the result). Somebody else's request is not found.</summary>
    public Task<RespostaDoPeriodo> PedidoAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await store.ObterPedidoAsync(org, id, ct) is not { } pedido || pedido.UsuarioId != request.UserId || pedido.UnidadeId != request.Organization.UnitId)
                {
                    return new RespostaDoPeriodo(ResultadoDoPeriodo.NaoEncontrado);
                }

                if (pedido.Estado == EstadosDoPedido.Pronto && pedido.ExpiraEm <= clock.UtcNow)
                {
                    pedido = pedido with { Estado = EstadosDoPedido.Expirado, Resultado = null };
                }

                if (pedido.Estado == EstadosDoPedido.Pronto)
                {
                    await avisos.ResolverAsync(request.Organization, FatoDoPedido(id), ct);
                }

                return new RespostaDoPeriodo(ResultadoDoPeriodo.Pedido, Pedido: pedido);
            },
            cancellationToken);
    }

    /// <summary>Sales of every unit of the organization side by side (closed months from the aggregates). The route asks for <c>relatorio:ver-todas-unidades</c>.</summary>
    public Task<RespostaDoComparativo> ComparativoAsync(IRequestContext request, DateOnly de, DateOnly ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!RegrasDeRelatorio.PeriodoValido(de, ate))
                {
                    return new RespostaDoComparativo(ResultadoDoPeriodo.Invalido);
                }

                var org = request.Organization.OrganizationId;
                var linhas = new List<UnidadeNoComparativo>();
                foreach (var (unidade, nome) in await store.UnidadesAsync(org, ct))
                {
                    var soma = await LerAsync(org, unidade, de, ate, false, ct);
                    linhas.Add(new UnidadeNoComparativo(unidade, nome, soma.Agregado.Comandas, soma.Agregado.BrutaCentavos, soma.Agregado.EstornosCentavos, soma.Agregado.LiquidaCentavos, RegrasDeRelatorio.TicketMedio(soma.Agregado.LiquidaCentavos, soma.Agregado.Comandas)));
                }

                return new RespostaDoComparativo(ResultadoDoPeriodo.Ok, new ComparativoDeUnidades(de, ate, [.. linhas.OrderByDescending(l => l.ReceitaLiquidaCentavos).ThenBy(l => l.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.UnidadeId)]));
            },
            cancellationToken);
    }

    // ----- the monthly aggregates ----------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Redoes every month that is not frozen, in every unit of the organization (after a rebuild of the daily model). Returns how many months were rewritten.</summary>
    public Task<int> ReconstruirMesesQuentesAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var refeitos = 0;
                foreach (var (unidade, mes) in await store.MesesQuentesAsync(org, ct))
                {
                    if (await GravarAsync(org, unidade, mes, ct))
                    {
                        refeitos++;
                    }
                }

                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.ReconstruirMensais, ObjectType = "relatorio", ObjectId = org.ToString("D"), After = new JsonObject { ["meses"] = refeitos } }, ct);
                return refeitos;
            },
            cancellationToken);
    }

    /// <summary>Closes the month of the unit (writes its aggregates). <paramref name="refazer"/> false leaves an already closed month as it is; true writes it again. False when the month is frozen or already closed.</summary>
    public Task<bool> FecharMesAsync(OrganizationContext unidade, DateOnly mes, bool refazer = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var primeiro = RegrasDeAgregados.MesDe(mes);
        return unitOfWork.ExecuteAsync(
            unidade,
            async ct => (refazer || !(await store.MesesGravadosAsync(unidade.OrganizationId, unidade.UnitId, ct)).Contains(primeiro)) && await GravarAsync(unidade.OrganizationId, unidade.UnitId, primeiro, ct),
            cancellationToken);
    }

    /// <summary>Every month of the unit that already ended and is not closed yet. Returns how many were closed.</summary>
    public async Task<int> FecharMesesEncerradosAsync(OrganizationContext unidade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var hoje = await dias.DoInstanteAsync(unidade, clock.UtcNow, cancellationToken);
        var (primeiro, gravados) = await unitOfWork.ExecuteAsync(
            unidade,
            async ct => (await store.PrimeiroDiaComVendasAsync(unidade.OrganizationId, unidade.UnitId, ct), await store.MesesGravadosAsync(unidade.OrganizationId, unidade.UnitId, ct)),
            cancellationToken);
        if (primeiro is null)
        {
            return 0;
        }

        var fechados = 0;
        foreach (var mes in RegrasDeAgregados.MesesEncerrados(primeiro.Value, hoje).Where(m => !gravados.Contains(m)))
        {
            if (await FecharMesAsync(unidade, mes, false, cancellationToken))
            {
                fechados++;
            }
        }

        return fechados;
    }

    // ----- the job -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>One round: for every unit that sells, close the months that ended and prepare the pending requests; one unit failing never stops the others.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One unit failing (database away) is logged and must not stop the other units; the next round tries again.")]
    public async Task RodarAsync(CancellationToken cancellationToken = default)
    {
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            try
            {
                _ = await FecharMesesEncerradosAsync(unidade, cancellationToken);
                await ProcessarPedidosAsync(unidade, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Write(LogSeverity.Error, "relatorios.agregados.falhou", new Dictionary<string, object?> { ["organizacaoId"] = unidade.OrganizationId, ["unidadeId"] = unidade.UnitId, ["erro"] = ex.GetType().Name });
            }
        }
    }

    /// <summary>Prepares the pending requests of the unit (and expires the old results). A request that fails is marked failed and logged; the others go on.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One failed request is marked failed and logged; the other requests of the round are still prepared.")]
    public async Task ProcessarPedidosAsync(OrganizationContext unidade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var org = unidade.OrganizationId;
        var pendentes = await unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                _ = await store.ExpirarPedidosAsync(org, clock.UtcNow, ct);
                return await store.PedidosPendentesAsync(org, unidade.UnitId, ct);
            },
            cancellationToken);
        foreach (var pedido in pendentes)
        {
            try
            {
                await PrepararAsync(unidade, pedido, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.ExecuteAsync(unidade, async ct => { await store.FalharPedidoAsync(org, pedido.Id, ct); return true; }, cancellationToken);
                log.Write(LogSeverity.Error, "relatorios.pedido.falhou", new Dictionary<string, object?> { ["organizacaoId"] = org, ["pedidoId"] = pedido.Id, ["erro"] = ex.GetType().Name });
            }
        }
    }

    private async Task PrepararAsync(OrganizationContext unidade, PedidoDeRelatorio pedido, CancellationToken cancellationToken)
    {
        var org = unidade.OrganizationId;
        var gravados = await unitOfWork.ExecuteAsync(unidade, ct => store.MesesGravadosAsync(org, unidade.UnitId, ct), cancellationToken);
        var plano = RegrasDeAgregados.Dividir(pedido.De, pedido.Ate, gravados.Contains);
        var partes = plano.Meses.Select(m => new Parte(m, RegrasDeAgregados.FimDoMes(m), true)).Concat(plano.Pontas.Select(p => new Parte(p.De, p.Ate, false))).ToList();
        var somas = new List<Agregado>();
        foreach (var (parte, indice) in partes.Select((p, i) => (p, i)))
        {
            somas.Add(await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    var lido = await LerParteAsync(org, unidade.UnitId, parte, pedido.ComDespesas, ct);
                    await store.AtualizarProgressoAsync(org, pedido.Id, Math.Min(99, (indice + 1) * 100 / partes.Count), ct);
                    return lido;
                },
                cancellationToken));
        }

        // Reading the imported history puts the transaction in read-only mode, so the report is composed in one unit of work and written in the next.
        var resultado = await unitOfWork.ExecuteAsync(unidade, ct => ComporAsync(unidade, pedido.De, pedido.Ate, Agregado.Somar(somas), plano, pedido.ComCustos, pedido.ComDespesas, ct), cancellationToken);
        await unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                var agora = clock.UtcNow;
                await store.ConcluirPedidoAsync(org, pedido.Id, resultado, agora, agora + Validade, ct);
                await avisos.PublicarAsync(
                    unidade,
                    new PedidoDeAviso(TiposDoAviso.RelatorioPronto, FatoDoPedido(pedido.Id), unidade.UnitId, "Seu relatório está pronto", $"O relatório de {pedido.De.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} a {pedido.Ate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} está pronto e fica disponível por 24 horas.", $"/relatorios?pedido={pedido.Id:D}", pedido.UsuarioId),
                    ct);
                return true;
            },
            cancellationToken);
    }

    // ----- shared ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static string FatoDoPedido(Guid id) => $"relatorio-pedido:{id:D}";

    private async Task<bool> GravarAsync(Guid org, Guid unidade, DateOnly mes, CancellationToken ct) =>
        await store.GravarMesAsync(org, unidade, mes, await CalcularAsync(org, unidade, mes, RegrasDeAgregados.FimDoMes(mes), true, ct), clock.UtcNow, ct);

    /// <summary>The figure of a window of days: the daily model and the stock ledger from the store, the expenses paid from the finance port.</summary>
    private async Task<Agregado> CalcularAsync(Guid org, Guid unidade, DateOnly de, DateOnly ate, bool comDespesas, CancellationToken ct)
    {
        var dosDias = await store.DosDiasAsync(org, unidade, de, ate, ct);
        if (!comDespesas)
        {
            return dosDias;
        }

        return dosDias with { Despesas = [.. (await despesas.PorCategoriaAsync(org, unidade, de, ate, ct)).Select(d => new DespesaAgregada(d.CategoriaId, d.Categoria, d.TotalCentavos, d.Pagamentos))] };
    }

    private async Task<Agregado> LerParteAsync(Guid org, Guid unidade, Parte parte, bool comDespesas, CancellationToken ct)
    {
        if (parte.Mes && (await store.MesesAsync(org, unidade, parte.De, parte.De, ct)).TryGetValue(parte.De, out var fechado))
        {
            return fechado;
        }

        return await CalcularAsync(org, unidade, parte.De, parte.Ate, comDespesas, ct);
    }

    private async Task<(Agregado Agregado, PlanoDoPeriodo Plano)> LerAsync(Guid org, Guid unidade, DateOnly de, DateOnly ate, bool comDespesas, CancellationToken ct)
    {
        var fechados = RegrasDeAgregados.ExigePedido(de, ate) ? await store.MesesAsync(org, unidade, de, ate, ct) : new Dictionary<DateOnly, Agregado>();
        var plano = RegrasDeAgregados.Dividir(de, ate, fechados.ContainsKey);
        var partes = new List<Agregado>(plano.Meses.Select(m => fechados[m]));
        foreach (var (inicio, fim) in plano.Pontas)
        {
            partes.Add(await CalcularAsync(org, unidade, inicio, fim, comDespesas, ct));
        }

        return (Agregado.Somar(partes), plano);
    }

    private async Task<PeriodoLongo> MontarAsync(OrganizationContext unidade, DateOnly de, DateOnly ate, PlanoDoPeriodo plano, bool custos, bool comDespesas, CancellationToken ct)
    {
        var soma = await LerAsync(unidade.OrganizationId, unidade.UnitId, de, ate, comDespesas, ct);
        return await ComporAsync(unidade, de, ate, soma.Agregado, soma.Plano, custos, comDespesas, ct);
    }

    private async Task<PeriodoLongo> ComporAsync(OrganizationContext unidade, DateOnly de, DateOnly ate, Agregado soma, PlanoDoPeriodo plano, bool custos, bool comDespesas, CancellationToken ct)
    {
        var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(unidade.OrganizationId, unidade.UnitId, de, ate, ct), MotivosDeLegado.SemDados);
        var completo = soma.Produtos.All(p => p.CustoCompleto);
        return new PeriodoLongo(
            de,
            ate,
            unidade.UnitId,
            new FonteDoPeriodo(plano.Meses.Count, plano.DiasDasPontas),
            soma.Comandas,
            soma.BrutaCentavos,
            soma.EstornosCentavos,
            soma.LiquidaCentavos,
            RegrasDeRelatorio.TicketMedio(soma.LiquidaCentavos, soma.Comandas),
            soma.Metodos,
            [.. soma.Produtos.Select(p => new ProdutoDoPeriodo(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.ReceitaCentavos, custos ? p.CustoCentavos : null, custos ? p.CustoCompleto : null))],
            custos ? soma.Produtos.Sum(p => p.CustoCentavos) : null,
            custos ? completo : null,
            comDespesas ? soma.Despesas : null,
            comDespesas ? soma.Despesas.Sum(d => d.TotalCentavos) : null,
            custos ? soma.Estoque : null,
            origem);
    }
}
