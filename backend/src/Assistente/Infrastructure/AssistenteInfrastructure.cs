using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Assistente.Infrastructure;

internal sealed class ChaveRow
{
    public string Modo { get; set; } = "";

    public string? Provedor { get; set; }

    public byte[]? ChaveCifrada { get; set; }

    public string? Final { get; set; }

    public string? Modelo { get; set; }

    public string? ModeloNome { get; set; }

    public int? AvisoVersao { get; set; }

    public Guid? AceitoPor { get; set; }

    public DateTimeOffset? AceitoEm { get; set; }
}

internal sealed class AssistenteDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

/// <summary>The AI key on PostgreSQL. Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does).</summary>
internal sealed class PostgresChavesDeIaStore : IChavesDeIaStore
{
    public async Task TravarAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var trava = "assistente-chaves:" + organizationId.ToString("D");
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({trava}, 0))", cancellationToken);
    }

    public async Task<ConfiguracaoDeIa?> LerAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var rows = await context.Database.SqlQuery<ChaveRow>(
            $"""
            SELECT modo AS "Modo", provedor AS "Provedor", chave_cifrada AS "ChaveCifrada", final AS "Final", modelo AS "Modelo", modelo_nome AS "ModeloNome",
                   aviso_versao AS "AvisoVersao", aceito_por AS "AceitoPor", aceito_em AS "AceitoEm"
            FROM assistente_chaves WHERE unidade_id IS NOT DISTINCT FROM {unitId}::uuid
            """).ToListAsync(cancellationToken);
        return rows.SingleOrDefault() is { } r
            ? new ConfiguracaoDeIa(unitId, r.Modo == "sem-ia" ? null : new ChaveDeIa(r.Provedor!, r.ChaveCifrada!, r.Final!, r.Modelo!, r.ModeloNome!, r.AvisoVersao!.Value, r.AceitoPor!.Value, r.AceitoEm!.Value))
            : null;
    }

    public async Task GravarAsync(Guid organizationId, ConfiguracaoDeIa configuracao, Guid por, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        await using var context = Contexto(organizationId);
        var k = configuracao.Chave;
        var cifrada = k?.Cifrada.ToArray();
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assistente_chaves (id, organizacao_id, unidade_id, modo, provedor, chave_cifrada, final, modelo, modelo_nome, aviso_versao, aceito_por, aceito_em, alterada_por, alterada_em)
            VALUES ({EntityId.New().Value}, {organizationId}, {configuracao.UnidadeId}::uuid, {(k is null ? "sem-ia" : "chave")}, {k?.Provedor}::text, {cifrada}::bytea, {k?.Final}::text, {k?.Modelo}::text, {k?.ModeloNome}::text,
                    {k?.AvisoVersao}::integer, {k?.AceitoPor}::uuid, {k?.AceitoEm}::timestamptz, {por}, {now})
            ON CONFLICT (organizacao_id, unidade_id) DO UPDATE SET
              modo = EXCLUDED.modo, provedor = EXCLUDED.provedor, chave_cifrada = EXCLUDED.chave_cifrada, final = EXCLUDED.final, modelo = EXCLUDED.modelo, modelo_nome = EXCLUDED.modelo_nome,
              aviso_versao = EXCLUDED.aviso_versao, aceito_por = EXCLUDED.aceito_por, aceito_em = EXCLUDED.aceito_em, alterada_por = EXCLUDED.alterada_por, alterada_em = EXCLUDED.alterada_em
            """,
            cancellationToken);
    }

    public async Task RemoverAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        await context.Database.ExecuteSqlAsync($"DELETE FROM assistente_chaves WHERE unidade_id IS NOT DISTINCT FROM {unitId}::uuid", cancellationToken);
    }

    private static AssistenteDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}

public static class AssistenteServices
{
    /// <summary><paramref name="chaveMestra"/> reads <c>ASSISTENTE_MASTER_KEY</c> late, after every configuration source is loaded. Missing or malformed: the assistant is unavailable and everything else works.
    /// <paramref name="limpeza"/>: how often the expired conversations are deleted; null turns the round off.</summary>
    public static IServiceCollection AddAssistente(this IServiceCollection services, Func<IServiceProvider, string?> chaveMestra, Func<IServiceProvider, TimeSpan?> limpeza)
    {
        ArgumentNullException.ThrowIfNull(limpeza);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(chaveMestra);
        services.AddSingleton<ICofreDeChaves>(provider => new CofreDeChaves(chaveMestra(provider)));
        services.AddSingleton(_ => new TransporteDosProvedores(TransporteDosProvedores.Rede()));
        services.AddSingleton<IProvedorDeIa, ProvedorAnthropic>();
        services.AddSingleton<IProvedorDeIa, ProvedorOpenAi>();
        services.AddSingleton<IProvedorDeIa, ProvedorGoogle>();
        services.AddSingleton<IChavesDeIaStore, PostgresChavesDeIaStore>();
        services.AddSingleton<ChaveDoAssistente>();
        services.AddSingleton(_ => ConhecimentoGerado.Ler());
        services.TryAddSingleton<AssistantUnitsDatabase>();
        services.AddSingleton<IConversasStore, PostgresConversasStore>();
        services.AddSingleton<IUnidadesComConversas, UnidadesComConversas>();
        services.AddSingleton<IFerramentaDoAssistente, FerramentaAbrirTela>();
        services.AddSingleton<ExecutorDeFerramentas>();
        services.AddSingleton<IPropostasStore, PostgresPropostasStore>();
        services.AddSingleton<PropostasDoAssistente>();
        services.AddSingleton<IConsumoStore, PostgresConsumoStore>();
        services.AddSingleton<ConsumoDoAssistente>();
        services.AddSingleton<ConversasDoAssistente>();
        services.AddHostedService(provider => new RodadaDasConversas(provider.GetRequiredService<ConversasDoAssistente>, provider.GetRequiredService<ITechnicalLog>(), () => limpeza(provider), provider.EmRepouso));
        return services;
    }
}
