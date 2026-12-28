using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Assistente.Application;

/// <summary>The question a card came from: kept with it and, once confirmed, in the audit trail.</summary>
public sealed record OrigemDaProposta(Guid ConversaId, Guid TrocaId, string Pedido, string Modelo);

/// <summary>
/// An action ready to be confirmed. <c>Acao</c>: the name of the action that will do it. <c>Id</c> is also its idempotency key (UUID v7). <c>Versao</c>: that of the comanda the card shows. <c>DependeDe</c>: the card that has to be confirmed first.
/// <c>Dados</c>: what the action needs to run, resolved by the server; only the action reads it.
/// </summary>
public sealed record PropostaNova(Guid Id, string Acao, Guid ComandaId, int? Versao, Guid? DependeDe, JsonObject Dados, CartaoDaAcao Cartao);

/// <summary>A kept card. <c>Acao</c>: the name of the action that made it. <c>Estado</c>: as stored, or as the session sees it now (<see cref="PropostasLidas"/>).</summary>
public sealed record Proposta(
    Guid Id,
    Guid TrocaId,
    Guid SessaoId,
    string Acao,
    Guid ComandaId,
    int? Versao,
    Guid? DependeDe,
    JsonObject Dados,
    CartaoDaAcao Cartao,
    string Pedido,
    string Modelo,
    EstadoDaProposta Estado,
    DateTimeOffset VenceEm);

/// <summary>
/// Port: a tool that prepares something the person then confirms (F4-0376). The model reaches <see cref="ProporAsync"/>, which writes nothing; <see cref="ConfirmarAsync"/> is reached only by the route the person's tap calls,
/// and runs the same service as the screen.
/// </summary>
public interface IAcaoDoAssistente : IFerramentaDoAssistente
{
    /// <summary>Checks what was asked and answers with a card, or with what is missing. <paramref name="daConversa"/>: the cards of this conversation made in this session, oldest first.</summary>
    Task<ResultadoDaFerramenta> ProporAsync(IRequestContext request, JsonElement entrada, IReadOnlyList<Proposta> daConversa, CancellationToken cancellationToken);

    /// <summary>Does it, inside the unit of work in progress. Null: done. Otherwise one of <see cref="RecusaDaProposta"/>, and everything is rolled back.</summary>
    Task<string?> ConfirmarAsync(IRequestContext request, Proposta proposta, CancellationToken cancellationToken);

    /// <summary>After <see cref="ConfirmarAsync"/> refused and everything was undone: for what is recorded about a refusal, which needs a transaction of its own.</summary>
    Task DepoisDaRecusaAsync(IRequestContext request, Proposta proposta, string recusa, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Why a card was not done, in a stable code; the sentence for the person is the app's.</summary>
public static class RecusaDaProposta
{
    /// <summary>Too old, of another session, or already refused for good.</summary>
    public const string Vencida = "vencida";

    /// <summary>The comanda, the table or a price is no longer what the card shows. The card is over.</summary>
    public const string Mudou = "mudou";

    public const string Descartada = "descartada";

    /// <summary>The comanda is on another card that waits to be confirmed.</summary>
    public const string AbrirAntes = "abrir-antes";

    /// <summary>The permission, the area or the choice of the house does not allow it any more.</summary>
    public const string NaoPermitida = "nao-permitida";

    public const string ForaDoHorario = "fora-do-horario";

    public const string SemEstoque = "sem-estoque";

    /// <summary>A product or an option left the menu.</summary>
    public const string Indisponivel = "indisponivel";

    /// <summary>A discount beyond what this person may give, by itself or with what they already gave today.</summary>
    public const string AcimaDoLimite = "acima-do-limite";
}

/// <summary><c>Proposta</c> null: there is none for this person here. <c>Recusa</c> null: done, now or by an earlier tap.</summary>
public sealed record ResultadoDaConfirmacao(Proposta? Proposta, string? Recusa = null);

/// <summary>Thrown to undo everything written so far in the unit of work: by an action that was refused half way, and by a rehearsal, which always ends like this.</summary>
public sealed class AcaoDesfeitaException : Exception
{
    public AcaoDesfeitaException()
        : base("A acao foi desfeita.")
    {
    }

    public AcaoDesfeitaException(string message)
        : base(message)
    {
    }

    public AcaoDesfeitaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Port: the kept cards. Every call joins the caller's unit of work and names the person and the unit.</summary>
public interface IPropostasStore
{
    /// <summary>Null when the conversation was deleted meanwhile: there is nowhere to show the card.</summary>
    Task<Proposta?> CriarAsync(DonoDaConversa dono, Guid sessaoId, OrigemDaProposta origem, PropostaNova nova, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>Oldest first, as stored.</summary>
    Task<IReadOnlyList<Proposta>> DaConversaAsync(DonoDaConversa dono, Guid conversaId, CancellationToken cancellationToken);

    /// <summary>As stored, held until the unit of work ends: two taps take turns.</summary>
    Task<Proposta?> TravarAsync(DonoDaConversa dono, Guid id, CancellationToken cancellationToken);

    Task MudarAsync(DonoDaConversa dono, Guid id, EstadoDaProposta estado, DateTimeOffset agora, CancellationToken cancellationToken);
}

public static class PropostasLidas
{
    /// <summary>The same cards, oldest first, each in the state this session sees it in now. A card that waits for another falls with it.</summary>
    public static IReadOnlyList<Proposta> Atuais(IReadOnlyList<Proposta> guardadas, Guid sessaoId, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guardadas);
        var vistas = new Dictionary<Guid, EstadoDaProposta>();
        var atuais = new List<Proposta>(guardadas.Count);
        foreach (var p in guardadas)
        {
            EstadoDaProposta? deOnde = p.DependeDe is { } id && vistas.TryGetValue(id, out var antes) ? antes : null;
            vistas[p.Id] = RegrasDaProposta.Estado(p.Estado, p.SessaoId == sessaoId, p.VenceEm, agora, deOnde);
            atuais.Add(p with { Estado = vistas[p.Id] });
        }

        return atuais;
    }
}

/// <summary>
/// What the person does with a card (F4-0376, ADR-043). The model has no way here: no tool leads to it. Confirming asks everything again with what is true now and does the action, its audit record and the new state of the
/// card in one unit of work, so a second tap, or two at once, finds it done.
/// </summary>
public sealed class PropostasDoAssistente(IUnitOfWork unitOfWork, IPropostasStore store, ExecutorDeFerramentas ferramentas, IAuditLog audit, IClock clock)
{
    public async Task<ResultadoDaConfirmacao> ConfirmarAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        var (vista, recusa) = await unitOfWork.ExecuteAsync(request, ct => LerAsync(request, dono, id, ct), cancellationToken);
        if (vista is null || recusa is not null || vista.Estado == EstadoDaProposta.Confirmada)
        {
            return new ResultadoDaConfirmacao(vista, recusa);
        }

        var (acao, proibida) = await ferramentas.AcaoAsync(request, vista.Acao, cancellationToken);
        if (acao is null || proibida is not null)
        {
            return new ResultadoDaConfirmacao(vista, RecusaDaProposta.NaoPermitida);
        }

        var assistido = new PedidoAssistido(request, new AcaoAssistida(vista.Id, vista.Pedido, vista.Modelo));
        ResultadoDaConfirmacao? resultado = null;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    var (proposta, agora) = await LerAsync(request, dono, id, ct);
                    if (proposta is null || agora is not null || proposta.Estado == EstadoDaProposta.Confirmada)
                    {
                        return new ResultadoDaConfirmacao(proposta, agora);
                    }

                    if (await acao.ConfirmarAsync(assistido, proposta, ct) is { } negada)
                    {
                        resultado = new ResultadoDaConfirmacao(proposta, negada);
                        throw new AcaoDesfeitaException();
                    }

                    await store.MudarAsync(dono, id, EstadoDaProposta.Confirmada, clock.UtcNow, ct);
                    return new ResultadoDaConfirmacao(proposta with { Estado = EstadoDaProposta.Confirmada });
                },
                cancellationToken);
        }
        catch (AcaoDesfeitaException) when (resultado is not null)
        {
            if (resultado.Recusa == RecusaDaProposta.Mudou)
            {
                await unitOfWork.ExecuteAsync(request.Organization, ct => store.MudarAsync(dono, id, EstadoDaProposta.Vencida, clock.UtcNow, ct), cancellationToken);
            }

            await acao.DepoisDaRecusaAsync(assistido, resultado.Proposta!, resultado.Recusa!, cancellationToken);
            return resultado;
        }
    }

    /// <summary>The person said no. Saying it again, or to a card that is over, changes nothing: the answer is the card as it is. Null when there is none.</summary>
    public Task<Proposta?> DescartarAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var proposta = await store.TravarAsync(dono, id, ct);
                if (proposta is not { Estado: EstadoDaProposta.Pendente })
                {
                    return proposta;
                }

                await store.MudarAsync(dono, id, EstadoDaProposta.Descartada, clock.UtcNow, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = AssistenteAuditActions.DescartarProposta, ObjectType = "proposta-do-assistente", ObjectId = id.ToString("D"), After = new JsonObject { ["acao"] = proposta.Acao } }, ct);
                return proposta with { Estado = EstadoDaProposta.Descartada };
            },
            cancellationToken);
    }

    /// <summary>The card as this session sees it now, and why it cannot be confirmed (null when it can, or already was).</summary>
    private async Task<(Proposta? Proposta, string? Recusa)> LerAsync(IRequestContext request, DonoDaConversa dono, Guid id, CancellationToken cancellationToken)
    {
        if (await store.TravarAsync(dono, id, cancellationToken) is not { } guardada)
        {
            return (null, null);
        }

        var mae = guardada.DependeDe is { } antes ? await store.TravarAsync(dono, antes, cancellationToken) : null;
        var agora = clock.UtcNow;
        var proposta = PropostasLidas.Atuais(mae is null ? [guardada] : [mae, guardada], request.SessionId, agora)[^1];
        return (proposta, proposta.Estado switch
        {
            EstadoDaProposta.Vencida => RecusaDaProposta.Vencida,
            EstadoDaProposta.Descartada => RecusaDaProposta.Descartada,
            EstadoDaProposta.Pendente when mae is { Estado: not EstadoDaProposta.Confirmada } => RecusaDaProposta.AbrirAntes,
            _ => null,
        });
    }

    /// <summary>The same person, session and unit, with the mark every audit record of the action will carry.</summary>
    private sealed class PedidoAssistido(IRequestContext pedido, AcaoAssistida assistida) : IRequestContext
    {
        public Guid UserId => pedido.UserId;

        public Guid SessionId => pedido.SessionId;

        public OrganizationContext Organization => pedido.Organization;

        public Guid? ImpersonatedBy => pedido.ImpersonatedBy;

        public AcaoAssistida? Assistida => assistida;
    }
}
