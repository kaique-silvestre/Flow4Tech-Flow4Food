using System.Text.Json.Nodes;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Application;

namespace Flow4Tech.Comandas.Application;

public enum ResultadoDaEdicao
{
    Ok,

    Invalido,

    /// <summary>No comanda of the unit with this id that the caller may see.</summary>
    ComandaNaoEncontrada,

    ComandaNaoAberta,

    ItemNaoEncontrado,

    ItemJaCancelado,

    /// <summary>The write carried a version other than the current one (the caller learns the current one).</summary>
    VersaoDesatualizada,

    /// <summary>Taking this away would put the bill below what was already received.</summary>
    ValorJaRecebido,

    /// <summary>The chosen waiter is not an active account of the unit (or is the one who already holds the comanda).</summary>
    GarcomInvalido,

    /// <summary>A comanda with a payment is not cancelled until the money is refunded (a refund before, or together with the cancellation).</summary>
    ComPagamentos,

    /// <summary>The refund that goes with the cancellation needs an open shift and there is none.</summary>
    SemTurnoAberto,

    /// <summary>The refund that goes with the cancellation is cash and the drawer holds less than it.</summary>
    CaixaSemDinheiro,

    /// <summary>The refund that goes with the cancellation is of a credit sale the customer already settled.</summary>
    DividaMenorQueEstorno,

    /// <summary>The customer to link is not one of the organization (or the caller sent no usable id).</summary>
    ClienteNaoEncontrado,

    /// <summary>The customer is anonymized or revoked the consent: it is not linked to anything new.</summary>
    ClienteIndisponivel,

    /// <summary>Blocking is on and the stock does not cover the larger quantity.</summary>
    SemEstoque,

    /// <summary>The engine refused the refund (not held, or beyond the limit). Answered as 403 with a typed body.</summary>
    Negado,
}

/// <summary><c>Comanda</c> is the comanda after the write (with its new version); <c>Item</c> is set by an item edit; <c>VersaoAtual</c> is set on a stale version.</summary>
public sealed record ResultadoDaEdicaoDaComanda(ResultadoDaEdicao Resultado, Comanda? Comanda = null, ItemDaComanda? Item = null, int? VersaoAtual = null, int ItensCancelados = 0, IReadOnlyList<string>? SemEstoque = null);

/// <summary>
/// Everything a waiter or manager changes on an open comanda without receiving money: an item's quantity or note, the name, the responsible waiter, the head count and the general note, and cancelling
/// the whole comanda while it has no payment (or together with the refund of what was paid). The route has already asked the engine for the permission of the action. Every write is ONE unit of work: the version check, the change, the audit record
/// and the outbox event commit or roll back together, and a stale version changes nothing. Closing is a write of the same row against the same version, so a launch racing a close (or a cancel) loses the
/// version check: nothing is ever launched into a comanda that is closing. A waiter reaches only comandas they opened unless they hold <c>comanda:ver-comandas-de-outros</c>.
/// </summary>
public sealed class GestaoDaEdicaoDaComanda(
    IUnitOfWork unitOfWork,
    IComandasStore comandas,
    IRodadasStore rodadas,
    IDescontosStore descontos,
    IGarconsDaUnidade garcons,
    IAuditLog audit,
    IEventosDeComandas eventos,
    IPermissaoDaComanda permissoes,
    GestaoDePagamentos pagamentos,
    IConsultaDeVinculo vinculo,
    EstoqueDaComanda estoque,
    IClock clock)
{
    /// <summary>Changes the quantity (1 or more; to remove an item cancel it) and the note of a launched item. The frozen price and options never change.</summary>
    public async Task<ResultadoDaEdicaoDaComanda> AlterarItemAsync(IRequestContext request, Guid comandaId, Guid itemId, int versao, int quantidade, string? observacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return await AlterarItemNaUnidadeAsync(request, comandaId, itemId, versao, quantidade, observacao, cancellationToken);
        }
        catch (SemEstoqueException recusa)
        {
            return recusa.Itens.Count == 0
                ? new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Invalido)
                : new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.SemEstoque, SemEstoque: recusa.Itens);
        }
    }

    private Task<ResultadoDaEdicaoDaComanda> AlterarItemNaUnidadeAsync(IRequestContext request, Guid comandaId, Guid itemId, int versao, int quantidade, string? observacao, CancellationToken cancellationToken)
    {
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (versao < 1 || !RegrasDeRodada.QuantidadeValida(quantidade) || !RegrasDeRodada.TentarObservacao(observacao, out var nota))
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Invalido);
                }

                var org = request.Organization;
                var comanda = await AcharVisivelAsync(request, comandaId, ct);
                if (comanda is null)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoEncontrada);
                }

                var item = await rodadas.AcharItemAsync(org.OrganizationId, itemId, ct);
                if (item is null || item.ComandaId != comandaId)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ItemNaoEncontrado);
                }

                if (item.Estado == EstadoDoItem.Cancelado)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ItemJaCancelado);
                }

                if (comanda.Estado != EstadoDaComanda.Aberta)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoAberta);
                }

                var novo = item with { Quantidade = quantidade, Observacao = nota };
                if (quantidade < item.Quantidade && await DeixariaAbaixoDoRecebidoAsync(request, comanda, item, novo, ct))
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ValorJaRecebido);
                }

                if (!await comandas.AvancarVersaoAsync(org.OrganizationId, comandaId, versao, ct))
                {
                    return await FalhaDeVersaoAsync(org, comandaId, ct);
                }

                if (!await rodadas.AlterarItemAsync(org.OrganizationId, itemId, quantidade, nota, ct))
                {
                    throw new InvalidOperationException("O item mudou durante a alteracao.");
                }

                await estoque.AjustarAsync(request, item, quantidade, ct);

                var antes = new JsonObject { ["produto"] = item.ProdutoNome, ["quantidade"] = item.Quantidade, ["observacao"] = item.Observacao };
                var depois = new JsonObject { ["comandaNumero"] = comanda.Numero, ["produto"] = item.ProdutoNome, ["quantidade"] = quantidade, ["observacao"] = nota, ["versao"] = versao + 1 };
                await audit.RecordAsync(request, new AuditEntry { Action = ComandasAuditActions.AlterarItem, ObjectType = "item-comanda", ObjectId = itemId.ToString("D"), Before = antes, After = depois }, ct);
                await eventos.PublicarAsync(org, new ItemAlterado(EntityId.New().Value, comandaId, itemId, comanda.UnidadeId, item.Quantidade, quantidade, request.UserId), ct);
                return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Ok, comanda with { Versao = versao + 1 }, novo);
            },
            cancellationToken);
    }

    public Task<ResultadoDaEdicaoDaComanda> RenomearAsync(IRequestContext request, Guid comandaId, int versao, string? identificacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var nome = RegrasDeComanda.Identificacao(identificacao);
        return EditarAsync(
            request,
            comandaId,
            versao,
            nome is null,
            (comanda, ct) => comandas.RenomearAsync(request.Organization.OrganizationId, comandaId, nome!, ct),
            comanda => (comanda with { Identificacao = nome! }, ComandasAuditActions.RenomearComanda, new JsonObject { ["identificacao"] = comanda.Identificacao }, new JsonObject { ["identificacao"] = nome }),
            cancellationToken);
    }

    public Task<ResultadoDaEdicaoDaComanda> TrocarGarcomAsync(IRequestContext request, Guid comandaId, int versao, Guid garcomId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return EditarAsync(
            request,
            comandaId,
            versao,
            garcomId == Guid.Empty,
            (comanda, ct) => comandas.TrocarGarcomAsync(request.Organization.OrganizationId, comandaId, garcomId, ct),
            comanda => (comanda with { GarcomId = garcomId }, ComandasAuditActions.TrocarGarcom, new JsonObject { ["garcomId"] = comanda.GarcomId.ToString("D") }, new JsonObject { ["garcomId"] = garcomId.ToString("D") }),
            cancellationToken,
            async (comanda, ct) => comanda.GarcomId != garcomId && await garcons.PodeAtenderAsync(request.Organization.OrganizationId, comanda.UnidadeId, garcomId, ct));
    }

    /// <summary>
    /// Links the comanda to a customer of the organization, or unlinks it (<paramref name="clienteId"/> null). Same shape as the small edits: version check, write, audit (ids only, no personal data).
    /// A customer that does not exist for the organization is "not found" (another organization's customer looks the same); an anonymized one or one that revoked the consent is refused.
    /// </summary>
    public Task<ResultadoDaEdicaoDaComanda> VincularClienteAsync(IRequestContext request, Guid comandaId, int versao, Guid? clienteId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (versao < 1 || clienteId == Guid.Empty)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Invalido);
                }

                var org = request.Organization;
                var comanda = await AcharVisivelAsync(request, comandaId, ct);
                if (comanda is null)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoEncontrada);
                }

                if (comanda.Estado != EstadoDaComanda.Aberta)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoAberta);
                }

                if (clienteId is { } id)
                {
                    var situacao = await vinculo.SituacaoAsync(org.OrganizationId, id, ct);
                    if (situacao != SituacaoParaVinculo.Disponivel)
                    {
                        return new ResultadoDaEdicaoDaComanda(situacao == SituacaoParaVinculo.NaoEncontrado ? ResultadoDaEdicao.ClienteNaoEncontrado : ResultadoDaEdicao.ClienteIndisponivel);
                    }
                }

                if (!await comandas.AvancarVersaoAsync(org.OrganizationId, comandaId, versao, ct))
                {
                    return await FalhaDeVersaoAsync(org, comandaId, ct);
                }

                if (!await comandas.VincularClienteAsync(org.OrganizationId, comandaId, clienteId, ct))
                {
                    throw new InvalidOperationException("A comanda mudou durante o vinculo do cliente.");
                }

                var antes = new JsonObject { ["clienteId"] = comanda.ClienteId?.ToString("D"), ["versao"] = versao };
                var depois = new JsonObject { ["comandaNumero"] = comanda.Numero, ["clienteId"] = clienteId?.ToString("D"), ["versao"] = versao + 1 };
                await audit.RecordAsync(request, new AuditEntry { Action = ComandasAuditActions.VincularCliente, ObjectType = "comanda", ObjectId = comandaId.ToString("D"), Before = antes, After = depois }, ct);
                return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Ok, comanda with { ClienteId = clienteId, Versao = versao + 1 });
            },
            cancellationToken);
    }

    /// <summary>Replaces the head count and the general note together (null clears each); the screen sends both.</summary>
    public Task<ResultadoDaEdicaoDaComanda> AlterarDadosAsync(IRequestContext request, Guid comandaId, int versao, int? pessoas, string? observacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notaValida = RegrasDeComanda.TentarObservacao(observacao, out var nota);
        return EditarAsync(
            request,
            comandaId,
            versao,
            !notaValida || !RegrasDeComanda.PessoasValidas(pessoas),
            (comanda, ct) => comandas.AtualizarDadosAsync(request.Organization.OrganizationId, comandaId, pessoas, nota, ct),
            comanda => (comanda with { Pessoas = pessoas, Observacao = nota }, ComandasAuditActions.AlterarDados, new JsonObject { ["pessoas"] = comanda.Pessoas, ["observacao"] = comanda.Observacao }, new JsonObject { ["pessoas"] = pessoas, ["observacao"] = nota }),
            cancellationToken);
    }

    /// <summary>
    /// Cancels an open comanda: every item still launched is cancelled with the same reason and the comanda leaves the open state. The reason is one of the standard list ('outro' carries free text).
    /// A comanda with money still received answers <see cref="ResultadoDaEdicao.ComPagamentos"/> unless <paramref name="motivoDoEstorno"/> comes with it: then every payment is refunded in the SAME unit of
    /// work (refund, audit, cancellation commit or roll back together), the engine is asked once for the total (<c>pagamento:estornar</c>) and a refusal is 403 with nothing written.
    /// </summary>
    public async Task<ResultadoDaEdicaoDaComanda> CancelarAsync(IRequestContext request, Guid comandaId, int versao, string? motivo, string? texto, string? motivoDoEstorno = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    var palavra = RegrasDeRodada.MotivoDeItem(motivo, texto);
                    if (palavra is null || versao < 1)
                    {
                        return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Invalido);
                    }

                    var org = request.Organization;
                    var comanda = await AcharVisivelAsync(request, comandaId, ct);
                    if (comanda is null)
                    {
                        return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoEncontrada);
                    }

                    if (comanda.Estado != EstadoDaComanda.Aberta)
                    {
                        return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoAberta);
                    }

                    // A payment changes the comanda version, so a payment that committed after the caller last saw the comanda also fails the version check below. What counts is what is still paid (refunds taken off).
                    var comPagamento = await pagamentos.SomaAplicadaAsync(request, comandaId, ct) > 0;
                    if (comPagamento && motivoDoEstorno is null)
                    {
                        return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComPagamentos);
                    }

                    if (!await comandas.AvancarVersaoAsync(org.OrganizationId, comandaId, versao, ct))
                    {
                        return await FalhaDeVersaoAsync(org, comandaId, ct);
                    }

                    // Before the refund: the stock balances are locked ahead of its audit records.
                    var vivos = (await rodadas.ListarItensAsync(org.OrganizationId, comandaId, ct)).Where(i => i.Estado == EstadoDoItem.Lancado).ToList();
                    await estoque.LiberarAsync(request, vivos, ct);

                    var estornado = 0L;
                    if (comPagamento)
                    {
                        // After the row lock, like the discount: a refusal or a failure throws so the version bump and any daily cap the engine reserved roll back with the refund.
                        var estorno = await pagamentos.EstornarComandaAsync(request, comandaId, motivoDoEstorno, ct);
                        if (estorno.Resultado != ResultadoDoEstorno.Ok)
                        {
                            throw new EstornoRecusadoException(estorno.Resultado);
                        }

                        estornado = -estorno.Estornos.Sum(e => e.ValorCentavos);
                    }

                    var quando = RegrasDeRodada.Microssegundos(clock.UtcNow);
                    var itens = await rodadas.CancelarItensVivosAsync(org.OrganizationId, comandaId, palavra, request.UserId, quando, ct);
                    if (!await comandas.CancelarAsync(org.OrganizationId, comandaId, palavra, request.UserId, quando, ct))
                    {
                        throw new InvalidOperationException("A comanda mudou durante o cancelamento.");
                    }

                    var depois = new JsonObject { ["comandaNumero"] = comanda.Numero, ["motivo"] = palavra, ["itensCancelados"] = itens, ["estornadoCentavos"] = estornado, ["versao"] = versao + 1 };
                    await audit.RecordAsync(request, new AuditEntry { Action = ComandasAuditActions.CancelarComanda, ObjectType = "comanda", ObjectId = comandaId.ToString("D"), After = depois }, ct);
                    await eventos.PublicarAsync(org, new ComandaCancelada(EntityId.New().Value, comandaId, comanda.UnidadeId, comanda.Numero, palavra, itens, request.UserId), ct);
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Ok, comanda with { Estado = EstadoDaComanda.Cancelada, FechadaEm = quando, MotivoCancelamento = palavra, Versao = versao + 1 }, ItensCancelados: itens);
                },
                cancellationToken);
        }
        catch (DecisaoDeEstornoNegadaException)
        {
            await pagamentos.RegistrarNegacaoAsync(request, "comanda", comandaId, cancellationToken);
            return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Negado);
        }
        catch (EstornoRecusadoException recusa)
        {
            return new ResultadoDaEdicaoDaComanda(recusa.Resultado switch
            {
                ResultadoDoEstorno.CaixaSemDinheiro => ResultadoDaEdicao.CaixaSemDinheiro,
                ResultadoDoEstorno.DividaMenorQueEstorno => ResultadoDaEdicao.DividaMenorQueEstorno,
                ResultadoDoEstorno.SemTurnoAberto or ResultadoDoEstorno.TurnoEncerrado => ResultadoDaEdicao.SemTurnoAberto,
                _ => ResultadoDaEdicao.Invalido,
            });
        }
    }

    /// <summary>The shared shape of the small edits: validate, find, open, optional extra check, version bump, write, audit.</summary>
    private Task<ResultadoDaEdicaoDaComanda> EditarAsync(
        IRequestContext request,
        Guid comandaId,
        int versao,
        bool entradaInvalida,
        Func<Comanda, CancellationToken, Task<bool>> escrever,
        Func<Comanda, (Comanda Depois, string Acao, JsonObject Antes, JsonObject Apos)> descrever,
        CancellationToken cancellationToken,
        Func<Comanda, CancellationToken, Task<bool>>? permitido = null)
    {
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (entradaInvalida || versao < 1)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Invalido);
                }

                var org = request.Organization;
                var comanda = await AcharVisivelAsync(request, comandaId, ct);
                if (comanda is null)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoEncontrada);
                }

                if (comanda.Estado != EstadoDaComanda.Aberta)
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoAberta);
                }

                if (permitido is not null && !await permitido(comanda, ct))
                {
                    return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.GarcomInvalido);
                }

                if (!await comandas.AvancarVersaoAsync(org.OrganizationId, comandaId, versao, ct))
                {
                    return await FalhaDeVersaoAsync(org, comandaId, ct);
                }

                if (!await escrever(comanda, ct))
                {
                    throw new InvalidOperationException("A comanda mudou durante a edicao.");
                }

                var (depois, acao, antes, apos) = descrever(comanda);
                antes["versao"] = versao;
                apos["comandaNumero"] = comanda.Numero;
                apos["versao"] = versao + 1;
                await audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "comanda", ObjectId = comandaId.ToString("D"), Before = antes, After = apos }, ct);
                return new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.Ok, depois with { Versao = versao + 1 });
            },
            cancellationToken);
    }

    /// <summary>True when the edited item would leave the bill below what the payments already applied.</summary>
    private async Task<bool> DeixariaAbaixoDoRecebidoAsync(IRequestContext request, Comanda comanda, ItemDaComanda antes, ItemDaComanda depois, CancellationToken ct)
    {
        var pago = await pagamentos.SomaAplicadaAsync(request, comanda.Id, ct);
        if (pago == 0)
        {
            return false;
        }

        var itens = (await rodadas.ListarItensAsync(request.Organization.OrganizationId, comanda.Id, ct)).Select(i => i.Id == antes.Id ? depois : i).ToList();
        var dados = await descontos.ListarAsync(request.Organization.OrganizationId, comanda.Id, ct);
        return RegrasDeComanda.Conta(RegrasDeRodada.Consumo(itens), comanda.TaxaServicoPercentual, comanda.TaxaServicoRemovida, pago, RegrasDeDesconto.Calcular(itens, dados).TotalCentavos).SaldoCentavos < 0;
    }

    private async Task<Comanda?> AcharVisivelAsync(IRequestContext request, Guid comandaId, CancellationToken ct)
    {
        var org = request.Organization;
        var comanda = await comandas.AcharAsync(org.OrganizationId, org.UnitId, comandaId, ct);
        if (comanda is null || comanda.GarcomId == request.UserId)
        {
            return comanda;
        }

        return await permissoes.PodeAsync(request, ComandaPermissions.VerComandasDeOutros, ct) ? comanda : null;
    }

    private async Task<ResultadoDaEdicaoDaComanda> FalhaDeVersaoAsync(OrganizationContext org, Guid comandaId, CancellationToken ct)
    {
        var atual = await comandas.AcharAsync(org.OrganizationId, org.UnitId, comandaId, ct);
        return atual is null || atual.Estado != EstadoDaComanda.Aberta
            ? new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.ComandaNaoAberta)
            : new ResultadoDaEdicaoDaComanda(ResultadoDaEdicao.VersaoDesatualizada, VersaoAtual: atual.Versao);
    }
}

/// <summary>The accounts of the active unit a comanda can be handed to (the route asks for <c>comanda:trocar-garcom</c>).</summary>
public sealed class ConsultaDeGarcons(IUnitOfWork unitOfWork, IGarconsDaUnidade garcons)
{
    public Task<IReadOnlyList<GarcomDaUnidade>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => garcons.ListarAsync(request.Organization.OrganizationId, request.Organization.UnitId, ct), cancellationToken);
    }
}

/// <summary>The timeline of a comanda for the caller who may see it, oldest first (the audit trail behind it, with who did it and when). Null when the comanda is not theirs to see.</summary>
public sealed class ConsultaDoHistoricoDaComanda(IUnitOfWork unitOfWork, IComandasStore comandas, IHistoricoDaComanda historico, IPermissaoDaComanda permissoes)
{
    public const int Limite = 500;

    public Task<IReadOnlyList<EventoDoHistorico>?> ListarAsync(IRequestContext request, Guid comandaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<EventoDoHistorico>?>(
            request,
            async ct =>
            {
                var org = request.Organization;
                var comanda = await comandas.AcharAsync(org.OrganizationId, org.UnitId, comandaId, ct);
                if (comanda is null || (comanda.GarcomId != request.UserId && !await permissoes.PodeAsync(request, ComandaPermissions.VerComandasDeOutros, ct)))
                {
                    return null;
                }

                return await historico.ListarAsync(org.OrganizationId, comandaId, Limite, ct);
            },
            cancellationToken);
    }
}
