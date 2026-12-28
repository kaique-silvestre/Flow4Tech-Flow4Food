using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Assistente.Infrastructure;

internal sealed class PropostaRow
{
    public Guid Id { get; set; }

    public Guid TrocaId { get; set; }

    public Guid SessaoId { get; set; }

    public string Acao { get; set; } = "";

    public Guid ComandaId { get; set; }

    public int? Versao { get; set; }

    public Guid? DependeDe { get; set; }

    public string Dados { get; set; } = "";

    public string Cartao { get; set; } = "";

    public string Pedido { get; set; } = "";

    public string Modelo { get; set; } = "";

    public string Estado { get; set; } = "";

    public DateTimeOffset VenceEm { get; set; }
}

/// <summary>The cards on PostgreSQL. RLS keeps the organization; the person and the unit are in every statement that takes an id from outside.</summary>
internal sealed class PostgresPropostasStore : IPropostasStore
{
    public async Task<Proposta?> CriarAsync(DonoDaConversa dono, Guid sessaoId, OrigemDaProposta origem, PropostaNova nova, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var (dados, cartao, vence) = (nova.Dados.ToJsonString(), JsonSerializer.Serialize(nova.Cartao, JsonSerializerOptions.Web), agora + RegrasDaProposta.Validade);
        var acao = nova.Acao;
        var gravadas = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO propostas_do_assistente (id, organizacao_id, unidade_id, conta_id, sessao_id, troca_id, acao, comanda_id, versao, depende_de, dados, cartao, pedido, modelo, estado, criada_em, vence_em)
            SELECT {nova.Id}, {dono.OrganizationId}, {dono.UnitId}, {dono.ContaId}, {sessaoId}, t.id, {acao}, {nova.ComandaId}, {nova.Versao}::integer, {nova.DependeDe}::uuid, {dados}::jsonb, {cartao}::jsonb,
                   {origem.Pedido}, {origem.Modelo}, 'pendente', {agora}, {vence}
              FROM assistente_trocas t WHERE t.id = {origem.TrocaId}
            """,
            cancellationToken);
        return gravadas == 0
            ? null
            : new Proposta(nova.Id, origem.TrocaId, sessaoId, acao, nova.ComandaId, nova.Versao, nova.DependeDe, nova.Dados, nova.Cartao, origem.Pedido, origem.Modelo, EstadoDaProposta.Pendente, vence);
    }

    public async Task<IReadOnlyList<Proposta>> DaConversaAsync(DonoDaConversa dono, Guid conversaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var linhas = await context.Database.SqlQuery<PropostaRow>(
            $"""
            SELECT p.id AS "Id", p.troca_id AS "TrocaId", p.sessao_id AS "SessaoId", p.acao AS "Acao", p.comanda_id AS "ComandaId", p.versao AS "Versao", p.depende_de AS "DependeDe", p.dados::text AS "Dados",
                   p.cartao::text AS "Cartao", p.pedido AS "Pedido", p.modelo AS "Modelo", p.estado AS "Estado", p.vence_em AS "VenceEm"
              FROM propostas_do_assistente p JOIN assistente_trocas t ON t.organizacao_id = p.organizacao_id AND t.id = p.troca_id
             WHERE t.conversa_id = {conversaId} AND p.unidade_id = {dono.UnitId} AND p.conta_id = {dono.ContaId}
             ORDER BY p.criada_em, p.id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(Ler)];
    }

    public async Task<Proposta?> TravarAsync(DonoDaConversa dono, Guid id, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var linhas = await context.Database.SqlQuery<PropostaRow>(
            $"""
            SELECT id AS "Id", troca_id AS "TrocaId", sessao_id AS "SessaoId", acao AS "Acao", comanda_id AS "ComandaId", versao AS "Versao", depende_de AS "DependeDe", dados::text AS "Dados",
                   cartao::text AS "Cartao", pedido AS "Pedido", modelo AS "Modelo", estado AS "Estado", vence_em AS "VenceEm"
              FROM propostas_do_assistente WHERE id = {id} AND unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId} FOR UPDATE
            """).ToListAsync(cancellationToken);
        return linhas.SingleOrDefault() is { } linha ? Ler(linha) : null;
    }

    public async Task MudarAsync(DonoDaConversa dono, Guid id, EstadoDaProposta estado, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await using var context = Contexto(dono.OrganizationId);
        var novo = Nome(estado);
        await context.Database.ExecuteSqlAsync(
            $"UPDATE propostas_do_assistente SET estado = {novo}, encerrada_em = {agora} WHERE id = {id} AND unidade_id = {dono.UnitId} AND conta_id = {dono.ContaId} AND estado = 'pendente'",
            cancellationToken);
    }

    private static Proposta Ler(PropostaRow l) => new(
        l.Id,
        l.TrocaId,
        l.SessaoId,
        l.Acao,
        l.ComandaId,
        l.Versao,
        l.DependeDe,
        JsonNode.Parse(l.Dados)!.AsObject(),
        JsonSerializer.Deserialize<CartaoDaAcao>(l.Cartao, JsonSerializerOptions.Web)!,
        l.Pedido,
        l.Modelo,
        Enum.Parse<EstadoDaProposta>(l.Estado, ignoreCase: true),
        l.VenceEm);

    private static string Nome(EstadoDaProposta estado) => estado switch
    {
        EstadoDaProposta.Pendente => "pendente",
        EstadoDaProposta.Confirmada => "confirmada",
        EstadoDaProposta.Descartada => "descartada",
        _ => "vencida",
    };

    private static AssistenteDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}
