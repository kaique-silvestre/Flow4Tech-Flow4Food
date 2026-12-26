using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Cozinha.Infrastructure;

internal sealed class PracaRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";

    public int Ordem { get; set; }

    public bool Ativa { get; set; }
}

internal sealed class PracaDaUnidadeRow
{
    public Guid PracaId { get; set; }

    public bool Padrao { get; set; }
}

internal sealed class DestinoRow
{
    public Guid? ProdutoId { get; set; }

    public Guid? CategoriaId { get; set; }

    public Guid? PracaId { get; set; }
}

internal sealed class CozinhaDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

/// <summary>The stations on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
public sealed class PostgresPracasStore : IPracasStore
{
    public async Task TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var chave = "cozinha-pracas:" + organizationId.ToString("D");
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<IReadOnlyList<Praca>> ListarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<PracaRow>($"""SELECT id AS "Id", nome AS "Nome", ordem AS "Ordem", ativa AS "Ativa" FROM pracas ORDER BY ordem, nome, id""").ToListAsync(cancellationToken);
        return [.. rows.Select(r => new Praca(r.Id, r.Nome, r.Ordem, r.Ativa))];
    }

    public async Task<PracasDaUnidade> DaUnidadeAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<PracaDaUnidadeRow>(
            $"""
            SELECT u.praca_id AS "PracaId", u.padrao AS "Padrao" FROM pracas_da_unidade u
            JOIN pracas p ON p.organizacao_id = u.organizacao_id AND p.id = u.praca_id
            WHERE u.unidade_id = {unitId} AND p.ativa
            """).ToListAsync(cancellationToken);
        return new PracasDaUnidade(rows.Select(r => r.PracaId).ToHashSet(), rows.FirstOrDefault(r => r.Padrao)?.PracaId);
    }

    public async Task<bool> EhPadraoAsync(Guid organizationId, Guid pracaId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        return (await context.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM pracas_da_unidade WHERE praca_id = {pracaId} AND padrao) AS "Value" """).ToListAsync(cancellationToken)).Single();
    }

    public async Task InserirAsync(Guid organizationId, Praca praca, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(praca);
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"INSERT INTO pracas (id, organizacao_id, nome, ordem, ativa, criada_em) VALUES ({praca.Id}, {organizationId}, {praca.Nome}, {praca.Ordem}, {praca.Ativa}, {now})", cancellationToken);
    }

    public async Task AlterarAsync(Guid organizationId, Praca praca, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(praca);
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"UPDATE pracas SET nome = {praca.Nome}, ordem = {praca.Ordem}, ativa = {praca.Ativa} WHERE id = {praca.Id}", cancellationToken);
    }

    public async Task DefinirDaUnidadeAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> pracas, Guid? padrao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pracas);
        await using var context = Contexto(organizationId);
        var ids = pracas.ToArray();
        await context.Database.ExecuteSqlAsync($"DELETE FROM pracas_da_unidade WHERE unidade_id = {unitId}", cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO pracas_da_unidade (organizacao_id, unidade_id, praca_id, padrao) SELECT {organizationId}, {unitId}, p, p IS NOT DISTINCT FROM {padrao}::uuid FROM unnest({ids}) AS p",
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<AlvoDoDestino, DestinoDefinido>> DestinosAsync(Guid organizationId, IReadOnlyCollection<AlvoDoDestino> alvos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alvos);
        await using var context = Contexto(organizationId);
        var (produtos, categorias) = (alvos.Where(a => !a.EhCategoria).Select(a => a.Id).ToArray(), alvos.Where(a => a.EhCategoria).Select(a => a.Id).ToArray());
        var rows = await context.Database.SqlQuery<DestinoRow>(
            $"""SELECT produto_id AS "ProdutoId", categoria_id AS "CategoriaId", praca_id AS "PracaId" FROM destinos_de_preparo WHERE produto_id = ANY({produtos}) OR categoria_id = ANY({categorias})""")
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.ProdutoId is { } p ? new AlvoDoDestino(p, false) : new AlvoDoDestino(r.CategoriaId!.Value, true), r => new DestinoDefinido(r.PracaId));
    }

    public async Task DefinirDestinoAsync(Guid organizationId, AlvoDoDestino alvo, DestinoDefinido? destino, Guid por, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alvo);
        await using var context = Contexto(organizationId);
        Guid? produto = alvo.EhCategoria ? null : alvo.Id;
        Guid? categoria = alvo.EhCategoria ? alvo.Id : null;
        await context.Database.ExecuteSqlAsync($"DELETE FROM destinos_de_preparo WHERE produto_id = {produto}::uuid OR categoria_id = {categoria}::uuid", cancellationToken);
        if (destino is not null)
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO destinos_de_preparo (id, organizacao_id, produto_id, categoria_id, praca_id, definido_por, definido_em) VALUES ({EntityId.New().Value}, {organizationId}, {produto}, {categoria}, {destino.PracaId}, {por}, {now})",
                cancellationToken);
        }
    }

    private static CozinhaDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

public static class CozinhaServices
{
    public static IServiceCollection AddCozinha(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IPracasStore, PostgresPracasStore>();
        services.AddSingleton<GestaoDePracas>();
        services.AddImpressao();
        services.AddPreparo();
        services.AddSingleton<ITemposDePreparoStore, PostgresTemposDePreparoStore>();
        services.AddSingleton<IConsultaDeTemposDePreparo, ConsultaDeTemposDePreparo>();
        return services;
    }
}
