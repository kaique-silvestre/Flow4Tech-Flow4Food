using System.Globalization;
using System.Text.Json;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Infrastructure.Audit;

[AuditCatalog]
public static class AuditColdCopyActions
{
    public const string Copiar = "auditoria:copiar-frio";
}

public enum ColdCopyOutcome
{
    Copied,
    AlreadyCopied,
    NoRecords,
    NotClosed,
}

/// <summary>Result of checking a copy. <see cref="Reason"/> is null when valid.</summary>
public sealed record ColdCopyCheck(bool IsValid, string? Reason);

/// <summary>
/// Monthly immutable cold copy of the audit trail (F4-0320, spec "Ciclo de vida dos dados"). The month's records (UTC) go, in sequence order, through <see cref="CamadaFria"/>
/// (encrypted, manifest, read back); the hash of the LAST record of the month is the anchor, kept in <c>auditoria_copia_fria</c> (insert-only for the application credential).
/// NOTHING is deleted from the trail (the application role cannot, and no code here tries); <see cref="AuditChainVerifier"/> keeps reading the database.
/// Idempotent per organization and month: the register row is the lock-protected "done" marker (advisory lock per organization+month, held until the unit ends).
/// <see cref="CheckAsync"/> re-reads the cold file (the layer checks its own manifest and hashes), recomputes every record hash and the links, and compares the last hash with the anchor.
/// </summary>
public sealed class AuditColdCopy(IUnitOfWork unitOfWork, TenantDatabase tenant, CamadaFria cold, IAuditLog audit, IClock clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Month(int year, int month) => string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}");

    public static string Key(Guid organizationId, string month) => $"auditoria/{organizationId:N}/{month}.jsonl";

    public Task<ColdCopyOutcome> CopyMonthAsync(OrganizationContext organization, int year, int month, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var label = Month(year, month);
        var from = new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero);
        var to = from.AddMonths(1);
        return unitOfWork.ExecuteAsync(organization, async ct =>
        {
            if (clock.UtcNow < to)
            {
                return ColdCopyOutcome.NotClosed;
            }

            var transaction = TenantUnitOfWork.Require(organization.OrganizationId);
            await using var context = new AuditContext(transaction);
            var lockKey = $"auditoria-copia-fria:{organization.OrganizationId:D}:{label}";
            await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
            if (await context.CopiasFrias.AsNoTracking().AnyAsync(c => c.Mes == label, ct))
            {
                return ColdCopyOutcome.AlreadyCopied;
            }

            var rows = await context.Registros.AsNoTracking()
                .Where(r => r.OcorridoEm >= from && r.OcorridoEm < to)
                .OrderBy(r => r.Sequencia)
                .ToListAsync(ct);
            if (rows.Count == 0)
            {
                return ColdCopyOutcome.NoRecords;
            }

            var key = Key(organization.OrganizationId, label);
            await cold.ArquivarAsync(organization.OrganizationId, key, [.. rows.Select(r => (r.Sequencia.ToString("D12", CultureInfo.InvariantCulture), JsonSerializer.Serialize(ToLine(r), Json)))], ct);

            var last = rows[^1];
            context.CopiasFrias.Add(new ColdCopyRow
            {
                OrganizacaoId = organization.OrganizationId,
                Mes = label,
                Chave = key,
                Contagem = rows.Count,
                SequenciaInicial = rows[0].Sequencia,
                SequenciaFinal = last.Sequencia,
                AncoraHash = last.Hash,
                CopiadoEm = clock.UtcNow,
            });
            await context.SaveChangesAsync(ct);
            await audit.RecordAsync(
                organization,
                new AuditEntry
                {
                    Action = AuditColdCopyActions.Copiar,
                    ObjectType = "auditoria-copia-fria",
                    ObjectId = label,
                    After = new System.Text.Json.Nodes.JsonObject { ["mes"] = label, ["registros"] = rows.Count, ["ancoraSequencia"] = last.Sequencia },
                },
                ct);
            return ColdCopyOutcome.Copied;
        }, cancellationToken);
    }

    public async Task<ColdCopyCheck> CheckAsync(OrganizationContext organization, int year, int month, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var label = Month(year, month);
        await using var transaction = await tenant.BeginAsync(organization, cancellationToken);
        await using var context = new AuditContext(transaction);
        var copy = await context.CopiasFrias.AsNoTracking().SingleOrDefaultAsync(c => c.Mes == label, cancellationToken);
        if (copy is null)
        {
            return new ColdCopyCheck(false, "no-copy");
        }

        IReadOnlyList<string> lines;
        try
        {
            lines = await cold.LerAsync(organization.OrganizationId, copy.Chave, cancellationToken);
        }
        catch (ArquivoFrioInvalidoException)
        {
            return new ColdCopyCheck(false, "cold-file-invalid");
        }

        if (lines.Count != copy.Contagem)
        {
            return new ColdCopyCheck(false, "count");
        }

        byte[]? previous = null;
        var expected = copy.SequenciaInicial;
        foreach (var text in lines)
        {
            ColdLine? line;
            try
            {
                line = JsonSerializer.Deserialize<ColdLine>(text, Json);
            }
            catch (JsonException)
            {
                return new ColdCopyCheck(false, "unreadable");
            }

            if (line is null || line.Sequencia != expected)
            {
                return new ColdCopyCheck(false, "sequence");
            }

            var hash = AuditHash.Compute(ToData(line));
            if (!Convert.ToHexStringLower(hash).Equals(line.Hash, StringComparison.Ordinal))
            {
                return new ColdCopyCheck(false, "altered");
            }

            if (previous is not null && !string.Equals(line.HashAnterior, Convert.ToHexStringLower(previous), StringComparison.Ordinal))
            {
                return new ColdCopyCheck(false, "link");
            }

            previous = hash;
            expected++;
        }

        if (previous is null || !previous.AsSpan().SequenceEqual(copy.AncoraHash) || expected - 1 != copy.SequenciaFinal)
        {
            return new ColdCopyCheck(false, "anchor");
        }

        // The live trail must still hold the same last record: catches a rewrite with recomputed hashes.
        var live = await context.Registros.AsNoTracking().Where(r => r.Sequencia == copy.SequenciaFinal).Select(r => r.Hash).SingleOrDefaultAsync(cancellationToken);
        return live is not null && live.AsSpan().SequenceEqual(copy.AncoraHash) && live.AsSpan().SequenceEqual(previous)
            ? new ColdCopyCheck(true, null)
            : new ColdCopyCheck(false, "live-trail");
    }

    private static ColdLine ToLine(AuditRow r) => new(
        r.Id, r.OrganizacaoId, r.UnidadeId, r.UsuarioId, r.SessaoId, r.AdministradorId, r.Acao, r.ObjetoTipo, r.ObjetoId,
        r.Antes, r.Depois, r.Resultado, r.CorrelationId, r.OcorridoEm, r.Sequencia,
        r.HashAnterior is null ? null : Convert.ToHexStringLower(r.HashAnterior), Convert.ToHexStringLower(r.Hash));

    private static AuditRecordData ToData(ColdLine l) => new(
        l.Id, l.OrganizacaoId, l.UnidadeId, l.UsuarioId, l.SessaoId, l.Acao, l.ObjetoTipo, l.ObjetoId,
        AuditHash.CanonicalJson(l.Antes), AuditHash.CanonicalJson(l.Depois), l.Resultado, l.CorrelationId, l.OcorridoEm, l.Sequencia,
        l.HashAnterior is null ? null : Convert.FromHexString(l.HashAnterior), l.AdministradorId);

    private sealed record ColdLine(
        Guid Id, Guid OrganizacaoId, Guid? UnidadeId, Guid? UsuarioId, Guid? SessaoId, Guid? AdministradorId, string Acao, string? ObjetoTipo, string? ObjetoId,
        string? Antes, string? Depois, string Resultado, string CorrelationId, DateTimeOffset OcorridoEm, long Sequencia, string? HashAnterior, string Hash);
}

/// <summary>Monthly job (F4-0320), behind <see cref="IBackgroundJobs"/>. OFF by default: the handler does nothing unless <c>enabled</c> (config flag <c>AUDIT_COLD_COPY_ENABLED</c>, read by whoever wires it) is true.</summary>
public static class AuditColdCopyJobs
{
    public const string CopyMonthType = "auditoria.copia-fria-mensal";

    public static Job CopyMonth(OrganizationContext organization, int year, int month) =>
        new(organization, CopyMonthType, JsonSerializer.Serialize(new { year, month }));

    public static JobHandler Handler(AuditColdCopy copy, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(copy);
        return async (job, cancellationToken) =>
        {
            if (!enabled || !string.Equals(job.Type, CopyMonthType, StringComparison.Ordinal))
            {
                return;
            }

            using var payload = JsonDocument.Parse(job.Payload);
            await copy.CopyMonthAsync(job.Organization, payload.RootElement.GetProperty("year").GetInt32(), payload.RootElement.GetProperty("month").GetInt32(), cancellationToken);
        };
    }
}
