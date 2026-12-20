using Npgsql;

namespace Flow4Tech.Carga;

/// <summary>Raised when the tool is pointed at a database that is not on this machine or in this compose project.</summary>
internal sealed class BancoNaoLocalException : Exception
{
    public BancoNaoLocalException()
    {
    }

    public BancoNaoLocalException(string message)
        : base(message)
    {
    }

    public BancoNaoLocalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The tool writes a year of fake sales: it must never reach staging or production. Only loopback addresses and the compose service names of the load stack are accepted; everything else is
/// refused BEFORE a connection is opened, whatever the database is called. An IP that is not loopback is refused too (a remote database can sit behind any name).
/// </summary>
internal static class GuardaDeBancoLocal
{
    private static readonly string[] HostsDaPilhaDeCarga = ["localhost", "db", "host.docker.internal"];

    public static bool EhLocal(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var limpo = host.Trim().TrimStart('[').TrimEnd(']');
        if (HostsDaPilhaDeCarga.Contains(limpo, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return System.Net.IPAddress.TryParse(limpo, out var ip) && System.Net.IPAddress.IsLoopback(ip);
    }

    /// <summary>Throws unless every host of the connection string (a list is allowed) is local.</summary>
    public static void Exigir(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        var host = new NpgsqlConnectionStringBuilder(connectionString).Host ?? string.Empty;
        foreach (var parte in host.Split(','))
        {
            if (!EhLocal(parte))
            {
                throw new BancoNaoLocalException($"Refused: '{parte}' is not a local database. The load tools run only against localhost, a loopback address or the compose service 'db'.");
            }
        }
    }
}
