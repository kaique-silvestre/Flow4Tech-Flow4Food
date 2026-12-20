using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class AuditoriaRow
{
    public Guid Id { get; set; }

    public long Sequencia { get; set; }

    public Guid? AdministradorId { get; set; }

    public string Acao { get; set; } = "";

    public string Resultado { get; set; } = "";

    public string? ObjetoTipo { get; set; }

    public string? ObjetoId { get; set; }

    public string? Antes { get; set; }

    public string? Depois { get; set; }

    public string? Ip { get; set; }

    public string? Correlacao { get; set; }

    public DateTimeOffset Em { get; set; }

    public string HashAnterior { get; set; } = "";

    public string Hash { get; set; } = "";
}

internal sealed class UltimoRegistroRow
{
    public long Sequencia { get; set; }

    public string Hash { get; set; } = "";
}

/// <summary>
/// The platform trail on PostgreSQL: append-only by privilege (the platform role has SELECT and INSERT only), hash chained (<see cref="CadeiaDeAuditoria"/>). Writers serialize on ONE transaction advisory lock
/// held until commit, so two administrators never read the same previous record; <c>UNIQUE (sequencia)</c> is the backstop. Keep the units that audit short.
/// </summary>
internal sealed class PostgresAuditoriaDaPlataforma(PlatformUnitOfWork unidade, IClock clock) : IAuditoriaDaPlataforma
{
    public async Task RegistrarAsync(AuditEntry entrada, string? ip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        AuditEntryRules.EnsureValid(entrada);
        await AnexarAsync(PlatformUnitOfWork.Require(), entrada, ip, cancellationToken);
    }

    public async Task RegistrarIsoladoAsync(AuditEntry entrada, string? ip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        AuditEntryRules.EnsureValid(entrada);
        if (PlatformUnitOfWork.InProgress)
        {
            throw new InvalidOperationException("A detached platform audit record cannot be written inside a unit of work: it would contend for the chain lock held by the unit's own records.");
        }

        await unidade.ExecuteAsync(async ct =>
        {
            await AnexarAsync(PlatformUnitOfWork.Require(), entrada, ip, ct);
            return true;
        }, cancellationToken);
    }

    public async Task<ResultadoDaVerificacao> VerificarAsync(CancellationToken cancellationToken) =>
        await unidade.ExecuteAsync(
            async ct =>
            {
                await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
                var linhas = await context.Database.SqlQuery<AuditoriaRow>(
                    $"""
                    SELECT id AS "Id", sequencia AS "Sequencia", administrador_id AS "AdministradorId", acao AS "Acao", resultado AS "Resultado", objeto_tipo AS "ObjetoTipo", objeto_id AS "ObjetoId",
                           antes AS "Antes", depois AS "Depois", ip AS "Ip", correlacao AS "Correlacao", em AS "Em", hash_anterior AS "HashAnterior", hash AS "Hash"
                      FROM plataforma_auditoria ORDER BY sequencia
                    """).ToListAsync(ct);
                return CadeiaDeAuditoria.Verificar(linhas.Select(l => new RegistroDeAuditoriaDaPlataforma(l.Id, l.Sequencia, l.AdministradorId, l.Acao, l.Resultado, l.ObjetoTipo, l.ObjetoId, l.Antes, l.Depois, l.Ip, l.Correlacao, l.Em, l.HashAnterior, l.Hash)));
            },
            cancellationToken);

    private async Task AnexarAsync(PlatformTransaction transaction, AuditEntry entrada, string? ip, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(transaction);
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended('plataforma:auditoria', 0))", cancellationToken);
        var ultimos = await context.Database.SqlQuery<UltimoRegistroRow>($"""SELECT sequencia AS "Sequencia", hash AS "Hash" FROM plataforma_auditoria ORDER BY sequencia DESC LIMIT 1""").ToListAsync(cancellationToken);
        var agora = clock.UtcNow;
        var registro = new RegistroDeAuditoriaDaPlataforma(
            EntityId.New().Value,
            (ultimos.Count == 0 ? 0 : ultimos[0].Sequencia) + 1,
            entrada.UserId,
            entrada.Action,
            Resultado(entrada.Result),
            entrada.ObjectType,
            entrada.ObjectId,
            entrada.Before?.ToJsonString(),
            entrada.After?.ToJsonString(),
            ip,
            Correlation.Current,
            new DateTimeOffset(agora.UtcTicks - (agora.UtcTicks % 10), TimeSpan.Zero), // the precision of timestamptz: what is hashed is what comes back
            ultimos.Count == 0 ? CadeiaDeAuditoria.Genesis : ultimos[0].Hash,
            string.Empty);
        var hash = CadeiaDeAuditoria.CalcularHash(registro);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_auditoria (id, sequencia, administrador_id, acao, resultado, objeto_tipo, objeto_id, antes, depois, ip, correlacao, em, hash_anterior, hash)
            VALUES ({registro.Id}, {registro.Sequencia}, {registro.AdministradorId}, {registro.Acao}, {registro.Resultado}, {registro.ObjetoTipo}, {registro.ObjetoId}, {registro.Antes}, {registro.Depois}, {registro.Ip}, {registro.Correlacao}, {registro.Em}, {registro.HashAnterior}, {hash})
            """,
            cancellationToken);
    }

    private static string Resultado(AuditResult resultado) => resultado switch
    {
        AuditResult.Sucesso => "sucesso",
        AuditResult.Negado => "negado",
        AuditResult.Falha => "falha",
        _ => throw new ArgumentOutOfRangeException(nameof(resultado)),
    };
}
