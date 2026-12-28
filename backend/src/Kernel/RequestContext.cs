namespace Flow4Tech.Kernel;

/// <summary>
/// Who is asking and in which organization/unit, resolved ONCE per request from the authenticated session by the host (never from the
/// route, body, query or a client header; spec 5.1). Business code takes this and hands it to <see cref="IUnitOfWork"/>; it does not build
/// an <see cref="OrganizationContext"/> itself. Reading it outside a request that resolved a context throws: there is no ambient default.
/// </summary>
public interface IRequestContext
{
    Guid UserId { get; }

    /// <summary>The session the request runs in (audit records carry it).</summary>
    Guid SessionId { get; }

    OrganizationContext Organization { get; }

    /// <summary>The platform administrator behind the session when it is an impersonation (F4-0288): the real actor of every act of the request. Null for a normal session.</summary>
    Guid? ImpersonatedBy => null;

    /// <summary>Set only while an action the person confirmed on a card of the AI assistant runs (F4-0376): every audit record of the request carries it. Null when the person acts by the screen.</summary>
    AcaoAssistida? Assistida => null;
}

/// <summary>What the assistant had to do with an action: the card (<c>PropostaId</c>), what the person asked for, in their words, and the model that understood it. The person is still the one who acted.</summary>
public sealed record AcaoAssistida(Guid PropostaId, string Pedido, string Modelo);

public static class RequestContextUnitOfWorkExtensions
{
    /// <summary>Runs <paramref name="work"/> in the unit of work of the request's own organization (see <see cref="IUnitOfWork"/>).</summary>
    public static Task<T> ExecuteAsync<T>(this IUnitOfWork unitOfWork, IRequestContext request, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request.Organization, work, cancellationToken);
    }
}
