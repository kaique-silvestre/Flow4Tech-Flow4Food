using Flow4Tech.Identidade.Application;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

/// <summary>Endpoint metadata: the route needs an authenticated session with a resolved organization/unit context (see <see cref="RequestContextMiddleware"/>).</summary>
internal sealed class SessionRequiredMetadata(bool allowWithoutUnit, bool allowPasswordChangePending)
{
    /// <summary>The route also works for a session that has no active unit yet (the selection routes, the password change).</summary>
    public bool AllowWithoutUnit { get; } = allowWithoutUnit;

    /// <summary>The route also works for a session in the "must change the password" state (only the password change itself).</summary>
    public bool AllowPasswordChangePending { get; } = allowPasswordChangePending;
}

/// <summary>Endpoint metadata: the route answers whatever the subscription allows (only the route that tells the person which state their organization is in).</summary>
internal sealed class SemRestricaoDeAssinaturaMetadata;

/// <summary>The body of a refusal by the subscription: <see cref="Codigo"/> is <c>assinatura-somente-leitura</c> (a write while the organization is read-only) or <c>assinatura-sem-acesso</c>; the screen translates it.</summary>
internal sealed record AssinaturaRecusadaResponse(string Codigo, string Estado);

/// <summary>Endpoint metadata (F4-0288): the route stays closed to an impersonation session in EVERY mode, because it hands out or changes a credential (password, Google link, temporary credential, invitation).</summary>
internal sealed class DeniedDuringImpersonationMetadata;

/// <summary>Endpoint metadata (F4-0288): the route is a write by its method but is allowed in a read-only impersonation (ending the impersonation itself).</summary>
internal sealed class AllowedInReadOnlyImpersonationMetadata;

internal static class RequestContextExtensions
{
    public const string CodigoSomenteLeitura = "assinatura-somente-leitura";
    public const string CodigoSemAcesso = "assinatura-sem-acesso";

    /// <summary>Marks a session route as reachable whatever the access of the subscription (F4-0286): used only by the route that reports it.</summary>
    public static TBuilder SemRestricaoDeAssinatura<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new SemRestricaoDeAssinaturaMetadata()));
        return builder;
    }

    /// <summary>
    /// Marks a route as authenticated: the request context is resolved from the session before the handler runs (401 without session, 403 without a link to the unit).
    /// By default a route is for a NORMAL session only: one that must still change its temporary password answers 403, and one with no active unit yet answers 403.
    /// <paramref name="allowWithoutUnit"/> and <paramref name="allowPasswordChangePending"/> open the few routes that those states may reach (ticket 04).
    /// </summary>
    public static TBuilder RequireSession<TBuilder>(this TBuilder builder, bool allowWithoutUnit = false, bool allowPasswordChangePending = false)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new SessionRequiredMetadata(allowWithoutUnit, allowPasswordChangePending)));
        return builder;
    }

    /// <summary>Closes the route to impersonation sessions in every mode (credentials and secrets: story 58). Always together with <see cref="RequireSession{TBuilder}"/>.</summary>
    public static TBuilder DenyDuringImpersonation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new DeniedDuringImpersonationMetadata()));
        return builder;
    }

    /// <summary>Lets a POST through a read-only impersonation (only the route that ends the impersonation).</summary>
    public static TBuilder AllowInReadOnlyImpersonation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new AllowedInReadOnlyImpersonationMetadata()));
        return builder;
    }
}

/// <summary>Per-request holder filled by <see cref="RequestContextMiddleware"/>. Reading before it is filled throws: there is no ambient default organization.</summary>
internal sealed class RequestContextAccessor : IRequestContext
{
    private AuthenticatedSession? _session;
    private OrganizationContext? _organization;

    public Guid UserId => (_session ?? throw NotResolved()).UserId;

    public Guid SessionId => (_session ?? throw NotResolved()).SessionId;

    public OrganizationContext Organization => _organization ?? throw NotResolved();

    /// <summary>The platform administrator behind an impersonation session (F4-0288); null in a normal session. Audit records name it as the real actor.</summary>
    public Guid? ImpersonatedBy => _session?.Impersonation?.AdministradorId;

    public AuthenticatedSession Session => _session ?? throw NotResolved();

    public void Set(AuthenticatedSession session, OrganizationContext organization)
    {
        _session = session;
        _organization = organization;
    }

    private static InvalidOperationException NotResolved() =>
        new("The request context was not resolved: the route must be marked .RequireSession() and run after the request context middleware.");
}

/// <summary>
/// The single place that resolves <see cref="OrganizationContext"/> (spec 5.1). For a route marked <c>RequireSession()</c>: no valid session -> 401; a session that must still
/// change its temporary password reaches only the routes that allow it -> 403; a session with no active unit reaches only the routes that allow it -> 403; a user with no link to
/// the active unit (or to a unit of that organization at all) -> 403, with no reason in the body. The organization and unit come from the session only; nothing in the route,
/// query, body or headers is read.
/// </summary>
internal sealed class RequestContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.GetEndpoint()?.Metadata.GetMetadata<SessionRequiredMetadata>() is not { } required)
        {
            await next(context);
            return;
        }

        // Resolved only for routes that need a session: public routes (health, version) must work with no database configured.
        var sessions = context.RequestServices.GetRequiredService<ISessionSource>();
        var session = await sessions.ReadAsync(context, context.RequestAborted);
        if (session is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        // The one filter of the subscription (F4-0286), decided before anything else for a normal session. An impersonation (F4-0288) is filtered by the impersonation first, then by the subscription below.
        if (session.Impersonation is null && !await SubscriptionAllowsAsync(context, session, required))
        {
            return;
        }

        if (session.PasswordChangePending && !required.AllowPasswordChangePending)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (session.Impersonation is { } impersonation
            && (!await ImpersonationAllowedAsync(context, session, impersonation) || !await SubscriptionAllowsAsync(context, session, required)))
        {
            return;
        }

        OrganizationContext organization;
        if (session.ActiveUnitId is { } unitId)
        {
            // The only place the context is assembled; the link is checked under RLS of the session's own organization.
            organization = new OrganizationContext(session.OrganizationId, unitId);
            var unidades = context.RequestServices.GetRequiredService<UnidadesDoUsuario>();
            if (!await unidades.TemVinculoAsync(session.UserId, organization, context.RequestAborted))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }
        else if (required.AllowWithoutUnit)
        {
            // No unit yet: the context carries the organization only (the routes that allow this list or choose a unit; none touches unit data).
            organization = new OrganizationContext(session.OrganizationId, Guid.Empty);
        }
        else
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        context.RequestServices.GetRequiredService<RequestContextAccessor>().Set(session, organization);
        await next(context);
    }

    /// <summary>
    /// The one filter of the subscription (F4-0286): decided from the row read with the session, on EVERY request, so a change made by the platform holds on the next call. Reading (GET, which includes the
    /// exports) is all a read-only organization may do; an organization with no access reaches only the route that tells it why. An impersonation works in ANY state (story 59): with no access it is treated
    /// as read-only, a read-only subscription still refuses its writes (but the route that ends the impersonation), and the routes closed to an impersonation were already refused before this.
    /// </summary>
    private static async Task<bool> SubscriptionAllowsAsync(HttpContext context, AuthenticatedSession session, SessionRequiredMetadata required)
    {
        var metadata = context.GetEndpoint()!.Metadata;
        if (metadata.GetMetadata<SemRestricaoDeAssinaturaMetadata>() is not null)
        {
            return true;
        }

        var acesso = session.Assinatura.Acesso(context.RequestServices.GetRequiredService<IClock>().UtcNow);
        if (session.Impersonation is not null && acesso == NivelDeAcesso.Nenhum)
        {
            acesso = NivelDeAcesso.Leitura;
        }

        var leitura = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        var liberadaNaLeitura = required.AllowPasswordChangePending
            || (session.Impersonation is not null && metadata.GetMetadata<AllowedInReadOnlyImpersonationMetadata>() is not null);
        if (acesso == NivelDeAcesso.Total || (acesso == NivelDeAcesso.Leitura && (leitura || liberadaNaLeitura)))
        {
            return true;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            new AssinaturaRecusadaResponse(acesso == NivelDeAcesso.Nenhum ? RequestContextExtensions.CodigoSemAcesso : RequestContextExtensions.CodigoSomenteLeitura, session.Assinatura.Estado),
            context.RequestAborted);
        return false;
    }

    /// <summary>
    /// F4-0288. The server, not the front, refuses: a read-only impersonation never writes (every method but GET/HEAD/OPTIONS is a 403 <c>impersonacao-somente-leitura</c>, but the route that ends it), and no mode reaches the
    /// routes that hand out or change a credential. The refusal is the answer; nothing was run.
    /// </summary>
    private static async Task<bool> ImpersonationAllowedAsync(HttpContext context, AuthenticatedSession session, ImpersonacaoDaRequisicao impersonation)
    {
        var metadata = context.GetEndpoint()!.Metadata;
        if (metadata.GetMetadata<DeniedDuringImpersonationMetadata>() is not null)
        {
            await RefuseAndRecordAsync(context, session, impersonation, "impersonacao-sem-credenciais");
            return false;
        }

        var safe = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || HttpMethods.IsOptions(context.Request.Method);
        if (impersonation.SomenteLeitura && !safe && metadata.GetMetadata<AllowedInReadOnlyImpersonationMetadata>() is null)
        {
            await RefuseAndRecordAsync(context, session, impersonation, "impersonacao-somente-leitura");
            return false;
        }

        return true;
    }

    /// <summary>A refusal of the impersonation is a denied act of the administrator: it goes to the organization's trail as <c>negado</c> with the administrator and the person, never the body or the query string.</summary>
    private static async Task RefuseAndRecordAsync(HttpContext context, AuthenticatedSession session, ImpersonacaoDaRequisicao impersonation, string code)
    {
        await context.RequestServices.GetRequiredService<IAuditLog>().RecordDetachedAsync(
            new OrganizationContext(session.OrganizationId, Guid.Empty),
            new AuditEntry
            {
                Action = PlatformAuditActions.AcessoNegar,
                Result = AuditResult.Negado,
                UserId = session.UserId,
                SessionId = session.SessionId,
                AdministratorId = impersonation.AdministradorId,
                ObjectType = "impersonacao",
                ObjectId = impersonation.Id.ToString("D"),
                After = new JsonObject { ["codigo"] = code, ["metodo"] = context.Request.Method, ["rota"] = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText },
            },
            context.RequestAborted);
        await Refuse(context, code);
    }

    private static Task Refuse(HttpContext context, string code)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsJsonAsync(new ImpersonationRefusal(code));
    }
}

/// <summary>The body of the refusal of an impersonation session: a stable code the app translates; never a reason beyond it.</summary>
internal sealed record ImpersonationRefusal(string Codigo);
