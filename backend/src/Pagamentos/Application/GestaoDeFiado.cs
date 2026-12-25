using System.Text.Json.Nodes;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>
/// The store credit of the organization's customers (ADR-021): reading it, setting the limit and settling the debt (selling on credit is a payment line). The route has already asked the engine for the
/// permission of the action. Every write is ONE unit of work with its audit record, on the locked account row.
/// </summary>
public sealed class GestaoDeFiado(
    IUnitOfWork unitOfWork,
    ICreditoStore store,
    IConsultaDeVinculo clientes,
    IConsultaDeNomes nomes,
    GestaoDePagamentos pagamentos,
    IMetodosDePagamentoStore metodos,
    IMovimentosDoCaixa caixa,
    IEventosDePagamentos eventos,
    IAuditLog audit,
    IClock clock)
{
    public const int LimiteDoExtrato = 100;

    public Task<ResultadoDeFiado> ContaAsync(IRequestContext request, Guid clienteId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await clientes.SituacaoAsync(org, clienteId, ct) == SituacaoParaVinculo.NaoEncontrado)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.ClienteNaoEncontrado);
                }

                return new ResultadoDeFiado(ResultadoDoFiado.Ok, await LerAsync(org, await store.AcharContaAsync(org, clienteId, ct) ?? ContaDeFiado.SemLimite(clienteId), ct));
            },
            cancellationToken);
    }

    /// <summary>Who has a limit or owes something, the largest debt first, then by name.</summary>
    public Task<IReadOnlyList<DevedorDeFiado>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<DevedorDeFiado>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var contas = await store.ListarContasEmUsoAsync(org, ct);
                var porId = await nomes.NomesAsync(org, [.. contas.Select(c => c.ClienteId)], ct);
                return
                [
                    .. contas
                        .Select(c => new DevedorDeFiado(c.ClienteId, porId[c.ClienteId], c.LimiteCentavos, c.DividaCentavos, c.DisponivelCentavos))
                        .OrderByDescending(d => d.DividaCentavos)
                        .ThenBy(d => d.Nome, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(d => d.ClienteId),
                ];
            },
            cancellationToken);
    }

    /// <summary>
    /// Sets the credit limit. Raising it needs a customer who can still be sold to; lowering it (even below the debt, which stays) is always possible. Setting the limit it already has writes nothing.
    /// </summary>
    public Task<ResultadoDeFiado> DefinirLimiteAsync(IRequestContext request, Guid clienteId, long limiteCentavos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (ContaDeFiado.SemLimite(clienteId).ComLimite(limiteCentavos) is null)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.Invalido);
                }

                var org = request.Organization.OrganizationId;
                if (await clientes.SituacaoAsync(org, clienteId, ct) == SituacaoParaVinculo.NaoEncontrado)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.ClienteNaoEncontrado);
                }

                await store.CriarContaSeFaltarAsync(org, clienteId, ct);
                var antes = await store.TravarContaAsync(org, clienteId, ct) ?? throw new InvalidOperationException("A conta de fiado acabou de ser criada.");

                // Read again with the account locked: an anonymization holds the same row, so a raise that waited for it sees the customer erased.
                if (limiteCentavos > antes.LimiteCentavos && await clientes.SituacaoAsync(org, clienteId, ct) != SituacaoParaVinculo.Disponivel)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.ClienteIndisponivel);
                }

                var depois = antes.ComLimite(limiteCentavos)!;
                if (depois != antes)
                {
                    await store.SalvarContaAsync(org, depois, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FiadoAuditActions.DefinirLimite,
                            ObjectType = "cliente",
                            ObjectId = clienteId.ToString("D"),
                            Before = new JsonObject { ["limiteCentavos"] = antes.LimiteCentavos },
                            After = new JsonObject { ["limiteCentavos"] = depois.LimiteCentavos, ["dividaCentavos"] = depois.DividaCentavos },
                        },
                        ct);
                }

                return new ResultadoDeFiado(ResultadoDoFiado.Ok, await LerAsync(org, depois, ct));
            },
            cancellationToken);
    }

    /// <summary>The term exception of a customer: days from the sale to the due date (0 to 365), or null to follow the organization's default. It only touches sales made afterwards.</summary>
    public Task<ResultadoDeFiado> DefinirPrazoAsync(IRequestContext request, Guid clienteId, int? prazoDias, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (ContaDeFiado.SemLimite(clienteId).ComPrazo(prazoDias) is null)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.Invalido);
                }

                var org = request.Organization.OrganizationId;
                if (await clientes.SituacaoAsync(org, clienteId, ct) == SituacaoParaVinculo.NaoEncontrado)
                {
                    return new ResultadoDeFiado(ResultadoDoFiado.ClienteNaoEncontrado);
                }

                await store.CriarContaSeFaltarAsync(org, clienteId, ct);
                var antes = await store.TravarContaAsync(org, clienteId, ct) ?? throw new InvalidOperationException("A conta de fiado acabou de ser criada.");
                var depois = antes.ComPrazo(prazoDias)!;
                if (depois != antes)
                {
                    await store.SalvarContaAsync(org, depois, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FiadoAuditActions.DefinirPrazo,
                            ObjectType = "cliente",
                            ObjectId = clienteId.ToString("D"),
                            Before = new JsonObject { ["prazoDias"] = antes.PrazoDias },
                            After = new JsonObject { ["prazoDias"] = depois.PrazoDias },
                        },
                        ct);
                }

                return new ResultadoDeFiado(ResultadoDoFiado.Ok, await LerAsync(org, depois, ct));
            },
            cancellationToken);
    }

    /// <summary>
    /// Settles part or all of a debt: from one cent up to what is owed, by any active method other than credit and voucher. The money belongs to the operator's open shift (when the unit requires one),
    /// cash entering its drawer. The customer's state does not matter: a debt can always be paid. A settlement is written once and is not undone here.
    /// </summary>
    public async Task<ResultadoDeFiado> ReceberAsync(IRequestContext request, Guid clienteId, PedidoDeQuitacao pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        try
        {
            return await unitOfWork.ExecuteAsync(request, ct => ReceberDentroAsync(request, clienteId, pedido, ct), cancellationToken);
        }
        catch (TurnoEncerradoException)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.CaixaFechado);
        }
        catch (IdDeRecebimentoEmUsoException)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.IdEmUso);
        }
    }

    private async Task<ResultadoDeFiado> ReceberDentroAsync(IRequestContext request, Guid clienteId, PedidoDeQuitacao pedido, CancellationToken ct)
    {
        if (pedido.RecebimentoId == Guid.Empty || !RegrasDeCredito.ValorValido(pedido.ValorCentavos))
        {
            return new ResultadoDeFiado(ResultadoDoFiado.Invalido);
        }

        var org = request.Organization;

        // The lock comes first, in its own statement: a concurrent repeat of this settlement waits here and then sees the row it wrote.
        var conta = await store.TravarContaAsync(org.OrganizationId, clienteId, ct);
        if (await store.AcharLancamentoAsync(org.OrganizationId, pedido.RecebimentoId, ct) is { } existente)
        {
            return existente.ClienteId == clienteId && existente.Tipo == LancamentoDeFiado.Recebimento && existente.MetodoId == pedido.MetodoId && existente.ValorCentavos == -pedido.ValorCentavos
                ? new ResultadoDeFiado(ResultadoDoFiado.Repetido, await LerAsync(org.OrganizationId, conta!, ct), LancamentoDeFiadoLido.De(existente))
                : new ResultadoDeFiado(ResultadoDoFiado.IdEmUso);
        }

        if (await clientes.SituacaoAsync(org.OrganizationId, clienteId, ct) == SituacaoParaVinculo.NaoEncontrado)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.ClienteNaoEncontrado);
        }

        await metodos.GarantirDeFabricaAsync(org.OrganizationId, clock.UtcNow, ct);
        if (await metodos.AcharAsync(org.OrganizationId, pedido.MetodoId, ct) is not { } metodo)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.Invalido);
        }

        if (!metodo.Ativo)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.MetodoInativo);
        }

        if (metodo.Chave is RegrasDeCredito.Fiado or RegrasDeCredito.Voucher)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.MetodoInvalido);
        }

        var contexto = await pagamentos.PrepararAsync(request, ct);
        if (contexto.CaixaExigido && contexto.TurnoId is null)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.CaixaFechado);
        }

        if (conta?.Abater(pedido.ValorCentavos) is not { } depois)
        {
            return new ResultadoDeFiado(ResultadoDoFiado.ExcedeDivida);
        }

        await store.SalvarContaAsync(org.OrganizationId, depois, ct);
        var dinheiro = metodo.Tipo == TipoDeMetodo.Dinheiro ? pedido.ValorCentavos : 0;
        if (contexto.TurnoId is { } turno && !await caixa.RegistrarRecebimentoEmDinheiroAsync(org.OrganizationId, turno, dinheiro, ct))
        {
            throw new TurnoEncerradoException();
        }

        var lancamento = new LancamentoDeFiado(pedido.RecebimentoId, org.UnitId, clienteId, LancamentoDeFiado.Recebimento, -pedido.ValorCentavos, depois.DividaCentavos, null, null, null, contexto.TurnoId, metodo.Id, metodo.Nome, request.UserId, RegrasDoInstante.Microssegundos(clock.UtcNow));
        if (!await store.InserirLancamentoAsync(org.OrganizationId, lancamento, ct))
        {
            throw new IdDeRecebimentoEmUsoException();
        }

        var registro = new JsonObject
        {
            ["recebimentoId"] = lancamento.Id.ToString("D"),
            ["valorCentavos"] = pedido.ValorCentavos,
            ["metodo"] = RegrasDeMetodo.ChaveDoPagamento(metodo.Chave),
            ["metodoNome"] = metodo.Nome,
            ["turnoId"] = contexto.TurnoId?.ToString("D"),
            ["dividaAposCentavos"] = depois.DividaCentavos,
        };
        await audit.RecordAsync(request, new AuditEntry { Action = FiadoAuditActions.Receber, ObjectType = "cliente", ObjectId = clienteId.ToString("D"), After = registro }, ct);
        await eventos.PublicarAsync(org, new FiadoQuitado(EntityId.New().Value, lancamento.Id, clienteId, org.UnitId, contexto.TurnoId, metodo.Id, metodo.Nome, metodo.Tipo == TipoDeMetodo.Dinheiro, pedido.ValorCentavos), ct);
        return new ResultadoDeFiado(ResultadoDoFiado.Ok, await LerAsync(org.OrganizationId, depois, ct), LancamentoDeFiadoLido.De(lancamento));
    }

    private async Task<ContaDeFiadoLida> LerAsync(Guid organizationId, ContaDeFiado conta, CancellationToken ct) =>
        new(conta.ClienteId, conta.LimiteCentavos, conta.DividaCentavos, conta.DisponivelCentavos, [.. (await store.ListarLancamentosAsync(organizationId, conta.ClienteId, LimiteDoExtrato, ct)).Select(LancamentoDeFiadoLido.De)], conta.PrazoDias);
}
