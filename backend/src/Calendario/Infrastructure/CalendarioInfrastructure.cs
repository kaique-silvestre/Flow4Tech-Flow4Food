using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Flow4Tech.Calendario.Infrastructure;

internal sealed class ItemRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public string Tipo { get; set; } = "";

    public string Titulo { get; set; } = "";

    public string? Descricao { get; set; }

    public DateOnly Data { get; set; }

    public bool DiaInteiro { get; set; }

    public TimeOnly? HoraInicio { get; set; }

    public TimeOnly? HoraFim { get; set; }

    public string? Cor { get; set; }

    public Guid? UnidadeId { get; set; }

    public string? Frequencia { get; set; }

    public int? Intervalo { get; set; }

    public DateOnly? TerminaEm { get; set; }

    public int? Ocorrencias { get; set; }

    public bool Concluida { get; set; }

    public int Versao { get; set; }

    public int? LembreteMinutos { get; set; }

    public string Visibilidade { get; set; } = "unidade";

    public bool PedeConfirmacao { get; set; }

    public Guid CriadoPor { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public DateTimeOffset AtualizadoEm { get; set; }

    public DateTimeOffset? ExcluidoEm { get; set; }
}

internal sealed class ResponsavelRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ItemId { get; set; }

    public Guid UsuarioId { get; set; }

    public string Confirmacao { get; set; } = "sem-resposta";
}

internal sealed class ExcecaoRow
{
    public Guid OrganizacaoId { get; set; }

    public Guid ItemId { get; set; }

    public DateOnly DataOriginal { get; set; }

    public bool Pulada { get; set; }

    public bool Editada { get; set; }

    public string? Titulo { get; set; }

    public string? Descricao { get; set; }

    public DateOnly? Data { get; set; }

    public bool? DiaInteiro { get; set; }

    public TimeOnly? HoraInicio { get; set; }

    public TimeOnly? HoraFim { get; set; }

    public bool Concluida { get; set; }
}

internal sealed class CalendarioDbContext(TenantTransaction transaction) : TenantDbContext(transaction)
{
    public DbSet<ItemRow> Itens => Set<ItemRow>();

    public DbSet<ResponsavelRow> Responsaveis => Set<ResponsavelRow>();

    public DbSet<ExcecaoRow> Excecoes => Set<ExcecaoRow>();

    public DbSet<FinanceiroRow> Financeiros => Set<FinanceiroRow>();

    public DbSet<CustoRow> Custos => Set<CustoRow>();

    public DbSet<ContaDoCustoRow> ContasDosCustos => Set<ContaDoCustoRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ItemRow>(e =>
        {
            e.ToTable("calendario_itens");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Titulo).HasColumnName("titulo");
            e.Property(x => x.Descricao).HasColumnName("descricao");
            e.Property(x => x.Data).HasColumnName("data");
            e.Property(x => x.DiaInteiro).HasColumnName("dia_inteiro");
            e.Property(x => x.HoraInicio).HasColumnName("hora_inicio");
            e.Property(x => x.HoraFim).HasColumnName("hora_fim");
            e.Property(x => x.Cor).HasColumnName("cor");
            e.Property(x => x.UnidadeId).HasColumnName("unidade_id");
            e.Property(x => x.Frequencia).HasColumnName("frequencia");
            e.Property(x => x.Intervalo).HasColumnName("intervalo");
            e.Property(x => x.TerminaEm).HasColumnName("termina_em");
            e.Property(x => x.Ocorrencias).HasColumnName("ocorrencias");
            e.Property(x => x.Concluida).HasColumnName("concluida");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.LembreteMinutos).HasColumnName("lembrete_minutos");
            e.Property(x => x.Visibilidade).HasColumnName("visibilidade");
            e.Property(x => x.PedeConfirmacao).HasColumnName("pede_confirmacao");
            e.Property(x => x.CriadoPor).HasColumnName("criado_por");
            e.Property(x => x.CriadoEm).HasColumnName("criado_em");
            e.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em");
            e.Property(x => x.ExcluidoEm).HasColumnName("excluido_em");
        });
        modelBuilder.Entity<ResponsavelRow>(e =>
        {
            e.ToTable("calendario_responsaveis");
            e.HasKey(x => new { x.OrganizacaoId, x.ItemId, x.UsuarioId });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.UsuarioId).HasColumnName("usuario_id");
            e.Property(x => x.Confirmacao).HasColumnName("confirmacao");
        });
        modelBuilder.Entity<ExcecaoRow>(e =>
        {
            e.ToTable("calendario_excecoes");
            e.HasKey(x => new { x.OrganizacaoId, x.ItemId, x.DataOriginal });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.DataOriginal).HasColumnName("data_original");
            e.Property(x => x.Pulada).HasColumnName("pulada");
            e.Property(x => x.Editada).HasColumnName("editada");
            e.Property(x => x.Titulo).HasColumnName("titulo");
            e.Property(x => x.Descricao).HasColumnName("descricao");
            e.Property(x => x.Data).HasColumnName("data");
            e.Property(x => x.DiaInteiro).HasColumnName("dia_inteiro");
            e.Property(x => x.HoraInicio).HasColumnName("hora_inicio");
            e.Property(x => x.HoraFim).HasColumnName("hora_fim");
            e.Property(x => x.Concluida).HasColumnName("concluida");
        });
        modelBuilder.Entity<FinanceiroRow>(e =>
        {
            e.ToTable("eventos_financeiro");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.DataOriginal).HasColumnName("data_original");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Atracao).HasColumnName("atracao");
            e.Property(x => x.CouvertCentavos).HasColumnName("couvert_centavos");
            e.Property(x => x.CouvertProdutoId).HasColumnName("couvert_produto_id");
            e.Property(x => x.ConsumacaoMinimaCentavos).HasColumnName("consumacao_minima_centavos");
            e.Property(x => x.Versao).HasColumnName("versao");
            e.Property(x => x.AtualizadoPor).HasColumnName("atualizado_por");
            e.Property(x => x.AtualizadoEm).HasColumnName("atualizado_em");
        });
        modelBuilder.Entity<CustoRow>(e =>
        {
            e.ToTable("eventos_financeiro_custos");
            e.HasKey(x => new { x.OrganizacaoId, x.FinanceiroId, x.Id });
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.FinanceiroId).HasColumnName("financeiro_id");
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.Ordem).HasColumnName("ordem");
            e.Property(x => x.Descricao).HasColumnName("descricao");
            e.Property(x => x.PrevistoCentavos).HasColumnName("previsto_centavos");
            e.Property(x => x.RealCentavos).HasColumnName("real_centavos");
        });
        modelBuilder.Entity<ContaDoCustoRow>(e =>
        {
            e.ToTable("eventos_financeiro_contas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.OrganizacaoId).HasColumnName("organizacao_id");
            e.Property(x => x.ItemId).HasColumnName("item_id");
            e.Property(x => x.DataOriginal).HasColumnName("data_original");
            e.Property(x => x.CustoId).HasColumnName("custo_id");
            e.Property(x => x.ContaId).HasColumnName("conta_id");
            e.Property(x => x.GeradaPor).HasColumnName("gerada_por");
            e.Property(x => x.GeradaEm).HasColumnName("gerada_em");
        });
    }
}

/// <summary>The calendar on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). Updates are conditional on the stored version.</summary>
public sealed class PostgresCalendarioStore : ICalendarioStore
{
    public async Task<IReadOnlyList<ItemComExcecoes>> ListarAsync(Guid organizationId, DateOnly de, DateOnly ate, Guid? unidadeId, Guid? responsavelId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var query = context.Itens.AsNoTracking().Where(i => i.ExcluidoEm == null && i.Data <= ate);
        if (unidadeId is { } unidade)
        {
            query = query.Where(i => i.UnidadeId == null || i.UnidadeId == unidade);
        }

        if (responsavelId is { } pessoa)
        {
            query = query.Where(i => context.Responsaveis.Any(r => r.ItemId == i.Id && r.UsuarioId == pessoa));
        }

        // Past the window nothing of a one-off shows; a series that ended before the window shows nothing either. A moved occurrence may reach the window from earlier, so exceptions decide too.
        var rows = await query
            .Where(i => i.Frequencia != null || i.Data >= de)
            .Where(i => i.Frequencia == null || i.TerminaEm == null || i.TerminaEm >= de || context.Excecoes.Any(x => x.ItemId == i.Id && x.Data >= de))
            .ToListAsync(cancellationToken);
        return await CarregarAsync(context, rows, cancellationToken);
    }

    public async Task<ItemComExcecoes?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var row = await context.Itens.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.ExcluidoEm == null, cancellationToken);
        return row is null ? null : (await CarregarAsync(context, [row], cancellationToken))[0];
    }

    public async Task InserirAsync(Guid organizationId, ItemDoCalendario item, Guid autor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var row = new ItemRow { Id = item.Id, OrganizacaoId = organizationId, CriadoPor = autor, CriadoEm = now };
        Copiar(item, row, now);
        context.Itens.Add(row);
        await context.SaveChangesAsync(cancellationToken);
        context.Responsaveis.AddRange(item.Responsaveis.Select(r => new ResponsavelRow { OrganizacaoId = organizationId, ItemId = item.Id, UsuarioId = r }));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> AtualizarAsync(Guid organizationId, ItemDoCalendario item, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var rows = await context.Itens
            .Where(i => i.Id == item.Id && i.Versao == versaoEsperada && i.ExcluidoEm == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(i => i.Tipo, item.Tipo)
                    .SetProperty(i => i.Titulo, item.Titulo)
                    .SetProperty(i => i.Descricao, item.Descricao)
                    .SetProperty(i => i.Data, item.Data)
                    .SetProperty(i => i.DiaInteiro, item.DiaInteiro)
                    .SetProperty(i => i.HoraInicio, item.HoraInicio)
                    .SetProperty(i => i.HoraFim, item.HoraFim)
                    .SetProperty(i => i.Cor, item.Cor)
                    .SetProperty(i => i.UnidadeId, item.UnidadeId)
                    .SetProperty(i => i.Frequencia, item.Recorrencia == null ? null : item.Recorrencia.Frequencia)
                    .SetProperty(i => i.Intervalo, item.Recorrencia == null ? (int?)null : item.Recorrencia.Intervalo)
                    .SetProperty(i => i.TerminaEm, item.Recorrencia == null ? null : item.Recorrencia.TerminaEm)
                    .SetProperty(i => i.Ocorrencias, item.Recorrencia == null ? null : item.Recorrencia.Ocorrencias)
                    .SetProperty(i => i.Concluida, item.Concluida)
                    .SetProperty(i => i.Versao, item.Versao)
                    .SetProperty(i => i.LembreteMinutos, item.LembreteMinutos)
                    .SetProperty(i => i.Visibilidade, item.Visibilidade)
                    .SetProperty(i => i.PedeConfirmacao, item.PedeConfirmacao)
                    .SetProperty(i => i.AtualizadoEm, now),
                cancellationToken);
        if (rows != 1)
        {
            return false;
        }

        // Who stays keeps their answer to the invitation; only who left goes and only who is new comes.
        var ids = item.Responsaveis.ToArray();
        await context.Responsaveis.Where(r => r.ItemId == item.Id && !ids.Contains(r.UsuarioId)).ExecuteDeleteAsync(cancellationToken);
        var ficam = await context.Responsaveis.Where(r => r.ItemId == item.Id).Select(r => r.UsuarioId).ToListAsync(cancellationToken);
        context.Responsaveis.AddRange(ids.Where(r => !ficam.Contains(r)).Select(r => new ResponsavelRow { OrganizacaoId = organizationId, ItemId = item.Id, UsuarioId = r }));
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ConfirmarAsync(Guid organizationId, Guid itemId, Guid usuarioId, string estado, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Responsaveis.Where(r => r.ItemId == itemId && r.UsuarioId == usuarioId).ExecuteUpdateAsync(s => s.SetProperty(r => r.Confirmacao, estado), cancellationToken) == 1;
    }

    public async Task ExcluirAsync(Guid organizationId, Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Itens.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExcluidoEm, now).SetProperty(i => i.AtualizadoEm, now), cancellationToken);
    }

    public async Task GravarExcecaoAsync(Guid organizationId, Guid itemId, ExcecaoDoCalendario excecao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(excecao);
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Excecoes.Where(x => x.ItemId == itemId && x.DataOriginal == excecao.DataOriginal).ExecuteDeleteAsync(cancellationToken);
        if (!excecao.Pulada && !excecao.Editada && !excecao.Concluida)
        {
            return;
        }

        context.Excecoes.Add(new ExcecaoRow
        {
            OrganizacaoId = organizationId,
            ItemId = itemId,
            DataOriginal = excecao.DataOriginal,
            Pulada = excecao.Pulada,
            Editada = excecao.Editada,
            Titulo = excecao.Titulo,
            Descricao = excecao.Descricao,
            Data = excecao.Data,
            DiaInteiro = excecao.DiaInteiro,
            HoraInicio = excecao.HoraInicio,
            HoraFim = excecao.HoraFim,
            Concluida = excecao.Concluida,
        });
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoverExcecoesAsync(Guid organizationId, Guid itemId, IReadOnlyCollection<DateOnly> datas, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var lista = datas.ToArray();
        await context.Excecoes.Where(x => x.ItemId == itemId && lista.Contains(x.DataOriginal)).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<bool> EntregarLembreteAsync(Guid organizationId, Guid itemId, DateOnly dataOriginal, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        return await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO calendario_lembretes (organizacao_id, item_id, data_original, usuario_id, entregue_em) VALUES ({organizationId}, {itemId}, {dataOriginal}, {usuarioId}, {now}) ON CONFLICT DO NOTHING",
            cancellationToken) == 1;
    }

    public async Task<int> ContasExistentesAsync(Guid organizationId, IReadOnlyCollection<Guid> contaIds, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = contaIds.ToArray();
        return await context.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM contas WHERE id = ANY({ids})").SingleAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ChaveDoCalendario>> LerChavesAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database.SqlQuery<ChaveRow>($"SELECT grupo AS \"Grupo\", chave AS \"Chave\", mostrar AS \"Mostrar\" FROM calendario_chaves").ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new ChaveDoCalendario(l.Grupo, l.Chave, l.Mostrar))];
    }

    public async Task<bool?> GravarChaveAsync(Guid organizationId, string grupo, string chave, bool mostrar, Guid por, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var antes = await context.Database.SqlQuery<bool>($"SELECT mostrar AS \"Value\" FROM calendario_chaves WHERE grupo = {grupo} AND chave = {chave}").ToListAsync(cancellationToken);
        _ = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO calendario_chaves (organizacao_id, grupo, chave, mostrar, atualizado_por, atualizado_em)
            VALUES ({organizationId}, {grupo}, {chave}, {mostrar}, {por}, {now})
            ON CONFLICT (organizacao_id, grupo, chave) DO UPDATE SET mostrar = EXCLUDED.mostrar, atualizado_por = EXCLUDED.atualizado_por, atualizado_em = EXCLUDED.atualizado_em
            """,
            cancellationToken);
        return antes.Count == 0 ? null : antes[0];
    }

    private sealed class ChaveRow
    {
        public string Grupo { get; set; } = "";

        public string Chave { get; set; } = "";

        public bool Mostrar { get; set; }
    }

    private static async Task<IReadOnlyList<ItemComExcecoes>> CarregarAsync(CalendarioDbContext context, List<ItemRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.Id).ToArray();
        var responsaveis = (await context.Responsaveis.AsNoTracking().Where(r => ids.Contains(r.ItemId)).ToListAsync(cancellationToken)).ToLookup(r => r.ItemId);
        var excecoes = (await context.Excecoes.AsNoTracking().Where(x => ids.Contains(x.ItemId)).ToListAsync(cancellationToken)).ToLookup(x => x.ItemId);
        return [.. rows.Select(r => new ItemComExcecoes(Mapa(r, [.. responsaveis[r.Id]]), [.. excecoes[r.Id].Select(Mapa)]))];
    }

    private static void Copiar(ItemDoCalendario item, ItemRow row, DateTimeOffset now)
    {
        row.Tipo = item.Tipo;
        row.Titulo = item.Titulo;
        row.Descricao = item.Descricao;
        row.Data = item.Data;
        row.DiaInteiro = item.DiaInteiro;
        row.HoraInicio = item.HoraInicio;
        row.HoraFim = item.HoraFim;
        row.Cor = item.Cor;
        row.UnidadeId = item.UnidadeId;
        row.Frequencia = item.Recorrencia?.Frequencia;
        row.Intervalo = item.Recorrencia?.Intervalo;
        row.TerminaEm = item.Recorrencia?.TerminaEm;
        row.Ocorrencias = item.Recorrencia?.Ocorrencias;
        row.Concluida = item.Concluida;
        row.Versao = item.Versao;
        row.LembreteMinutos = item.LembreteMinutos;
        row.Visibilidade = item.Visibilidade;
        row.PedeConfirmacao = item.PedeConfirmacao;
        row.AtualizadoEm = now;
    }

    private static ItemDoCalendario Mapa(ItemRow r, IReadOnlyList<ResponsavelRow> responsaveis) =>
        new(
            r.Id,
            r.Tipo,
            r.Titulo,
            r.Descricao,
            r.Data,
            r.DiaInteiro,
            r.HoraInicio,
            r.HoraFim,
            r.Cor,
            r.UnidadeId,
            r.Frequencia is null ? null : new Recorrencia(r.Frequencia, r.Intervalo ?? 1, r.TerminaEm, r.Ocorrencias),
            r.Concluida,
            [.. responsaveis.Select(x => x.UsuarioId)],
            r.Versao,
            r.LembreteMinutos,
            r.Visibilidade,
            r.CriadoPor,
            r.PedeConfirmacao,
            [.. responsaveis.Select(x => new ConfirmacaoDoResponsavel(x.UsuarioId, x.Confirmacao))]);

    private static ExcecaoDoCalendario Mapa(ExcecaoRow x) =>
        new(x.DataOriginal, x.Pulada, x.Editada, x.Titulo, x.Descricao, x.Data, x.DiaInteiro, x.HoraInicio, x.HoraFim, x.Concluida);
}

internal sealed class PostgresAssinaturasIcal(IcalSubscriptionsDatabase pre) : IAssinaturasIcal
{
    public async Task<AssinaturaIcalViva?> ObterVivaAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        return (await context.Database.SqlQuery<VivaRow>($"SELECT id AS \"Id\", criado_em AS \"CriadoEm\" FROM calendario_assinaturas WHERE usuario_id = {usuarioId} AND revogado_em IS NULL").ToListAsync(cancellationToken))
            .Select(r => new AssinaturaIcalViva(r.Id, r.CriadoEm)).FirstOrDefault();
    }

    public async Task<Guid?> RevogarAsync(Guid organizationId, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        var ids = await context.Database.SqlQuery<Guid>($"UPDATE calendario_assinaturas SET revogado_em = {now} WHERE usuario_id = {usuarioId} AND revogado_em IS NULL RETURNING id AS \"Value\"").ToListAsync(cancellationToken);
        return ids.Count == 0 ? null : ids[0];
    }

    public async Task InserirAsync(Guid organizationId, Guid id, Guid usuarioId, byte[] tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = new CalendarioDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO calendario_assinaturas (organizacao_id, id, usuario_id, token_hash, criado_em) VALUES ({organizationId}, {id}, {usuarioId}, {tokenHash}, {now})",
            cancellationToken);
    }

    public async Task<AssinanteDoFeed?> LocalizarAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        var linhas = await pre.LocateAsync(tokenHash, cancellationToken);
        return linhas.Count == 0
            ? null
            : new AssinanteDoFeed(linhas[0].SubscriptionId, linhas[0].UserId, [.. linhas.Select(l => new OrganizationContext(l.OrganizationId, l.UnitId))]);
    }

    private sealed class VivaRow
    {
        public Guid Id { get; set; }

        public DateTimeOffset CriadoEm { get; set; }
    }
}

/// <summary>The units that ever sold (registry of migration 0260): the round visits each one under its own context.</summary>
internal sealed class UnidadesDosLembretes(SalesUnitsDatabase unidades) : IUnidadesDosLembretes
{
    public Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken) => unidades.ListAsync(cancellationToken);
}

/// <summary>Runs the reminder round inside the host every <c>intervalo</c>; null leaves it off. A round never overlaps the previous one.</summary>
internal sealed class RodadaDeLembretes(Func<LembretesEntregues> lembretes, ITechnicalLog log, Func<TimeSpan?> intervalo, Func<bool> emRepouso) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _parando = new();
    private Timer? _relogio;
    private Task _rodada = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (intervalo() is { } cada)
        {
            _relogio = new Timer(_ => Rodar(), null, cada, cada);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_relogio is not null)
        {
            await _relogio.DisposeAsync();
        }

        if (!_rodada.IsCompleted)
        {
            await _parando.CancelAsync();
            await _rodada;
        }
    }

    public void Dispose()
    {
        _relogio?.Dispose();
        _parando.Dispose();
    }

    private void Rodar()
    {
        if (_rodada.IsCompleted && !_parando.IsCancellationRequested && !emRepouso())
        {
            _rodada = RodarAsync(_parando.Token);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed round (database away) is logged and the next one tries again.")]
    private async Task RodarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await lembretes().RodarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        catch (Exception ex)
        {
            log.Write(LogSeverity.Error, "calendario.lembretes.rodada-falhou", new Dictionary<string, object?>(StringComparer.Ordinal) { ["Erro"] = ex.GetType().Name });
        }
    }
}

public static class CalendarioServiceCollectionExtensions
{
    /// <summary>The reminders pushed to the center. The round runs every <paramref name="intervalo"/> (null = off; the host reads <c>Flow4Tech:Calendario:LembretesSegundos</c>).</summary>
    public static IServiceCollection AddLembretesDoCalendario(this IServiceCollection services, Func<IServiceProvider, TimeSpan?> intervalo)
    {
        ArgumentNullException.ThrowIfNull(intervalo);
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton<IUnidadesDosLembretes, UnidadesDosLembretes>();
        services.AddSingleton<LembretesEntregues>();
        services.AddHostedService(provider => new RodadaDeLembretes(provider.GetRequiredService<LembretesEntregues>, provider.GetRequiredService<ITechnicalLog>(), () => intervalo(provider), provider.EmRepouso));
        return services;
    }

    public static IServiceCollection AddCalendario(this IServiceCollection services)
    {
        services.AddSingleton<ICalendarioStore, PostgresCalendarioStore>();
        services.AddSingleton<IFinanceiroDoEventoStore, PostgresFinanceiroDoEventoStore>();
        services.AddSingleton<GestaoDoCalendario>();
        services.AddSingleton<GestaoDoFinanceiroDoEvento>();
        services.AddSingleton<EventosParaResultado>();
        services.AddSingleton<IcalSubscriptionsDatabase>();
        services.AddSingleton<IAssinaturasIcal, PostgresAssinaturasIcal>();
        services.AddSingleton<AssinaturaIcal>();
        return services;
    }
}
