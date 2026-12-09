using System.Text.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Pagamentos.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Equipe.Infrastructure;

internal sealed class NomeDoGarcomRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

/// <summary>The commission entries on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Updates are conditional on the stored version.</summary>
public sealed class PostgresComissoesStore : IComissoesStore
{
    public async Task<IReadOnlyList<LancamentoDaLista>> ListarAsync(Guid organizationId, FiltroDeComissoes filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await Filtrar(context.Lancamentos.AsNoTracking(), filtro).OrderByDescending(l => l.FechadaEm).ThenBy(l => l.Id).Take(filtro.Limite).ToListAsync(cancellationToken);
        var nomes = await NomesAsync(context, [.. rows.Select(r => r.GarcomId).Distinct()], cancellationToken);
        return [.. rows.Select(r => new LancamentoDaLista(Mapa(r), nomes.GetValueOrDefault(r.GarcomId, "")))];
    }

    public async Task<IReadOnlyList<ResumoDoGarcom>> ResumirAsync(Guid organizationId, FiltroDeComissoes filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var grupos = await Filtrar(context.Lancamentos.AsNoTracking(), filtro with { Situacao = null })
            .GroupBy(l => l.GarcomId)
            .Select(g => new
            {
                GarcomId = g.Key,
                Vendas = g.Sum(l => l.Tipo == LancamentoDeComissaoTipo.Venda && l.Situacao != LancamentoDeComissaoSituacao.Revertida ? 1 : 0),
                Vendido = g.Sum(l => l.Tipo == LancamentoDeComissaoTipo.Venda && l.Situacao != LancamentoDeComissaoSituacao.Revertida ? l.TotalCentavos : 0),
                Aberta = g.Sum(l => l.Situacao == LancamentoDeComissaoSituacao.Aberta ? l.ValorCentavos : 0),
                Paga = g.Sum(l => l.Situacao == LancamentoDeComissaoSituacao.Paga ? l.ValorCentavos : 0),
            })
            .ToListAsync(cancellationToken);
        var nomes = await NomesAsync(context, [.. grupos.Select(g => g.GarcomId)], cancellationToken);
        return
        [
            .. grupos
                .Select(g => new ResumoDoGarcom(g.GarcomId, nomes.GetValueOrDefault(g.GarcomId, ""), g.Vendas, g.Vendido, g.Vendas == 0 ? 0 : (long)Math.Round((decimal)g.Vendido / g.Vendas, 0, MidpointRounding.AwayFromZero), g.Aberta, g.Paga))
                .OrderBy(r => r.Nome, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.GarcomId),
        ];
    }

    public async Task<LancamentoDeComissao?> TravarEAcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SELECT 1 FROM comissoes_lancamentos WHERE id = {id} FOR UPDATE", cancellationToken);
        return await context.Lancamentos.AsNoTracking().Where(l => l.Id == id).Select(l => Mapa(l)).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LancamentoDeComissao>> TravarAbertosAsync(Guid organizationId, Guid unidadeId, Guid garcomId, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        if (ids is null)
        {
            _ = await context.Database.ExecuteSqlAsync($"SELECT 1 FROM comissoes_lancamentos WHERE unidade_id = {unidadeId} AND garcom_id = {garcomId} AND situacao = 'aberta' ORDER BY id FOR UPDATE", cancellationToken);
        }
        else
        {
            var escolhidos = ids.ToArray();
            _ = await context.Database.ExecuteSqlAsync($"SELECT 1 FROM comissoes_lancamentos WHERE unidade_id = {unidadeId} AND garcom_id = {garcomId} AND situacao = 'aberta' AND id = ANY({escolhidos}) ORDER BY id FOR UPDATE", cancellationToken);
        }

        var query = context.Lancamentos.AsNoTracking().Where(l => l.UnidadeId == unidadeId && l.GarcomId == garcomId && l.Situacao == LancamentoDeComissaoSituacao.Aberta);
        if (ids is not null)
        {
            var escolhidos = ids.ToArray();
            query = query.Where(l => escolhidos.Contains(l.Id));
        }

        return [.. (await query.OrderBy(l => l.FechadaEm).ThenBy(l => l.Id).ToListAsync(cancellationToken)).Select(Mapa)];
    }

    public async Task<bool> AjustarAsync(Guid organizationId, Guid id, long valorCentavos, string motivo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Lancamentos
            .Where(l => l.Id == id && l.Versao == versaoEsperada && l.Tipo == LancamentoDeComissaoTipo.Venda && l.Situacao == LancamentoDeComissaoSituacao.Aberta)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ValorCentavos, valorCentavos).SetProperty(l => l.Motivo, motivo).SetProperty(l => l.Versao, versaoEsperada + 1).SetProperty(l => l.AtualizadoEm, now), cancellationToken);
        return linhas == 1;
    }

    public async Task<bool> ExcluirAsync(Guid organizationId, Guid id, string motivo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Lancamentos
            .Where(l => l.Id == id && l.Versao == versaoEsperada && l.Tipo == LancamentoDeComissaoTipo.Venda && l.Situacao == LancamentoDeComissaoSituacao.Aberta)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ValorCentavos, 0L).SetProperty(l => l.Situacao, LancamentoDeComissaoSituacao.Excluida).SetProperty(l => l.Motivo, motivo).SetProperty(l => l.Versao, versaoEsperada + 1).SetProperty(l => l.AtualizadoEm, now), cancellationToken);
        return linhas == 1;
    }

    public async Task MarcarPagosAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, Guid contaPagarId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var escolhidos = ids.ToArray();
        _ = await context.Lancamentos
            .Where(l => escolhidos.Contains(l.Id) && l.Situacao == LancamentoDeComissaoSituacao.Aberta)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Situacao, LancamentoDeComissaoSituacao.Paga).SetProperty(l => l.ContaPagarId, contaPagarId).SetProperty(l => l.PagaEm, now).SetProperty(l => l.Versao, l => l.Versao + 1).SetProperty(l => l.AtualizadoEm, now), cancellationToken);
    }

    public async Task<string?> NomeDoGarcomAsync(Guid organizationId, Guid garcomId, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        return (await NomesAsync(context, [garcomId], cancellationToken)).GetValueOrDefault(garcomId);
    }

    public async Task<LancamentoDeComissao?> AcharLegadoAsync(Guid organizationId, Guid garcomId, string origemChave, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Lancamentos.AsNoTracking()
            .Where(l => l.Tipo == LancamentoDeComissaoTipo.Legado && l.GarcomId == garcomId && l.OrigemChave == origemChave && l.Situacao != LancamentoDeComissaoSituacao.Excluida)
            .Select(l => Mapa(l))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task InserirLegadoAsync(Guid organizationId, LancamentoDeComissao lancamento, string origemChave, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lancamento);
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        context.Lancamentos.Add(new LancamentoRow
        {
            Id = lancamento.Id,
            OrganizacaoId = organizationId,
            UnidadeId = lancamento.UnidadeId,
            ComandaId = lancamento.ComandaId,
            ComandaNumero = lancamento.ComandaNumero,
            GarcomId = lancamento.GarcomId,
            ColaboradorId = lancamento.ColaboradorId,
            Tipo = LancamentoDeComissaoTipo.Legado,
            ValorOriginalCentavos = lancamento.ValorOriginalCentavos,
            ValorCentavos = lancamento.ValorCentavos,
            Situacao = LancamentoDeComissaoSituacao.Aberta,
            Motivo = lancamento.Motivo,
            EventoId = lancamento.Id,
            FechadaEm = lancamento.FechadaEm,
            Versao = 1,
            CriadoEm = now,
            AtualizadoEm = now,
            OrigemChave = origemChave,
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> ReajustarLegadoAsync(Guid organizationId, Guid id, long valorCentavos, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Lancamentos
            .Where(l => l.Id == id && l.Tipo == LancamentoDeComissaoTipo.Legado && l.Situacao == LancamentoDeComissaoSituacao.Aberta)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ValorCentavos, valorCentavos).SetProperty(l => l.ValorOriginalCentavos, valorCentavos).SetProperty(l => l.Versao, l => l.Versao + 1).SetProperty(l => l.AtualizadoEm, now), cancellationToken);
        return linhas == 1;
    }

    public async Task<bool> ExcluirLegadoAsync(Guid organizationId, Guid id, string motivo, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new EquipeDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Lancamentos
            .Where(l => l.Id == id && l.Tipo == LancamentoDeComissaoTipo.Legado && l.Situacao == LancamentoDeComissaoSituacao.Aberta)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.ValorCentavos, 0L).SetProperty(l => l.Situacao, LancamentoDeComissaoSituacao.Excluida).SetProperty(l => l.Motivo, motivo).SetProperty(l => l.Versao, l => l.Versao + 1).SetProperty(l => l.AtualizadoEm, now), cancellationToken);
        return linhas == 1;
    }

    private static IQueryable<LancamentoRow> Filtrar(IQueryable<LancamentoRow> query, FiltroDeComissoes f)
    {
        if (f.UnidadeId is { } unidade)
        {
            query = query.Where(l => l.UnidadeId == unidade);
        }

        if (f.GarcomId is { } garcom)
        {
            query = query.Where(l => l.GarcomId == garcom);
        }

        if (f.Situacao is { } situacao)
        {
            query = query.Where(l => l.Situacao == situacao);
        }

        if (f.De is { } de)
        {
            var inicio = RegrasDeComissao.InicioDoDia(de);
            query = query.Where(l => l.FechadaEm >= inicio);
        }

        if (f.Ate is { } ate)
        {
            var fim = RegrasDeComissao.InicioDoDia(ate.AddDays(1));
            query = query.Where(l => l.FechadaEm < fim);
        }

        return query;
    }

    /// <summary>The collaborator's name linked to the account, or the account's own name.</summary>
    private static async Task<Dictionary<Guid, string>> NomesAsync(EquipeDbContext context, Guid[] ids, CancellationToken cancellationToken)
    {
        var linhas = await context.Database
            .SqlQuery<NomeDoGarcomRow>($"SELECT g.id AS \"Id\", COALESCE(c.nome, g.nome) AS \"Nome\" FROM contas g LEFT JOIN colaboradores c ON c.usuario_id = g.id WHERE g.id = ANY({ids})")
            .ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.Id, l => l.Nome);
    }

    internal static LancamentoDeComissao Mapa(LancamentoRow r) =>
        new(r.Id, r.UnidadeId, r.ComandaId, r.ComandaNumero, r.GarcomId, r.ColaboradorId, r.Tipo, r.TotalCentavos, r.BaseCentavos, r.Percentual, r.InclTaxaServico, r.AbateDescontos, r.ValorOriginalCentavos, r.ValorCentavos, r.RevertidoCentavos, r.Situacao, r.Motivo, r.ContaPagarId, r.FechadaEm, r.PagaEm, r.Versao);
}

/// <summary>
/// Turns the events of the comanda and of the payments into commission entries, inside the transaction the dispatcher opened for the event (so the entry commits with the "delivered" mark). The rule is read
/// as of the instant the event happened and written on the entry.
/// </summary>
internal sealed class ProjetorDeComissoes(ISettings settings, IAuditLog audit)
{
    public async Task FecharAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var e = JsonSerializer.Deserialize<ComandaFechada>(message.Payload)!;
        if (e.GarcomId == Guid.Empty || e.ConsumoCentavos <= 0)
        {
            return;
        }

        var org = message.Organization.OrganizationId;
        var quando = message.OccurredAt;
        using var unidadeDeTrabalho = TenantUnitOfWork.Adopt(transaction, org);
        await using var context = new EquipeDbContext(transaction);
        var colaborador = await context.Colaboradores.AsNoTracking().Where(c => c.UsuarioId == e.GarcomId).Select(c => new { c.Id, c.ComissaoExcecaoPercentual }).FirstOrDefaultAsync(cancellationToken);
        var daRegra = (await settings.ResolveAsync(EquipeSettings.ComissaoPercentual, org, e.UnidadeId, quando, cancellationToken)).AsDecimal();
        var taxa = (await settings.ResolveAsync(EquipeSettings.IncluirTaxaDeServico, org, e.UnidadeId, quando, cancellationToken)).AsBoolean();
        var descontos = (await settings.ResolveAsync(EquipeSettings.AbaterDescontos, org, e.UnidadeId, quando, cancellationToken)).AsBoolean();
        var percentual = RegrasDeComissao.Aplicavel(colaborador?.ComissaoExcecaoPercentual, daRegra);
        var baseCentavos = RegrasDeComissao.Base(e.ConsumoCentavos, e.DescontoCentavos, e.TaxaServicoCentavos, taxa, descontos);
        var valor = RegrasDeComissao.Valor(baseCentavos, percentual);
        if (valor <= 0)
        {
            return;
        }

        var (id, colaboradorId) = (Guid.CreateVersion7(), colaborador?.Id);
        var inseridos = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO comissoes_lancamentos (id, organizacao_id, unidade_id, comanda_id, comanda_numero, garcom_id, colaborador_id, tipo, total_centavos, base_centavos, percentual, inclui_taxa_servico, abate_descontos,
                valor_original_centavos, valor_centavos, situacao, evento_id, fechada_em, criado_em, atualizado_em)
            VALUES ({id}, {org}, {e.UnidadeId}, {e.ComandaId}, {e.Numero}, {e.GarcomId}, {colaboradorId}::uuid, 'venda', {e.TotalCentavos}, {baseCentavos}, {percentual}, {taxa}, {descontos},
                {valor}, {valor}, 'aberta', {message.Id}, {quando}, {quando}, {quando})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        if (inseridos == 0)
        {
            return;
        }

        await audit.RecordAsync(
            message.Organization,
            new AuditEntry
            {
                Action = EquipeAuditActions.ComissaoLancar,
                UnitId = e.UnidadeId,
                ObjectType = "comissao",
                ObjectId = id.ToString("D"),
                After = new JsonObject { ["comandaId"] = e.ComandaId.ToString("D"), ["garcomId"] = e.GarcomId.ToString("D"), ["baseCentavos"] = baseCentavos, ["percentual"] = percentual, ["valorCentavos"] = valor },
            },
            cancellationToken);
    }

    public async Task CancelarAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var e = JsonSerializer.Deserialize<ComandaCancelada>(message.Payload)!;
        await ReverterAsync(message, transaction, e.ComandaId, venda => venda.ValorOriginalCentavos - venda.RevertidoCentavos, cancellationToken);
    }

    public async Task EstornarAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var e = JsonSerializer.Deserialize<PagamentoEstornado>(message.Payload)!;
        await ReverterAsync(message, transaction, e.ComandaId, venda => RegrasDeComissao.Reducao(venda.ValorOriginalCentavos, venda.RevertidoCentavos, -e.ValorCentavos, venda.TotalCentavos), cancellationToken);
    }

    /// <summary>
    /// Takes <paramref name="reducao"/> off the sale entry of the comanda. Open: the value goes down (and the entry is "revertida" when nothing is left of the original). Already sent to the bills to pay: it is
    /// never touched; a negative open entry carries the reversal into the next payment.
    /// </summary>
    private async Task ReverterAsync(OutboxMessage message, TenantTransaction transaction, Guid comandaId, Func<LancamentoRow, long> reducao, CancellationToken cancellationToken)
    {
        var org = message.Organization.OrganizationId;
        var quando = message.OccurredAt;
        using var unidadeDeTrabalho = TenantUnitOfWork.Adopt(transaction, org);
        await using var context = new EquipeDbContext(transaction);
        _ = await context.Database.ExecuteSqlAsync($"SELECT 1 FROM comissoes_lancamentos WHERE comanda_id = {comandaId} AND tipo = 'venda' FOR UPDATE", cancellationToken);
        if (await context.Lancamentos.AsNoTracking().FirstOrDefaultAsync(l => l.ComandaId == comandaId && l.Tipo == LancamentoDeComissaoTipo.Venda, cancellationToken) is not { } venda)
        {
            return;
        }

        var tira = reducao(venda);
        if (tira <= 0 || venda.Situacao is LancamentoDeComissaoSituacao.Revertida or LancamentoDeComissaoSituacao.Excluida)
        {
            return;
        }

        var revertido = venda.RevertidoCentavos + tira;
        if (venda.Situacao == LancamentoDeComissaoSituacao.Aberta)
        {
            var valor = Math.Max(0, venda.ValorCentavos - tira);
            var situacao = revertido >= venda.ValorOriginalCentavos ? LancamentoDeComissaoSituacao.Revertida : LancamentoDeComissaoSituacao.Aberta;
            _ = await context.Lancamentos.Where(l => l.Id == venda.Id).ExecuteUpdateAsync(
                s => s.SetProperty(l => l.ValorCentavos, valor).SetProperty(l => l.RevertidoCentavos, revertido).SetProperty(l => l.Situacao, situacao).SetProperty(l => l.Versao, l => l.Versao + 1).SetProperty(l => l.AtualizadoEm, quando),
                cancellationToken);
            await AuditarReversaoAsync(message, venda, tira, valor, situacao, cancellationToken);
            return;
        }

        _ = await context.Lancamentos.Where(l => l.Id == venda.Id).ExecuteUpdateAsync(
            s => s.SetProperty(l => l.RevertidoCentavos, revertido).SetProperty(l => l.Versao, l => l.Versao + 1).SetProperty(l => l.AtualizadoEm, quando),
            cancellationToken);
        var (id, negativo, colaboradorId) = (Guid.CreateVersion7(), -tira, venda.ColaboradorId);
        _ = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO comissoes_lancamentos (id, organizacao_id, unidade_id, comanda_id, comanda_numero, garcom_id, colaborador_id, tipo, total_centavos, base_centavos, percentual, inclui_taxa_servico, abate_descontos,
                valor_original_centavos, valor_centavos, situacao, evento_id, fechada_em, criado_em, atualizado_em)
            VALUES ({id}, {org}, {venda.UnidadeId}, {venda.ComandaId}, {venda.ComandaNumero}, {venda.GarcomId}, {colaboradorId}::uuid, 'estorno', {venda.TotalCentavos}, {venda.BaseCentavos}, {venda.Percentual}, {venda.InclTaxaServico}, {venda.AbateDescontos},
                {negativo}, {negativo}, 'aberta', {message.Id}, {quando}, {quando}, {quando})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        await AuditarReversaoAsync(message, venda, tira, negativo, LancamentoDeComissaoSituacao.Paga, cancellationToken);
    }

    private Task AuditarReversaoAsync(OutboxMessage message, LancamentoRow venda, long tirado, long valorDepois, string situacao, CancellationToken cancellationToken) =>
        audit.RecordAsync(
            message.Organization,
            new AuditEntry
            {
                Action = EquipeAuditActions.ComissaoReverter,
                UnitId = venda.UnidadeId,
                ObjectType = "comissao",
                ObjectId = venda.Id.ToString("D"),
                Before = new JsonObject { ["valorCentavos"] = venda.ValorCentavos, ["situacao"] = venda.Situacao },
                After = new JsonObject { ["comandaId"] = venda.ComandaId.ToString("D"), ["reducaoCentavos"] = tirado, ["valorCentavos"] = valorDepois, ["situacao"] = situacao, ["evento"] = message.EventType },
            },
            cancellationToken);
}

public static class ComissoesServiceCollectionExtensions
{
    /// <summary>Commission entries: the store, the service and one idempotent consumer per event. Needs <c>AddTenantData</c>, <c>AddAuditoria</c>, <c>AddOutboxWorker</c>, <c>IClock</c>, <c>ISettings</c>, <c>AddFinanceiro</c> and an <see cref="IDecisaoDeAjusteDeComissao"/> (the host).</summary>
    public static IServiceCollection AddComissoes(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IProcessedEventStore, DatabaseProcessedEventStore>();
        services.AddSingleton<IComissoesStore, PostgresComissoesStore>();
        services.AddSingleton<GestaoDeComissoes>();
        services.AddSingleton<ProjetorDeComissoes>();
        services.AddSingleton<IOutboxConsumer>(p => Consumidor(p, "equipe.comissao-fechada", ComandaFechada.Type, (projetor, m, tx, ct) => projetor.FecharAsync(m, tx, ct)));
        services.AddSingleton<IOutboxConsumer>(p => Consumidor(p, "equipe.comissao-cancelada", ComandaCancelada.Type, (projetor, m, tx, ct) => projetor.CancelarAsync(m, tx, ct)));
        services.AddSingleton<IOutboxConsumer>(p => Consumidor(p, "equipe.comissao-estornada", PagamentoEstornado.Type, (projetor, m, tx, ct) => projetor.EstornarAsync(m, tx, ct)));
        return services;
    }

    private static IdempotentConsumer Consumidor(IServiceProvider provider, string nome, string tipo, Func<ProjetorDeComissoes, OutboxMessage, TenantTransaction, CancellationToken, Task> efeito)
    {
        var projetor = provider.GetRequiredService<ProjetorDeComissoes>();
        return new IdempotentConsumer(nome, tipo, provider.GetRequiredService<IProcessedEventStore>(), (m, tx, ct) => efeito(projetor, m, tx, ct));
    }
}
