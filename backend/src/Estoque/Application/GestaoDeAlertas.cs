using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Events;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

[PermissionCatalog]
public static class AlertaPermissions
{
    /// <summary>Set the limits of an item and silence it.</summary>
    public const string Configurar = "estoque:alerta-configurar";

    /// <summary>Be warned of low stock.</summary>
    public const string Receber = "estoque:alerta-receber";
}

[AuditCatalog]
public static class AlertaAuditActions
{
    public const string Regra = "estoque:alerta-regra";

    public const string Silenciar = "estoque:alerta-silenciar";
}

[SettingsCatalog]
public static class AlertaSettings
{
    public static readonly SettingDefinition PercentualGeral = new(
        "estoque.alerta-percentual",
        SettingType.Inteiro,
        "20",
        SettingLayers.OrganizacaoEUnidade,
        "Alerta de estoque baixo: avisar quando o insumo chegar a esta porcentagem do estoque ideal (0 desliga).")
    {
        Minimum = 0,
        Maximum = 100,
    };
}

/// <summary>An item of the unit crossed its limit. One per fall: the next comes only after the stock was above the limit again.</summary>
public sealed record EstoqueAbaixoDoMinimo(Guid EventId, Guid UnidadeId, Guid InsumoId) : IDomainEvent
{
    public const string Type = "estoque.abaixo-do-minimo";

    public string EventType => Type;
}

/// <summary>A standing warning. <paramref name="Desde"/> is when the stock fell.</summary>
public sealed record Aviso(Guid InsumoId, string Nome, string UnidadeBase, decimal Disponivel, decimal Limite, DateTimeOffset Desde);

/// <summary>A warning and the unit it stands in.</summary>
public sealed record AvisoDaUnidade(Guid UnidadeId, Aviso Aviso);

public sealed record VersaoDaRegra(int Versao, RegraDeAlerta Regra, Guid UsuarioId, DateTimeOffset CriadoEm);

/// <summary><paramref name="Historico"/> newest first; its first entry is the rule in force.</summary>
public sealed record RegraDoInsumo(IReadOnlyList<VersaoDaRegra> Historico, bool Silenciado, int PercentualGeral)
{
    public int Versao => Historico.Count == 0 ? 0 : Historico[0].Versao;

    public RegraDeAlerta Atual => Historico.Count == 0 ? new RegraDeAlerta(RegrasDeAlerta.Geral, null, null) : Historico[0].Regra;
}

/// <summary>A rule as typed: <paramref name="Medida"/> applies to the fixed value and to the ideal stock (blank = base unit; kg, L or a package).</summary>
public sealed record NovaRegraDeAlerta(string? Tipo, decimal? Valor, decimal? Ideal, string? Medida, int Versao);

/// <summary>Port: warning rules and warnings of the current organization. Runs inside a unit of work (RLS filters).</summary>
public interface IAlertaStore
{
    Task<IReadOnlyList<VersaoDaRegra>> HistoricoAsync(Guid organizationId, ChaveDoSaldo chave, CancellationToken cancellationToken);

    Task<bool> SilenciadoAsync(Guid organizationId, ChaveDoSaldo chave, CancellationToken cancellationToken);

    /// <summary>False when that version number was written meanwhile.</summary>
    Task<bool> GravarRegraAsync(Guid organizationId, ChaveDoSaldo chave, VersaoDaRegra versao, CancellationToken cancellationToken);

    Task SilenciarAsync(Guid organizationId, ChaveDoSaldo chave, bool silenciado, CancellationToken cancellationToken);

    /// <summary>Compares the stock with the limit now and opens or closes the warning. Repeating it changes nothing.</summary>
    Task AvaliarAsync(OrganizationContext organization, ChaveDoSaldo chave, CancellationToken cancellationToken);

    /// <summary>Not silenced, of active items under stock control, oldest first.</summary>
    Task<IReadOnlyList<Aviso>> AvisosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>The same warnings of every unit of the organization, one per (unit, item) and each with its unit (the consolidated live panel, F4-0237), oldest first.</summary>
    Task<IReadOnlyList<AvisoDaUnidade>> AvisosDaOrganizacaoAsync(Guid organizationId, CancellationToken cancellationToken);
}

public enum ResultadoDoAlerta
{
    Ok,

    NaoEncontrado,

    Invalido,

    VersaoDesatualizada,
}

/// <summary>The warnings of the session's unit. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeAlertas(IUnitOfWork unitOfWork, IInsumoStore insumos, IAlertaStore alertas, ISettings settings, IAuditLog audit, IClock clock)
{
    public Task<IReadOnlyList<Aviso>> AvisosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => alertas.AvisosAsync(request.Organization.OrganizationId, request.Organization.UnitId, ct), cancellationToken);
    }

    public Task<RegraDoInsumo?> RegraAsync(IRequestContext request, Guid insumoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<RegraDoInsumo?>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await insumos.AcharAsync(org, insumoId, ct) is null)
                {
                    return null;
                }

                var chave = new ChaveDoSaldo(request.Organization.UnitId, insumoId);
                var geral = await settings.ResolveAsync(AlertaSettings.PercentualGeral, org, request.Organization.UnitId, clock.UtcNow, ct);
                return new RegraDoInsumo(await alertas.HistoricoAsync(org, chave, ct), await alertas.SilenciadoAsync(org, chave, ct), (int)geral.AsInteger());
            },
            cancellationToken);
    }

    public Task<ResultadoDoAlerta> DefinirAsync(IRequestContext request, Guid insumoId, NovaRegraDeAlerta nova, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(nova);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await insumos.AcharAsync(org, insumoId, ct) is not { } insumo)
                {
                    return ResultadoDoAlerta.NaoEncontrado;
                }

                var mapa = CatalogoDeInsumos.Mapa(insumo);

                // A percentage is not a quantity: only the fixed value and the ideal stock are converted.
                decimal? NaBase(decimal? q) => q is null or 0 ? q : Conversoes.Valida(q.Value) ? mapa.NaBase(q.Value, nova.Medida) : -1;
                var regra = new RegraDeAlerta(nova.Tipo ?? string.Empty, nova.Tipo == RegrasDeAlerta.Fixo ? NaBase(nova.Valor) : nova.Valor, NaBase(nova.Ideal));
                if (!RegrasDeAlerta.Valida(regra) || (regra.Valor is { } v && decimal.Round(v, 6) != v))
                {
                    return ResultadoDoAlerta.Invalido;
                }

                var chave = new ChaveDoSaldo(request.Organization.UnitId, insumoId);
                var historico = await alertas.HistoricoAsync(org, chave, ct);
                var atual = historico.Count == 0 ? 0 : historico[0].Versao;
                if (nova.Versao != atual || !await alertas.GravarRegraAsync(org, chave, new VersaoDaRegra(atual + 1, regra, request.UserId, clock.UtcNow), ct))
                {
                    return ResultadoDoAlerta.VersaoDesatualizada;
                }

                await alertas.AvaliarAsync(request.Organization, chave, ct);
                await RegistrarAsync(request, AlertaAuditActions.Regra, insumoId, historico.Count == 0 ? null : Retrato(historico[0].Regra), Retrato(regra), ct);
                return ResultadoDoAlerta.Ok;
            },
            cancellationToken);
    }

    public Task<ResultadoDoAlerta> SilenciarAsync(IRequestContext request, Guid insumoId, bool silenciado, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await insumos.AcharAsync(org, insumoId, ct) is null)
                {
                    return ResultadoDoAlerta.NaoEncontrado;
                }

                var chave = new ChaveDoSaldo(request.Organization.UnitId, insumoId);
                var antes = await alertas.SilenciadoAsync(org, chave, ct);
                await alertas.SilenciarAsync(org, chave, silenciado, ct);
                await RegistrarAsync(request, AlertaAuditActions.Silenciar, insumoId, new JsonObject { ["silenciado"] = antes }, new JsonObject { ["silenciado"] = silenciado }, ct);
                return ResultadoDoAlerta.Ok;
            },
            cancellationToken);
    }

    private static JsonObject Retrato(RegraDeAlerta regra) => new() { ["tipo"] = regra.Tipo, ["valor"] = regra.Valor, ["ideal"] = regra.Ideal };

    private Task RegistrarAsync(IRequestContext request, string acao, Guid insumoId, JsonObject? antes, JsonObject depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "insumo", ObjectId = insumoId.ToString("D"), Before = antes, After = depois }, ct);
}
