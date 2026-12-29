using Flow4Tech.Infrastructure.Data;

namespace Flow4Tech.Api;

/// <summary>
/// Every request to a route of the system is a use (F4-0384): it wakes the database after a rest and keeps the background rounds running while it lasts (a live stream included).
/// The health probes and unknown addresses are not, so a monitor or a scanner does not keep the database awake.
/// </summary>
internal sealed class RepousoMiddleware(RequestDelegate next, Repouso repouso)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!repouso.Ligado || context.GetEndpoint() is null || context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        using var uso = await repouso.UsarAsync();
        await next(context);
    }
}
