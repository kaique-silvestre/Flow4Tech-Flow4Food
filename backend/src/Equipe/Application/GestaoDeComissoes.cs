using System.Text.Json.Nodes;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Equipe.Application;

/// <summary>Port: asks the one authorization engine whether the caller may move this many cents of commission (<c>comissao:ajustar</c>, limited by amount). Runs inside the unit of work in progress.</summary>
public interface IDecisaoDeAjusteDeComissao
{
    Task<bool> PodeAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken);
}

/// <summary>Filters of the list: the unit (null for any), the waiter, the state and the period (civil days of the platform zone, both inclusive).</summary>
public sealed record FiltroDeComissoes(Guid? UnidadeId = null, Guid? GarcomId = null, string? Situacao = null, DateOnly? De = null, DateOnly? Ate = null, int Limite = FiltroDeComissoes.LimitePadrao)
{
    public const int LimitePadrao = 200;

    public const int LimiteMaximo = 500;

    public static readonly IReadOnlyList<string> Situacoes = [LancamentoDeComissaoSituacao.Aberta, LancamentoDeComissaoSituacao.Paga, LancamentoDeComissaoSituacao.Revertida, LancamentoDeComissaoSituacao.Excluida];
}

/// <summary><c>GarcomNome</c> is the collaborator's name, or the account's when none is linked.</summary>
public sealed record LancamentoDaLista(LancamentoDeComissao Lancamento, string GarcomNome);

/// <summary>Per waiter over the period: sales that stand, the total sold, and the commission still owed (<c>Aberta</c>, refunds net) and already sent to the bills to pay (<c>Paga</c>).</summary>
public sealed record ResumoDoGarcom(Guid GarcomId, string Nome, int Vendas, long VendidoCentavos, long TicketMedioCentavos, long AbertaCentavos, long PagaCentavos);

public sealed record ListaDeComissoes(IReadOnlyList<LancamentoDaLista> Lancamentos, IReadOnlyList<ResumoDoGarcom> Resumo);

public enum ResultadoDaComissao
{
    Ok,

    NaoEncontrado,

    Invalido,

    VersaoDesatualizada,

    /// <summary>The engine refused (no permission, or above the limit).</summary>
    Negado,

    /// <summary>Already sent to the bills to pay, reverted or deleted, or not a sale entry: it can no longer change.</summary>
    Encerrado,

    /// <summary>Nothing owed to send (no open entry, or they net to zero).</summary>
    SemSaldo,
}

public sealed record RespostaDaComissao(ResultadoDaComissao Resultado, LancamentoDeComissao? Lancamento = null);

/// <summary><c>ContaPagarId</c> is the bill of Financeiro; <c>ValorCentavos</c> the net sent; <c>Lancamentos</c> how many entries.</summary>
public sealed record RespostaDoPagamentoDeComissao(ResultadoDaComissao Resultado, Guid? ContaPagarId = null, long ValorCentavos = 0, int Lancamentos = 0);

/// <summary>Port: the commission entries of the current organization. Every method runs inside a unit of work; RLS scopes the organization.</summary>
public interface IComissoesStore
{
    Task<IReadOnlyList<LancamentoDaLista>> ListarAsync(Guid organizationId, FiltroDeComissoes filtro, CancellationToken cancellationToken);

    /// <summary>Over every entry the filter matches (not only the page), by waiter.</summary>
    Task<IReadOnlyList<ResumoDoGarcom>> ResumirAsync(Guid organizationId, FiltroDeComissoes filtro, CancellationToken cancellationToken);

    /// <summary>Takes the row lock held to the end of the unit of work and reads it AFTER, in a second statement; null when there is no such entry.</summary>
    Task<LancamentoDeComissao?> TravarEAcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The open entries of a waiter in a unit (all, or only <paramref name="ids"/>), locked until the unit of work ends.</summary>
    Task<IReadOnlyList<LancamentoDeComissao>> TravarAbertosAsync(Guid organizationId, Guid unidadeId, Guid garcomId, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken);

    /// <summary>Value and reason of an open sale entry, conditional on the stored version.</summary>
    Task<bool> AjustarAsync(Guid organizationId, Guid id, long valorCentavos, string motivo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> ExcluirAsync(Guid organizationId, Guid id, string motivo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task MarcarPagosAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, Guid contaPagarId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<string?> NomeDoGarcomAsync(Guid organizationId, Guid garcomId, CancellationToken cancellationToken);

    /// <summary>The entry of the old system with this waiter and origin (a deleted one does not count), or null.</summary>
    Task<LancamentoDeComissao?> AcharLegadoAsync(Guid organizationId, Guid garcomId, string origemChave, CancellationToken cancellationToken);

    Task InserirLegadoAsync(Guid organizationId, LancamentoDeComissao lancamento, string origemChave, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>New value of an OPEN entry of the old system; false when it is not one or is no longer open.</summary>
    Task<bool> ReajustarLegadoAsync(Guid organizationId, Guid id, long valorCentavos, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Deletes (state "excluida", value zero) an OPEN entry of the old system; false when it is not one or is no longer open.</summary>
    Task<bool> ExcluirLegadoAsync(Guid organizationId, Guid id, string motivo, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Signal that aborts the unit of work when the engine refuses an adjustment.</summary>
public sealed class AjusteNegadoException : Exception
{
    public AjusteNegadoException()
    {
    }

    public AjusteNegadoException(string message)
        : base(message)
    {
    }

    public AjusteNegadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The commission entries (created by the close of the comanda, see the consumer in Infrastructure): list, adjust, delete and send to the bills to pay. Who may SEE is the route's job; adjusting
/// and deleting are asked of the engine here, with the cents the server measured, inside the unit of work. Each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDeComissoes(IUnitOfWork unitOfWork, IComissoesStore store, IDecisaoDeAjusteDeComissao decisao, GestaoDeContasAPagar contas, GestaoDeCategoriasDeDespesa categorias, IAuditLog audit, IClock clock)
{
    public Task<ListaDeComissoes> ListarAsync(IRequestContext request, FiltroDeComissoes? filtro = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var f = Normalizar(filtro ?? new FiltroDeComissoes());
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct => new ListaDeComissoes(await store.ListarAsync(org, f, ct), await store.ResumirAsync(org, f, ct)),
            cancellationToken);
    }

    /// <summary>What the caller sees of themself: their entries and figures, in any unit, whatever the filter says about the waiter.</summary>
    public Task<ListaDeComissoes> ListarProprioAsync(IRequestContext request, FiltroDeComissoes? filtro = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ListarAsync(request, (filtro ?? new FiltroDeComissoes()) with { UnidadeId = null, GarcomId = request.UserId }, cancellationToken);
    }

    public async Task<RespostaDaComissao> AjustarAsync(IRequestContext request, Guid id, long valorCentavos, string? motivo, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeComissao.Motivo(motivo) is not { } texto || valorCentavos is < 0 or > RegrasDeComissao.MaximoDoValor)
        {
            return new RespostaDaComissao(ResultadoDaComissao.Invalido);
        }

        return await MudarAsync(
            request,
            id,
            versao,
            EquipeAuditActions.ComissaoAjustar,
            antes => Math.Abs(valorCentavos - antes.ValorCentavos),
            (org, antes, now, ct) => store.AjustarAsync(org, id, valorCentavos, texto, versao, now, ct),
            antes => antes with { ValorCentavos = valorCentavos, Motivo = texto, Versao = antes.Versao + 1 },
            cancellationToken);
    }

    public async Task<RespostaDaComissao> ExcluirAsync(IRequestContext request, Guid id, string? motivo, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeComissao.Motivo(motivo) is not { } texto)
        {
            return new RespostaDaComissao(ResultadoDaComissao.Invalido);
        }

        return await MudarAsync(
            request,
            id,
            versao,
            EquipeAuditActions.ComissaoExcluir,
            antes => antes.ValorCentavos,
            (org, antes, now, ct) => store.ExcluirAsync(org, id, texto, versao, now, ct),
            antes => antes with { ValorCentavos = 0, Situacao = LancamentoDeComissaoSituacao.Excluida, Motivo = texto, Versao = antes.Versao + 1 },
            cancellationToken);
    }

    /// <summary>
    /// Sends the open entries of a waiter (all of the active unit, or only <paramref name="ids"/>) to the bills to pay as ONE bill with the net amount, and marks them. The bill is paid there, by who
    /// may pay it. Refused when nothing is owed.
    /// </summary>
    public async Task<RespostaDoPagamentoDeComissao> PagarAsync(IRequestContext request, Guid garcomId, IReadOnlyCollection<Guid>? ids, DateOnly venceEm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        if (org.UnitId == Guid.Empty || !RegrasDeComissao.VencimentoValido(venceEm, clock.UtcNow) || ids is { Count: 0 } || ids?.Count > RegrasDeComissao.MaximoDeLancamentosNoPagamento)
        {
            return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.Invalido);
        }

        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var nome = await store.NomeDoGarcomAsync(org.OrganizationId, garcomId, ct);
                if (nome is null)
                {
                    return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.NaoEncontrado);
                }

                var abertos = await store.TravarAbertosAsync(org.OrganizationId, org.UnitId, garcomId, ids?.Distinct().ToList(), ct);
                if (ids is not null && abertos.Count != ids.Distinct().Count())
                {
                    return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.Encerrado);
                }

                var liquido = abertos.Sum(l => l.ValorCentavos);
                if (abertos.Count == 0 || liquido <= 0)
                {
                    return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.SemSaldo);
                }

                var categoria = (await categorias.ListarAsync(request, ct)).Where(c => c.Ativo).OrderBy(c => !string.Equals(c.Nome, "Pessoal", StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
                if (categoria is null)
                {
                    return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.Invalido);
                }

                var descricao = $"Comissao {nome}";
                var conta = await contas.CriarAsync(request, new NovaContaAPagar(descricao.Length > 120 ? descricao[..120] : descricao, categoria.Id, liquido, venceEm), ct);
                if (conta is not { Resultado: ResultadoDaConta.Ok, Contas: [var criada] })
                {
                    return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.Invalido);
                }

                var contaId = criada.Conta.Id;
                await store.MarcarPagosAsync(org.OrganizationId, [.. abertos.Select(l => l.Id)], contaId, clock.UtcNow, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = EquipeAuditActions.ComissaoPagar,
                        ObjectType = "conta-pagar",
                        ObjectId = contaId.ToString("D"),
                        After = new JsonObject
                        {
                            ["garcomId"] = garcomId.ToString("D"),
                            ["valorCentavos"] = liquido,
                            ["lancamentos"] = new JsonArray([.. abertos.Select(l => (JsonNode)JsonValue.Create(l.Id.ToString("D")))]),
                        },
                    },
                    ct);
                return new RespostaDoPagamentoDeComissao(ResultadoDaComissao.Ok, contaId, liquido, abertos.Count);
            },
            cancellationToken);
    }

    private async Task<RespostaDaComissao> MudarAsync(
        IRequestContext request,
        Guid id,
        int versao,
        string acao,
        Func<LancamentoDeComissao, long> medir,
        Func<Guid, LancamentoDeComissao, DateTimeOffset, CancellationToken, Task<bool>> gravar,
        Func<LancamentoDeComissao, LancamentoDeComissao> depois,
        CancellationToken cancellationToken)
    {
        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    if (await store.TravarEAcharAsync(org, id, ct) is not { } antes)
                    {
                        return new RespostaDaComissao(ResultadoDaComissao.NaoEncontrado);
                    }

                    if (antes.Versao != versao)
                    {
                        return new RespostaDaComissao(ResultadoDaComissao.VersaoDesatualizada);
                    }

                    if (antes.Tipo != LancamentoDeComissaoTipo.Venda || antes.Situacao != LancamentoDeComissaoSituacao.Aberta)
                    {
                        return new RespostaDaComissao(ResultadoDaComissao.Encerrado);
                    }

                    if (!await decisao.PodeAsync(request, medir(antes), ct))
                    {
                        throw new AjusteNegadoException();
                    }

                    if (!await gravar(org, antes, clock.UtcNow, ct))
                    {
                        return new RespostaDaComissao(ResultadoDaComissao.VersaoDesatualizada);
                    }

                    var novo = depois(antes);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry { Action = acao, ObjectType = "comissao", ObjectId = id.ToString("D"), Before = Retrato(antes), After = Retrato(novo) },
                        ct);
                    return new RespostaDaComissao(ResultadoDaComissao.Ok, novo);
                },
                cancellationToken);
        }
        catch (AjusteNegadoException)
        {
            await audit.RecordDetachedAsync(
                request,
                new AuditEntry { Action = PlatformAuditActions.AcessoNegar, Result = AuditResult.Negado, ObjectType = "comissao", ObjectId = id.ToString("D"), After = new JsonObject { ["permissao"] = EquipePermissions.AjustarComissao } },
                cancellationToken);
            return new RespostaDaComissao(ResultadoDaComissao.Negado);
        }
    }

    private static JsonObject Retrato(LancamentoDeComissao l) => new()
    {
        ["comandaId"] = l.ComandaId.ToString("D"),
        ["valorCentavos"] = l.ValorCentavos,
        ["valorOriginalCentavos"] = l.ValorOriginalCentavos,
        ["situacao"] = l.Situacao,
        ["motivo"] = l.Motivo,
    };

    private static FiltroDeComissoes Normalizar(FiltroDeComissoes f) =>
        f with { Limite = Math.Clamp(f.Limite, 1, FiltroDeComissoes.LimiteMaximo), Ate = f.Ate == DateOnly.MaxValue ? null : f.Ate };
}
