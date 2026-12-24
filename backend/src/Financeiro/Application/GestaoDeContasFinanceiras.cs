using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// Financial accounts and their ledger (F4-0299, ADR-029). Who may call is the route's job, EXCEPT a transfer: the limited permission <c>conta-financeira:transferir</c> is asked of the engine here with the amount the server
/// measured, after both accounts are locked (in id order, so crossed transfers take turns instead of deadlocking) and inside the unit of work that reserves the daily cap. Each change and its audit record are ONE unit of work.
/// The caller sees the accounts of the active unit and of the whole organization, nothing else.
/// </summary>
public sealed class GestaoDeContasFinanceiras(IUnitOfWork unitOfWork, IContaFinanceiraStore store, ICategoriaDeDespesaStore categorias, IDecisaoDeTransferencia decisao, IAuditLog audit, IClock clock)
{
    private const int DiasDoExtratoPadrao = 30;

    private const int DiasDoExtratoMaximo = 366;

    public Task<IReadOnlyList<ContaFinanceira>> ListarAsync(IRequestContext request, bool incluirInativas = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync(request, ct => store.ListarAsync(org.OrganizationId, org.UnitId, incluirInativas, ct), cancellationToken);
    }

    public Task<RespostaDoExtrato> ExtratoAsync(IRequestContext request, Guid id, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        var fim = ate ?? hoje;
        var inicio = de ?? fim.AddDays(-DiasDoExtratoPadrao);
        if (inicio > fim || fim.DayNumber - inicio.DayNumber > DiasDoExtratoMaximo)
        {
            return Task.FromResult(new RespostaDoExtrato(ResultadoDaContaFinanceira.Invalido));
        }

        var org = request.Organization;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await VisivelAsync(request, id, ct) is not { } conta)
                {
                    return new RespostaDoExtrato(ResultadoDaContaFinanceira.NaoEncontrada);
                }

                var antes = await store.SaldoAntesDeAsync(org.OrganizationId, id, inicio, ct);
                var linhas = RegrasDeContaFinanceira.Extrato(antes, await store.ExtratoAsync(org.OrganizationId, id, inicio, fim, ct));
                return new RespostaDoExtrato(ResultadoDaContaFinanceira.Ok, new ExtratoDaConta(conta, inicio, fim, antes, linhas));
            },
            cancellationToken);
    }

    public async Task<RespostaDaContaFinanceira> CriarAsync(IRequestContext request, NovaContaFinanceira nova, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nova);
        var org = request.Organization;
        var agora = clock.UtcNow;
        var hoje = RegrasDeContaAPagar.Hoje(agora);
        var em = nova.SaldoInicialEm ?? hoje;
        if (RegrasDeContaFinanceira.Nome(nova.Nome) is not { } nome
            || !RegrasDeContaFinanceira.TipoValido(nova.Tipo)
            || !RegrasDeContaFinanceira.SaldoInicialValido(nova.SaldoInicialCentavos)
            || em > hoje
            || (!nova.DaOrganizacao && org.UnitId == Guid.Empty))
        {
            return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.Invalido);
        }

        var conta = new ContaFinanceira(EntityId.New().Value, nova.DaOrganizacao ? null : org.UnitId, nova.Tipo!, nome, true, nova.SaldoInicialCentavos, em, nova.SaldoInicialCentavos);
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.InserirAsync(org.OrganizationId, conta, request.UserId, agora, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FinanceiroAuditActions.CriarContaFinanceira,
                            ObjectType = "conta-financeira",
                            ObjectId = conta.Id.ToString("D"),
                            After = new JsonObject
                            {
                                ["nome"] = conta.Nome,
                                ["tipo"] = conta.Tipo,
                                ["daOrganizacao"] = conta.UnidadeId is null,
                                ["saldoInicialCentavos"] = conta.SaldoInicialCentavos,
                                ["saldoInicialEm"] = em.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                            },
                        },
                        ct);
                    return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.Ok, conta);
                },
                cancellationToken);
        }
        catch (NomeRepetidoException)
        {
            return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.NomeEmUso);
        }
    }

    /// <summary>Renames and/or deactivates (or reactivates) an account. The history stays: nothing is deleted.</summary>
    public async Task<RespostaDaContaFinanceira> AtualizarAsync(IRequestContext request, Guid id, string? nome, bool? ativa, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((nome is null && ativa is null) || (nome is not null && RegrasDeContaFinanceira.Nome(nome) is null))
        {
            return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.Invalido);
        }

        var org = request.Organization;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    if (await VisivelAsync(request, id, ct) is null || await store.TravarUmaAsync(org.OrganizationId, id, ct) is not { } antes)
                    {
                        return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.NaoEncontrada);
                    }

                    var novoNome = nome is null ? antes.Nome : RegrasDeContaFinanceira.Nome(nome)!;
                    var novaAtiva = ativa ?? antes.Ativa;
                    await store.AtualizarAsync(org.OrganizationId, id, novoNome, novaAtiva, clock.UtcNow, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FinanceiroAuditActions.AlterarContaFinanceira,
                            ObjectType = "conta-financeira",
                            ObjectId = id.ToString("D"),
                            Before = new JsonObject { ["nome"] = antes.Nome, ["ativa"] = antes.Ativa },
                            After = new JsonObject { ["nome"] = novoNome, ["ativa"] = novaAtiva },
                        },
                        ct);
                    return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.Ok, antes with { Nome = novoNome, Ativa = novaAtiva });
                },
                cancellationToken);
        }
        catch (NomeRepetidoException)
        {
            return new RespostaDaContaFinanceira(ResultadoDaContaFinanceira.NomeEmUso);
        }
    }

    /// <summary>A free entry or exit with category and reason (bank fee, yield, adjustment).</summary>
    public Task<RespostaDoLancamento> LancarAsync(IRequestContext request, Guid id, string? sentido, long valorCentavos, Guid categoriaId, string? motivo, DateOnly? caixaEm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var agora = clock.UtcNow;
        var hoje = RegrasDeContaAPagar.Hoje(agora);
        var data = caixaEm ?? hoje;
        if (sentido is not (RegrasDeContaFinanceira.Entrada or RegrasDeContaFinanceira.Saida)
            || !RegrasDeContaFinanceira.ValorValido(valorCentavos)
            || RegrasDeContaFinanceira.Motivo(motivo) is not { } texto
            || data > hoje
            || org.UnitId == Guid.Empty)
        {
            return Task.FromResult(new RespostaDoLancamento(ResultadoDaContaFinanceira.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await VisivelAsync(request, id, ct) is null || await store.TravarUmaAsync(org.OrganizationId, id, ct) is not { } conta)
                {
                    return new RespostaDoLancamento(ResultadoDaContaFinanceira.NaoEncontrada);
                }

                if (!conta.Ativa)
                {
                    return new RespostaDoLancamento(ResultadoDaContaFinanceira.Inativa);
                }

                if (await categorias.AcharAsync(org.OrganizationId, categoriaId, ct) is not { Ativo: true })
                {
                    return new RespostaDoLancamento(ResultadoDaContaFinanceira.Invalido);
                }

                var unidade = conta.UnidadeId ?? org.UnitId;
                var lancamentoId = EntityId.New().Value;
                var valor = sentido == RegrasDeContaFinanceira.Entrada ? valorCentavos : -valorCentavos;
                var lancamento = new LancamentoFinanceiro(lancamentoId, id, valor, data, data, categoriaId, unidade, RegrasDeContaFinanceira.OrigemAvulso, null, null, $"avulso:{lancamentoId:N}", texto, request.UserId, agora);
                await store.LancarAsync(org.OrganizationId, lancamento, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.LancarNaConta,
                        ObjectType = "conta-financeira",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["saldoCentavos"] = conta.SaldoCentavos },
                        After = new JsonObject { ["lancamentoId"] = lancamentoId.ToString("D"), ["valorCentavos"] = valor, ["categoriaId"] = categoriaId.ToString("D"), ["motivo"] = texto, ["saldoCentavos"] = conta.SaldoCentavos + valor },
                    },
                    ct);
                return new RespostaDoLancamento(ResultadoDaContaFinanceira.Ok, conta with { SaldoCentavos = conta.SaldoCentavos + valor }, lancamento);
            },
            cancellationToken);
    }

    /// <summary>
    /// Moves money from one account to another as a pair of postings with the same group id. Lock order: the two accounts by id, then the cap of the limit, then the audit. A refusal of the engine rolls back the reservation of the
    /// cap with everything else (403, audited on its own transaction).
    /// </summary>
    public async Task<RespostaDaTransferencia> TransferirAsync(IRequestContext request, Guid origemId, Guid destinoId, long valorCentavos, string? motivo, DateOnly? data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        var agora = clock.UtcNow;
        var hoje = RegrasDeContaAPagar.Hoje(agora);
        var dia = data ?? hoje;
        if (origemId == destinoId || !RegrasDeContaFinanceira.ValorValido(valorCentavos) || RegrasDeContaFinanceira.Motivo(motivo) is not { } texto || dia > hoje || org.UnitId == Guid.Empty)
        {
            return new RespostaDaTransferencia(ResultadoDaContaFinanceira.Invalido);
        }

        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    if (await VisivelAsync(request, origemId, ct) is null || await VisivelAsync(request, destinoId, ct) is null)
                    {
                        return new RespostaDaTransferencia(ResultadoDaContaFinanceira.NaoEncontrada);
                    }

                    var travadas = await store.TravarAsync(org.OrganizationId, [origemId, destinoId], ct);
                    if (travadas.FirstOrDefault(c => c.Id == origemId) is not { } origem || travadas.FirstOrDefault(c => c.Id == destinoId) is not { } destino)
                    {
                        return new RespostaDaTransferencia(ResultadoDaContaFinanceira.NaoEncontrada);
                    }

                    if (!origem.Ativa || !destino.Ativa)
                    {
                        return new RespostaDaTransferencia(ResultadoDaContaFinanceira.Inativa);
                    }

                    if (!await decisao.PodeAsync(request, valorCentavos, ct))
                    {
                        throw new PagamentoNegadoException();
                    }

                    var grupo = EntityId.New().Value;
                    var saida = new LancamentoFinanceiro(EntityId.New().Value, origemId, -valorCentavos, dia, dia, null, origem.UnidadeId ?? org.UnitId, RegrasDeContaFinanceira.OrigemTransferencia, destinoId, grupo, $"transferencia:{grupo:N}:saida", texto, request.UserId, agora);
                    var entrada = new LancamentoFinanceiro(EntityId.New().Value, destinoId, valorCentavos, dia, dia, null, destino.UnidadeId ?? org.UnitId, RegrasDeContaFinanceira.OrigemTransferencia, origemId, grupo, $"transferencia:{grupo:N}:entrada", texto, request.UserId, agora);
                    await store.LancarAsync(org.OrganizationId, saida, ct);
                    await store.LancarAsync(org.OrganizationId, entrada, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FinanceiroAuditActions.TransferirEntreContas,
                            ObjectType = "conta-financeira",
                            ObjectId = origemId.ToString("D"),
                            Before = new JsonObject { ["origemSaldoCentavos"] = origem.SaldoCentavos, ["destinoSaldoCentavos"] = destino.SaldoCentavos },
                            After = new JsonObject
                            {
                                ["grupoId"] = grupo.ToString("D"),
                                ["destinoId"] = destinoId.ToString("D"),
                                ["valorCentavos"] = valorCentavos,
                                ["motivo"] = texto,
                                ["origemSaldoCentavos"] = origem.SaldoCentavos - valorCentavos,
                                ["destinoSaldoCentavos"] = destino.SaldoCentavos + valorCentavos,
                            },
                        },
                        ct);
                    return new RespostaDaTransferencia(ResultadoDaContaFinanceira.Ok, grupo, origem with { SaldoCentavos = origem.SaldoCentavos - valorCentavos }, destino with { SaldoCentavos = destino.SaldoCentavos + valorCentavos });
                },
                cancellationToken);
        }
        catch (PagamentoNegadoException)
        {
            await audit.RecordDetachedAsync(
                request,
                new AuditEntry { Action = PlatformAuditActions.AcessoNegar, Result = AuditResult.Negado, ObjectType = "conta-financeira", ObjectId = origemId.ToString("D"), After = new JsonObject { ["permissao"] = FinanceiroPermissions.TransferirEntreContas } },
                cancellationToken);
            return new RespostaDaTransferencia(ResultadoDaContaFinanceira.Negado);
        }
    }

    /// <summary>The account when it is of the active unit or of the whole organization; null otherwise (another unit's account answers like an unknown id).</summary>
    private async Task<ContaFinanceira?> VisivelAsync(IRequestContext request, Guid id, CancellationToken cancellationToken)
    {
        var org = request.Organization;
        return await store.AcharAsync(org.OrganizationId, id, cancellationToken) is { } conta && (conta.UnidadeId is null || conta.UnidadeId == org.UnitId) ? conta : null;
    }
}
