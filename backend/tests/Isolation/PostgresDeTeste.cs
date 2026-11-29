using Testcontainers.PostgreSql;

namespace Flow4Tech.Isolation.Tests;

/// <summary>
/// The one way a test creates its PostgreSQL container (linked into every test project that starts one). The port is published on 127.0.0.1 ONLY. Published on all interfaces,
/// as Testcontainers does by default, Docker Desktop on macOS can pick a port that another process already listens on at 127.0.0.1; the more specific listener answers the tests
/// in place of the database ("unknown response H for SSLRequest" when it speaks HTTP) and whichever test drew that port fails (F4-0123). Assumes a local Docker daemon.
/// </summary>
internal static class PostgresDeTeste
{
    public static PostgreSqlBuilder Builder() => new PostgreSqlBuilder("postgres:17-alpine")
        .WithCreateParameterModifier(parameters =>
        {
            var published = parameters.HostConfig?.PortBindings ?? throw new InvalidOperationException("the PostgreSQL container publishes no port");
            foreach (var binding in published.Values.SelectMany(bindings => bindings))
            {
                binding.HostIP = "127.0.0.1";
            }
        });
}
