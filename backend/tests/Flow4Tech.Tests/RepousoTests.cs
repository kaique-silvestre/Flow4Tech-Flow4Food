using System.Net.Sockets;
using Flow4Tech.Infrastructure.Data;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0384: when the host rests, when a use wakes the database, and how long it waits for it.</summary>
public sealed class RepousoTests
{
    private static readonly TimeSpan SemUso = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Without_a_limit_the_host_never_rests_and_never_wakes_anything()
    {
        var despertar = new Despertar();
        var repouso = new Repouso(null, despertar.AcordarAsync, new Relogio());

        Assert.False(repouso.EmRepouso);
        using (await repouso.UsarAsync())
        {
            Assert.False(repouso.EmRepouso);
        }

        Assert.Equal(0, despertar.Vezes);
    }

    [Fact]
    public async Task It_rests_from_the_start_and_again_after_the_limit_without_a_use()
    {
        var relogio = new Relogio();
        var despertar = new Despertar();
        var repouso = new Repouso(SemUso, despertar.AcordarAsync, relogio);
        Assert.True(repouso.EmRepouso);

        (await repouso.UsarAsync()).Dispose();
        Assert.False(repouso.EmRepouso);
        relogio.Avancar(SemUso - TimeSpan.FromSeconds(1));
        Assert.False(repouso.EmRepouso);
        (await repouso.UsarAsync()).Dispose();
        Assert.Equal(1, despertar.Vezes);

        relogio.Avancar(SemUso);
        Assert.True(repouso.EmRepouso);
        (await repouso.UsarAsync()).Dispose();
        Assert.Equal(2, despertar.Vezes);
    }

    [Fact]
    public async Task A_long_use_keeps_it_awake_and_the_limit_counts_from_its_end()
    {
        var relogio = new Relogio();
        var repouso = new Repouso(SemUso, () => Task.CompletedTask, relogio);

        var uso = await repouso.UsarAsync();
        relogio.Avancar(SemUso * 3);
        Assert.False(repouso.EmRepouso);
        uso.Dispose();
        uso.Dispose();
        Assert.False(repouso.EmRepouso);
        relogio.Avancar(SemUso);
        Assert.True(repouso.EmRepouso);
    }

    [Fact]
    public async Task Uses_that_arrive_together_share_one_wake_and_the_rounds_wait_for_it_too()
    {
        var acordou = new TaskCompletionSource();
        var despertar = new Despertar(acordou.Task);
        var repouso = new Repouso(SemUso, despertar.AcordarAsync, new Relogio());

        var primeiro = repouso.UsarAsync();
        var segundo = repouso.UsarAsync();
        Assert.False(primeiro.IsCompleted);
        Assert.False(segundo.IsCompleted);
        Assert.True(repouso.EmRepouso);

        acordou.SetResult();
        using var a = await primeiro;
        using var b = await segundo;
        Assert.Equal(1, despertar.Vezes);
        Assert.False(repouso.EmRepouso);
    }

    [Fact]
    public async Task The_wait_tries_again_while_the_database_is_waking()
    {
        var tentativas = 0;
        var acordou = await EsperaDoBanco.EsperarAsync(
            _ => ++tentativas < 3 ? throw new NpgsqlException("refused", new SocketException((int)SocketError.ConnectionRefused)) : Task.CompletedTask,
            TimeSpan.FromSeconds(30));

        Assert.True(acordou);
        Assert.Equal(3, tentativas);
    }

    [Fact]
    public async Task The_wait_gives_up_at_the_limit_and_at_once_when_waiting_does_not_help()
    {
        Assert.False(await EsperaDoBanco.EsperarAsync(_ => throw new NpgsqlException("refused", new SocketException((int)SocketError.ConnectionRefused)), TimeSpan.FromMilliseconds(600)));

        var tentativas = 0;
        Assert.False(await EsperaDoBanco.EsperarAsync(
            _ =>
            {
                tentativas++;
                throw new PostgresException("password authentication failed", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword);
            },
            TimeSpan.FromSeconds(30)));
        Assert.Equal(1, tentativas);
    }

    private sealed class Despertar(Task? ate = null)
    {
        public int Vezes { get; private set; }

        public Task AcordarAsync()
        {
            Vezes++;
            return ate ?? Task.CompletedTask;
        }
    }

    private sealed class Relogio : TimeProvider
    {
        private long _agora = 1;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _agora;

        public void Avancar(TimeSpan tempo) => _agora += tempo.Ticks;
    }
}
