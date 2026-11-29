using System.Net;
using System.Net.Sockets;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0123: the address the tests connect to must belong to the test database alone. If another socket can still bind it, that process answers in its place. Only macOS lets a
/// specific address be bound over a listener of all addresses, so on Linux this holds either way.
/// </summary>
public sealed class PortaDoBancoIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = PostgresDeTeste.Builder().Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    Task IAsyncLifetime.DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public void No_other_listener_can_take_over_the_address_of_the_test_database()
    {
        var address = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        Assert.Equal("127.0.0.1", address.Host);
        using var intruder = new TcpListener(IPAddress.Loopback, address.Port);

        var refused = Assert.Throws<SocketException>(() => intruder.Start());

        Assert.Equal(SocketError.AddressAlreadyInUse, refused.SocketErrorCode);
    }
}
