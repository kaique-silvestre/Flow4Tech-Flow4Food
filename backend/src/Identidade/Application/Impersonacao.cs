using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Identidade.Application;

/// <summary>The two modes of an impersonation (F4-0288). Stored as text in <c>impersonacoes.modo</c>.</summary>
public static class ModosDeImpersonacao
{
    public const string Leitura = "leitura";
    public const string Escrita = "escrita";

    public static bool Valido(string? modo) => modo is Leitura or Escrita;
}

/// <summary>What the per-request check needs about the impersonation behind a session: who really is in, and whether writing is refused.</summary>
public sealed record ImpersonacaoDaRequisicao(Guid Id, Guid AdministradorId, string Modo)
{
    public bool SomenteLeitura => Modo == ModosDeImpersonacao.Leitura;
}

/// <summary>What the front shows in the fixed strip: who, where, as whom, mode, until when. Names only, never a secret.</summary>
public sealed record ImpersonacaoParaOCliente(Guid Id, string AdministradorNome, string OrganizacaoNome, string UsuarioNome, string Modo, DateTimeOffset FimEm);

/// <summary>The request the platform makes once its policy accepted it. Everything here was decided on the server by the platform; the organization only checks the person exists and is active.</summary>
public sealed record PedidoDeImpersonacao(Guid OrganizacaoId, Guid ContaId, Guid AdministradorId, string AdministradorNome, string Modo, int? Minutos, string? Motivo);

public enum StatusDaConcessao
{
    Concedida,
    ContaNaoEncontrada,
    ContaInativa,
}

/// <summary>The one-time code is a secret: it prints as a placeholder and lives only in the answer to the platform.</summary>
public sealed record ConcessaoDeImpersonacao(StatusDaConcessao Status, Guid? ImpersonacaoId = null, string? Codigo = null, DateTimeOffset? CodigoExpiraEm = null, string? UsuarioNome = null, string? OrganizacaoNome = null)
{
    public override string ToString() => "[concessao]";
}

public enum StatusDaEntrada
{
    Entrou,

    /// <summary>Unknown, malformed, used, expired or ended code, or the person is gone: the same answer, so nothing is learned about which.</summary>
    Invalida,

    /// <summary>The global switch is off.</summary>
    Desligada,
}

public sealed record ResultadoDaEntrada(StatusDaEntrada Status, SessaoEmitida? Sessao = null, Guid? AdministradorId = null, Guid? OrganizacaoId = null, Guid? ImpersonacaoId = null, Guid? ContaId = null);

/// <summary>One impersonation as the store keeps it (the code lookup, FOR UPDATE).</summary>
public sealed record ImpersonacaoGuardada(
    Guid Id,
    Guid ContaId,
    Guid AdministradorId,
    string AdministradorNome,
    string Modo,
    string? Motivo,
    int? Minutos,
    DateTimeOffset CodigoExpiraEm,
    DateTimeOffset? EntradaEm,
    DateTimeOffset? FimEm,
    DateTimeOffset? EncerradaEm);

public sealed record NovaImpersonacao(
    Guid Id,
    Guid ContaId,
    Guid AdministradorId,
    string AdministradorNome,
    string Modo,
    string? Motivo,
    int? Minutos,
    DateTimeOffset CriadaEm,
    DateTimeOffset CodigoExpiraEm);

/// <summary>An impersonation still open (not ended): the clock may have passed its end without anyone closing it.</summary>
public sealed record ImpersonacaoAberta(Guid Id, Guid AdministradorId, string AdministradorNome, Guid ContaId, string Modo, DateTimeOffset? EntradaEm, DateTimeOffset? FimEm, DateTimeOffset CodigoExpiraEm, bool SemSessaoViva = false);

/// <summary>Storage of the impersonations of the current organization. EVERY member runs inside a unit of work of the organization (RLS filters).</summary>
public interface IImpersonacaoStore
{
    Task InserirAsync(Guid organizacaoId, NovaImpersonacao nova, byte[] codigoHash, CancellationToken cancellationToken);

    /// <summary>Finds the impersonation by the SHA-256 of its code and LOCKS the row until the unit of work ends (two uses of one code serialize and the second finds it used).</summary>
    Task<ImpersonacaoGuardada?> ObterPorCodigoTravadoAsync(Guid organizacaoId, byte[] codigoHash, CancellationToken cancellationToken);

    Task<ImpersonacaoGuardada?> ObterAsync(Guid organizacaoId, Guid impersonacaoId, CancellationToken cancellationToken);

    Task MarcarEntradaAsync(Guid organizacaoId, Guid impersonacaoId, DateTimeOffset entradaEm, DateTimeOffset fimEm, CancellationToken cancellationToken);

    /// <summary>Ends an OPEN impersonation. False when it was already ended (nothing written).</summary>
    Task<bool> EncerrarAsync(Guid organizacaoId, Guid impersonacaoId, string por, DateTimeOffset agora, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImpersonacaoAberta>> ListarAbertasAsync(Guid organizacaoId, CancellationToken cancellationToken);

    Task<ImpersonacaoParaOCliente?> ObterParaOClienteAsync(Guid organizacaoId, Guid impersonacaoId, CancellationToken cancellationToken);

    Task<(string Usuario, string Organizacao)?> NomesAsync(Guid organizacaoId, Guid contaId, CancellationToken cancellationToken);
}

/// <summary>
/// The global "impersonation off" switch of the platform (F4-0281), as the app sees it. Implemented by the platform module over its own credential; the app never reads the platform tables itself.
/// When no implementation is registered (a host without the Control Tower) impersonation cannot be requested at all, so there is nothing to refuse.
/// </summary>
public interface IChaveDeImpersonacao
{
    Task<bool> DesligadaAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The platform trail of an impersonation entry or exit, in the order of every act on an organization (F4-0277): <see cref="TentarAsync"/> is COMMITTED before the act runs, <see cref="FalharAsync"/> when it did not
/// finish, <see cref="ConcluirAsync"/> when it did. Implemented by the platform module; without one (a host with no Control Tower) no impersonation exists to record.
/// </summary>
public interface IRastroDaImpersonacao
{
    Task TentarAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, string? ip, CancellationToken cancellationToken);

    Task FalharAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, string? ip, CancellationToken cancellationToken);

    Task ConcluirAsync(string acao, Guid administradorId, Guid organizacaoId, Guid contaId, Guid impersonacaoId, string? ip, CancellationToken cancellationToken);
}

/// <summary>
/// Impersonation inside an organization (F4-0288, S13): the platform asks for it, the organization hands over a one-time code, the app exchanges the code for a session that carries the real administrator, the mode
/// and the end. The session row IS the authority on every request (ADR-010), so the mode, the end and the global switch hold on the next call in any process.
/// </summary>
public sealed partial class Sessoes
{
    private const string CodigoPrefixo = "i1";
    private static readonly TimeSpan CodigoVigencia = TimeSpan.FromSeconds(90);
    private const string MotivoImpersonacaoEncerrada = "impersonacao-encerrada";

    /// <summary>The limit of the code the platform hands over (also the least time it takes to open the app in another origin).</summary>
    public static TimeSpan VigenciaDoCodigo => CodigoVigencia;

    /// <summary>
    /// Records the impersonation the platform accepted and returns the one-time code (<c>i1.&lt;organization&gt;.&lt;secret&gt;</c>; only its SHA-256 is stored). The person must exist and be active in the organization,
    /// in ANY state of the organization (a suspended one included).
    /// </summary>
    public Task<ConcessaoDeImpersonacao> ConcederImpersonacaoAsync(PedidoDeImpersonacao pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var contexto = OrganizationContext.WithoutUnit(pedido.OrganizacaoId);
        return unitOfWork.ExecuteAsync(
            contexto,
            async ct =>
            {
                var conta = await contas.ObterAsync(pedido.OrganizacaoId, pedido.ContaId, ct);
                if (conta is null)
                {
                    return new ConcessaoDeImpersonacao(StatusDaConcessao.ContaNaoEncontrada);
                }

                if (!conta.Ativa)
                {
                    return new ConcessaoDeImpersonacao(StatusDaConcessao.ContaInativa);
                }

                var now = clock.UtcNow;
                await FecharVencidasAsync(contexto, now, ct);
                var (codigo, hash) = NovoCodigo(pedido.OrganizacaoId);
                var id = EntityId.New().Value;
                var expira = now + CodigoVigencia;
                await impersonacoes.InserirAsync(pedido.OrganizacaoId, new NovaImpersonacao(id, pedido.ContaId, pedido.AdministradorId, pedido.AdministradorNome, pedido.Modo, pedido.Motivo, pedido.Minutos, now, expira), hash, ct);
                await audit.RecordAsync(
                    contexto,
                    new AuditEntry
                    {
                        Action = IdentidadeAuditActions.ImpersonacaoConceder,
                        AdministratorId = pedido.AdministradorId,
                        UserId = pedido.ContaId,
                        ObjectType = "impersonacao",
                        ObjectId = id.ToString("D"),
                        After = Resumo(pedido.AdministradorNome, pedido.Modo, pedido.Minutos, pedido.Motivo),
                    },
                    ct);
                var nomes = await impersonacoes.NomesAsync(pedido.OrganizacaoId, pedido.ContaId, ct);
                return new ConcessaoDeImpersonacao(StatusDaConcessao.Concedida, id, codigo, expira, nomes?.Usuario ?? conta.Nome, nomes?.Organizacao);
            },
            cancellationToken);
    }

    /// <summary>
    /// Exchanges the code for the session. Single use (the row is locked and marked in the same unit of work), short, and refused when the global switch is off or the person is no longer active. The session
    /// ends at the end of the impersonation (its absolute AND inactivity limits are both that instant: it neither slides nor renews past it). It is not a login: no new-device alert, no password involved.
    /// </summary>
    public async Task<ResultadoDaEntrada> EntrarComCodigoAsync(string? codigo, ClienteDaSessao cliente, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        if (!TryParseCodigo(codigo, out var organizacaoId, out var hash))
        {
            return new ResultadoDaEntrada(StatusDaEntrada.Invalida);
        }

        if (chaveDeImpersonacao is not null && await chaveDeImpersonacao.DesligadaAsync(cancellationToken))
        {
            return new ResultadoDaEntrada(StatusDaEntrada.Desligada);
        }

        var contexto = OrganizationContext.WithoutUnit(organizacaoId);
        if (rastro is null)
        {
            return await EntrarNaOrganizacaoAsync(contexto, organizacaoId, hash, cliente, cancellationToken);
        }

        // The attempt is on the platform trail, committed, BEFORE the session exists. A code that does not open (unknown, used, expired) is read first without locking: it leaves no record because nothing was tried.
        var previa = await unitOfWork.ExecuteAsync(contexto, ct => impersonacoes.ObterPorCodigoTravadoAsync(organizacaoId, hash, ct), cancellationToken);
        if (previa is null || previa.EntradaEm is not null || previa.EncerradaEm is not null || previa.CodigoExpiraEm <= clock.UtcNow)
        {
            return new ResultadoDaEntrada(StatusDaEntrada.Invalida);
        }

        await rastro.TentarAsync(AcaoDeEntrada, previa.AdministradorId, organizacaoId, previa.ContaId, cliente.Ip, cancellationToken);
        ResultadoDaEntrada resultado;
        try
        {
            resultado = await EntrarNaOrganizacaoAsync(contexto, organizacaoId, hash, cliente, cancellationToken);
        }
        catch (Exception)
        {
            await rastro.FalharAsync(AcaoDeEntrada, previa.AdministradorId, organizacaoId, previa.ContaId, cliente.Ip, CancellationToken.None);
            throw;
        }

        if (resultado.Status != StatusDaEntrada.Entrou)
        {
            await rastro.FalharAsync(AcaoDeEntrada, previa.AdministradorId, organizacaoId, previa.ContaId, cliente.Ip, CancellationToken.None);
            return resultado;
        }

        await rastro.ConcluirAsync(AcaoDeEntrada, previa.AdministradorId, organizacaoId, previa.ContaId, resultado.ImpersonacaoId!.Value, cliente.Ip, cancellationToken);
        return resultado;
    }

    private const string AcaoDeEntrada = "impersonacao:entrada";
    private const string AcaoDeSaida = "impersonacao:saida";

    private Task<ResultadoDaEntrada> EntrarNaOrganizacaoAsync(OrganizationContext contexto, Guid organizacaoId, byte[] hash, ClienteDaSessao cliente, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(
            contexto,
            async ct =>
            {
                var now = clock.UtcNow;
                var imp = await impersonacoes.ObterPorCodigoTravadoAsync(organizacaoId, hash, ct);
                if (imp is null || imp.EntradaEm is not null || imp.EncerradaEm is not null || imp.CodigoExpiraEm <= now)
                {
                    return new ResultadoDaEntrada(StatusDaEntrada.Invalida);
                }

                var conta = await contas.ObterAsync(organizacaoId, imp.ContaId, ct);
                if (conta is not { Ativa: true })
                {
                    return new ResultadoDaEntrada(StatusDaEntrada.Invalida);
                }

                var relogios = await ConfiguracoesDeIdentidade.RelogiosAsync(settings, organizacaoId, now, ct);
                var fim = imp.Minutos is { } m ? now + TimeSpan.FromMinutes(m) : now + relogios.Absoluta;
                await impersonacoes.MarcarEntradaAsync(organizacaoId, imp.Id, now, fim, ct);
                var emitida = await CriarImpersonadaAsync(organizacaoId, conta.Id, conta.VersaoCredencial, cliente, imp, fim, now, ct);
                await audit.RecordAsync(
                    contexto,
                    new AuditEntry
                    {
                        Action = IdentidadeAuditActions.ImpersonacaoEntrar,
                        AdministratorId = imp.AdministradorId,
                        UserId = conta.Id,
                        SessionId = emitida.SessaoId,
                        UnitId = emitida.UnidadeAtivaId,
                        ObjectType = "impersonacao",
                        ObjectId = imp.Id.ToString("D"),
                        After = Resumo(imp.AdministradorNome, imp.Modo, imp.Minutos, imp.Motivo, fim),
                    },
                    ct);
                return new ResultadoDaEntrada(StatusDaEntrada.Entrou, emitida, imp.AdministradorId, organizacaoId, imp.Id, conta.Id);
            },
            cancellationToken);

    private async Task<SessaoEmitida> CriarImpersonadaAsync(Guid organizacaoId, Guid contaId, int versaoCredencial, ClienteDaSessao cliente, ImpersonacaoGuardada imp, DateTimeOffset fim, DateTimeOffset now, CancellationToken ct)
    {
        var linked = await unidades.ListarAsync(organizacaoId, contaId, ct);
        Guid? active = linked.Count == 1 ? linked[0] : null;
        var sessao = new NovaSessao(EntityId.New().Value, contaId, active, EntityId.New().Value, false, versaoCredencial, now, fim, fim, Truncate(cliente.Ip, 45), Truncate(cliente.Agente, 200), imp.Id);
        await store.InserirAsync(organizacaoId, sessao, ct);
        var (refresh, hash) = NewRefreshToken(organizacaoId);
        await store.InserirRefreshAsync(organizacaoId, EntityId.New().Value, sessao.Id, hash, now, ct);
        var faixa = await impersonacoes.ObterParaOClienteAsync(organizacaoId, imp.Id, ct);
        return Emitida(sessao.Id, contaId, organizacaoId, active, false, versaoCredencial, fim, refresh, now, faixa);
    }

    /// <summary>
    /// The administrator ends the impersonation they are in (the strip's "Encerrar"). Revokes the session and the impersonation and records the exit in the organization's trail. False when the session is not an
    /// impersonation (nothing is done).
    /// </summary>
    public Task<bool> EncerrarImpersonacaoAsync(IRequestContext request, ImpersonacaoDaRequisicao imp, string? ip = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(imp);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var organizacaoId = request.Organization.OrganizationId;
                var now = clock.UtcNow;
                await store.RevogarAsync(organizacaoId, request.SessionId, MotivoImpersonacaoEncerrada, now, ct);
                await FecharAsync(request.Organization, organizacaoId, imp.Id, imp.AdministradorId, request.UserId, request.SessionId, "administrador", now, null, ct, ip: ip);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// Ends every open impersonation of the organization: sessions revoked, rows closed, one exit record per impersonation (<c>chave-global</c> for the global switch). Idempotent. Returns how many sessions were live.
    /// </summary>
    public Task<int> EncerrarImpersonacoesAsync(Guid organizacaoId, string por, CancellationToken cancellationToken = default)
    {
        var contexto = OrganizationContext.WithoutUnit(organizacaoId);
        return unitOfWork.ExecuteAsync(
            contexto,
            async ct =>
            {
                var now = clock.UtcNow;
                var total = 0;
                foreach (var aberta in await impersonacoes.ListarAbertasAsync(organizacaoId, ct))
                {
                    var revogadas = await store.RevogarDaImpersonacaoAsync(organizacaoId, aberta.Id, MotivoImpersonacaoEncerrada, now, ct);
                    total += revogadas;
                    await FecharAsync(contexto, organizacaoId, aberta.Id, aberta.AdministradorId, aberta.ContaId, null, por, now, revogadas, ct);
                }

                return total;
            },
            cancellationToken);
    }

    /// <summary>The impersonations whose clock ran out are closed here ("tempo") the next time the organization is touched by one: nothing runs at the exact second, so the exit record carries the real end in <c>fimEm</c>.</summary>
    /// <summary>After sessions of an organization were revoked by any path (operator, recovery, owner), closes the impersonations that were left with no live session: row, <c>impersonacao:encerrar</c> in the organization and the exit on the platform trail.</summary>
    public Task FecharImpersonacoesSemSessaoAsync(Guid organizacaoId, CancellationToken cancellationToken = default) =>
        unitOfWork.ExecuteAsync(OrganizationContext.WithoutUnit(organizacaoId), async ct =>
        {
            await FecharVencidasAsync(OrganizationContext.WithoutUnit(organizacaoId), clock.UtcNow, ct);
            return true;
        }, cancellationToken);

    private async Task FecharVencidasAsync(OrganizationContext contexto, DateTimeOffset now, CancellationToken ct)
    {
        foreach (var aberta in await impersonacoes.ListarAbertasAsync(contexto.OrganizationId, ct))
        {
            if (aberta.SemSessaoViva)
            {
                // Every session of it was revoked (logout, password change, owner, operator): the impersonation ends with them.
                await FecharAsync(contexto, contexto.OrganizationId, aberta.Id, aberta.AdministradorId, aberta.ContaId, null, "revogada", now, null, ct);
                continue;
            }

            var venceu = aberta.EntradaEm is null ? aberta.CodigoExpiraEm <= now : aberta.FimEm <= now;
            if (venceu)
            {
                await FecharAsync(contexto, contexto.OrganizationId, aberta.Id, aberta.AdministradorId, aberta.ContaId, null, aberta.EntradaEm is null ? "codigo-vencido" : "tempo", now, null, ct, aberta.FimEm);
            }
        }
    }

    private async Task FecharAsync(OrganizationContext contexto, Guid organizacaoId, Guid impersonacaoId, Guid administradorId, Guid contaId, Guid? sessaoId, string por, DateTimeOffset now, int? revogadas, CancellationToken ct, DateTimeOffset? fimReal = null, string? ip = null)
    {
        // The exit is on the platform trail first (committed), then the organization closes it, then the finished exit is recorded: a crash in between leaves the attempt, never a silent exit.
        if (rastro is not null)
        {
            await rastro.TentarAsync(AcaoDeSaida, administradorId, organizacaoId, contaId, ip, ct);
        }

        try
        {
            if (!await FecharNaOrganizacaoAsync(contexto, organizacaoId, impersonacaoId, administradorId, contaId, sessaoId, por, now, revogadas, fimReal, ct))
            {
                return;
            }
        }
        catch (Exception) when (rastro is not null)
        {
            await rastro.FalharAsync(AcaoDeSaida, administradorId, organizacaoId, contaId, ip, CancellationToken.None);
            throw;
        }

        if (rastro is not null)
        {
            await rastro.ConcluirAsync(AcaoDeSaida, administradorId, organizacaoId, contaId, impersonacaoId, ip, ct);
        }
    }

    private async Task<bool> FecharNaOrganizacaoAsync(OrganizationContext contexto, Guid organizacaoId, Guid impersonacaoId, Guid administradorId, Guid contaId, Guid? sessaoId, string por, DateTimeOffset now, int? revogadas, DateTimeOffset? fimReal, CancellationToken ct)
    {
        if (!await impersonacoes.EncerrarAsync(organizacaoId, impersonacaoId, por, now, ct))
        {
            return false;
        }

        var depois = new JsonObject { ["por"] = por };
        if (revogadas is { } r)
        {
            depois["sessoesRevogadas"] = r;
        }

        if (fimReal is { } fim)
        {
            depois["fimEm"] = fim.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }

        await audit.RecordAsync(
            contexto,
            new AuditEntry
            {
                Action = IdentidadeAuditActions.ImpersonacaoEncerrar,
                AdministratorId = administradorId,
                UserId = contaId,
                SessionId = sessaoId,
                ObjectType = "impersonacao",
                ObjectId = impersonacaoId.ToString("D"),
                After = depois,
            },
            ct);
        return true;
    }

    private static JsonObject Resumo(string administradorNome, string modo, int? minutos, string? motivo, DateTimeOffset? fim = null)
    {
        var json = new JsonObject { ["administrador"] = administradorNome, ["modo"] = modo };
        if (minutos is { } m)
        {
            json["minutos"] = m;
        }

        if (motivo is not null)
        {
            json["motivo"] = motivo;
        }

        if (fim is { } f)
        {
            json["fimEm"] = f.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }

        return json;
    }

    private static (string Codigo, byte[] Hash) NovoCodigo(Guid organizacaoId)
    {
        var codigo = $"{CodigoPrefixo}.{organizacaoId:N}.{Base64Url(RandomNumberGenerator.GetBytes(32))}";
        return (codigo, SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));
    }

    private static bool TryParseCodigo(string? codigo, out Guid organizacaoId, out byte[] hash)
    {
        organizacaoId = Guid.Empty;
        hash = [];
        if (string.IsNullOrEmpty(codigo) || codigo.Length > 100)
        {
            return false;
        }

        var parts = codigo.Split('.');
        if (parts.Length != 3 || parts[0] != CodigoPrefixo || parts[1].Length != 32 || !Guid.TryParseExact(parts[1], "N", out organizacaoId) || organizacaoId == Guid.Empty || parts[2].Length != 43 || !parts[2].All(IsBase64UrlChar))
        {
            organizacaoId = Guid.Empty;
            return false;
        }

        hash = SHA256.HashData(Encoding.UTF8.GetBytes(codigo));
        return true;
    }
}
