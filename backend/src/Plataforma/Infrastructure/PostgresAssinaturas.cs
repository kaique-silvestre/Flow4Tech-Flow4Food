using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>The subscription on the organization's row through the platform role's functions (migration 0400): reads under each organization's own context, one write door that checks the state.</summary>
internal sealed class PostgresAssinaturasDaOrganizacao(CrossTenantDatabase database) : IAssinaturasDaOrganizacao
{
    public async Task<IReadOnlyList<AssinaturaLida>> LerAsync(Guid? organizacaoId, CancellationToken cancellationToken) =>
        [.. (await database.AssinaturasAsync(organizacaoId, cancellationToken)).Select(l => new AssinaturaLida(
            l.Id,
            new AssinaturaDaOrganizacao(l.Estado, l.Modo, l.Desde, l.Motivo, l.TesteFim, l.PeriodoPagoAte, l.ToleranciaDias, l.ExcecaoAte, l.LeituraAte),
            l.SuspensaEm is not null))];

    public Task<bool> GravarAsync(Guid organizacaoId, string estadoEsperado, AssinaturaDaOrganizacao nova, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nova);
        return database.GravarAssinaturaAsync(
            organizacaoId,
            estadoEsperado,
            new AssinaturaLinha(organizacaoId, nova.Estado, nova.Modo, nova.Desde, nova.Motivo, nova.TesteFim, nova.PeriodoPagoAte, nova.ToleranciaDias, nova.ExcecaoAte, nova.LeituraAte, null),
            cancellationToken);
    }

    public async Task<IReadOnlyList<AssinaturaDevida>> DevidasAsync(DateTimeOffset agora, CancellationToken cancellationToken) =>
        [.. (await database.AssinaturasDevidasAsync(agora, cancellationToken)).Select(l => new AssinaturaDevida(l.OrganizacaoId, l.Razao))];
}

internal sealed class AgendamentoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public string Para { get; set; } = "";

    public string? Modo { get; set; }

    public DateTimeOffset Quando { get; set; }

    public string Motivo { get; set; } = "";

    public string Origem { get; set; } = "";

    public Guid? CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public string Situacao { get; set; } = "";
}

/// <summary>The schedule on <c>plataforma_assinatura_agendamentos</c>, on the transaction of the platform unit of work in progress.</summary>
internal sealed class PostgresAgendamentosDaAssinatura : IAgendamentosDaAssinatura
{
    public async Task<IReadOnlyList<Agendamento>> PendentesAsync(Guid organizacaoId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AgendamentoRow>(
            $"""
            SELECT id AS "Id", organizacao_id AS "OrganizacaoId", para AS "Para", modo AS "Modo", quando AS "Quando", motivo AS "Motivo", origem AS "Origem",
                   criado_por AS "CriadoPor", criado_em AS "CriadoEm", situacao AS "Situacao"
              FROM plataforma_assinatura_agendamentos WHERE organizacao_id = {organizacaoId} AND situacao = 'pendente' ORDER BY quando, id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapear)];
    }

    public async Task<IReadOnlyList<Agendamento>> VencidosAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AgendamentoRow>(
            $"""
            SELECT id AS "Id", organizacao_id AS "OrganizacaoId", para AS "Para", modo AS "Modo", quando AS "Quando", motivo AS "Motivo", origem AS "Origem",
                   criado_por AS "CriadoPor", criado_em AS "CriadoEm", situacao AS "Situacao"
              FROM plataforma_assinatura_agendamentos WHERE situacao = 'pendente' AND quando <= {agora} ORDER BY quando, id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Mapear)];
    }

    public async Task<Agendamento?> ObterAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AgendamentoRow>(
            $"""
            SELECT id AS "Id", organizacao_id AS "OrganizacaoId", para AS "Para", modo AS "Modo", quando AS "Quando", motivo AS "Motivo", origem AS "Origem",
                   criado_por AS "CriadoPor", criado_em AS "CriadoEm", situacao AS "Situacao"
              FROM plataforma_assinatura_agendamentos WHERE id = {id}
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : Mapear(linhas[0]);
    }

    public async Task<bool> InserirAsync(Agendamento agendamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var n = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_assinatura_agendamentos (id, organizacao_id, para, modo, quando, motivo, origem, criado_por, criado_em)
            VALUES ({agendamento.Id}, {agendamento.OrganizacaoId}, {agendamento.Para}, {agendamento.Modo}, {agendamento.Quando}, {agendamento.Motivo}, {agendamento.Origem}, {agendamento.CriadoPor}, {agendamento.CriadoEm})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        return n == 1;
    }

    public async Task<bool> ResolverAsync(Guid id, string situacao, DateTimeOffset em, Guid? por, string? motivo, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var n = await context.Database.ExecuteSqlAsync(
            $"UPDATE plataforma_assinatura_agendamentos SET situacao = {situacao}, resolvido_em = {em}, resolvido_por = {por}, resolvido_motivo = {motivo} WHERE id = {id} AND situacao = 'pendente'",
            cancellationToken);
        return n == 1;
    }

    private static Agendamento Mapear(AgendamentoRow r) => new(r.Id, r.OrganizacaoId, r.Para, r.Modo, r.Quando, r.Motivo, r.Origem, r.CriadoPor, r.CriadoEm, r.Situacao);
}

internal sealed class EventoDaAssinaturaRow
{
    public DateTimeOffset Em { get; set; }

    public string Por { get; set; } = "";

    public string Acao { get; set; } = "";

    public string? Antes { get; set; }

    public string? Depois { get; set; }
}

/// <summary>The history of the subscription: the platform trail of the organization, only the successful acts of <c>assinatura:*</c>, newest first.</summary>
internal sealed class PostgresHistoricoDaAssinatura : IHistoricoDaAssinatura
{
    public async Task<IReadOnlyList<EventoDaAssinatura>> ListarAsync(Guid organizacaoId, int maximo, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var id = organizacaoId.ToString("D");
        var linhas = await context.Database.SqlQuery<EventoDaAssinaturaRow>(
            $"""
            SELECT a.em AS "Em", COALESCE(d.nome, 'Sistema') AS "Por", a.acao AS "Acao", a.antes AS "Antes", a.depois AS "Depois"
              FROM plataforma_auditoria a LEFT JOIN plataforma_administradores d ON d.id = a.administrador_id
             WHERE a.objeto_tipo = 'organizacao' AND a.objeto_id = {id} AND a.acao LIKE 'assinatura:%' AND a.resultado = 'sucesso'
             ORDER BY a.sequencia DESC LIMIT {maximo}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new EventoDaAssinatura(l.Em, l.Por, l.Acao, Texto(l.Depois, "de") ?? Texto(l.Antes, "estado"), Texto(l.Depois, "para") ?? Texto(l.Depois, "estado"), Texto(l.Depois, "motivo"), l.Antes, l.Depois))];
    }

    private static string? Texto(string? json, string campo)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(json);
            return documento.RootElement.ValueKind == JsonValueKind.Object && documento.RootElement.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
