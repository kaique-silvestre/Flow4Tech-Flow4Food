using System.Security.Cryptography;
using Flow4Tech.Infrastructure.Audit;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Isolation.Tests;
using Flow4Tech.Kernel;
using Npgsql;
using static Flow4Tech.Isolation.Tests.TestDatabase;

namespace Flow4Tech.Audit.Tests;

/// <summary>F4-0320: monthly cold copy of the audit trail, against real PostgreSQL and the disk cold layer.</summary>
[Collection(PostgresDefinition.Name)]
public sealed class AuditColdCopyIntegrationTests(PostgresFixture postgres) : IDisposable
{
    private static readonly OrganizationContext A = Ctx(OrgA);
    private static readonly OrganizationContext B = Ctx(OrgB);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "f4-cold-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private async Task<(AuditEnv Env, AuditColdCopy Copy)> SeededAsync()
    {
        var env = await AuditEnv.CreateAsync(postgres);
        env.Clock.UtcNow = new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
        await env.RecordInUnitOfWorkAsync(A, AuditEnv.Entry("out"));
        env.Clock.UtcNow = new DateTimeOffset(2026, 11, 2, 12, 0, 0, 123, 456, TimeSpan.Zero);
        for (var i = 1; i <= 4; i++)
        {
            await env.RecordInUnitOfWorkAsync(A, AuditEnv.Entry("nov" + i));
        }

        await env.RecordInUnitOfWorkAsync(B, AuditEnv.Entry("b"));
        env.Clock.UtcNow = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        await env.RecordInUnitOfWorkAsync(A, AuditEnv.Entry("dez"));
        var cold = new CamadaFria(new ArmazenamentoFrioEmDisco(_dir), RandomNumberGenerator.GetBytes(32));
        return (env, new AuditColdCopy(env.Uow, env.Tenant, cold, env.Log, env.Clock));
    }

    [Fact]
    public async Task A_known_month_is_copied_and_checks_against_its_anchor_and_nothing_is_deleted()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        var before = await env.ChainAsync(A);

        Assert.Equal(ColdCopyOutcome.Copied, await copy.CopyMonthAsync(A, 2026, 11));

        Assert.True((await copy.CheckAsync(A, 2026, 11)).IsValid);
        var after = await env.ChainAsync(A);
        Assert.Equal(before, after.Take(before.Count).ToList()); // the trail is untouched; only the copy's own audit record was appended
        Assert.Equal(before.Count + 1, after.Count);
        Assert.Equal(1, await AuditEnv.ScalarAsync(env.App, A, "SELECT count(*) FROM auditoria_copia_fria WHERE mes = '2026-11' AND ancora_hash = (SELECT hash FROM auditoria_registros WHERE sequencia = 5) AND sequencia_inicial = 2 AND sequencia_final = 5 AND contagem = 4"));
        Assert.Equal(0, await AuditEnv.ScalarAsync(env.App, B, "SELECT count(*) FROM auditoria_copia_fria")); // RLS: the other organization sees nothing
        Assert.True((await env.Verifier.VerifyAsync(A)).IsValid); // the verifier still reads the database
    }

    [Fact]
    public async Task Copying_the_same_month_twice_changes_nothing()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        await copy.CopyMonthAsync(A, 2026, 11);
        var files = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Select(f => (f, File.ReadAllBytes(f))).ToList();
        var records = await env.CountAsync(A);

        Assert.Equal(ColdCopyOutcome.AlreadyCopied, await copy.CopyMonthAsync(A, 2026, 11));

        Assert.Equal(records, await env.CountAsync(A));
        Assert.Equal(1, await AuditEnv.ScalarAsync(env.App, A, "SELECT count(*) FROM auditoria_copia_fria"));
        Assert.All(files, f => Assert.Equal(f.Item2, File.ReadAllBytes(f.f)));
    }

    [Fact]
    public async Task A_month_without_records_is_not_copied()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;

        Assert.Equal(ColdCopyOutcome.NoRecords, await copy.CopyMonthAsync(A, 2026, 9));
        Assert.Equal(0, await AuditEnv.ScalarAsync(env.App, A, "SELECT count(*) FROM auditoria_copia_fria"));
        Assert.False((await copy.CheckAsync(A, 2026, 9)).IsValid);
    }

    [Fact]
    public async Task A_tampered_cold_file_is_detected()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        await copy.CopyMonthAsync(A, 2026, 11);
        var file = Directory.GetFiles(_dir, "*.jsonl", SearchOption.AllDirectories).Single();
        var bytes = await File.ReadAllBytesAsync(file);
        bytes[^20] ^= 0xFF;
        await File.WriteAllBytesAsync(file, bytes);

        var check = await copy.CheckAsync(A, 2026, 11);

        Assert.False(check.IsValid);
        Assert.Equal("cold-file-invalid", check.Reason);
    }

    [Fact]
    public async Task A_rewritten_anchor_is_detected()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        await copy.CopyMonthAsync(A, 2026, 11);
        await env.OwnerExecAsync(A, "UPDATE auditoria_copia_fria SET ancora_hash = sha256('x'::bytea)");

        var check = await copy.CheckAsync(A, 2026, 11);

        Assert.False(check.IsValid);
        Assert.Equal("anchor", check.Reason);
    }

    [Fact]
    public async Task The_application_credential_cannot_change_or_delete_a_copy_record()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        await copy.CopyMonthAsync(A, 2026, 11);

        await Assert.ThrowsAsync<PostgresException>(() => AuditEnv.ScalarAsync(env.App, A, "UPDATE auditoria_copia_fria SET contagem = 1"));
        await Assert.ThrowsAsync<PostgresException>(() => AuditEnv.ScalarAsync(env.App, A, "DELETE FROM auditoria_copia_fria"));
    }

    [Fact]
    public async Task The_job_copies_only_when_enabled()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        foreach (var enabled in new[] { false, true })
        {
            var jobs = new InProcessBackgroundJobs();
            await jobs.StartAsync(AuditColdCopyJobs.Handler(copy, enabled));
            await jobs.EnqueueAsync(AuditColdCopyJobs.CopyMonth(A, 2026, 11));
            await jobs.StopAsync();
            Assert.Equal(enabled ? 1 : 0, await AuditEnv.ScalarAsync(env.App, A, "SELECT count(*) FROM auditoria_copia_fria"));
        }
    }

    [Fact]
    public async Task A_month_not_yet_over_is_refused()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;

        Assert.Equal(ColdCopyOutcome.NotClosed, await copy.CopyMonthAsync(A, 2026, 12));
        Assert.Equal(0, await AuditEnv.ScalarAsync(env.App, A, "SELECT count(*) FROM auditoria_copia_fria"));
    }

    [Fact]
    public async Task A_rewritten_live_trail_is_detected()
    {
        var (env, copy) = await SeededAsync();
        await using var _ = env;
        await copy.CopyMonthAsync(A, 2026, 11);
        await env.OwnerExecAsync(A, "UPDATE auditoria_registros SET hash = sha256('y'::bytea) WHERE sequencia = 5");

        var check = await copy.CheckAsync(A, 2026, 11);

        Assert.False(check.IsValid);
        Assert.Equal("live-trail", check.Reason);
    }
}
