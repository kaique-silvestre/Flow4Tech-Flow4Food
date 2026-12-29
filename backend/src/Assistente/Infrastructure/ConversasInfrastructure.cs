using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Assistente.Infrastructure;

internal sealed class ConversaRow
{
    public Guid Id { get; set; }

    public string Titulo { get; set; } = "";

    public DateTimeOffset UsadaEm { get; set; }
}

internal sealed class TrocaRow
{
    public Guid Id { get; set; }

    public string Pergunta { get; set; } = "";

    public string Resposta { get; set; } = "";

    public string[] Telas { get; set; } = [];

    public string Estado { get; set; } = "";

    public string? Falha { get; set; }

    public DateTimeOffset CriadaEm { get; set; }
}

/// <summary>The conversations on PostgreSQL. RLS keeps the organization; the person and the unit are in every statement that takes an id from outside. The two that do not name them take ids this server has just checked or made.</summary>
internal sealed class PostgresConversasStore : IConversasStore
{
    public async Task<IReadOnlyList<Conversa>> ListarAsync(DonoDaConversa dono, DateTimeOffset desde, int maximo, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var linhas = await context.Database.SqlQuery<ConversaRow>(
            $"""
            SELECT id AS "Id", titulo AS "Titulo", usada_em AS "UsadaEm" FROM assistente_conversas
             WHERE unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId} AND usada_em >= {desde}
             ORDER BY usada_em DESC, id DESC LIMIT {maximo}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new Conversa(l.Id, l.Titulo, l.UsadaEm))];
    }

    public async Task<Conversa?> LerAsync(DonoDaConversa dono, Guid conversaId, DateTimeOffset desde, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var linhas = await context.Database.SqlQuery<ConversaRow>(
            $"""
            SELECT id AS "Id", titulo AS "Titulo", usada_em AS "UsadaEm" FROM assistente_conversas
             WHERE id = {conversaId} AND unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId} AND usada_em >= {desde}
            """).ToListAsync(cancellationToken);
        return linhas.SingleOrDefault() is { } l ? new Conversa(l.Id, l.Titulo, l.UsadaEm) : null;
    }

    public async Task<IReadOnlyList<Troca>> TrocasAsync(DonoDaConversa dono, Guid conversaId, int maximo, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var linhas = await context.Database.SqlQuery<TrocaRow>(
            $"""
            SELECT t.id AS "Id", t.pergunta AS "Pergunta", t.resposta AS "Resposta", t.telas AS "Telas", t.estado AS "Estado", t.falha AS "Falha", t.criada_em AS "CriadaEm"
              FROM assistente_trocas t JOIN assistente_conversas c ON c.organizacao_id = t.organizacao_id AND c.id = t.conversa_id
             WHERE c.id = {conversaId} AND c.unidade_id = {dono.UnitId} AND c.conta_id = {dono.ContaId}
             ORDER BY t.id DESC LIMIT {maximo}
            """).ToListAsync(cancellationToken);
        linhas.Reverse();
        return [.. linhas.Select(l => new Troca(l.Id, l.Pergunta, l.Resposta, l.Telas, Enum.Parse<EstadoDaTroca>(l.Estado, ignoreCase: true), l.Falha, l.CriadaEm))];
    }

    public async Task CriarAsync(DonoDaConversa dono, Conversa conversa, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assistente_conversas (id, organizacao_id, unidade_id, conta_id, titulo, criada_em, usada_em)
            VALUES ({conversa.Id}, {dono.OrganizationId}, {dono.UnitId}, {dono.ContaId}, {conversa.Titulo}, {conversa.UsadaEm}, {conversa.UsadaEm})
            """,
            cancellationToken);
    }

    public async Task PerguntarAsync(DonoDaConversa dono, Guid conversaId, Guid trocaId, string pergunta, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        await context.Database.ExecuteSqlAsync(
            $"UPDATE assistente_conversas SET usada_em = {agora} WHERE id = {conversaId} AND unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId}", cancellationToken);
        await context.Database.ExecuteSqlAsync($"UPDATE assistente_trocas SET estado = 'interrompida' WHERE conversa_id = {conversaId} AND estado = 'andamento'", cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assistente_trocas (id, organizacao_id, conversa_id, pergunta, estado, criada_em)
            VALUES ({trocaId}, {dono.OrganizationId}, {conversaId}, {pergunta}, 'andamento', {agora})
            """,
            cancellationToken);
    }

    public async Task EncerrarAsync(DonoDaConversa dono, Guid trocaId, string resposta, IReadOnlyList<string> telas, EstadoDaTroca estado, string? falha, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var (novo, enderecos) = (Nome(estado), telas.ToArray());
        await context.Database.ExecuteSqlAsync(
            $"""
            UPDATE assistente_trocas SET resposta = {resposta}, telas = {enderecos}::text[],
                   estado = CASE estado WHEN 'andamento' THEN {novo}::text ELSE estado END,
                   falha = CASE estado WHEN 'andamento' THEN {falha}::text ELSE falha END
             WHERE id = {trocaId}
            """,
            cancellationToken);
    }

    public async Task<bool> ApagarAsync(DonoDaConversa dono, Guid conversaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        return await context.Database.ExecuteSqlAsync($"DELETE FROM assistente_conversas WHERE id = {conversaId} AND unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId}", cancellationToken) > 0;
    }

    public async Task<int> ApagarVencidasAsync(OrganizationContext unidade, DateTimeOffset limite, CancellationToken cancellationToken)
    {
        await using var context = Contexto(unidade.OrganizationId);
        return await context.Database.ExecuteSqlAsync($"DELETE FROM assistente_conversas WHERE unidade_id = {unidade.UnitId} AND usada_em < {limite}", cancellationToken);
    }

    private static string Nome(EstadoDaTroca estado) => estado switch
    {
        EstadoDaTroca.Andamento => "andamento",
        EstadoDaTroca.Completa => "completa",
        EstadoDaTroca.Interrompida => "interrompida",
        _ => "falhou",
    };

    private static AssistenteDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

internal sealed class UnidadesComConversas(AssistantUnitsDatabase unidades) : IUnidadesComConversas
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Deletes the expired conversations every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one.</summary>
internal sealed class RodadaDasConversas(Func<ConversasDoAssistente> conversas, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : BackgroundService
{
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next one tries again.")]
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (intervalo() is not { } cada)
        {
            return;
        }

        using var relogio = new PeriodicTimer(cada);
        try
        {
            while (await relogio.WaitForNextTickAsync(stoppingToken))
            {
                if (emRepouso())
                {
                    continue;
                }

                try
                {
                    await conversas().ApagarVencidasAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    log.Write(LogSeverity.Error, "assistente.limpeza-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The host is stopping.
        }
    }
}
