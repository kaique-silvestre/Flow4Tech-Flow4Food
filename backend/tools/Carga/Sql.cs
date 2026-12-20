using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Flow4Tech.Infrastructure.Data;
using Npgsql;

namespace Flow4Tech.Carga;

/// <summary>
/// The one place that runs a SQL text held in a variable. Justified suppression of CA2100 (same precedent as <c>MigrationRunner</c>): every text passed here is a literal written in this project
/// (checks and DDL-free reads), never input from a person, a file or the network; values always travel as parameters.
/// </summary>
internal static class Sql
{
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Texts are literals of this tool; values are parameters.")]
    public static NpgsqlCommand Comando(TenantTransaction tx, string texto, params (string Nome, object Valor)[] parametros)
    {
        ArgumentNullException.ThrowIfNull(tx);
        var comando = new NpgsqlCommand(texto, tx.Connection, tx.Transaction);
        foreach (var (nome, valor) in parametros)
        {
            _ = comando.Parameters.AddWithValue(nome, valor);
        }

        return comando;
    }

    public static async Task<long> EscalarAsync(TenantTransaction tx, string texto, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = Comando(tx, texto, parametros);
        var valor = await comando.ExecuteScalarAsync();
        return valor is null or DBNull ? 0L : Convert.ToInt64(valor, CultureInfo.InvariantCulture);
    }

    public static async Task<int> ExecutarAsync(TenantTransaction tx, string texto, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = Comando(tx, texto, parametros);
        return await comando.ExecuteNonQueryAsync();
    }

    public static async Task<List<object?[]>> LerAsync(TenantTransaction tx, string texto, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = Comando(tx, texto, parametros);
        await using var leitor = await comando.ExecuteReaderAsync();
        var linhas = new List<object?[]>();
        while (await leitor.ReadAsync())
        {
            var linha = new object?[leitor.FieldCount];
            for (var i = 0; i < linha.Length; i++)
            {
                linha[i] = await leitor.IsDBNullAsync(i) ? null : leitor.GetValue(i);
            }

            linhas.Add(linha);
        }

        return linhas;
    }
}
