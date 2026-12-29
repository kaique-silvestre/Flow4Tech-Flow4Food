using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Lets the database of an environment sleep while nobody uses the system (F4-0384). The background rounds ask <see cref="EmRepouso"/> before they touch the database, so after
/// <c>semUso</c> without a request (and from the start of the host until the first one) nothing talks to it and the hosting platform can stop it. The next request waits for it to
/// answer. With <c>semUso</c> null (the default, and what a real house needs) the host never rests. While it rests nothing is lost: pending events and rounds wait for the next use.
/// </summary>
public sealed class Repouso(TimeSpan? semUso, Func<Task> acordar, TimeProvider tempo)
{
    private readonly Lock _trava = new();
    private Task _acordando = Task.CompletedTask;
    private int _emCurso;
    private long? _ultimoUso;

    public bool Ligado => semUso is not null;

    /// <summary>True when the background rounds must leave the database alone; also while it is still waking up.</summary>
    public bool EmRepouso
    {
        get
        {
            lock (_trava)
            {
                return SemUso() || !_acordando.IsCompleted;
            }
        }
    }

    /// <summary>Marks a use for as long as the result is not disposed. The first use after a rest wakes the database, and every use that arrives meanwhile waits for that same wake.</summary>
    public async Task<IDisposable> UsarAsync()
    {
        Task acordando;
        lock (_trava)
        {
            if (SemUso())
            {
                _acordando = acordar();
            }

            _emCurso++;
            acordando = _acordando;
        }

        var uso = new Uso(this);
        try
        {
            await acordando;
            return uso;
        }
        catch
        {
            uso.Dispose();
            throw;
        }
    }

    private bool SemUso() => semUso is { } limite && _emCurso == 0 && (_ultimoUso is not { } ultimo || tempo.GetElapsedTime(ultimo) >= limite);

    private void Terminar()
    {
        lock (_trava)
        {
            _emCurso--;
            _ultimoUso = tempo.GetTimestamp();
        }
    }

    private sealed class Uso(Repouso repouso) : IDisposable
    {
        private int _terminado;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _terminado, 1) == 0)
            {
                repouso.Terminar();
            }
        }
    }
}

public static class RepousoServices
{
    /// <summary>How long a request waits for the database to wake; past it the request goes on and fails the way it does with the database away.</summary>
    private static readonly TimeSpan LimiteParaAcordar = TimeSpan.FromSeconds(30);

    /// <summary>Registers the rest of the host. <paramref name="semUso"/> is read once, on first use; null means never. Needs <c>AddTenantData</c>.</summary>
    public static IServiceCollection AddRepouso(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> semUso)
    {
        ArgumentNullException.ThrowIfNull(semUso);
        return services.AddSingleton(provider => new Repouso(
            semUso(provider),
            async () =>
            {
                var banco = provider.GetRequiredService<NpgsqlDataSource>();
                banco.Clear(); // connections left from before the rest belong to a server that may have stopped
                _ = await EsperaDoBanco.EsperarAsync(
                    async ct =>
                    {
                        await using var connection = await banco.OpenConnectionAsync(ct);
                    },
                    LimiteParaAcordar);
            },
            TimeProvider.System));
    }

    /// <summary>What a background round asks before it touches the database. False on a host that did not register the rest.</summary>
    public static bool EmRepouso(this IServiceProvider services) => services.GetService<Repouso>()?.EmRepouso ?? false;
}
