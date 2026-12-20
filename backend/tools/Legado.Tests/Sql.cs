using System.Diagnostics.CodeAnalysis;
using Npgsql;

namespace Flow4Tech.Legado.Tests;

/// <summary>The one place of the tests that runs a SQL text held in a variable (same justified CA2100 suppression as the tool): every text is a literal of these tests, never input.</summary>
internal static class Sql
{
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Texts are literals of the tests.")]
    public static NpgsqlCommand Comando(NpgsqlConnection conexao, string texto, NpgsqlTransaction? transacao = null, params (string Nome, object Valor)[] parametros)
    {
        var comando = new NpgsqlCommand(texto, conexao, transacao);
        foreach (var (nome, valor) in parametros)
        {
            _ = comando.Parameters.AddWithValue(nome, valor);
        }

        return comando;
    }
}
