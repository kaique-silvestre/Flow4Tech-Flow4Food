using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Calendario.Application;

/// <summary>The live subscription of a person (never the token).</summary>
public sealed record AssinaturaIcalViva(Guid Id, DateTimeOffset CriadaEm);

/// <summary>Who owns a live subscription, with one organization context per unit of the person (built by the infrastructure from the database, never from the client).</summary>
public sealed record AssinanteDoFeed(Guid AssinaturaId, Guid UsuarioId, IReadOnlyList<OrganizationContext> Contextos);

/// <summary>Port: the iCal subscriptions. The tenant methods run inside a unit of work (RLS filters); <see cref="LocalizarAsync"/> runs before any context, by the hash of the token only.</summary>
public interface IAssinaturasIcal
{
    Task<AssinaturaIcalViva?> ObterVivaAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken);

    /// <summary>Revokes the live subscription of the person; the id revoked, or null when there was none.</summary>
    Task<Guid?> RevogarAsync(Guid organizationId, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, Guid id, Guid usuarioId, byte[] tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Null for a wrong, revoked, deactivated or suspended case (one answer for all).</summary>
    Task<AssinanteDoFeed?> LocalizarAsync(byte[] tokenHash, CancellationToken cancellationToken);
}

/// <summary>The feed: the text, or why not (<see cref="Generico"/> is the one answer for every refusal).</summary>
public sealed record ResultadoDoFeed(string? Texto, bool LimiteExcedido)
{
    public static ResultadoDoFeed Generico { get; } = new(null, false);
}

/// <summary>A new address: <paramref name="Token"/> is shown once and never stored.</summary>
public sealed record NovaAssinaturaIcal(Guid Id, string Token, DateTimeOffset CriadaEm);

/// <summary>An address of the calendar for a client with no session (F4-0312). Who may use it is the engine's decision on EVERY access; each create and revoke and its audit record are ONE unit of work.</summary>
public sealed class AssinaturaIcal(IUnitOfWork unitOfWork, IAssinaturasIcal assinaturas, ICalendarioStore store, GestaoDoCalendario calendario, IAuditLog audit, IClock clock, IPermissaoDoCalendario permissoes, AgendaDaUnidade agenda)
{
    public const int AcessosPorHora = 60;

    private const int TamanhoMaximoDoToken = 64;

    private readonly ConcurrentDictionary<Guid, (DateTimeOffset Inicio, int Acessos)> janelas = new();

    public async Task<AssinaturaIcalViva?> ConsultarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await unitOfWork.ExecuteAsync(request, ct => assinaturas.ObterVivaAsync(request.Organization.OrganizationId, request.UserId, ct), cancellationToken);
    }

    /// <summary>Revokes the live address (if any) and makes a new one. Audit records carry the ids only, never the token or its hash.</summary>
    public async Task<NovaAssinaturaIcal> GerarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var id = EntityId.New().Value;
        var agora = clock.UtcNow;
        var org = request.Organization.OrganizationId;
        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var anterior = await assinaturas.RevogarAsync(org, request.UserId, agora, ct);
                if (anterior is { } revogada)
                {
                    await Registrar(request, CalendarioAuditActions.RevogarAssinaturaIcal, revogada, ct);
                }

                await assinaturas.InserirAsync(org, id, request.UserId, Hash(token), agora, ct);
                await Registrar(request, CalendarioAuditActions.GerarAssinaturaIcal, id, ct);
                return true;
            },
            cancellationToken);
        return new NovaAssinaturaIcal(id, token, agora);
    }

    /// <summary>True when there was a live address to revoke.</summary>
    public Task<bool> RevogarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await assinaturas.RevogarAsync(request.Organization.OrganizationId, request.UserId, clock.UtcNow, ct) is not { } id)
                {
                    return false;
                }

                await Registrar(request, CalendarioAuditActions.RevogarAssinaturaIcal, id, ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// The feed behind an address. The person is found by the hash of the token, then the permissions they hold NOW are asked of the engine, unit by unit: a unit counts only when the person may export
    /// and see the calendar there. Nothing counts: the generic refusal.
    /// </summary>
    public async Task<ResultadoDoFeed> FeedAsync(string? token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(token) || token.Length > TamanhoMaximoDoToken || await assinaturas.LocalizarAsync(Hash(token), cancellationToken) is not { } assinante)
        {
            return ResultadoDoFeed.Generico;
        }

        var agora = clock.UtcNow;
        if (!DentroDoLimite(assinante.AssinaturaId, agora))
        {
            return new ResultadoDoFeed(null, true);
        }

        var ocorrencias = new Dictionary<(Guid Item, DateOnly Original), OcorrenciaDoCalendario>();
        var algum = false;
        foreach (var contexto in assinante.Contextos)
        {
            var pedido = new PedidoDaAssinatura(contexto, assinante.UsuarioId);
            var unidade = contexto.UnitId == Guid.Empty ? (Guid?)null : contexto.UnitId;
            var local = await agenda.HoraLocalAsync(contexto.OrganizationId, unidade, agora, cancellationToken);
            var hoje = DateOnly.FromDateTime(local);
            var de = hoje.AddDays(-IcalDoCalendario.JanelaPassadoEmDias);
            var ate = hoje.AddDays(IcalDoCalendario.JanelaFuturoEmDias);
            var itens = await unitOfWork.ExecuteAsync<IReadOnlyList<ItemComExcecoes>?>(
                pedido,
                async ct =>
                {
                    if (!await permissoes.PodeAsync(pedido, CalendarioPermissions.ExportarIcal, ct) || !await permissoes.PodeAsync(pedido, CalendarioPermissions.Ver, ct))
                    {
                        return null;
                    }

                    return await calendario.SoVisiveisAsync(pedido, await store.ListarAsync(contexto.OrganizationId, de, ate, unidade, null, ct), ct);
                },
                cancellationToken);
            if (itens is null)
            {
                continue;
            }

            algum = true;
            foreach (var o in itens.SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, de, ate, hoje, TimeOnly.FromDateTime(local))))
            {
                ocorrencias.TryAdd((o.ItemId, o.DataOriginal), o);
            }
        }

        return algum ? new ResultadoDoFeed(IcalDoCalendario.Gerar(ocorrencias.Values, agora), false) : ResultadoDoFeed.Generico;
    }

    private bool DentroDoLimite(Guid assinaturaId, DateTimeOffset agora)
    {
        var atual = janelas.AddOrUpdate(
            assinaturaId,
            _ => (agora, 1),
            (_, w) => agora - w.Inicio >= TimeSpan.FromHours(1) ? (agora, 1) : (w.Inicio, w.Acessos + 1));
        return atual.Acessos <= AcessosPorHora;
    }

    private Task Registrar(IRequestContext request, string acao, Guid id, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "calendario_assinatura_ical", ObjectId = id.ToString("D"), After = new JsonObject { ["assinaturaId"] = id.ToString("D") } }, ct);

    private static byte[] Hash(string token) => SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The person behind an address, seen as a request: it has no session, but the one authorization engine still decides what they may read now.</summary>
    private sealed record PedidoDaAssinatura(OrganizationContext Organization, Guid UserId) : IRequestContext
    {
        public Guid SessionId => Guid.Empty;
    }
}
