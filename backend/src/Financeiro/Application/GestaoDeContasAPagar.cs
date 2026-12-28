using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// The bills to pay of the active unit. Who may call is the route's job, EXCEPT paying: the limited permission <c>conta-pagar:pagar</c> is asked of the engine here, with the amount the server computed, after the
/// row of the bill is locked (so two payments of the same balance take turns) and inside the unit of work that reserves the daily cap. Each change and its audit record are ONE unit of work. A payment is never
/// deleted: a mistake is reversed, the reversal stays beside it.
/// </summary>
public sealed partial class GestaoDeContasAPagar(
    IUnitOfWork unitOfWork,
    IContaPagarStore store,
    IContaFinanceiraStore contasFinanceiras,
    ICategoriaDeDespesaStore categorias,
    IDecisaoDePagamento decisao,
    IAuditLog audit,
    IClock clock,
    IAvisos avisos)
{
    public Task<ListaDeContas> ListarAsync(IRequestContext request, FiltroDeContas? filtro = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = Normalizar(filtro ?? new FiltroDeContas());
        var org = request.Organization;
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var contas = await store.ListarAsync(org.OrganizationId, org.UnitId, f, hoje, ct);
                var totais = await store.TotaisAsync(org.OrganizationId, org.UnitId, f, hoje, ct);
                return new ListaDeContas([.. contas.Select(c => Da(c, hoje))], totais);
            },
            cancellationToken);
    }

    public Task<RespostaDaConta> AcharAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await DaUnidadeAsync(request, id, ct) is { } conta
                ? new RespostaDaConta(ResultadoDaConta.Ok, await DetalheAsync(request, conta, ct))
                : new RespostaDaConta(ResultadoDaConta.NaoEncontrado),
            cancellationToken);
    }

    /// <summary>
    /// The situation of bills another module generated and remembers by id (the cost of an event, F4-0362), of any unit of the organization: the caller decides what of it the person may see.
    /// </summary>
    public Task<IReadOnlyList<ContaDaLista>> PorIdsAsync(IRequestContext request, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ids);
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ContaDaLista>>(
            request,
            async ct => ids.Count == 0 ? [] : [.. (await store.PorIdsAsync(request.Organization.OrganizationId, ids, ct)).Select(c => Da(c, hoje))],
            cancellationToken);
    }

    public async Task<RespostaDasContas> CriarAsync(IRequestContext request, NovaContaAPagar nova, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nova);
        var org = request.Organization;
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        if (Montar(request, nova, EntityId.New().Value, clock.UtcNow) is not { } contas)
        {
            return new RespostaDasContas(ResultadoDaConta.Invalido);
        }

        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await categorias.GarantirPadroesAsync(org.OrganizationId, clock.UtcNow, ct);
                if (await categorias.AcharAsync(org.OrganizationId, nova.CategoriaId, ct) is not { Ativo: true, Tipo: PlanoDeContas.Despesa })
                {
                    return new RespostaDasContas(ResultadoDaConta.Invalido);
                }

                await store.InserirAsync(org.OrganizationId, contas, clock.UtcNow, ct);
                foreach (var conta in contas)
                {
                    await audit.RecordAsync(request, new AuditEntry { Action = FinanceiroAuditActions.CriarConta, ObjectType = "conta-pagar", ObjectId = conta.Id.ToString("D"), After = Retrato(conta) }, ct);
                }

                return new RespostaDasContas(ResultadoDaConta.Ok, [.. contas.Select(c => Da(c, hoje))]);
            },
            cancellationToken);
    }

    /// <summary>Changes one bill. Never pays it. Not once it is paid or cancelled, and the amount not once something was paid.</summary>
    public async Task<RespostaDaConta> AlterarAsync(IRequestContext request, Guid id, DadosDaConta dados, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        if (RegrasDeContaAPagar.Descricao(dados.Descricao) is not { } descricao || !RegrasDeContaAPagar.ValorValido(dados.ValorCentavos))
        {
            return new RespostaDaConta(ResultadoDaConta.Invalido);
        }

        var org = request.Organization;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarAsync(org.OrganizationId, id, ct) || await DaUnidadeAsync(request, id, ct) is not { } antes)
                {
                    return new RespostaDaConta(ResultadoDaConta.NaoEncontrado);
                }

                if (antes.Versao != versao)
                {
                    return new RespostaDaConta(ResultadoDaConta.VersaoDesatualizada);
                }

                if (antes.Situacao != ContaAPagar.Aberta)
                {
                    return new RespostaDaConta(ResultadoDaConta.Encerrada);
                }

                if (dados.ValorCentavos != antes.ValorCentavos && antes.PagoCentavos > 0)
                {
                    return new RespostaDaConta(ResultadoDaConta.TemPagamento);
                }

                await categorias.GarantirPadroesAsync(org.OrganizationId, clock.UtcNow, ct);
                if (await categorias.AcharAsync(org.OrganizationId, dados.CategoriaId, ct) is not { Tipo: PlanoDeContas.Despesa } categoria || (!categoria.Ativo && dados.CategoriaId != antes.CategoriaId))
                {
                    return new RespostaDaConta(ResultadoDaConta.Invalido);
                }

                var depois = antes with { Descricao = descricao, CategoriaId = dados.CategoriaId, ValorCentavos = dados.ValorCentavos, VenceEm = dados.VenceEm, Versao = versao + 1 };
                if (!await store.AlterarAsync(org.OrganizationId, depois, versao, clock.UtcNow, ct))
                {
                    return new RespostaDaConta(ResultadoDaConta.VersaoDesatualizada);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry { Action = FinanceiroAuditActions.AlterarConta, ObjectType = "conta-pagar", ObjectId = id.ToString("D"), Before = Retrato(antes), After = Retrato(depois) },
                    ct);
                return new RespostaDaConta(ResultadoDaConta.Ok, await DetalheAsync(request, depois, ct));
            },
            cancellationToken);
    }

    /// <summary>Cancels a bill with a reason. Refused while a payment stands: reverse it first (nothing paid is ever erased).</summary>
    public async Task<RespostaDaConta> CancelarAsync(IRequestContext request, Guid id, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeContaAPagar.Motivo(motivo) is not { } texto)
        {
            return new RespostaDaConta(ResultadoDaConta.Invalido);
        }

        var org = request.Organization;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarAsync(org.OrganizationId, id, ct) || await DaUnidadeAsync(request, id, ct) is not { } antes)
                {
                    return new RespostaDaConta(ResultadoDaConta.NaoEncontrado);
                }

                if (antes.Situacao == ContaAPagar.Cancelada)
                {
                    return new RespostaDaConta(ResultadoDaConta.Encerrada);
                }

                if (antes.PagoCentavos > 0)
                {
                    return new RespostaDaConta(ResultadoDaConta.TemPagamento);
                }

                var agora = clock.UtcNow;
                await store.CancelarAsync(org.OrganizationId, id, new CancelamentoDaConta(texto, request.UserId, agora), ct);
                await avisos.ResolverAsync(org, AvisosDeVencimento.FatoDaConta(id), ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.CancelarConta,
                        ObjectType = "conta-pagar",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["situacao"] = antes.Situacao },
                        After = new JsonObject { ["situacao"] = ContaAPagar.Cancelada, ["motivo"] = texto },
                    },
                    ct);
                return new RespostaDaConta(ResultadoDaConta.Ok, await DetalheAsync(request, (await store.AcharAsync(org.OrganizationId, id, ct))!, ct));
            },
            cancellationToken);
    }

    private static FiltroDeContas Normalizar(FiltroDeContas f) =>
        f with { Limite = Math.Clamp(f.Limite, 1, FiltroDeContas.LimiteMaximo) };

    private static ContaDaLista Da(ContaAPagar conta, DateOnly hoje) => new(conta, RegrasDeContaAPagar.SituacaoExibida(conta.Situacao, conta.VenceEm, hoje));

    private async Task<ContaAPagar?> DaUnidadeAsync(IRequestContext request, Guid id, CancellationToken ct) =>
        await store.AcharAsync(request.Organization.OrganizationId, id, ct) is { } conta && conta.UnidadeId == request.Organization.UnitId ? conta : null;

    private async Task<DetalheDaConta> DetalheAsync(IRequestContext request, ContaAPagar conta, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        return new DetalheDaConta(Da(conta, RegrasDeContaAPagar.Hoje(clock.UtcNow)), await store.PagamentosAsync(org, conta.Id, ct), await store.AnexosAsync(org, conta.Id, ct));
    }

    /// <summary>The rows of a new bill (one per installment or month), or null when the request is not valid.</summary>
    private static List<ContaAPagar>? Montar(IRequestContext request, NovaContaAPagar nova, Guid grupo, DateTimeOffset agora)
    {
        if (RegrasDeContaAPagar.Descricao(nova.Descricao) is not { } descricao || nova.Parcelas is not null && nova.RepetirMensalmente is not null)
        {
            return null;
        }

        var parcelado = nova.Parcelas is not null;
        var repetido = nova.RepetirMensalmente is not null;
        var quantidade = nova.Parcelas ?? nova.RepetirMensalmente ?? 1;
        IReadOnlyList<long>? valores = repetido
            ? quantidade is >= 2 and <= RegrasDeContaAPagar.MaximoDeRepeticoes && RegrasDeContaAPagar.ValorValido(nova.ValorCentavos) ? [.. Enumerable.Repeat(nova.ValorCentavos, quantidade)] : null
            : RegrasDeContaAPagar.Parcelar(nova.ValorCentavos, quantidade);
        if (valores is null || parcelado && quantidade < 2)
        {
            return null;
        }

        var tipo = parcelado ? ContaAPagar.Parcelada : repetido ? ContaAPagar.Mensal : ContaAPagar.Avulsa;
        var vencimentos = RegrasDeContaAPagar.Vencimentos(nova.VenceEm, quantidade);
        return
        [
            .. valores.Select((valor, i) => new ContaAPagar(
                EntityId.New().Value,
                request.Organization.UnitId,
                grupo,
                i + 1,
                quantidade,
                tipo,
                descricao,
                nova.CategoriaId,
                valor,
                vencimentos[i],
                0,
                ContaAPagar.Aberta,
                1,
                request.UserId,
                agora)),
        ];
    }

    private static JsonObject Retrato(ContaAPagar c) => new()
    {
        ["descricao"] = c.Descricao,
        ["categoriaId"] = c.CategoriaId.ToString("D"),
        ["valorCentavos"] = c.ValorCentavos,
        ["venceEm"] = c.VenceEm.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["parcela"] = c.Parcela,
        ["parcelas"] = c.Parcelas,
        ["tipo"] = c.Tipo,
        ["grupoId"] = c.GrupoId.ToString("D"),
        ["situacao"] = c.Situacao,
        ["pagoCentavos"] = c.PagoCentavos,
        ["versao"] = c.Versao,
    };
}
