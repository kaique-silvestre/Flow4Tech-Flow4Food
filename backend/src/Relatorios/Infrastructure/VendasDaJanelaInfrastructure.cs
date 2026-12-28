using System.Text.Json;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Relatorios.Infrastructure;

internal sealed class LinhaDaJanela
{
    public int Comandas { get; set; }

    public string Produtos { get; set; } = "";

    public DateTimeOffset CongeladoEm { get; set; }
}

public sealed class PostgresVendasDaJanelaStore : IVendasDaJanelaStore
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public async Task<VendasCongeladas?> AcharAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var linhas = await context.Database.SqlQuery<LinhaDaJanela>(
            $"""
            SELECT comandas AS "Comandas", produtos::text AS "Produtos", congelado_em AS "CongeladoEm"
            FROM relatorio_vendas_janela WHERE unidade_id = {unitId} AND desde = {janela.Desde} AND ate = {janela.Ate}
            """).ToListAsync(cancellationToken);
        return linhas.Select(l => new VendasCongeladas(l.Comandas, JsonSerializer.Deserialize<List<ProdutoDaJanela>>(l.Produtos, Json)!, l.CongeladoEm)).SingleOrDefault();
    }

    public async Task<bool> CongelarAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, VendasCongeladas vendas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vendas);
        await using var context = Contexto(organizationId);
        var produtos = JsonSerializer.Serialize(vendas.Produtos, Json);
        return await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO relatorio_vendas_janela (organizacao_id, unidade_id, desde, ate, comandas, produtos, congelado_em)
            VALUES ({organizationId}, {unitId}, {janela.Desde}, {janela.Ate}, {vendas.Comandas}, {produtos}::jsonb, {vendas.CongeladoEm})
            ON CONFLICT (organizacao_id, unidade_id, desde, ate) DO NOTHING
            """,
            cancellationToken) > 0;
    }

    public async Task RemoverAsync(Guid organizationId, Guid unitId, JanelaDoEvento janela, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_vendas_janela WHERE unidade_id = {unitId} AND desde = {janela.Desde} AND ate = {janela.Ate}", cancellationToken);
    }

    public async Task<bool> ArquivadoAsync(Guid organizationId, IReadOnlyCollection<DateOnly> meses, CancellationToken cancellationToken)
    {
        await using var context = Contexto(organizationId);
        var lista = meses.ToArray();
        return (await context.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM relatorio_mes WHERE congelado AND mes = ANY({lista})) AS "Value" """).ToListAsync(cancellationToken)).Single();
    }

    private static RelatoriosDbContext Contexto(Guid organizationId) => new(TenantUnitOfWork.Require(organizationId));
}
