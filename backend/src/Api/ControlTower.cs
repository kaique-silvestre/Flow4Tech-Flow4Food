using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// Endpoint metadata of a <c>/control</c> route (the Control Tower, realm <c>control</c>). It replaces <c>RequireSession</c> and <c>RequirePermission</c> of the application: those resolve an
/// ORGANIZATION context from an app session, which an administrator does not have. <see cref="Permission"/> is a name of the PLATFORM catalog (<see cref="PermissoesDaPlataforma"/>),
/// decided by <see cref="AutorizacaoDaPlataforma"/>.
/// </summary>
internal sealed class ControlRouteMetadata(string? permission, bool requiresSession, bool allowPasswordChangePending)
{
    public string? Permission { get; } = permission;

    /// <summary>The route needs a valid administrator session (a Bearer token of the control realm). The public ones (login, refresh, logout) carry their credential in the body or the cookie.</summary>
    public bool RequiresSession { get; } = requiresSession;

    /// <summary>The route also works for a session that must still change its temporary password (only the password change and the logout).</summary>
    public bool AllowPasswordChangePending { get; } = allowPasswordChangePending;
}

internal static class ControlRouteExtensions
{
    /// <summary>A <c>/control</c> route that needs an administrator session and, when <paramref name="permission"/> is given, that permission of the platform catalog.</summary>
    public static TBuilder RequireControlSession<TBuilder>(this TBuilder builder, string? permission, bool allowPasswordChangePending = false)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint =>
        {
            endpoint.Metadata.Add(new ControlRouteMetadata(permission, true, allowPasswordChangePending));
            if (permission is not null)
            {
                endpoint.Metadata.Add(new PermissionDeclaration(permission));
            }
        });
        return builder;
    }

    /// <summary>A <c>/control</c> route reached before a session exists (login) or authenticated by the refresh cookie (refresh, logout). Only the address list guards it.</summary>
    public static TBuilder ControlPublic<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(endpoint => endpoint.Metadata.Add(new ControlRouteMetadata(null, false, false)));
        return builder;
    }

    internal static AdministradorAutenticado? Administrador(this HttpContext context) => context.Items.TryGetValue(ControlMiddleware.ItemKey, out var value) ? value as AdministradorAutenticado : null;
}

/// <summary>
/// The door of every <c>/control</c> route, in this order, and every refusal a bare status with an EMPTY body (the reason goes to the technical log only):
/// <list type="number">
/// <item>No control signing key configured: 404 (the Control Tower is not exposed).</item>
/// <item>The address of the caller is not in the allow list (the global parameters, read from the database on every request; <c>Flow4Tech:Plataforma:IpsPermitidos</c> is only the seed; the real address behind the proxy is decided by the host): 401, the same as a wrong password.</item>
/// <item>A route that needs a session reads the Bearer token of the CONTROL realm: an app token is signed with another key and carries another audience, so it never validates here (and the other way round). Invalid, expired or revoked: 401.</item>
/// <item>A session that must still change its temporary password reaches only the routes that allow it: 403.</item>
/// <item>The permission, when the route names one, is decided by the platform engine (<see cref="AutorizacaoDaPlataforma"/>): denied is 403.</item>
/// </list>
/// </summary>
internal sealed class ControlMiddleware(RequestDelegate next)
{
    public const string ItemKey = "flow4tech.control.administrador";

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.GetEndpoint()?.Metadata.GetMetadata<ControlRouteMetadata>() is not { } route)
        {
            await next(context);
            return;
        }

        var inicio = System.Diagnostics.Stopwatch.GetTimestamp();
        var services = context.RequestServices;
        var log = services.GetRequiredService<ITechnicalLog>();
        if (string.IsNullOrEmpty(services.GetRequiredService<IConfiguration>()["Flow4Tech:Tokens:ControlKey"]))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!(await services.GetRequiredService<ConfiguracaoDaPlataforma>().IpsAsync(context.RequestAborted)).Permite(context.Connection.RemoteIpAddress))
        {
            log.Write(LogSeverity.Warning, "control.ip-recusado", new Dictionary<string, object?> { ["rota"] = context.Request.Path.Value });
            // The same response-time floor as the login: an address refusal must not answer faster than a wrong password.
            await services.GetRequiredService<Flow4Tech.Identidade.Application.IResponseTimeFloor>().AguardarAsync(inicio, context.RequestAborted);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (!route.RequiresSession)
        {
            await next(context);
            return;
        }

        var header = context.Request.Headers.Authorization;
        var autenticado = header.Count == 1 && header[0] is { } valor && valor.StartsWith("Bearer ", StringComparison.Ordinal)
            ? await services.GetRequiredService<AcessoDoControl>().AutenticarAsync(valor["Bearer ".Length..].Trim(), context.RequestAborted)
            : null;
        if (autenticado is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (autenticado.DeveTrocarSenha && !route.AllowPasswordChangePending)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (route.Permission is { } permissao)
        {
            var decisao = await services.GetRequiredService<AutorizacaoDaPlataforma>()
                .DecidirAsync(new Subject(autenticado.AdministradorId, []), permissao, new Scope(Guid.Empty), new DecisionContext(), context.RequestAborted);
            if (!decisao.IsAllowed)
            {
                log.Write(
                    LogSeverity.Warning,
                    "control.acesso-negado",
                    new Dictionary<string, object?> { ["permissao"] = permissao, ["motivo"] = decisao.Reason, ["administrador"] = autenticado.AdministradorId, ["sessao"] = autenticado.SessaoId });
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        context.Items[ItemKey] = autenticado;
        await next(context);
    }
}
