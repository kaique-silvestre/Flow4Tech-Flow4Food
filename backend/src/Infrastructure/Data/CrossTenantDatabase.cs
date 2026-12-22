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
                await reader.GetFieldValueAsync<DateTimeOffset>(14, cancellationToken),
                await reader.IsDBNullAsync(15, cancellationToken) ? null : reader.GetGuid(15),
                await TextoAsync(reader, 16, cancellationToken),
                await reader.IsDBNullAsync(17, cancellationToken) ? null : reader.GetInt32(17),
                await reader.IsDBNullAsync(18, cancellationToken) ? null : reader.GetInt32(18)));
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

    // ---- aggregate reads for the Operation panel and the cockpit (migration 0380): counts and dates only, one function each, never a row of an organization ----

    /// <summary>The outbox queue per organization, only the ones with something pending or failed.</summary>
    public async Task<IReadOnlyList<FilaDoOutboxLinha>> FilasDoOutboxAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT r_organizacao_id, r_pendentes, r_falhas, r_mais_antiga_em FROM plataforma_filas_do_outbox()", connection);
        var linhas = new List<FilaDoOutboxLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new FilaDoOutboxLinha(reader.GetGuid(0), reader.GetInt32(1), reader.GetInt32(2), await InstanteAsync(reader, 3, cancellationToken)));
        }

        return linhas;
    }

    /// <summary>What the audit chain verifier stored per organization (the last check and the violation it found, if any).</summary>
    public async Task<IReadOnlyList<VerificacaoDaAuditoriaLinha>> VerificacaoDaAuditoriaAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT r_organizacao_id, r_verificado_em, r_violacao_sequencia, r_violacao_tipo FROM plataforma_verificacao_da_auditoria()", connection);
        var linhas = new List<VerificacaoDaAuditoriaLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new VerificacaoDaAuditoriaLinha(
                reader.GetGuid(0),
                await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken),
                await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetInt64(2),
                await TextoAsync(reader, 3, cancellationToken)));
        }

        return linhas;
    }

    /// <summary>The usage counts of every organization: units, active users, last access and tabs of today and of the period (days in <paramref name="fuso"/>).</summary>
    public async Task<IReadOnlyList<UsoDaOrganizacaoLinha>> UsoDasOrganizacoesAsync(DateTimeOffset agora, string fuso, int dias, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT r_organizacao_id, r_nome, r_suspensa_em, r_encerrada_em, r_criada_em, r_unidades, r_usuarios, r_ultimo_acesso, r_comandas_hoje, r_comandas_periodo FROM plataforma_uso_das_organizacoes(@agora, @fuso, @dias)",
            connection);
        command.Parameters.Add(Instante("agora", agora));
        command.Parameters.Add(Texto("fuso", fuso));
        command.Parameters.Add(new NpgsqlParameter("dias", NpgsqlTypes.NpgsqlDbType.Integer) { Value = dias });
        var linhas = new List<UsoDaOrganizacaoLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new UsoDaOrganizacaoLinha(
                reader.GetGuid(0),
                reader.GetString(1),
                await InstanteAsync(reader, 2, cancellationToken),
                await InstanteAsync(reader, 3, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
                reader.GetInt32(5),
                reader.GetInt32(6),
                await InstanteAsync(reader, 7, cancellationToken),
                reader.GetInt32(8),
                reader.GetInt32(9)));
        }

        return linhas;
    }

    /// <summary>Tabs opened per day and organization over the last <paramref name="dias"/> days (days that had none are absent).</summary>
    public async Task<IReadOnlyList<ComandasDoDiaLinha>> ComandasPorDiaAsync(DateTimeOffset agora, string fuso, int dias, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT r_organizacao_id, r_dia, r_comandas FROM plataforma_comandas_por_dia(@agora, @fuso, @dias)", connection);
        command.Parameters.Add(Instante("agora", agora));
        command.Parameters.Add(Texto("fuso", fuso));
        command.Parameters.Add(new NpgsqlParameter("dias", NpgsqlTypes.NpgsqlDbType.Integer) { Value = dias });
        var linhas = new List<ComandasDoDiaLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new ComandasDoDiaLinha(reader.GetGuid(0), await reader.GetFieldValueAsync<DateOnly>(1, cancellationToken), reader.GetInt32(2)));
        }

        return linhas;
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

    /// <summary>
    /// Moves the organization to the plan (F4-0285): the function locks the organization row and refuses a plan whose limits are below the use. The word of the answer: <c>feito</c>, <c>plano-inexistente</c>,
    /// <c>organizacao-inexistente</c>, <c>abaixo-do-uso-usuarios</c> or <c>abaixo-do-uso-unidades</c>.
    /// </summary>
    public async Task<string> DefinirPlanoAsync(Guid organizacaoId, Guid planoId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT plataforma_definir_plano_da_organizacao(@id, @plano)", connection);
        command.Parameters.Add(Uuid("id", organizacaoId));
        command.Parameters.Add(Uuid("plano", planoId));
        return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // ---- the subscription (migration 0400): read every organization's, the single door that writes it, and what the routines owe ----

    /// <summary>The subscription of every organization (or the one named), each read under its OWN context.</summary>
    public async Task<IReadOnlyList<AssinaturaLinha>> AssinaturasAsync(Guid? organizacaoId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT r_id, r_estado, r_modo, r_desde, r_motivo, r_teste_fim, r_periodo_pago_ate, r_tolerancia_dias, r_excecao_ate, r_leitura_ate, r_suspensa_em FROM plataforma_assinaturas_das_organizacoes(@id)",
            connection);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = organizacaoId is { } id ? id : DBNull.Value });
        var linhas = new List<AssinaturaLinha>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add(new AssinaturaLinha(
                reader.GetGuid(0),
                reader.GetString(1),
                await TextoAsync(reader, 2, cancellationToken),
                await InstanteAsync(reader, 3, cancellationToken),
                await TextoAsync(reader, 4, cancellationToken),
                await InstanteAsync(reader, 5, cancellationToken),
                await InstanteAsync(reader, 6, cancellationToken),
                reader.GetInt32(7),
                await InstanteAsync(reader, 8, cancellationToken),
                await InstanteAsync(reader, 9, cancellationToken),
                await InstanteAsync(reader, 10, cancellationToken)));
        }

        return linhas;
    }

    /// <summary>Writes the whole subscription snapshot if the state is still the expected one (<c>plataforma_assinatura_gravar</c>). False when it moved.</summary>
    public async Task<bool> GravarAssinaturaAsync(Guid organizacaoId, string estadoEsperado, AssinaturaLinha nova, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nova);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT plataforma_assinatura_gravar(@id, @esperado, @estado, @modo, @desde, @motivo, @teste, @pago, @tol, @excecao, @leitura)", connection);
        command.Parameters.Add(Uuid("id", organizacaoId));
        command.Parameters.Add(Texto("esperado", estadoEsperado));
        command.Parameters.Add(Texto("estado", nova.Estado));
        command.Parameters.Add(Texto("modo", nova.Modo));
        command.Parameters.Add(InstanteOuNulo("desde", nova.Desde));
        command.Parameters.Add(Texto("motivo", nova.Motivo));
        command.Parameters.Add(InstanteOuNulo("teste", nova.TesteFim));
        command.Parameters.Add(InstanteOuNulo("pago", nova.PeriodoPagoAte));
        command.Parameters.Add(new NpgsqlParameter("tol", NpgsqlTypes.NpgsqlDbType.Integer) { Value = nova.ToleranciaDias });
        command.Parameters.Add(InstanteOuNulo("excecao", nova.ExcecaoAte));
        command.Parameters.Add(InstanteOuNulo("leitura", nova.LeituraAte));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// Registers a manual payment through <c>plataforma_registrar_pagamento</c> (migration 0410): ONE transaction checks the expected state and paid-until date, writes the new snapshot on the organization's
    /// row under its own context and inserts the payment. Answers <c>feito</c>, <c>referencia-ja-registrada</c> or <c>estado-mudou</c>.
    /// </summary>
    public async Task<string> RegistrarPagamentoAsync(PagamentoLinha pagamento, AssinaturaLinha nova, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pagamento);
        ArgumentNullException.ThrowIfNull(nova);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT plataforma_registrar_pagamento(@pagamento, @id, @esperado, @periodoEsperado, @estado, @modo, @desde, @motivo, @pago, @excecao, @valor, @moeda, @pagoEm, @referencia, @observacao, @administrador, @em)",
            connection);
        command.Parameters.Add(Uuid("pagamento", pagamento.Id));
        command.Parameters.Add(Uuid("id", pagamento.OrganizacaoId));
        command.Parameters.Add(Texto("esperado", pagamento.EstadoAntes));
        command.Parameters.Add(InstanteOuNulo("periodoEsperado", pagamento.PeriodoAntes));
        command.Parameters.Add(Texto("estado", nova.Estado));
        command.Parameters.Add(Texto("modo", nova.Modo));
        command.Parameters.Add(InstanteOuNulo("desde", nova.Desde));
        command.Parameters.Add(Texto("motivo", nova.Motivo));
        command.Parameters.Add(InstanteOuNulo("pago", nova.PeriodoPagoAte));
        command.Parameters.Add(InstanteOuNulo("excecao", nova.ExcecaoAte));
        command.Parameters.Add(new NpgsqlParameter("valor", NpgsqlTypes.NpgsqlDbType.Bigint) { Value = pagamento.ValorEmCentavos });
        command.Parameters.Add(Texto("moeda", pagamento.Moeda));
        command.Parameters.Add(new NpgsqlParameter("pagoEm", NpgsqlTypes.NpgsqlDbType.Date) { Value = pagamento.PagoEm });
        command.Parameters.Add(Texto("referencia", pagamento.Referencia));
        command.Parameters.Add(Texto("observacao", pagamento.Observacao));
        command.Parameters.Add(Uuid("administrador", pagamento.AdministradorId));
        command.Parameters.Add(Instante("em", pagamento.RegistradoEm));
        return (string)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>The organizations the routines have to act on at <paramref name="agora"/> and why (<c>plataforma_assinaturas_devidas</c>).</summary>
    public async Task<IReadOnlyList<(Guid OrganizacaoId, string Razao)>> AssinaturasDevidasAsync(DateTimeOffset agora, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT r_id, r_razao FROM plataforma_assinaturas_devidas(@agora)", connection);
        command.Parameters.Add(Instante("agora", agora));
        var linhas = new List<(Guid, string)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            linhas.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return linhas;
    }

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

    private static NpgsqlParameter InstanteOuNulo(string nome, DateTimeOffset? valor) => new(nome, NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = valor is { } v ? v.ToUniversalTime() : DBNull.Value };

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
    DateTimeOffset CriadaEm,
    Guid? PlanoId,
    string? PlanoNome,
    int? PlanoLimiteUsuarios,
    int? PlanoLimiteUnidades);

/// <summary>One read receipt of an announcement: who (id and name) read it, in which organization, when.</summary>
public sealed record LeituraDeComunicadoLinha(Guid OrganizacaoId, Guid UsuarioId, string Nome, DateTimeOffset LidoEm);
/// <summary>One row of <c>plataforma_filas_do_outbox</c>: counts and the date of the oldest pending event, never the event.</summary>
public sealed record FilaDoOutboxLinha(Guid OrganizacaoId, int Pendentes, int Falhas, DateTimeOffset? MaisAntigaEm);

/// <summary>One row of <c>plataforma_verificacao_da_auditoria</c>: when the chain was last verified and the violation found, if any.</summary>
public sealed record VerificacaoDaAuditoriaLinha(Guid OrganizacaoId, DateTimeOffset VerificadoEm, long? ViolacaoSequencia, string? ViolacaoTipo);

/// <summary>One row of <c>plataforma_uso_das_organizacoes</c>.</summary>
public sealed record UsoDaOrganizacaoLinha(
    Guid OrganizacaoId,
    string Nome,
    DateTimeOffset? SuspensaEm,
    DateTimeOffset? EncerradaEm,
    DateTimeOffset CriadaEm,
    int Unidades,
    int Usuarios,
    DateTimeOffset? UltimoAcesso,
    int ComandasHoje,
    int ComandasNoPeriodo);

/// <summary>One row of <c>plataforma_comandas_por_dia</c>.</summary>
public sealed record ComandasDoDiaLinha(Guid OrganizacaoId, DateOnly Dia, int Comandas);

/// <summary>One row of <c>plataforma_assinaturas_das_organizacoes</c>: the subscription columns of an organization, and the old emergency suspension (<c>suspensa_em</c>).</summary>
public sealed record AssinaturaLinha(
    Guid Id,
    string Estado,
    string? Modo,
    DateTimeOffset? Desde,
    string? Motivo,
    DateTimeOffset? TesteFim,
    DateTimeOffset? PeriodoPagoAte,
    int ToleranciaDias,
    DateTimeOffset? ExcecaoAte,
    DateTimeOffset? LeituraAte,
    DateTimeOffset? SuspensaEm);

/// <summary>A manual payment as <c>plataforma_registrar_pagamento</c> takes it: the state and paid-until date it expects to find (<see cref="EstadoAntes"/>, <see cref="PeriodoAntes"/>) and the money.</summary>
public sealed record PagamentoLinha(
    Guid Id,
    Guid OrganizacaoId,
    long ValorEmCentavos,
    string Moeda,
    DateOnly PagoEm,
    string Referencia,
    string? Observacao,
    string EstadoAntes,
    DateTimeOffset? PeriodoAntes,
    Guid AdministradorId,
    DateTimeOffset RegistradoEm);
