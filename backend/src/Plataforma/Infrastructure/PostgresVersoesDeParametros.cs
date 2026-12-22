using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class VersaoDeParametrosRow
{
    public int Versao { get; set; }

    public string Valores { get; set; } = "";

    public string Motivo { get; set; } = "";

    public Guid AdministradorId { get; set; }

    public string AdministradorNome { get; set; } = "";

    public DateTimeOffset CriadaEm { get; set; }

    public int? RestauraVersao { get; set; }
}

/// <summary>The versions of the global parameters on PostgreSQL (migration 0370), on the transaction of the unit of work in progress. Append-only: the platform role has SELECT and INSERT only.</summary>
internal sealed class PostgresVersoesDeParametros : IVersoesDeParametros
{
    public Task<VersaoDeParametros?> UltimaAsync(CancellationToken cancellationToken) => PrimeiraAsync(null, cancellationToken);

    public Task<VersaoDeParametros?> PorNumeroAsync(int versao, CancellationToken cancellationToken) => PrimeiraAsync(versao, cancellationToken);

    public async Task<IReadOnlyList<VersaoDeParametros>> HistoricoAsync(int limite, CancellationToken cancellationToken) => await ListarAsync(limite, null, cancellationToken);

    public async Task TravarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended('plataforma:parametros', 0))", cancellationToken);
    }

    public async Task InserirAsync(VersaoDeParametros versao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versao);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var json = ParametrosJson.Serializar(versao.Parametros);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_parametros_versoes (versao, valores, motivo, administrador_id, restaura_versao, criada_em)
            VALUES ({versao.Versao}, CAST({json} AS jsonb), {versao.Motivo}, {versao.AdministradorId}, {versao.RestauraVersao}, {versao.CriadaEm})
            """,
            cancellationToken);
    }

    private static async Task<VersaoDeParametros?> PrimeiraAsync(int? numero, CancellationToken cancellationToken)
    {
        var linhas = await ListarAsync(1, numero, cancellationToken);
        return linhas.Count > 0 ? linhas[0] : null;
    }

    private static async Task<IReadOnlyList<VersaoDeParametros>> ListarAsync(int limite, int? numero, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<VersaoDeParametrosRow>($"""
            SELECT v.versao AS "Versao", v.valores::text AS "Valores", v.motivo AS "Motivo", v.administrador_id AS "AdministradorId", a.nome AS "AdministradorNome", v.criada_em AS "CriadaEm", v.restaura_versao AS "RestauraVersao"
              FROM plataforma_parametros_versoes v JOIN plataforma_administradores a ON a.id = v.administrador_id
             WHERE CAST({numero} AS integer) IS NULL OR v.versao = CAST({numero} AS integer)
             ORDER BY v.versao DESC
             LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new VersaoDeParametros(l.Versao, ParametrosJson.Ler(l.Valores), l.Motivo, l.AdministradorId, l.AdministradorNome, l.CriadaEm, l.RestauraVersao))];
    }
}
