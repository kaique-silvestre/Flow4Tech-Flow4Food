using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the platform trail for the emergency buttons (F4-0281). Stable names. Order of every act: <c>tentar</c> first (own transaction), the act, then its record (or <c>falhar-ato</c>).</summary>
[AuditCatalog]
public static class PlataformaEmergenciaAuditActions
{
    public const string Tentar = "emergencia:tentar";
    public const string FalharAto = "emergencia:falhar-ato";
    public const string RevogarOrganizacao = "emergencia:revogar-organizacao";
    public const string RevogarUsuario = "emergencia:revogar-usuario";
    public const string RevogarTodas = "emergencia:revogar-todas";
    public const string RevogarAdministradores = "emergencia:revogar-administradores";
    public const string SuspenderAgora = "emergencia:suspender-agora";
    public const string ImpersonacaoDesligar = "emergencia:impersonacao-desligar";
    public const string ImpersonacaoReligar = "emergencia:impersonacao-religar";
    public const string RotacionarSegredos = "emergencia:rotacionar-segredos";
}

public sealed record FilaDaOrganizacao(Guid OrganizacaoId, int Pendentes, int Falhas, DateTimeOffset? MaisAntigaEm);

public sealed record VerificacaoDaOrganizacaoLida(Guid OrganizacaoId, DateTimeOffset VerificadoEm, long? ViolacaoSequencia, string? ViolacaoTipo);

public sealed record UsoDaOrganizacao(Guid OrganizacaoId, string Nome, DateTimeOffset? SuspensaEm, DateTimeOffset? EncerradaEm, DateTimeOffset CriadaEm, int Unidades, int Usuarios, DateTimeOffset? UltimoAcesso, int ComandasHoje, int ComandasNoPeriodo);

public sealed record ComandasDoDia(Guid OrganizacaoId, DateOnly Dia, int Comandas);

/// <summary>Aggregate reads across organizations on the platform credential: counts and dates only, by narrow functions (migration 0380). Never a row of an organization.</summary>
public interface ILeituraAgregada
{
    Task<IReadOnlyList<FilaDaOrganizacao>> FilasAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<VerificacaoDaOrganizacaoLida>> VerificacoesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<UsoDaOrganizacao>> UsoAsync(DateTimeOffset agora, int dias, CancellationToken cancellationToken);

    Task<IReadOnlyList<ComandasDoDia>> ComandasPorDiaAsync(DateTimeOffset agora, int dias, CancellationToken cancellationToken);
}

/// <summary>The value in force of a global switch (the last row of its history).</summary>
public sealed record ChaveGlobalVigente(bool Valor, string? Motivo, DateTimeOffset? Em, string? PorNome);

public interface IChavesGlobais
{
    /// <summary>Runs INSIDE a platform unit of work.</summary>
    Task<ChaveGlobalVigente> ImpersonacaoDesligadaAsync(CancellationToken cancellationToken);

    /// <summary>Runs INSIDE a platform unit of work.</summary>
    Task DefinirImpersonacaoDesligadaAsync(bool valor, string motivo, Guid administradorId, DateTimeOffset em, CancellationToken cancellationToken);
}

public static class SituacaoDaRotina
{
    public const string EmDia = "em-dia";
    public const string Atrasada = "atrasada";
    public const string ComFalhas = "com-falhas";
    public const string Integra = "integra";
    public const string Violada = "violada";
    public const string Parcial = "parcial";
    public const string SemVerificacao = "sem-verificacao";
}

public sealed record FilaNoPainel(Guid OrganizacaoId, string Nome, int Pendentes, int Falhas, DateTimeOffset? MaisAntigaEm);

public sealed record RotinaNoPainel(string Chave, string Nome, string Situacao, string Detalhe);

public sealed record ViolacaoNoPainel(Guid OrganizacaoId, string Nome, long Sequencia, string? Tipo, DateTimeOffset VerificadoEm);

public sealed record AuditoriaNoPainel(string Situacao, int Verificadas, int SemVerificacao, DateTimeOffset? VerificadaMaisAntigaEm, IReadOnlyList<ViolacaoNoPainel> Violacoes);

public sealed record PainelDaOperacao(
    int Pendentes,
    int Falhas,
    DateTimeOffset? MaisAntigaEm,
    string SituacaoDaFila,
    IReadOnlyList<FilaNoPainel> Filas,
    IReadOnlyList<RotinaNoPainel> Rotinas,
    AuditoriaNoPainel Auditoria,
    ChaveGlobalVigente ImpersonacaoDesligada);

/// <summary>Pure rules of the panel: what a queue or a check is called in words.</summary>
public static class RegrasDaOperacao
{
    /// <summary>A pending event older than this means the dispatcher is behind.</summary>
    public static readonly TimeSpan FilaAtrasada = TimeSpan.FromMinutes(5);

    public static string SituacaoDaFila(int falhas, DateTimeOffset? maisAntigaEm, DateTimeOffset agora) =>
        falhas > 0 ? SituacaoDaRotina.ComFalhas : maisAntigaEm is { } m && agora - m > FilaAtrasada ? SituacaoDaRotina.Atrasada : SituacaoDaRotina.EmDia;

    public static string SituacaoDaAuditoria(int violacoes, int verificadas, int total) =>
        violacoes > 0 ? SituacaoDaRotina.Violada : verificadas == 0 ? SituacaoDaRotina.SemVerificacao : verificadas < total ? SituacaoDaRotina.Parcial : SituacaoDaRotina.Integra;
}

/// <summary>The Operation screen's read side (queues, routines, audit verification) plus the emergency switch. Counts only; scope of the administrator applied to the per-organization lists.</summary>
public sealed class PainelDeOperacao(ILeituraAgregada leitura, IConsultaDeOrganizacoes organizacoes, IOperadorDaPlataforma operador, IEscopoDosAdministradores escopo, IChavesGlobais chaves, IUnidadeDaPlataforma unidade, IClock clock)
{
    public async Task<PainelDaOperacao> LerAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        var meu = await unidade.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
        var (filas, verificacoes, resumos) = await operador.ExecutarAsync(async () =>
            (await leitura.FilasAsync(cancellationToken), await leitura.VerificacoesAsync(cancellationToken), await organizacoes.ResumosAsync(null, cancellationToken)));
        var nomes = resumos.Where(r => meu.Permite(r.Id)).ToDictionary(r => r.Id, r => r.Nome);
        var visiveis = filas.Where(f => nomes.ContainsKey(f.OrganizacaoId)).ToList();
        var pendentes = visiveis.Sum(f => f.Pendentes);
        var falhas = visiveis.Sum(f => f.Falhas);
        var maisAntiga = visiveis.Where(f => f.MaisAntigaEm is not null).Select(f => f.MaisAntigaEm).DefaultIfEmpty(null).Min();
        var situacao = RegrasDaOperacao.SituacaoDaFila(falhas, maisAntiga, agora);

        var minhas = verificacoes.Where(v => nomes.ContainsKey(v.OrganizacaoId)).ToList();
        var violadas = minhas.Where(v => v.ViolacaoSequencia is not null).ToList();
        var auditoria = new AuditoriaNoPainel(
            RegrasDaOperacao.SituacaoDaAuditoria(violadas.Count, minhas.Count, nomes.Count),
            minhas.Count,
            nomes.Count - minhas.Count,
            minhas.Count == 0 ? null : minhas.Min(v => v.VerificadoEm),
            [.. violadas.Select(v => new ViolacaoNoPainel(v.OrganizacaoId, nomes[v.OrganizacaoId], v.ViolacaoSequencia!.Value, v.ViolacaoTipo, v.VerificadoEm))]);
        var rotinas = new List<RotinaNoPainel>
        {
            new("entrega-de-eventos", "Entrega de eventos (outbox)", situacao, situacao switch
            {
                SituacaoDaRotina.ComFalhas => $"{falhas} evento(s) com falha",
                SituacaoDaRotina.Atrasada => $"{pendentes} evento(s) esperando há mais de {(int)RegrasDaOperacao.FilaAtrasada.TotalMinutes} minutos",
                _ => pendentes == 0 ? "Nada esperando" : $"{pendentes} evento(s) a caminho",
            }),
            new("verificacao-da-auditoria", "Verificação da cadeia de auditoria", auditoria.Situacao, auditoria.Situacao switch
            {
                SituacaoDaRotina.Violada => $"{violadas.Count} organização(ões) com cadeia violada",
                SituacaoDaRotina.SemVerificacao => "Nenhuma organização verificada ainda",
                SituacaoDaRotina.Parcial => $"{nomes.Count - minhas.Count} organização(ões) ainda sem verificação",
                _ => "Todas verificadas, sem violação",
            }),
        };
        var chave = await unidade.ExecutarAsync(ct => chaves.ImpersonacaoDesligadaAsync(ct), cancellationToken);
        return new PainelDaOperacao(
            pendentes,
            falhas,
            maisAntiga,
            situacao,
            [.. visiveis.OrderByDescending(f => f.Falhas).ThenByDescending(f => f.Pendentes).Take(20).Select(f => new FilaNoPainel(f.OrganizacaoId, nomes[f.OrganizacaoId], f.Pendentes, f.Falhas, f.MaisAntigaEm))],
            rotinas,
            auditoria,
            chave);
    }
}

public sealed record ResultadoDaEmergencia(int Organizacoes, int Sessoes, int Falhas = 0, IReadOnlyList<string>? Roteiro = null);

/// <summary>The emergency buttons (F4-0281). Each demands the word CONFIRMAR and a reason, and runs in the order of the platform trail: the attempt is committed first, then the act, then its record (or the failure).</summary>
public sealed class EmergenciaDaPlataforma(
    OperacaoDePlataforma operacao,
    OrganizacoesDaPlataforma organizacoes,
    IOperadorDaPlataforma operador,
    IAdministradores administradores,
    ISessoesDoControl sessoesDoControl,
    IChavesGlobais chaves,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IClock clock)
{
    public const string Confirmacao = "CONFIRMAR";
    public const int MinimoMotivo = 5;
    public const int MaximoMotivo = 500;
    public const string MotivoDaSessaoDoControl = "emergencia";

    /// <summary>The runbook steps that follow the button (the sessions are revoked here; the secrets themselves are changed by whoever holds the host). Source: docs/runbooks/console-de-operacao.md, "Rotação de segredos".</summary>
    public static IReadOnlyList<string> RoteiroDeRotacao { get; } =
    [
        "Gere o valor novo de cada segredo (openssl rand -base64 48 para chaves; openssl rand -hex 24 para senhas de banco).",
        "Chave do app: mova o valor atual para Flow4Tech__Tokens__AppKeyPrevious, ponha a nova em Flow4Tech__Tokens__AppKey e faça o deploy; depois de 6 minutos remova AppKeyPrevious.",
        "Chave do control: troque Flow4Tech__Tokens__ControlKey (diferente de AppKey e AppKeyPrevious) e faça o deploy.",
        "Senhas de banco: troque APP_DB_PASSWORD e PLATFORM_DB_PASSWORD no ambiente e rode o migrador no deploy (ele aplica a senha nova nos papéis).",
        "Confira /health/ready e entre de novo no app e no Control Tower; as sessões antigas já foram revogadas por este botão.",
    ];

    public Task<ResultadoDaAcao<ResultadoDaEmergencia>> RevogarOrganizacaoAsync(AtorDoControl ator, Guid organizacaoId, string? motivo, string? confirmacao, CancellationToken cancellationToken) =>
        AgirAsync(ator, PlataformaEmergenciaAuditActions.RevogarOrganizacao, "organizacao", organizacaoId.ToString("D"), motivo, confirmacao, async (quem, ct) =>
        {
            var r = await operador.ExecutarAsync(() => operacao.RevogarDaOrganizacaoAsync(quem, organizacaoId, ct));
            return r.Status == StatusDaOperacao.Feito
                ? new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Feito, new ResultadoDaEmergencia(r.Organizacoes, r.Sessoes))
                : Mapear(r.Status);
        }, cancellationToken);

    public Task<ResultadoDaAcao<ResultadoDaEmergencia>> RevogarUsuarioAsync(AtorDoControl ator, Guid organizacaoId, Guid contaId, string? motivo, string? confirmacao, CancellationToken cancellationToken) =>
        AgirAsync(ator, PlataformaEmergenciaAuditActions.RevogarUsuario, "conta", contaId.ToString("D"), motivo, confirmacao, async (quem, ct) =>
        {
            var r = await operador.ExecutarAsync(() => operacao.RevogarDaContaAsync(quem, organizacaoId, contaId, ct));
            return r.Status == StatusDaOperacao.Feito
                ? new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Feito, new ResultadoDaEmergencia(1, r.Sessoes))
                : Mapear(r.Status);
        }, cancellationToken, new JsonObject { ["organizacaoId"] = organizacaoId.ToString("D") });

    public Task<ResultadoDaAcao<ResultadoDaEmergencia>> RevogarTodasAsync(AtorDoControl ator, string? motivo, string? confirmacao, CancellationToken cancellationToken) =>
        AgirAsync(ator, PlataformaEmergenciaAuditActions.RevogarTodas, "plataforma", "todas", motivo, confirmacao, async (quem, ct) =>
        {
            var r = await operador.ExecutarAsync(() => operacao.RevogarTudoAsync(quem, ct));
            return r.Status is StatusDaOperacao.Feito or StatusDaOperacao.FalhaParcial
                ? new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Feito, new ResultadoDaEmergencia(r.Organizacoes, r.Sessoes, r.Falhas?.Count ?? 0))
                : Mapear(r.Status);
        }, cancellationToken);

    /// <summary>Every administrator session but the one that pressed the button (so the person can still finish the job); the answer says so.</summary>
    public Task<ResultadoDaAcao<ResultadoDaEmergencia>> RevogarAdministradoresAsync(AtorDoControl ator, string? motivo, string? confirmacao, CancellationToken cancellationToken) =>
        AgirAsync(ator, PlataformaEmergenciaAuditActions.RevogarAdministradores, "plataforma", "administradores", motivo, confirmacao, async (_, ct) =>
        {
            var n = await RevogarAdministradoresInternoAsync(ator, ct);
            return new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Feito, new ResultadoDaEmergencia(0, n));
        }, cancellationToken);

    public async Task<ResultadoDaAcao<ResultadoDaEmergencia>> SuspenderAgoraAsync(AtorDoControl ator, Guid organizacaoId, string? motivo, string? confirmacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (Validar(motivo, confirmacao) is not { } porque)
        {
            return new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Invalida);
        }

        // The act itself keeps the whole path of the organization acts (attempt, function, both trails); the emergency record is added when it changed something.
        var r = await organizacoes.SuspenderAsync(new AtorDaPlataforma(ator.AdministradorId, ator.Ip), organizacaoId, porque, cancellationToken);
        if (r.Status == StatusDaAcao.Feito)
        {
            await RegistrarFinalAsync(ator, PlataformaEmergenciaAuditActions.SuspenderAgora, "organizacao", organizacaoId.ToString("D"), porque, new JsonObject(), cancellationToken);
        }

        return r.Status switch
        {
            StatusDaAcao.Feito or StatusDaAcao.JaEstava => new ResultadoDaAcao<ResultadoDaEmergencia>(r.Status, new ResultadoDaEmergencia(1, 0)),
            _ => new ResultadoDaAcao<ResultadoDaEmergencia>(r.Status, Codigo: r.Codigo),
        };
    }

    public async Task<ResultadoDaAcao<ChaveGlobalVigente>> DefinirImpersonacaoDesligadaAsync(AtorDoControl ator, bool desligada, string? motivo, string? confirmacao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        if (Validar(motivo, confirmacao) is not { } porque)
        {
            return new ResultadoDaAcao<ChaveGlobalVigente>(StatusDaAcao.Invalida);
        }

        var acao = desligada ? PlataformaEmergenciaAuditActions.ImpersonacaoDesligar : PlataformaEmergenciaAuditActions.ImpersonacaoReligar;
        await RegistrarTentativaAsync(ator, acao, "chave", "impersonacao-desligada", cancellationToken);
        try
        {
            var r = await unidade.ExecutarAsync(
                async ct =>
                {
                    var atual = await chaves.ImpersonacaoDesligadaAsync(ct);
                    if (atual.Valor == desligada)
                    {
                        return new ResultadoDaAcao<ChaveGlobalVigente>(StatusDaAcao.JaEstava, atual);
                    }

                    var agora = clock.UtcNow;
                    await chaves.DefinirImpersonacaoDesligadaAsync(desligada, porque, ator.AdministradorId, agora, ct);
                    await auditoria.RegistrarAsync(Entrada(ator, acao, "chave", "impersonacao-desligada", new JsonObject { ["desligada"] = desligada, ["motivo"] = porque }), ator.Ip, ct);
                    return new ResultadoDaAcao<ChaveGlobalVigente>(StatusDaAcao.Feito, await chaves.ImpersonacaoDesligadaAsync(ct));
                },
                cancellationToken);
            if (desligada)
            {
                // F4-0288: turning it OFF ends every open impersonation (also on a repeat, which is how a partial sweep is finished). The per-request check of the switch already refuses them meanwhile.
                var quem = await QuemAsync(ator, cancellationToken);
                var fim = await operador.ExecutarAsync(() => operacao.EncerrarImpersonacoesAsync(quem, cancellationToken));
                if (fim.Status == StatusDaOperacao.FalhaParcial)
                {
                    throw new InvalidOperationException("The sweep of the open impersonations did not reach every organization.");
                }
            }

            return r;
        }
        catch (Exception)
        {
            await RegistrarFalhaAsync(ator, acao, "chave", "impersonacao-desligada");
            throw;
        }
    }

    /// <summary>Revokes every session (the people of every organization and the other administrators) and gives the runbook steps. It changes no secret.</summary>
    public Task<ResultadoDaAcao<ResultadoDaEmergencia>> RotacionarSegredosAsync(AtorDoControl ator, string? motivo, string? confirmacao, CancellationToken cancellationToken) =>
        AgirAsync(ator, PlataformaEmergenciaAuditActions.RotacionarSegredos, "plataforma", "segredos", motivo, confirmacao, async (quem, ct) =>
        {
            var r = await operador.ExecutarAsync(() => operacao.RevogarTudoAsync(quem, ct));
            var admins = await RevogarAdministradoresInternoAsync(ator, ct);
            return new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Feito, new ResultadoDaEmergencia(r.Organizacoes, r.Sessoes + admins, r.Falhas?.Count ?? 0, RoteiroDeRotacao));
        }, cancellationToken);

    private async Task<int> RevogarAdministradoresInternoAsync(AtorDoControl ator, CancellationToken cancellationToken) =>
        await unidade.ExecutarAsync(ct => sessoesDoControl.RevogarTodasExcetoAsync(ator.SessaoId, MotivoDaSessaoDoControl, clock.UtcNow, ct), cancellationToken);

    private static ResultadoDaAcao<ResultadoDaEmergencia> Mapear(StatusDaOperacao status) =>
        status is StatusDaOperacao.NaoEncontrada or StatusDaOperacao.ContaNaoEncontrada
            ? new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.NaoEncontrada)
            : new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Invalida);

    private static string? Validar(string? motivo, string? confirmacao) =>
        string.Equals(confirmacao, Confirmacao, StringComparison.Ordinal) && motivo?.Trim() is { Length: >= MinimoMotivo and <= MaximoMotivo } m ? m : null;

    private async Task<ResultadoDaAcao<ResultadoDaEmergencia>> AgirAsync(
        AtorDoControl ator,
        string acao,
        string objetoTipo,
        string objetoId,
        string? motivo,
        string? confirmacao,
        Func<string, CancellationToken, Task<ResultadoDaAcao<ResultadoDaEmergencia>>> ato,
        CancellationToken cancellationToken,
        JsonObject? extra = null)
    {
        if (Validar(motivo, confirmacao) is not { } porque)
        {
            return new ResultadoDaAcao<ResultadoDaEmergencia>(StatusDaAcao.Invalida);
        }

        var quem = await QuemAsync(ator, cancellationToken);
        await RegistrarTentativaAsync(ator, acao, objetoTipo, objetoId, cancellationToken);
        ResultadoDaAcao<ResultadoDaEmergencia> r;
        try
        {
            r = await ato(quem, cancellationToken);
        }
        catch (Exception)
        {
            await RegistrarFalhaAsync(ator, acao, objetoTipo, objetoId);
            throw;
        }

        if (r.Status == StatusDaAcao.Feito)
        {
            var depois = extra ?? new JsonObject();
            depois["revogadas"] = r.Valor!.Sessoes;
            depois["organizacoes"] = r.Valor.Organizacoes;
            depois["falhas"] = r.Valor.Falhas;
            await RegistrarFinalAsync(ator, acao, objetoTipo, objetoId, porque, depois, cancellationToken);
        }

        return r;
    }

    private Task<bool> RegistrarTentativaAsync(AtorDoControl ator, string acao, string objetoTipo, string objetoId, CancellationToken cancellationToken) =>
        unidade.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(Entrada(ator, PlataformaEmergenciaAuditActions.Tentar, objetoTipo, objetoId, new JsonObject { ["acao"] = acao }), ator.Ip, ct);
                return true;
            },
            cancellationToken);

    private Task<bool> RegistrarFalhaAsync(AtorDoControl ator, string acao, string objetoTipo, string objetoId) =>
        unidade.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(Entrada(ator, PlataformaEmergenciaAuditActions.FalharAto, objetoTipo, objetoId, new JsonObject { ["acao"] = acao }), ator.Ip, ct);
                return true;
            },
            CancellationToken.None);

    private Task<bool> RegistrarFinalAsync(AtorDoControl ator, string acao, string objetoTipo, string objetoId, string motivo, JsonObject depois, CancellationToken cancellationToken)
    {
        depois["motivo"] = motivo;
        return unidade.ExecutarAsync(
            async ct =>
            {
                await auditoria.RegistrarAsync(Entrada(ator, acao, objetoTipo, objetoId, depois), ator.Ip, ct);
                return true;
            },
            cancellationToken);
    }

    private static AuditEntry Entrada(AtorDoControl ator, string acao, string objetoTipo, string objetoId, JsonObject depois) =>
        new() { Action = acao, UserId = ator.AdministradorId, ObjectType = objetoTipo, ObjectId = objetoId, After = depois };

    private async Task<string> QuemAsync(AtorDoControl ator, CancellationToken cancellationToken)
    {
        var a = await unidade.ExecutarAsync(ct => administradores.PorIdAsync(ator.AdministradorId, ct), cancellationToken);
        return a is not null && OperacaoDePlataforma.OperadorEhValido(a.Email) ? a.Email : $"admin-{ator.AdministradorId:N}";
    }
}

/// <summary>Who presses an emergency button: the administrator, the session (kept alive by the "revoke administrators" button) and the address of the call.</summary>
public sealed record AtorDoControl(Guid AdministradorId, Guid SessaoId, string? Ip);
