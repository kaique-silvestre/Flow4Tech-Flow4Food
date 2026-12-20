using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Npgsql;
using NpgsqlTypes;

namespace Flow4Tech.Carga;

/// <summary>The two credentials of the load stack, the same model as production: the owner creates the organizations, the restricted application role (RLS enforced) writes and reads everything else.</summary>
internal sealed class BancoDeCarga : IAsyncDisposable
{
    private BancoDeCarga(NpgsqlDataSource dono, NpgsqlDataSource app)
    {
        Dono = dono;
        App = app;
        Tenant = new TenantDatabase(app);
    }

    public NpgsqlDataSource Dono { get; }

    public NpgsqlDataSource App { get; }

    public TenantDatabase Tenant { get; }

    public static BancoDeCarga Abrir(string donoUrl, string appUrl)
    {
        var dono = ToConnectionString(donoUrl);
        var app = ToConnectionString(appUrl);
        GuardaDeBancoLocal.Exigir(dono);
        GuardaDeBancoLocal.Exigir(app);
        return new BancoDeCarga(NpgsqlDataSource.Create(dono), NpgsqlDataSource.Create(app));
    }

    public async ValueTask DisposeAsync()
    {
        await Dono.DisposeAsync();
        await App.DisposeAsync();
    }

    /// <summary>Accepts the compose style <c>postgres://user:password@host:port/db</c> or an Npgsql connection string.</summary>
    public static string ToConnectionString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.StartsWith("postgres", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        var credentials = uri.UserInfo.Split(':', 2);
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : null,
            CommandTimeout = 600,
        }.ConnectionString;
    }

    public async Task<TenantTransaction> ComecarAsync(Guid organizacao, Guid unidade) => await Tenant.BeginAsync(new OrganizationContext(organizacao, unidade));
}

/// <summary>
/// Bulk insert of one table inside the unit of work in progress: batches of rows sent as typed arrays and expanded by <c>unnest</c> in ONE statement. (COPY would be faster but PostgreSQL refuses it on a
/// table with row-level security, and the tables must keep their RLS: the application credential writes them, under the organization context, exactly as the server does.) The same constraints,
/// composite foreign keys and policies apply as to any insert.
/// </summary>
internal static class Copia
{
    private const int TamanhoDoLote = 2000;

    public static async Task<long> EscreverAsync(TenantTransaction tx, string tabela, (string Coluna, NpgsqlDbType Tipo)[] colunas, IEnumerable<object?[]> linhas)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(colunas);
        ArgumentNullException.ThrowIfNull(linhas);
        var lote = new List<object?[]>(TamanhoDoLote);
        long total = 0;
        foreach (var linha in linhas)
        {
            lote.Add(linha);
            if (lote.Count == TamanhoDoLote)
            {
                total += await InserirAsync(tx, tabela, colunas, lote);
                lote.Clear();
            }
        }

        return lote.Count > 0 ? total + await InserirAsync(tx, tabela, colunas, lote) : total;
    }

    private static async Task<long> InserirAsync(TenantTransaction tx, string tabela, (string Coluna, NpgsqlDbType Tipo)[] colunas, List<object?[]> lote)
    {
        var nomes = string.Join(", ", colunas.Select(c => c.Coluna));
        var arrays = string.Join(", ", colunas.Select((_, i) => $"@p{i}"));
        var apelidos = string.Join(", ", colunas.Select((_, i) => $"c{i}"));
        await using var comando = Sql.Comando(tx, $"INSERT INTO {tabela} ({nomes}) SELECT {apelidos} FROM unnest({arrays}) AS t({apelidos})");
        for (var i = 0; i < colunas.Length; i++)
        {
            comando.Parameters.Add(new NpgsqlParameter($"p{i}", NpgsqlDbType.Array | colunas[i].Tipo) { Value = Coluna(colunas[i].Tipo, lote, i) });
        }

        return await comando.ExecuteNonQueryAsync();
    }

    private static Array Coluna(NpgsqlDbType tipo, List<object?[]> lote, int i) => tipo switch
    {
        NpgsqlDbType.Uuid => lote.Select(l => (Guid?)l[i]).ToArray(),
        NpgsqlDbType.Text or NpgsqlDbType.Jsonb => lote.Select(l => (string?)l[i]).ToArray(),
        NpgsqlDbType.Integer => lote.Select(l => (int?)l[i]).ToArray(),
        NpgsqlDbType.Bigint => lote.Select(l => (long?)l[i]).ToArray(),
        NpgsqlDbType.Smallint => lote.Select(l => (short?)l[i]).ToArray(),
        NpgsqlDbType.Boolean => lote.Select(l => (bool?)l[i]).ToArray(),
        NpgsqlDbType.Numeric => lote.Select(l => (decimal?)l[i]).ToArray(),
        NpgsqlDbType.Date => lote.Select(l => (DateTime?)l[i]).ToArray(),
        NpgsqlDbType.TimestampTz => lote.Select(l => (DateTimeOffset?)l[i]).ToArray(),
        _ => throw new NotSupportedException($"Column type {tipo} is not handled by the bulk insert."),
    };
}
