using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Npgsql;

namespace Flow4Tech.Legado;

/// <summary>Connection strings come from environment variables only and are never printed: this is also where an error text is scrubbed of them.</summary>
internal static class Conexao
{
    /// <summary>Accepts <c>postgres://user:password@host:port/database</c> or the Npgsql "Host=...;..." form.</summary>
    public static NpgsqlConnectionStringBuilder Construir(string valor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(valor);
        if (!valor.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) && !valor.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return new NpgsqlConnectionStringBuilder(valor);
        }

        var uri = new Uri(valor);
        var partes = uri.UserInfo.Split(':', 2);
        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(partes[0]),
            Password = partes.Length > 1 ? Uri.UnescapeDataString(partes[1]) : null,
        };
    }

    /// <summary>The old database is a RESTORED COPY on this machine. Anything else (a host that is not loopback or a socket) is refused unless the operator says so explicitly.</summary>
    public static void ExigirLocal(NpgsqlConnectionStringBuilder conexao, Func<string, string?> ambiente)
    {
        ArgumentNullException.ThrowIfNull(conexao);
        ArgumentNullException.ThrowIfNull(ambiente);
        var host = conexao.Host ?? string.Empty;
        var local = host.StartsWith('/') || host is "localhost" or "127.0.0.1" or "::1" or "[::1]";
        if (!local && ambiente("LEGADO_PERMITIR_BANCO_REMOTO") != "sim")
        {
            throw new ErroDeUsoException("O banco antigo precisa ser uma cópia restaurada nesta máquina (localhost). Para outro endereço, defina LEGADO_PERMITIR_BANCO_REMOTO=sim sabendo que é uma cópia, nunca o banco em uso.");
        }
    }

    /// <summary>The operator names the restored copy; it must be exactly the database the connection reaches (a tunnel to production on localhost is caught here).</summary>
    public static void ExigirCopia(NpgsqlConnectionStringBuilder conexao, string? copiaRestaurada)
    {
        ArgumentNullException.ThrowIfNull(conexao);
        if (string.IsNullOrWhiteSpace(copiaRestaurada))
        {
            throw new ErroDeUsoException("Falta --copia-restaurada <nome do banco>: informe o nome da cópia restaurada que você está lendo.");
        }

        if (!string.Equals(conexao.Database, copiaRestaurada, StringComparison.Ordinal))
        {
            throw new ErroDeUsoException("O banco da conexão não é o informado em --copia-restaurada: confira que a URL aponta para a cópia restaurada.");
        }
    }

    /// <summary>Two connections that reach the same server, port and database are the same database.</summary>
    public static bool MesmoBanco(NpgsqlConnectionStringBuilder a, NpgsqlConnectionStringBuilder b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        static string Servidor(string? host) => host is "localhost" or "127.0.0.1" or "::1" or "[::1]" or null or "" ? "local" : host.ToUpperInvariant();
        return string.Equals(a.Database, b.Database, StringComparison.Ordinal) && a.Port == b.Port && Servidor(a.Host) == Servidor(b.Host);
    }

    /// <summary>The text without any of the secrets (the whole connection strings, the passwords).</summary>
    public static string Esconder(string texto, IEnumerable<string?> segredos)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentNullException.ThrowIfNull(segredos);
        var limpo = texto;
        foreach (var segredo in segredos.Where(s => !string.IsNullOrEmpty(s)).SelectMany(Pedacos).OrderByDescending(s => s.Length))
        {
            limpo = limpo.Replace(segredo, "***", StringComparison.Ordinal);
        }

        return limpo;
    }

    private static IEnumerable<string> Pedacos(string? segredo)
    {
        yield return segredo!;
        NpgsqlConnectionStringBuilder? construido = null;
        try
        {
            construido = Construir(segredo!);
        }
        catch (Exception erro) when (erro is ArgumentException or UriFormatException or FormatException)
        {
            // not a connection string: the whole text is the secret.
        }

        if (construido?.Password is { Length: > 0 } senha)
        {
            yield return senha;
        }
    }

    /// <summary>The wrapper that runs every query: text held in a variable is built only from literals of this tool (values travel as parameters), and a query that is not a read is refused before the database sees it.</summary>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Texts are literals of this tool; values are parameters; only SELECT/WITH are accepted.")]
    public static NpgsqlCommand Comando(NpgsqlConnection conexao, NpgsqlTransaction transacao, string texto, params (string Nome, object? Valor)[] parametros)
    {
        ArgumentNullException.ThrowIfNull(conexao);
        ArgumentNullException.ThrowIfNull(texto);
        var inicio = texto.TrimStart();
        if (!inicio.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && !inicio.StartsWith("WITH", StringComparison.OrdinalIgnoreCase) && !inicio.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase))
        {
            throw new ErroDeUsoException("Só leituras são permitidas.");
        }

        var comando = new NpgsqlCommand(texto, conexao, transacao);
        foreach (var (nome, valor) in parametros)
        {
            _ = comando.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
        }

        return comando;
    }

    public static async Task<List<T>> LerAsync<T>(NpgsqlConnection conexao, NpgsqlTransaction transacao, string texto, Func<NpgsqlDataReader, T> mapear, params (string Nome, object? Valor)[] parametros)
    {
        ArgumentNullException.ThrowIfNull(mapear);
        await using var comando = Comando(conexao, transacao, texto, parametros);
        await using var leitor = await comando.ExecuteReaderAsync();
        var itens = new List<T>();
        while (await leitor.ReadAsync())
        {
            itens.Add(mapear(leitor));
        }

        return itens;
    }

    public static async Task<long> EscalarAsync(NpgsqlConnection conexao, NpgsqlTransaction transacao, string texto, params (string Nome, object? Valor)[] parametros)
    {
        await using var comando = Comando(conexao, transacao, texto, parametros);
        var valor = await comando.ExecuteScalarAsync();
        return valor is null or DBNull ? 0L : Convert.ToInt64(valor, CultureInfo.InvariantCulture);
    }
}

/// <summary>An error of ours, with a message written by this tool (no value of any row): the only kind whose text is printed as it is.</summary>
internal sealed class ErroDeUsoException : Exception
{
    public ErroDeUsoException()
    {
    }

    public ErroDeUsoException(string message)
        : base(message)
    {
    }

    public ErroDeUsoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
