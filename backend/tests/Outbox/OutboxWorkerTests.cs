using Flow4Tech.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Outbox.Tests;

/// <summary>F4-0220: a host that disposes its services before it stops them (the test factory does) must still stop the worker cleanly.</summary>
public sealed class OutboxWorkerTests
{
    [Fact]
    public async Task Stopping_after_the_worker_was_disposed_does_not_throw()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var worker = new OutboxWorker(services, _ => null);

        worker.Dispose();

        await worker.StopAsync(CancellationToken.None);
    }
}
