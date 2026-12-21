using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for the subscription (F4-0286). Stable names: never rename one once published. An act that fails leaves <c>organizacao:tentar</c> / <c>organizacao:falhar-ato</c> (see docs/agents/plataforma.md).</summary>
[AuditCatalog]
public static class PlataformaAssinaturaAuditActions
{
    public const string IniciarTeste = "assinatura:iniciar-teste";
    public const string ProrrogarTeste = "assinatura:prorrogar-teste";
    public const string Converter = "assinatura:converter";
    public const string Cortesia = "assinatura:conceder-cortesia";
    public const string Excecao = "assinatura:excecao-manual";
    public const string Suspender = "assinatura:suspender";
    public const string Bloquear = "assinatura:bloquear";
    public const string Reativar = "assinatura:reativar";
    public const string Cancelar = "assinatura:cancelar";
    public const string DesfazerCancelamento = "assinatura:desfazer-cancelamento";
    public const string Encerrar = "assinatura:encerrar";
    public const string Agendar = "assinatura:agendar";
    public const string CancelarAgendamento = "assinatura:cancelar-agendamento";
    public const string FimDoTeste = "assinatura:fim-do-teste";
    public const string FimDaTolerancia = "assinatura:fim-da-tolerancia";
    public const string FimDaJanela = "assinatura:fim-da-janela";
    public const string AplicarAgendamento = "assinatura:aplicar-agendamento";
}

/// <summary>The record in the ORGANIZATION's own trail when its subscription changes (the owner sees it). The actor is in <c>depois.operador</c>: the administrator, or <c>sistema</c> for a routine.</summary>
[AuditCatalog]
public static class OperacaoAssinaturaAuditActions
{
    public const string Alterar = "operacao:alterar-assinatura";
}

/// <summary>One organization's subscription as the platform reads it, plus the emergency lock of the old suspension (<c>suspensa_em</c>) that keeps refusing the login.</summary>
public sealed record AssinaturaLida(Guid OrganizacaoId, AssinaturaDaOrganizacao Assinatura, bool TravaDeEmergencia);

/// <summary>An organization the routine has something to do for, and why: <c>fim-do-teste</c>, <c>fim-da-tolerancia</c> or <c>fim-da-janela</c>.</summary>
public sealed record AssinaturaDevida(Guid OrganizacaoId, string Razao);

/// <summary>The subscription on the organization's row, on the PLATFORM credential (migration 0400): reads and the single write door are SECURITY DEFINER functions. Not inside a unit of work.</summary>
public interface IAssinaturasDaOrganizacao
{
    /// <summary>Every organization (or the one named), each read under its own context.</summary>
    Task<IReadOnlyList<AssinaturaLida>> LerAsync(Guid? organizacaoId, CancellationToken cancellationToken);

    /// <summary>Writes the whole snapshot IF the state is still <paramref name="estadoEsperado"/>; false when it changed (or an ended organization is asked to leave that state).</summary>
    Task<bool> GravarAsync(Guid organizacaoId, string estadoEsperado, AssinaturaDaOrganizacao nova, CancellationToken cancellationToken);

    /// <summary>What the routines have to do at <paramref name="agora"/> (end of trial, of tolerance, of reading window).</summary>
    Task<IReadOnlyList<AssinaturaDevida>> DevidasAsync(DateTimeOffset agora, CancellationToken cancellationToken);
}

public static class SituacaoDoAgendamento
{
    public const string Pendente = "pendente";
    public const string Aplicado = "aplicado";
    public const string Cancelado = "cancelado";
    public const string Descartado = "descartado";
}

public static class OrigemDoAgendamento
{
    public const string Agendamento = "agendamento";
    public const string Cancelamento = "cancelamento";
}

/// <summary>A change of state set for a date. <see cref="Origem"/> <c>cancelamento</c> is the cancellation (ends at the end of the paid period).</summary>
public sealed record Agendamento(
    Guid Id,
    Guid OrganizacaoId,
    string Para,
    string? Modo,
    DateTimeOffset Quando,
    string Motivo,
    string Origem,
    Guid? CriadoPor,
    DateTimeOffset CriadoEm,
    string Situacao = SituacaoDoAgendamento.Pendente);

/// <summary>The schedule on the platform tables. Every member runs INSIDE a platform unit of work.</summary>
public interface IAgendamentosDaAssinatura
{
    Task<IReadOnlyList<Agendamento>> PendentesAsync(Guid organizacaoId, CancellationToken cancellationToken);

    /// <summary>Every pending schedule whose date arrived.</summary>
    Task<IReadOnlyList<Agendamento>> VencidosAsync(DateTimeOffset agora, CancellationToken cancellationToken);

    Task<Agendamento?> ObterAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Inserts; false when it is a second pending cancellation for the organization.</summary>
    Task<bool> InserirAsync(Agendamento agendamento, CancellationToken cancellationToken);

    /// <summary>Closes a pending one (applied, cancelled or discarded). False when it was no longer pending (another run or a click got there first).</summary>
    Task<bool> ResolverAsync(Guid id, string situacao, DateTimeOffset em, Guid? por, string? motivo, CancellationToken cancellationToken);
}

/// <summary>One line of the history of the subscription (the platform trail filtered to it): who, when, which act, the states before and after, the reason.</summary>
public sealed record EventoDaAssinatura(DateTimeOffset Em, string Por, string Acao, string? De, string? Para, string? Motivo, string? Antes, string? Depois);

/// <summary>Reads the history from the platform trail. Runs INSIDE a platform unit of work.</summary>
public interface IHistoricoDaAssinatura
{
    Task<IReadOnlyList<EventoDaAssinatura>> ListarAsync(Guid organizacaoId, int maximo, CancellationToken cancellationToken);
}

/// <summary>How far the administrator may go on their own ([L] limits of the profile); null = no limit.</summary>
public sealed record LimitesDoAdministrador(int? ProrrogarTesteDias, int? CortesiaDias, int? ExcecaoDias);

public sealed record FichaDaAssinatura(
    Guid OrganizacaoId,
    string Nome,
    AssinaturaDaOrganizacao Assinatura,
    NivelDeAcesso Acesso,
    bool EmAtraso,
    DateTimeOffset? FimDaTolerancia,
    bool TravaDeEmergencia,
    IReadOnlyList<string> Alcancaveis,
    IReadOnlyList<Agendamento> Agendamentos,
    IReadOnlyList<EventoDaAssinatura> Historico,
    LimitesDoAdministrador Limites,
    bool PodeLiberarBloqueada,
    DateTimeOffset Agora);

/// <summary>
/// The subscription cycle as the Control Tower drives it (F4-0286, stories 29 to 42). Every act is: scope (outside it the organization does not exist), the pure rule of <see cref="MaquinaDaAssinatura"/> (a refusal leaves
/// nothing), then the order of the platform acts (attempt confirmed first, the write by the single SECURITY DEFINER function with the state checked, the record in the organization's own trail, the record of the act in the
/// platform trail), and a best-effort e-mail to the owner with the reason. The routines (<see cref="RotinaDaAssinatura"/>) apply the same rules on their dates.
/// </summary>
public sealed class AssinaturasDaPlataforma(
    OrganizacoesDaPlataforma organizacoes,
    IAssinaturasDaOrganizacao assinaturas,
    IAgendamentosDaAssinatura agendamentos,
    IHistoricoDaAssinatura historico,
    ILeitorDeParametros parametros,
    IConsultaDeOrganizacoes consulta,
    IOperadorDaPlataforma operador,
    OperacaoDePlataforma operacao,
    IAdministradores administradores,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IAuditLog auditLog,
    IEnviadorDeEmail email,
    ITechnicalLog log,
    IClock clock)
{
    private const int HistoricoDaFicha = 100;

    // ---- reading ----

    public async Task<ResultadoDaAcao<FichaDaAssinatura>> LerAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        if (!(await organizacoes.EscopoAsync(administradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var ficha = await MontarAsync(administradorId, organizacaoId, cancellationToken);
        return ficha is null ? new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada) : new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Feito, ficha);
    }

    // ---- acts ----

    public async Task<ResultadoDaAcao<FichaDaAssinatura>> IniciarTesteAsync(AtorDaPlataforma ator, Guid organizacaoId, int? dias, DateTimeOffset? ate, string? motivo, CancellationToken cancellationToken)
    {
        var padrao = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas.TesteDias;
        return await AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.IniciarTeste,
            motivo,
            (a, agora, _, _) => MaquinaDaAssinatura.IniciarTeste(a, agora, ate ?? agora.AddDays(dias ?? padrao)),
            cancellationToken);
    }

    public Task<ResultadoDaAcao<FichaDaAssinatura>> ProrrogarTesteAsync(AtorDaPlataforma ator, Guid organizacaoId, int dias, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.ProrrogarTeste,
            motivo,
            (a, agora, politica, admin) => AcimaDoLimite(politica, PermissoesDaPlataforma.AssinaturaProrrogarTeste, admin, dias) ?? MaquinaDaAssinatura.ProrrogarTeste(a, agora, dias),
            cancellationToken);

    public Task<ResultadoDaAcao<FichaDaAssinatura>> ConverterAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(ator, organizacaoId, PlataformaAssinaturaAuditActions.Converter, motivo, (a, agora, politica, _) => MaquinaDaAssinatura.Converter(a, agora, politica), cancellationToken);

    public Task<ResultadoDaAcao<FichaDaAssinatura>> ConcederCortesiaAsync(AtorDaPlataforma ator, Guid organizacaoId, int dias, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Cortesia,
            motivo,
            (a, agora, politica, admin) => AcimaDoLimite(politica, PermissoesDaPlataforma.AssinaturaConcederCortesia, admin, dias) ?? MaquinaDaAssinatura.Cortesia(a, agora, dias),
            cancellationToken);

    public Task<ResultadoDaAcao<FichaDaAssinatura>> ExcecaoManualAsync(AtorDaPlataforma ator, Guid organizacaoId, DateTimeOffset ate, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Excecao,
            motivo,
            (a, agora, politica, admin) => AcimaDoLimite(politica, PermissoesDaPlataforma.AssinaturaExcecaoManual, admin, (int)Math.Ceiling((ate - agora).TotalDays)) ?? MaquinaDaAssinatura.ExcecaoManual(a, agora, ate),
            cancellationToken);

    public Task<ResultadoDaAcao<FichaDaAssinatura>> SuspenderAsync(AtorDaPlataforma ator, Guid organizacaoId, string? modo, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(ator, organizacaoId, PlataformaAssinaturaAuditActions.Suspender, motivo, (a, agora, _, _) => MaquinaDaAssinatura.Suspender(a, modo, agora, Motivo(motivo)!), cancellationToken);

    public Task<ResultadoDaAcao<FichaDaAssinatura>> BloquearAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(ator, organizacaoId, PlataformaAssinaturaAuditActions.Bloquear, motivo, (a, agora, _, _) => MaquinaDaAssinatura.Bloquear(a, agora, Motivo(motivo)!), cancellationToken);

    /// <summary>Brings the organization back to active (or, from blocked and only by the super admin, to suspended with the <paramref name="modo"/> given).</summary>
    public Task<ResultadoDaAcao<FichaDaAssinatura>> ReativarAsync(AtorDaPlataforma ator, Guid organizacaoId, bool paraSuspensa, string? modo, string? motivo, CancellationToken cancellationToken) =>
        AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Reativar,
            motivo,
            (a, agora, _, admin) => MaquinaDaAssinatura.Reativar(a, paraSuspensa, admin.SuperAdmin, agora, Motivo(motivo)!, modo),
            cancellationToken);

    /// <summary>Immediate end of the subscription, with the name of the organization typed as confirmation. Reading and export stay open for the reading window.</summary>
    public async Task<ResultadoDaAcao<FichaDaAssinatura>> EncerrarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? confirmacao, string? motivo, CancellationToken cancellationToken)
    {
        var nome = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault()?.Nome;
        return await AgirAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Encerrar,
            motivo,
            (a, agora, politica, _) => !string.Equals(confirmacao?.Trim(), nome, StringComparison.Ordinal)
                ? MudancaDaAssinatura.Nao(RecusasDaAssinatura.ConfirmacaoDiferente)
                : MaquinaDaAssinatura.Encerrar(a, agora, Motivo(motivo)!, politica),
            cancellationToken);
    }

    // ---- schedules and cancellation ----

    /// <summary>Schedules a change of state for a date. The destination is checked again on the date, by the same table.</summary>
    public async Task<ResultadoDaAcao<FichaDaAssinatura>> AgendarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? para, string? modo, DateTimeOffset quando, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        var agora = clock.UtcNow;
        if (porque is null || para is not (EstadosDaAssinatura.Suspensa or EstadosDaAssinatura.Bloqueada or EstadosDaAssinatura.Encerrada)
            || quando <= agora || quando > agora.AddDays(MaquinaDaAssinatura.MaximoDeDias)
            || (para == EstadosDaAssinatura.Suspensa) != (modo is not null) || (modo is not null && modo is not (ModosDaSuspensao.Leitura or ModosDaSuspensao.Nenhum)))
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida, Codigo: quando <= agora || quando > agora.AddDays(MaquinaDaAssinatura.MaximoDeDias) ? RecusasDaAssinatura.DataInvalida : RecusasDaAssinatura.ModoInvalido);
        }

        return await AgendarOuCancelarAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Agendar,
            async (lida, ct) =>
            {
                if (lida.Assinatura.Estado == EstadosDaAssinatura.Encerrada)
                {
                    return (StatusDaAcao.Recusada, RecusasDaAssinatura.TransicaoInvalida, (JsonObject?)null);
                }

                await unidade.ExecutarAsync(c => agendamentos.InserirAsync(new Agendamento(EntityId.New().Value, organizacaoId, para, modo, quando, porque, OrigemDoAgendamento.Agendamento, ator.AdministradorId, agora), c), ct);
                return (StatusDaAcao.Feito, null, new JsonObject { ["para"] = para, ["modo"] = modo, ["quando"] = quando.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), ["motivo"] = porque });
            },
            cancellationToken);
    }

    public async Task<ResultadoDaAcao<FichaDaAssinatura>> CancelarAgendamentoAsync(AtorDaPlataforma ator, Guid organizacaoId, Guid agendamentoId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida);
        }

        return await AgendarOuCancelarAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.CancelarAgendamento,
            async (_, ct) =>
            {
                var a = await unidade.ExecutarAsync(c => agendamentos.ObterAsync(agendamentoId, c), ct);
                if (a is null || a.OrganizacaoId != organizacaoId || a.Origem != OrigemDoAgendamento.Agendamento)
                {
                    return (StatusDaAcao.NaoEncontrada, RecusasDaAssinatura.AgendamentoInexistente, (JsonObject?)null);
                }

                var feito = await unidade.ExecutarAsync(c => agendamentos.ResolverAsync(agendamentoId, SituacaoDoAgendamento.Cancelado, clock.UtcNow, ator.AdministradorId, porque, c), ct);
                return feito
                    ? (StatusDaAcao.Feito, null, new JsonObject { ["para"] = a.Para, ["quando"] = a.Quando.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), ["motivo"] = porque })
                    : (StatusDaAcao.Recusada, RecusasDaAssinatura.AgendamentoInexistente, (JsonObject?)null);
            },
            cancellationToken);
    }

    /// <summary>
    /// Cancels the subscription: it is not a state, it schedules the end for the end of the paid period (of the trial, in a trial). Until then nothing changes. There must be such a date in the future; for
    /// anything sooner the administrator ends it now. Repeating is harmless (one cancellation at a time).
    /// </summary>
    public async Task<ResultadoDaAcao<FichaDaAssinatura>> CancelarAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida);
        }

        return await AgendarOuCancelarAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.Cancelar,
            async (lida, ct) =>
            {
                var a = lida.Assinatura;
                var agora = clock.UtcNow;
                if (a.Estado is EstadosDaAssinatura.Encerrada or EstadosDaAssinatura.Bloqueada)
                {
                    return (StatusDaAcao.Recusada, RecusasDaAssinatura.TransicaoInvalida, (JsonObject?)null);
                }

                var fim = a.Estado == EstadosDaAssinatura.EmTeste ? a.TesteFim : a.PeriodoPagoAte;
                if (fim is not { } quando || quando <= agora)
                {
                    return (StatusDaAcao.Recusada, RecusasDaAssinatura.SemPeriodoPago, (JsonObject?)null);
                }

                var inserido = await unidade.ExecutarAsync(
                    c => agendamentos.InserirAsync(new Agendamento(EntityId.New().Value, organizacaoId, EstadosDaAssinatura.Encerrada, null, quando, porque, OrigemDoAgendamento.Cancelamento, ator.AdministradorId, agora), c),
                    ct);
                return inserido
                    ? (StatusDaAcao.Feito, null, new JsonObject { ["para"] = EstadosDaAssinatura.Encerrada, ["quando"] = quando.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), ["motivo"] = porque })
                    : (StatusDaAcao.JaEstava, null, null);
            },
            cancellationToken);
    }

    /// <summary>Takes the cancellation back (before its date): the subscription simply goes on.</summary>
    public async Task<ResultadoDaAcao<FichaDaAssinatura>> DesfazerCancelamentoAsync(AtorDaPlataforma ator, Guid organizacaoId, string? motivo, CancellationToken cancellationToken)
    {
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida);
        }

        return await AgendarOuCancelarAsync(
            ator,
            organizacaoId,
            PlataformaAssinaturaAuditActions.DesfazerCancelamento,
            async (_, ct) =>
            {
                var pendente = (await unidade.ExecutarAsync(c => agendamentos.PendentesAsync(organizacaoId, c), ct)).FirstOrDefault(a => a.Origem == OrigemDoAgendamento.Cancelamento);
                if (pendente is null)
                {
                    return (StatusDaAcao.Recusada, RecusasDaAssinatura.AgendamentoInexistente, (JsonObject?)null);
                }

                var feito = await unidade.ExecutarAsync(c => agendamentos.ResolverAsync(pendente.Id, SituacaoDoAgendamento.Cancelado, clock.UtcNow, ator.AdministradorId, porque, c), ct);
                return feito
                    ? (StatusDaAcao.Feito, null, new JsonObject { ["para"] = pendente.Para, ["quando"] = pendente.Quando.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), ["motivo"] = porque })
                    : (StatusDaAcao.Recusada, RecusasDaAssinatura.AgendamentoInexistente, null);
            },
            cancellationToken);
    }

    // ---- shared ----

    private delegate MudancaDaAssinatura Regra(AssinaturaDaOrganizacao atual, DateTimeOffset agora, ParametrosDeAssinatura politica, Administrador administrador);

    /// <summary>Refuses a number of days above the limit [L] of the administrator's profile; null = within it.</summary>
    private static MudancaDaAssinatura? AcimaDoLimite(ParametrosDeAssinatura politica, string permissao, Administrador admin, int dias) =>
        politica.Limites.DiasDoLimite(permissao, admin.Perfil) is { } limite && dias > limite ? MudancaDaAssinatura.Nao(RecusasDaAssinatura.AcimaDoLimite) : null;

    private async Task<ResultadoDaAcao<FichaDaAssinatura>> AgirAsync(AtorDaPlataforma ator, Guid organizacaoId, string acao, string? motivo, Regra regra, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var porque = Motivo(motivo);
        if (porque is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida);
        }

        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var admin = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(ator.AdministradorId, ct), cancellationToken);
        var lida = (await assinaturas.LerAsync(organizacaoId, cancellationToken)).SingleOrDefault();
        if (admin is null || lida is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var politica = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas;
        var primeira = regra(lida.Assinatura, clock.UtcNow, politica, admin);
        if (!primeira.Feita)
        {
            return Recusa(primeira.Recusa!, politica, admin, acao);
        }

        var quem = await organizacoes.QuemAsync(ator, cancellationToken);
        var (status, codigo, registro, nova) = await organizacoes.ComTentativaAsync(
            ator,
            organizacaoId,
            acao,
            async ct =>
            {
                // Read again inside the attempt: the state may have moved since the first look (a click and a routine at once).
                var fresca = (await assinaturas.LerAsync(organizacaoId, ct)).SingleOrDefault();
                if (fresca is null)
                {
                    return (StatusDaAcao.NaoEncontrada, (string?)null, (AuditEntry?)null, (AssinaturaDaOrganizacao?)null);
                }

                var agora = clock.UtcNow;
                var mudanca = regra(fresca.Assinatura, agora, politica, admin);
                if (!mudanca.Feita)
                {
                    return (StatusDaAcao.Recusada, mudanca.Recusa, null, null);
                }

                if (!await GravarComAuditoriaAsync(organizacaoId, fresca.Assinatura, mudanca.Nova!, acao, porque, quem, ct))
                {
                    return (StatusDaAcao.Recusada, RecusasDaAssinatura.EstadoMudou, null, null);
                }

                return (StatusDaAcao.Feito, (string?)null, Registro(ator.AdministradorId, acao, organizacaoId, fresca.Assinatura, mudanca.Nova!, porque), mudanca.Nova);
            },
            cancellationToken);
        if (status != StatusDaAcao.Feito)
        {
            return status == StatusDaAcao.Recusada ? Recusa(codigo!, politica, admin, acao) : new ResultadoDaAcao<FichaDaAssinatura>(status, Codigo: codigo);
        }

        await RegistrarNaPlataformaAsync(registro!, ator.Ip, cancellationToken);
        await AvisarODonoAsync(organizacaoId, DescricaoDaMudanca(nova!), porque, cancellationToken);
        return await FichaOuNaoEncontradaAsync(ator.AdministradorId, organizacaoId, cancellationToken);
    }

    /// <summary>The acts that touch only the schedule (nothing of the organization's row changes): the same attempt order, the record in the platform trail and in the organization's own trail.</summary>
    private async Task<ResultadoDaAcao<FichaDaAssinatura>> AgendarOuCancelarAsync(
        AtorDaPlataforma ator,
        Guid organizacaoId,
        string acao,
        Func<AssinaturaLida, CancellationToken, Task<(StatusDaAcao Status, string? Codigo, JsonObject? Depois)>> trabalho,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var lida = (await assinaturas.LerAsync(organizacaoId, cancellationToken)).SingleOrDefault();
        if (lida is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var quem = await organizacoes.QuemAsync(ator, cancellationToken);
        var (status, codigo, depois) = await organizacoes.ComTentativaAsync(
            ator,
            organizacaoId,
            acao,
            async ct =>
            {
                var r = await trabalho(lida, ct);
                if (r.Status == StatusDaAcao.Feito)
                {
                    await operacao.NaOrganizacaoAsync(
                        organizacaoId,
                        async (contexto, inner) =>
                        {
                            await auditLog.RecordAsync(
                                contexto,
                                new AuditEntry
                                {
                                    Action = OperacaoAssinaturaAuditActions.Alterar,
                                    ObjectType = "organizacao",
                                    ObjectId = organizacaoId.ToString("D"),
                                    After = Com(r.Depois!, "acao", acao, "operador", quem),
                                },
                                inner);
                            return true;
                        },
                        ct);
                }

                return r;
            },
            cancellationToken);
        if (status == StatusDaAcao.Feito)
        {
            await RegistrarNaPlataformaAsync(OrganizacoesDaPlataforma.Entrada(ator, acao, organizacaoId, null, depois), ator.Ip, cancellationToken);
            if (acao is PlataformaAssinaturaAuditActions.Cancelar or PlataformaAssinaturaAuditActions.Agendar)
            {
                var para = depois?["para"]?.GetValue<string>() ?? "";
                var quando = depois?["quando"]?.GetValue<string>() ?? "";
                var descricao = acao == PlataformaAssinaturaAuditActions.Cancelar
                    ? $"A assinatura de {{nome}} foi cancelada e será encerrada em {quando}."
                    : $"Foi agendada uma mudança na assinatura de {{nome}} para {quando} (estado: {para}).";
                await AvisarODonoAsync(organizacaoId, descricao, depois?["motivo"]?.GetValue<string>() ?? "", cancellationToken);
            }
        }

        return status is StatusDaAcao.Feito or StatusDaAcao.JaEstava
            ? await FichaOuNaoEncontradaAsync(ator.AdministradorId, organizacaoId, cancellationToken)
            : new ResultadoDaAcao<FichaDaAssinatura>(status, Codigo: codigo);
    }

    /// <summary>Writes the snapshot (one door, state checked) and the record in the organization's own trail in the unit of work of the organization. False when the state moved.</summary>
    internal Task<bool> GravarComAuditoriaAsync(Guid organizacaoId, AssinaturaDaOrganizacao antes, AssinaturaDaOrganizacao nova, string acao, string motivo, string quem, CancellationToken cancellationToken) =>
        operacao.NaOrganizacaoAsync(
            organizacaoId,
            async (contexto, inner) =>
            {
                if (!await assinaturas.GravarAsync(organizacaoId, antes.Estado, nova, inner))
                {
                    return false;
                }

                await auditLog.RecordAsync(
                    contexto,
                    new AuditEntry
                    {
                        Action = OperacaoAssinaturaAuditActions.Alterar,
                        ObjectType = "organizacao",
                        ObjectId = organizacaoId.ToString("D"),
                        Before = Documento(antes),
                        After = Com(Documento(nova), "acao", acao, "operador", quem, "motivo", motivo),
                    },
                    inner);
                return true;
            },
            cancellationToken);

    internal static AuditEntry Registro(Guid? administradorId, string acao, Guid organizacaoId, AssinaturaDaOrganizacao antes, AssinaturaDaOrganizacao nova, string motivo) => new()
    {
        Action = acao,
        UserId = administradorId,
        ObjectType = "organizacao",
        ObjectId = organizacaoId.ToString("D"),
        Before = Documento(antes),
        After = Com(Documento(nova), "de", antes.Estado, "para", nova.Estado, "motivo", motivo),
    };

    internal Task RegistrarNaPlataformaAsync(AuditEntry entrada, string? ip, CancellationToken cancellationToken) =>
        unidade.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(entrada, ip, ct);
                return true;
            },
            cancellationToken);

    /// <summary>The snapshot as the trail and the screens read it. No secret is ever in it (it is dates, states and a reason).</summary>
    internal static JsonObject Documento(AssinaturaDaOrganizacao a) => new()
    {
        ["estado"] = a.Estado,
        ["modo"] = a.Modo,
        ["desde"] = Instante(a.Desde),
        ["motivo"] = a.Motivo,
        ["testeFim"] = Instante(a.TesteFim),
        ["periodoPagoAte"] = Instante(a.PeriodoPagoAte),
        ["toleranciaDias"] = a.ToleranciaDias,
        ["excecaoAte"] = Instante(a.ExcecaoAte),
        ["leituraAte"] = Instante(a.LeituraAte),
    };

    private static string? Instante(DateTimeOffset? valor) => valor?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static JsonObject Com(JsonObject objeto, params string[] pares)
    {
        var copia = (JsonObject)objeto.DeepClone();
        for (var i = 0; i + 1 < pares.Length; i += 2)
        {
            copia[pares[i]] = pares[i + 1];
        }

        return copia;
    }

    internal static string? Motivo(string? motivo) => OrganizacoesDaPlataforma.Motivo(motivo);

    private static ResultadoDaAcao<FichaDaAssinatura> Recusa(string codigo, ParametrosDeAssinatura politica, Administrador admin, string acao)
    {
        if (codigo != RecusasDaAssinatura.AcimaDoLimite)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(codigo is RecusasDaAssinatura.DuracaoInvalida or RecusasDaAssinatura.DataInvalida or RecusasDaAssinatura.ModoInvalido ? StatusDaAcao.Invalida : StatusDaAcao.Recusada, Codigo: codigo);
        }

        var permissao = acao switch
        {
            PlataformaAssinaturaAuditActions.ProrrogarTeste => PermissoesDaPlataforma.AssinaturaProrrogarTeste,
            PlataformaAssinaturaAuditActions.Cortesia => PermissoesDaPlataforma.AssinaturaConcederCortesia,
            _ => PermissoesDaPlataforma.AssinaturaExcecaoManual,
        };
        return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Recusada, Codigo: codigo, Detalhes: new Dictionary<string, object?> { ["limite"] = politica.Limites.DiasDoLimite(permissao, admin.Perfil) });
    }

    private async Task<ResultadoDaAcao<FichaDaAssinatura>> FichaOuNaoEncontradaAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        var ficha = await MontarAsync(administradorId, organizacaoId, cancellationToken);
        return ficha is null ? new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada) : new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Feito, ficha);
    }

    private async Task<FichaDaAssinatura?> MontarAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        var lida = (await assinaturas.LerAsync(organizacaoId, cancellationToken)).SingleOrDefault();
        var nome = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault()?.Nome;
        if (lida is null || nome is null)
        {
            return null;
        }

        var (admin, pendentes, eventos) = await unidade.ExecutarAsync(
            async ct => (await administradores.PorIdAsync(administradorId, ct), await agendamentos.PendentesAsync(organizacaoId, ct), await historico.ListarAsync(organizacaoId, HistoricoDaFicha, ct)),
            cancellationToken);
        var politica = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas;
        var agora = clock.UtcNow;
        var a = lida.Assinatura;
        var perfil = admin?.Perfil;
        var limites = new LimitesDoAdministrador(
            politica.Limites.DiasDoLimite(PermissoesDaPlataforma.AssinaturaProrrogarTeste, perfil),
            politica.Limites.DiasDoLimite(PermissoesDaPlataforma.AssinaturaConcederCortesia, perfil),
            politica.Limites.DiasDoLimite(PermissoesDaPlataforma.AssinaturaExcecaoManual, perfil));
        return new FichaDaAssinatura(organizacaoId, nome, a, a.Acesso(agora), a.EmAtraso(agora), a.FimDaTolerancia, lida.TravaDeEmergencia, MaquinaDaAssinatura.Alcancaveis(a.Estado), pendentes, eventos, limites, admin?.SuperAdmin == true, agora);
    }

    /// <summary>Best effort (story 37): the owner is told of every change with the reason. A failure to send is logged and never undoes or blocks the change. <c>{nome}</c> in <paramref name="descricao"/> is the organization's name.</summary>
    internal async Task AvisarODonoAsync(Guid organizacaoId, string descricao, string motivo, CancellationToken cancellationToken)
    {
        try
        {
            var resumo = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault();
            if (resumo?.DonoEmail is not { } para)
            {
                return;
            }

            await email.EnviarAsync(
                new MensagemDeEmail(para, "Mudança na assinatura da sua organização", $"{descricao.Replace("{nome}", resumo.Nome, StringComparison.Ordinal)} Motivo: {motivo}. Em caso de dúvida, fale com o suporte."),
                cancellationToken);
        }
        catch (FalhaNoEnvioDeEmailException)
        {
            log.Write(LogSeverity.Warning, "assinatura.aviso-ao-dono-falhou", new Dictionary<string, object?> { ["organizacao"] = organizacaoId });
        }
    }

    internal static string DescricaoDaMudanca(AssinaturaDaOrganizacao a) => $"A assinatura de {{nome}} agora está {RotuloDoEstado(a)}.";

    private static string RotuloDoEstado(AssinaturaDaOrganizacao a) => a.Estado switch
    {
        EstadosDaAssinatura.EmTeste => "em teste",
        EstadosDaAssinatura.Ativa => "ativa",
        EstadosDaAssinatura.Suspensa => a.Modo == ModosDaSuspensao.Leitura ? "suspensa (somente leitura e exportação)" : "suspensa (sem acesso)",
        EstadosDaAssinatura.Bloqueada => "bloqueada",
        _ => "encerrada",
    };
}

/// <summary>
/// The routines of the subscription (F4-0286): the end of the trial, the end of the tolerance (or of a manual exception), the schedules and cancellations that came due, and the close of the reading window. Each
/// is idempotent: the write checks the state it expects (a second run, or a click at the same time, finds it moved and does nothing), a schedule is closed once, and what is not due is not touched. The caller
/// (the worker behind <c>IBackgroundJobs</c>, or a test with a clock) passes the instant.
/// </summary>
public sealed class RotinaDaAssinatura(
    AssinaturasDaPlataforma servico,
    IAssinaturasDaOrganizacao assinaturas,
    IAgendamentosDaAssinatura agendamentos,
    ILeitorDeParametros parametros,
    IUnidadeDaPlataforma unidade,
    ITechnicalLog log)
{
    private const string Sistema = "sistema";

    /// <summary>Applies everything due at <paramref name="agora"/>; returns how many organizations changed.</summary>
    public async Task<int> ExecutarAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var politica = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas;
        var mudadas = 0;
        foreach (var devida in await assinaturas.DevidasAsync(agora, cancellationToken))
        {
            mudadas += await AplicarDevidaAsync(devida, agora, politica, cancellationToken) ? 1 : 0;
        }

        foreach (var vencido in await unidade.ExecutarAsync(ct => agendamentos.VencidosAsync(agora, ct), cancellationToken))
        {
            mudadas += await AplicarAgendamentoAsync(vencido, agora, politica, cancellationToken) ? 1 : 0;
        }

        return mudadas;
    }

    private async Task<bool> AplicarDevidaAsync(AssinaturaDevida devida, DateTimeOffset agora, ParametrosDeAssinatura politica, CancellationToken cancellationToken)
    {
        var atual = (await assinaturas.LerAsync(devida.OrganizacaoId, cancellationToken)).SingleOrDefault()?.Assinatura;
        if (atual is null)
        {
            return false;
        }

        var (acao, mudanca, motivo) = devida.Razao switch
        {
            "fim-do-teste" => (PlataformaAssinaturaAuditActions.FimDoTeste, MaquinaDaAssinatura.FimDoTeste(atual, agora, politica), "Fim do período de teste"),
            "fim-da-tolerancia" => (PlataformaAssinaturaAuditActions.FimDaTolerancia, MaquinaDaAssinatura.FimDaTolerancia(atual, agora, politica), "Fim da tolerância de atraso"),
            "fim-da-janela" => (PlataformaAssinaturaAuditActions.FimDaJanela, MaquinaDaAssinatura.FimDaJanela(atual, agora), "Fim da janela de leitura"),
            _ => ("", MudancaDaAssinatura.Nao(RecusasDaAssinatura.TransicaoInvalida), ""),
        };
        return mudanca.Feita && await AplicarAsync(devida.OrganizacaoId, atual, mudanca.Nova!, acao, motivo, notificar: devida.Razao != "fim-da-janela", cancellationToken);
    }

    private async Task<bool> AplicarAgendamentoAsync(Agendamento agendamento, DateTimeOffset agora, ParametrosDeAssinatura politica, CancellationToken cancellationToken)
    {
        var atual = (await assinaturas.LerAsync(agendamento.OrganizacaoId, cancellationToken)).SingleOrDefault()?.Assinatura;
        if (atual is null)
        {
            _ = await Fechar(agendamento, SituacaoDoAgendamento.Descartado, agora, "organizacao-inexistente", cancellationToken);
            return false;
        }

        var motivo = Cortar(agendamento.Origem == OrigemDoAgendamento.Cancelamento ? $"Cancelamento da assinatura: {agendamento.Motivo}" : agendamento.Motivo);
        var mudanca = MaquinaDaAssinatura.Aplicar(atual, agendamento.Para, agendamento.Modo, agora, motivo, politica);
        if (!mudanca.Feita)
        {
            // Already there (a crash between the write and the closing of the schedule) counts as applied; anything else is discarded with the reason.
            _ = await Fechar(agendamento, atual.Estado == agendamento.Para ? SituacaoDoAgendamento.Aplicado : SituacaoDoAgendamento.Descartado, agora, mudanca.Recusa, cancellationToken);
            return false;
        }

        // The write checks the state it expects, so two runs at once cannot both change the organization; the schedule is closed after, and a crash in between is closed as applied by the next run (above).
        var aplicou = await AplicarAsync(agendamento.OrganizacaoId, atual, mudanca.Nova!, PlataformaAssinaturaAuditActions.AplicarAgendamento, motivo, notificar: true, cancellationToken);
        if (aplicou)
        {
            _ = await Fechar(agendamento, SituacaoDoAgendamento.Aplicado, agora, null, cancellationToken);
        }

        return aplicou;
    }

    private async Task<bool> AplicarAsync(Guid organizacaoId, AssinaturaDaOrganizacao antes, AssinaturaDaOrganizacao nova, string acao, string motivo, bool notificar, CancellationToken cancellationToken)
    {
        // Attempt first, then the change, then the record: a crash in between leaves the attempt (who: the system, what: this act on this organization).
        await servico.RegistrarNaPlataformaAsync(
            new AuditEntry { Action = OrganizacaoTentar, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = new JsonObject { ["acao"] = acao } },
            null,
            cancellationToken);
        bool gravou;
        try
        {
            gravou = await servico.GravarComAuditoriaAsync(organizacaoId, antes, nova, acao, motivo, Sistema, cancellationToken);
        }
        catch (Exception)
        {
            await servico.RegistrarNaPlataformaAsync(
                new AuditEntry { Action = OrganizacaoFalharAto, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = new JsonObject { ["acao"] = acao } },
                null,
                CancellationToken.None);
            throw;
        }

        if (!gravou)
        {
            return false;
        }

        await servico.RegistrarNaPlataformaAsync(AssinaturasDaPlataforma.Registro(null, acao, organizacaoId, antes, nova, motivo), null, cancellationToken);
        log.Write(LogSeverity.Information, "assinatura.rotina", new Dictionary<string, object?> { ["organizacao"] = organizacaoId, ["acao"] = acao, ["para"] = nova.Estado });
        if (notificar)
        {
            await servico.AvisarODonoAsync(organizacaoId, AssinaturasDaPlataforma.DescricaoDaMudanca(nova), motivo, cancellationToken);
        }

        return true;
    }

    private const string OrganizacaoTentar = PlataformaOrganizacaoAuditActions.Tentar;
    private const string OrganizacaoFalharAto = PlataformaOrganizacaoAuditActions.FalharAto;

    private Task<bool> Fechar(Agendamento a, string situacao, DateTimeOffset agora, string? motivo, CancellationToken cancellationToken) =>
        unidade.ExecutarAsync(ct => agendamentos.ResolverAsync(a.Id, situacao, agora, null, motivo, ct), cancellationToken);

    private static string Cortar(string texto) => texto.Length <= 500 ? texto : texto[..500];
}
