using System.Diagnostics;
using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// Waits for a database that is asleep or starting (F4-0384): the hosting platform stops an idle PostgreSQL and starts it again on the next connection, which is refused, times out or gets
/// 57P03 ("the database system is starting up") until the server is up.
/// </summary>
public static class EsperaDoBanco
{
    private static readonly TimeSpan PorTentativa = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Pausa = TimeSpan.FromMilliseconds(250);

    /// <summary>True as soon as a connection opens. False when <paramref name="limite"/> passes, or at once when the failure is not a matter of waiting (a wrong password, for example).</summary>
    public static async Task<bool> EsperarAsync(Func<CancellationToken, Task> conectar, TimeSpan limite, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conectar);
        var inicio = Stopwatch.GetTimestamp();
        while (true)
        {
            using var tentativa = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            tentativa.CancelAfter(PorTentativa);
            try
            {
                await conectar(tentativa.Token);
                return true;
            }
            catch (NpgsqlException ex) when (!ex.IsTransient)
            {
                return false;
            }
            catch (Exception ex) when (ex is NpgsqlException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                if (Stopwatch.GetElapsedTime(inicio) + Pausa >= limite)
                {
                    return false;
                }
            }

            await Task.Delay(Pausa, cancellationToken);
        }
    }

    /// <summary>The same wait for a plain connection string (the migrator, whose deploy may find the database asleep).</summary>
    public static Task<bool> EsperarAsync(string connectionString, TimeSpan limite, CancellationToken cancellationToken = default) =>
        EsperarAsync(
            async ct =>
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(ct);
            },
            limite,
            cancellationToken);
}
