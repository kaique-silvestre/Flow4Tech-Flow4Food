using Npgsql;

namespace Flow4Tech.Infrastructure.Data;

/// <summary>
/// What the Control Tower does ACROSS organizations, on the PLATFORM-role credential (<c>flow4tech_plataforma</c>, already in the web host for the platform's own tables) with the narrow privilege migrations 0360
/// and 0361 gave that role and nothing else: the platform registry (<c>operacao_organizacoes</c>, ids and keys), the list of every organization (<c>plataforma_resumo_das_organizacoes</c>) and one
/// <c>SECURITY DEFINER</c> function per act that changes the organization's own row. Each function sets the organization's context itself, so the RLS is never switched off. The operator credential (console)
/// never enters the web process, and tenant data keeps the application credential. <see cref="RunAsync{T}"/> makes <see cref="PlatformRegistryDatabase"/> use the platform credential for the work inside it.
/// </summary>
public sealed class CrossTenantDatabase(PlatformDatabase platform)
{
    private static readonly AsyncLocal<NpgsqlDataSource?> Ambient = new();

    /// <summary>The data source of the work in progress inside <see cref="RunAsync{T}"/>, or null outside it.</summary>
    internal static NpgsqlDataSource? Current => Ambient.Value;

    /// <summary>True when the platform credential is configured on this host (a host without it keeps the original behavior of the console's services).</summary>
    public bool Configured => platform.Configured;

    /// <summary>Runs <paramref name="work"/> with the platform credential as the one the platform registry uses.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var source = platform.Source;
        var previous = Ambient.Value;
        Ambient.Value = source;
        try
        {
            return await work();
        }
        finally
        {
            Ambient.Value = previous;
        }
    }

    /// <summary>An open connection with the platform credential, outside any organization context.</summary>
    public async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken = default) => await platform.Source.OpenConnectionAsync(cancellationToken);

    /// <summary>
    /// Every organization (or the one named) with its counts, from <c>plataforma_resumo_das_organizacoes</c> (migration 0360): the function visits each organization under its OWN context, so the RLS is
    /// never switched off. Platform credential only; no organization context is open on this connection.
    /// </summary>
    public async Task<IReadOnlyList<ResumoDeOrganizacaoLinha>> ResumosAsync(Guid? organizacaoId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT * FROM plataforma_resumo_das_organizacoes(@id)", connection);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = organizacaoId is { } id ? id : DBNull.Value });
        var linhas = new List<ResumoDeOrganizacaoLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new ResumoDeOrganizacaoLinha(
                reader.GetGuid(0),
                reader.GetString(1),
                await TextoAsync(reader, 2, cancellationToken),
                await TextoAsync(reader, 3, cancellationToken),
                await TextoAsync(reader, 4, cancellationToken),
                await InstanteAsync(reader, 5, cancellationToken),
                await TextoAsync(reader, 6, cancellationToken),
                await InstanteAsync(reader, 7, cancellationToken),
                await reader.IsDBNullAsync(8, cancellationToken) ? null : reader.GetInt32(8),
                reader.GetInt32(9),
                reader.GetInt32(10),
                await InstanteAsync(reader, 11, cancellationToken),
                await TextoAsync(reader, 12, cancellationToken),
                await TextoAsync(reader, 13, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(14, cancellationToken)));
        }

        return linhas;
    }

    /// <summary>Who read an announcement, in each of the given organizations, from <c>plataforma_leituras_do_comunicado</c> (migration 0385): the function visits each under its OWN context, so the RLS is never switched off.</summary>
    public async Task<IReadOnlyList<LeituraDeComunicadoLinha>> LeiturasDoComunicadoAsync(Guid comunicadoId, IReadOnlyCollection<Guid> organizacoes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacoes);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT r_organizacao, r_usuario, r_nome, r_lido_em FROM plataforma_leituras_do_comunicado(@c, @o)", connection);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = comunicadoId });
        command.Parameters.Add(new NpgsqlParameter("o", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid) { Value = organizacoes.ToArray() });
        var lista = new List<LeituraDeComunicadoLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            lista.Add(new LeituraDeComunicadoLinha(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
        }

        return lista;
    }

    // ---- the acts that change the organization's own row: one SECURITY DEFINER function each (migration 0361) ----

    /// <summary>Edits the registration data. False when the organization does not exist.</summary>
    public Task<bool> EditarAsync(Guid organizacaoId, string nome, string? documento, string? contatoEmail, string? contatoTelefone, CancellationToken cancellationToken = default) =>
        FuncaoAsync(
            Funcao.Editar,
            [Uuid("id", organizacaoId), Texto("nome", nome), Texto("doc", documento), Texto("email", contatoEmail), Texto("tel", contatoTelefone)],
            cancellationToken);

    /// <summary>Sets the own unit limit (null = the default). False when the organization does not exist.</summary>
    public Task<bool> DefinirLimiteAsync(Guid organizacaoId, int? limite, CancellationToken cancellationToken = default) =>
        FuncaoAsync(
            Funcao.DefinirLimite,
            [Uuid("id", organizacaoId), new NpgsqlParameter("limite", NpgsqlTypes.NpgsqlDbType.Integer) { Value = limite is { } l ? l : DBNull.Value }],
            cancellationToken);

    /// <summary>Suspends. False when it already was.</summary>
    public Task<bool> SuspenderAsync(Guid organizacaoId, DateTimeOffset em, string motivo, CancellationToken cancellationToken = default) =>
        FuncaoAsync(Funcao.Suspender, [Uuid("id", organizacaoId), Instante("em", em), Texto("motivo", motivo)], cancellationToken);

    /// <summary>Reactivates. False when it was not suspended.</summary>
    public Task<bool> ReativarAsync(Guid organizacaoId, CancellationToken cancellationToken = default) =>
        FuncaoAsync(Funcao.Reativar, [Uuid("id", organizacaoId)], cancellationToken);

    /// <summary>Ends the organization (marks it and suspends it). False when it already was ended.</summary>
    public Task<bool> EncerrarAsync(Guid organizacaoId, DateTimeOffset em, string motivo, CancellationToken cancellationToken = default) =>
        FuncaoAsync(Funcao.Encerrar, [Uuid("id", organizacaoId), Instante("em", em), Texto("motivo", motivo)], cancellationToken);

    private enum Funcao
    {
        Editar,
        DefinirLimite,
        Suspender,
        Reativar,
        Encerrar,
    }

    private async Task<bool> FuncaoAsync(Funcao funcao, NpgsqlParameter[] parametros, CancellationToken cancellationToken)
    {
        // Literals only: the statement never carries a value, the values are parameters.
        var sql = funcao switch
        {
            Funcao.Editar => "SELECT plataforma_editar_organizacao(@id, @nome, @doc, @email, @tel)",
            Funcao.DefinirLimite => "SELECT plataforma_definir_limite_de_unidades(@id, @limite)",
            Funcao.Suspender => "SELECT plataforma_suspender_organizacao(@id, @em, @motivo)",
            Funcao.Reativar => "SELECT plataforma_reativar_organizacao(@id)",
            _ => "SELECT plataforma_encerrar_organizacao(@id, @em, @motivo)",
        };
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parametros);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static NpgsqlParameter Uuid(string nome, Guid valor) => new(nome, NpgsqlTypes.NpgsqlDbType.Uuid) { Value = valor };

    private static NpgsqlParameter Texto(string nome, string? valor) => new(nome, NpgsqlTypes.NpgsqlDbType.Text) { Value = valor is null ? DBNull.Value : valor };

    private static NpgsqlParameter Instante(string nome, DateTimeOffset valor) => new(nome, NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = valor.ToUniversalTime() };

    private static async Task<string?> TextoAsync(NpgsqlDataReader reader, int coluna, CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(coluna, cancellationToken) ? null : reader.GetString(coluna);

    private static async Task<DateTimeOffset?> InstanteAsync(NpgsqlDataReader reader, int coluna, CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(coluna, cancellationToken) ? null : await reader.GetFieldValueAsync<DateTimeOffset>(coluna, cancellationToken);
}

/// <summary>One row of <c>plataforma_resumo_das_organizacoes</c>: an organization with the counts the platform screens show.</summary>
public sealed record ResumoDeOrganizacaoLinha(
    Guid Id,
    string Nome,
    string? Documento,
    string? ContatoEmail,
    string? ContatoTelefone,
    DateTimeOffset? SuspensaEm,
    string? SuspensaoMotivo,
    DateTimeOffset? EncerradaEm,
    int? LimiteUnidades,
    int Unidades,
    int Usuarios,
    DateTimeOffset? UltimoAcesso,
    string? DonoNome,
    string? DonoEmail,
    DateTimeOffset CriadaEm);

/// <summary>One read receipt of an announcement: who (id and name) read it, in which organization, when.</summary>
public sealed record LeituraDeComunicadoLinha(Guid OrganizacaoId, Guid UsuarioId, string Nome, DateTimeOffset LidoEm);
