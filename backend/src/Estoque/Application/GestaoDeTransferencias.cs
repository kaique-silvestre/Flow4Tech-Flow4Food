using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

public sealed record UnidadeDaTransferencia(Guid Id, string Nome);

/// <summary>Port: the units of the organization the caller may move stock from and to, the session's one included.</summary>
public interface IUnidadesDeTransferencia
{
    Task<IReadOnlyList<UnidadeDaTransferencia>> ListarAsync(IRequestContext request, CancellationToken cancellationToken);
}

/// <summary>A transfer as typed: the quantity in <paramref name="Medida"/> (blank = base unit; kg, L or the name of one of the item's packages). It always leaves from the session's unit.</summary>
public sealed record PedidoDeTransferencia(Guid UnidadeDestinoId, decimal Quantidade, string? Medida, string? Observacao, Guid Chave);

public enum ResultadoDaTransferencia
{
    /// <summary>Written now, or already written under this key.</summary>
    Ok,

    NaoEncontrado,

    Invalido,

    InsumoInativo,

    SemControle,

    SaldoInsuficiente,

    ChaveReutilizada,

    /// <summary>The destination is not a unit the caller may transfer to.</summary>
    Negado,
}

/// <summary>
/// Moves stock between units (story 42). Who may call is the route's job; whether the DESTINATION is open to the caller is checked here. The exit, the entry (carrying the value that left) and the audit record
/// are ONE unit of work. A transfer is undone by transferring back.
/// </summary>
public sealed class GestaoDeTransferencias(
    IUnitOfWork unitOfWork,
    IInsumoStore insumos,
    LivroDeEstoque livro,
    IUnidadesDeTransferencia unidades,
    IAuditLog audit,
    ISettings settings,
    IClock clock)
{
    public const int MaximoDaObservacao = 120;

    public async Task<IReadOnlyList<UnidadeDaTransferencia>> DestinosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return [.. (await unidades.ListarAsync(request, cancellationToken)).Where(u => u.Id != request.Organization.UnitId)];
    }

    public async Task<ResultadoDaTransferencia> TransferirAsync(IRequestContext request, Guid insumoId, PedidoDeTransferencia pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        var origem = request.Organization.UnitId;
        var observacao = pedido.Observacao?.Trim() ?? "";
        if (pedido.Chave == Guid.Empty || pedido.UnidadeDestinoId == origem || observacao.Length > MaximoDaObservacao || !Conversoes.Valida(pedido.Quantidade))
        {
            return ResultadoDaTransferencia.Invalido;
        }

        var permitidas = await unidades.ListarAsync(request, cancellationToken);
        var de = permitidas.FirstOrDefault(u => u.Id == origem);
        var para = permitidas.FirstOrDefault(u => u.Id == pedido.UnidadeDestinoId);
        if (de is null || para is null)
        {
            await audit.RecordDetachedAsync(
                request,
                new AuditEntry { Action = PlatformAuditActions.AcessoNegar, Result = AuditResult.Negado, ObjectType = "unidade", ObjectId = pedido.UnidadeDestinoId.ToString("D"), After = new JsonObject { ["permissao"] = EstoquePermissions.Transferir } },
                cancellationToken);
            return ResultadoDaTransferencia.Negado;
        }

        try
        {
            return await unitOfWork.ExecuteAsync(request, ct => GravarAsync(request, insumoId, pedido, Razao("para", para, observacao), Razao("de", de, observacao), ct), cancellationToken);
        }
        catch (MovimentoRecusadoException ex) when (ex.Recusa == RecusaDoMovimento.ChaveReutilizada)
        {
            return ResultadoDaTransferencia.ChaveReutilizada;
        }
    }

    /// <summary>The other unit's name is cut so the reason always fits the movement.</summary>
    private static string Razao(string sentido, UnidadeDaTransferencia unidade, string observacao)
    {
        var nome = unidade.Nome.Length > 50 ? unidade.Nome[..50] : unidade.Nome;
        return observacao.Length == 0 ? $"Transferência {sentido} {nome}" : $"Transferência {sentido} {nome}: {observacao}";
    }

    private async Task<ResultadoDaTransferencia> GravarAsync(IRequestContext request, Guid insumoId, PedidoDeTransferencia pedido, string razaoDaSaida, string razaoDaEntrada, CancellationToken ct)
    {
        var org = request.Organization;
        if (await insumos.AcharAsync(org.OrganizationId, insumoId, ct) is not { } insumo)
        {
            return ResultadoDaTransferencia.NaoEncontrado;
        }

        if (CatalogoDeInsumos.Mapa(insumo).NaBase(pedido.Quantidade, pedido.Medida) is not { } naBase)
        {
            return ResultadoDaTransferencia.Invalido;
        }

        var aqui = new ChaveDoSaldo(org.UnitId, insumoId);
        var la = new ChaveDoSaldo(pedido.UnidadeDestinoId, insumoId);
        var saldos = await livro.TravarAsync(request, [aqui, la], ct);
        var chaveDaSaida = $"transferencia:{pedido.Chave:N}:saida";
        var chaveDaEntrada = $"transferencia:{pedido.Chave:N}:entrada";

        // A repeat answers as the first time did, whatever changed since.
        if (await livro.PorChaveAsync(request, chaveDaSaida, ct) is { } gravada)
        {
            var entrou = await livro.PorChaveAsync(request, chaveDaEntrada, ct);
            return gravada.UnidadeId == org.UnitId && gravada.InsumoId == insumoId && gravada.Quantidade == -naBase && gravada.Motivo == razaoDaSaida && entrou?.UnidadeId == pedido.UnidadeDestinoId
                ? ResultadoDaTransferencia.Ok
                : ResultadoDaTransferencia.ChaveReutilizada;
        }

        if (!insumo.Ativo)
        {
            return ResultadoDaTransferencia.InsumoInativo;
        }

        if (!insumo.ControlaEstoque)
        {
            return ResultadoDaTransferencia.SemControle;
        }

        if (saldos[aqui].Disponivel < naBase && (await settings.ResolveAsync(ReservaSettings.BloquearSemEstoque, org.OrganizationId, org.UnitId, clock.UtcNow, ct)).AsBoolean())
        {
            return ResultadoDaTransferencia.SaldoInsuficiente;
        }

        var transferencia = new OrigemDoMovimento("transferencia", EntityId.New().Value);
        var saida = (await livro.LancarAsync(request, [new LancamentoDeSaida(org.UnitId, insumoId, chaveDaSaida, razaoDaSaida, TiposDeMovimento.TransferenciaSaida, naBase) { Origem = transferencia }], ct))[0].Movimento;

        // What left is what arrives: the value is never recomputed at the destination.
        var valor = -saida.ValorCentavos;
        await livro.LancarAsync(request, [new LancamentoDeEntrada(pedido.UnidadeDestinoId, insumoId, chaveDaEntrada, razaoDaEntrada, TiposDeMovimento.TransferenciaEntrada, naBase, valor) { Origem = transferencia }], ct);

        await audit.RecordAsync(
            request,
            new AuditEntry
            {
                Action = EstoqueAuditActions.Transferir,
                ObjectType = "transferencia-de-estoque",
                ObjectId = transferencia.Id.ToString("D"),
                After = new JsonObject
                {
                    ["insumoId"] = insumoId.ToString("D"),
                    ["unidadeOrigemId"] = org.UnitId.ToString("D"),
                    ["unidadeDestinoId"] = pedido.UnidadeDestinoId.ToString("D"),
                    ["quantidade"] = naBase,
                    ["valorCentavos"] = valor,
                    ["motivo"] = razaoDaSaida,
                },
            },
            ct);
        return ResultadoDaTransferencia.Ok;
    }
}
