using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Events;

namespace Flow4Tech.Compras.Application;

/// <summary>The kinds and states written so far. A later ticket adds its own constants; never rename one.</summary>
public static class Compra
{
    public const string AVista = "vista";

    public const string Recebida = "recebida";

    /// <summary>The <c>OrigemDoMovimento.Tipo</c> of a movement born of a purchase.</summary>
    public const string Origem = "compra";

    public const int MaximoDeItens = 100;

    /// <summary>The idempotency key of the stock entry of one line (1-based).</summary>
    public static string ChaveDoMovimento(Guid compraId, int linha) => $"compra:{compraId:N}:{linha}";
}

/// <summary>A line as typed: the quantity in <paramref name="Medida"/> and what the whole line cost.</summary>
public sealed record LinhaPedida(Guid InsumoId, decimal Quantidade, string? Medida, long ValorTotalCentavos);

public sealed record PedidoDeCompra(Guid FornecedorId, IReadOnlyList<LinhaPedida>? Itens, Guid Chave);

/// <summary>A stored line. <paramref name="MovimentoId"/> is null for an item without stock control.</summary>
public sealed record LinhaDaCompra(int Linha, Guid InsumoId, decimal Quantidade, string? Medida, decimal QuantidadeNaBase, long ValorTotalCentavos, Guid? MovimentoId);

public sealed record CompraRegistrada(
    Guid Id,
    long Numero,
    Guid UnidadeId,
    Guid FornecedorId,
    string Tipo,
    string Situacao,
    Guid Chave,
    Guid UsuarioId,
    DateTimeOffset CriadaEm,
    IReadOnlyList<LinhaDaCompra> Itens)
{
    public long TotalCentavos => Itens.Sum(i => i.ValorTotalCentavos);
}

/// <summary>Port: the purchases of the current organization. Runs inside a unit of work.</summary>
public interface ICompraStore
{
    /// <summary>The next number of the organization; concurrent purchases wait for each other.</summary>
    Task<long> ProximoNumeroAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<CompraRegistrada?> PorChaveAsync(Guid organizationId, Guid chave, CancellationToken cancellationToken);

    /// <summary>A key taken meanwhile throws <see cref="RegistroRepetidoException"/>.</summary>
    Task InserirAsync(Guid organizationId, CompraRegistrada compra, CancellationToken cancellationToken);

    /// <summary>The purchases of one unit, newest first, those before <paramref name="antesDoNumero"/> when given.</summary>
    Task<IReadOnlyList<CompraRegistrada>> ListarAsync(Guid organizationId, Guid unitId, long? antesDoNumero, int limite, CancellationToken cancellationToken);
}

/// <summary>Port: purchase events through the outbox, on the unit of work in progress.</summary>
public interface IEventosDeCompras
{
    Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken);
}

/// <summary>The goods of a purchase came in. The finance module will consume it.</summary>
public sealed record CompraRecebida(Guid EventId, Guid CompraId, Guid UnidadeId, Guid FornecedorId, string Tipo, long TotalCentavos) : IDomainEvent
{
    public const string Type = "compra.recebida";

    public string EventType => Type;
}

public enum ResultadoDaCompra
{
    Ok,

    /// <summary>The same key again: the first purchase, nothing written.</summary>
    Repetida,

    /// <summary>Unknown supplier, or one of another organization.</summary>
    NaoEncontrado,

    Invalido,

    /// <summary>May create but not receive.</summary>
    Negado,

    FornecedorInativo,

    InsumoInativo,

    ChaveReutilizada,
}

/// <summary>A purchase with the names the screen needs. Without <paramref name="VePrecos"/> no value may leave the server.</summary>
public sealed record ComprasComNomes(
    IReadOnlyList<CompraRegistrada> Itens,
    IReadOnlyDictionary<Guid, string> Fornecedores,
    IReadOnlyDictionary<Guid, InsumoDoCatalogo> Insumos,
    bool VePrecos,
    long? Proxima = null);

public sealed record RespostaDaCompra(ResultadoDaCompra Resultado, ComprasComNomes? Compra = null);

/// <summary>
/// Purchases of the session's unit. An immediate purchase is received as it is registered: the purchase, its stock entries, its audit record and its event are ONE unit of work.
/// </summary>
public sealed class GestaoDeCompras(
    IUnitOfWork unitOfWork,
    ICompraStore store,
    IFornecedorStore fornecedores,
    CatalogoDeInsumos insumos,
    LivroDeEstoque livro,
    IEventosDeCompras eventos,
    IAuditLog audit,
    IPermissaoDeCompras permissoes,
    IClock clock)
{
    public const int PorPagina = 50;

    public Task<ComprasComNomes> ListarAsync(IRequestContext request, long? antes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var linhas = await store.ListarAsync(request.Organization.OrganizationId, request.Organization.UnitId, antes, PorPagina + 1, ct);
                var pagina = linhas.Take(PorPagina).ToList();
                return await ComNomesAsync(request, pagina, linhas.Count > PorPagina ? pagina[^1].Numero : null, ct);
            },
            cancellationToken);
    }

    public async Task<RespostaDaCompra> RegistrarAVistaAsync(IRequestContext request, PedidoDeCompra pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Chave == Guid.Empty
            || pedido.Itens is not { Count: > 0 and <= Compra.MaximoDeItens }
            || pedido.Itens.Any(i => i is null || i.ValorTotalCentavos is < 0 or > LivroDeEstoque.MaximoDeCentavos))
        {
            return new RespostaDaCompra(ResultadoDaCompra.Invalido);
        }

        try
        {
            return await unitOfWork.ExecuteAsync(request, ct => GravarAsync(request, pedido, ct), cancellationToken);
        }
        catch (RegistroRepetidoException)
        {
            // The same key was committed while this one ran: answer as a repeat.
            return await unitOfWork.ExecuteAsync(request, ct => GravarAsync(request, pedido, ct), cancellationToken);
        }
    }

    private async Task<RespostaDaCompra> GravarAsync(IRequestContext request, PedidoDeCompra pedido, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        if (!await permissoes.PodeAsync(request, ComprasPermissions.Receber, ct))
        {
            return new RespostaDaCompra(ResultadoDaCompra.Negado);
        }

        if (await store.PorChaveAsync(org, pedido.Chave, ct) is { } gravada)
        {
            return Mesma(gravada, request, pedido)
                ? new RespostaDaCompra(ResultadoDaCompra.Repetida, await ComNomesAsync(request, [gravada], null, ct))
                : new RespostaDaCompra(ResultadoDaCompra.ChaveReutilizada);
        }

        if (await fornecedores.AcharAsync(org, pedido.FornecedorId, ct) is not { } fornecedor)
        {
            return new RespostaDaCompra(ResultadoDaCompra.NaoEncontrado);
        }

        if (!fornecedor.Ativo)
        {
            return new RespostaDaCompra(ResultadoDaCompra.FornecedorInativo);
        }

        var catalogo = await insumos.TodosAsync(request, ct);
        var id = EntityId.New().Value;
        var itens = new List<LinhaDaCompra>(pedido.Itens!.Count);
        var entradas = new List<int>();
        foreach (var linha in pedido.Itens)
        {
            if (!catalogo.TryGetValue(linha.InsumoId, out var insumo) || insumo.NaBase(linha.Quantidade, linha.Medida) is not { } naBase)
            {
                return new RespostaDaCompra(ResultadoDaCompra.Invalido);
            }

            if (!insumo.Ativo)
            {
                return new RespostaDaCompra(ResultadoDaCompra.InsumoInativo);
            }

            var posicao = itens.Count + 1;
            itens.Add(new LinhaDaCompra(posicao, linha.InsumoId, linha.Quantidade, Medida(linha.Medida), naBase, linha.ValorTotalCentavos, null));
            if (insumo.ControlaEstoque)
            {
                entradas.Add(posicao - 1);
            }
        }

        // The number is taken last, after every refusal, so none is lost; it also makes purchases of one organization wait for each other, so the key is looked at again.
        var numero = await store.ProximoNumeroAsync(org, ct);
        if (await store.PorChaveAsync(org, pedido.Chave, ct) is not null)
        {
            throw new RegistroRepetidoException("Purchase key taken meanwhile.");
        }

        // One call for all lines: the book locks the balances in its stable order.
        var motivo = $"Compra #{numero}, {fornecedor.Nome}";
        var feitos = await livro.LancarAsync(
            request,
            [.. entradas.Select(i => itens[i]).Select(l => new LancamentoDeEntrada(request.Organization.UnitId, l.InsumoId, Compra.ChaveDoMovimento(id, l.Linha), motivo, TiposDeMovimento.EntradaCompra, l.QuantidadeNaBase, l.ValorTotalCentavos)
            {
                Origem = new OrigemDoMovimento(Compra.Origem, id),
            })],
            ct);
        for (var i = 0; i < feitos.Count; i++)
        {
            itens[entradas[i]] = itens[entradas[i]] with { MovimentoId = feitos[i].Movimento.Id };
        }

        var compra = new CompraRegistrada(id, numero, request.Organization.UnitId, fornecedor.Id, Compra.AVista, Compra.Recebida, pedido.Chave, request.UserId, clock.UtcNow, itens);
        await store.InserirAsync(org, compra, ct);
        await audit.RecordAsync(request, new AuditEntry { Action = ComprasAuditActions.Registrar, ObjectType = "compra", ObjectId = id.ToString("D"), After = Retrato(compra) }, ct);
        await eventos.PublicarAsync(request.Organization, new CompraRecebida(EntityId.New().Value, id, compra.UnidadeId, fornecedor.Id, compra.Tipo, compra.TotalCentavos), ct);
        return new RespostaDaCompra(ResultadoDaCompra.Ok, await ComNomesAsync(request, [compra], null, ct));
    }

    /// <summary>Is this the same request as the purchase stored under its key?</summary>
    private static bool Mesma(CompraRegistrada gravada, IRequestContext request, PedidoDeCompra pedido) =>
        gravada.UnidadeId == request.Organization.UnitId
        && gravada.FornecedorId == pedido.FornecedorId
        && gravada.Itens.Select(i => new LinhaPedida(i.InsumoId, i.Quantidade, i.Medida, i.ValorTotalCentavos))
            .SequenceEqual(pedido.Itens!.Select(i => i with { Medida = Medida(i.Medida) }));

    private static string? Medida(string? medida) => string.IsNullOrWhiteSpace(medida) ? null : medida.Trim();

    private async Task<ComprasComNomes> ComNomesAsync(IRequestContext request, IReadOnlyList<CompraRegistrada> compras, long? proxima, CancellationToken ct)
    {
        var nomes = (await fornecedores.ListarAsync(request.Organization.OrganizationId, ct)).ToDictionary(f => f.Id, f => f.Nome);
        return new ComprasComNomes(compras, nomes, await insumos.TodosAsync(request, ct), await permissoes.PodeAsync(request, ComprasPermissions.VerPrecos, ct), proxima);
    }

    private static JsonObject Retrato(CompraRegistrada compra) => new()
    {
        ["numero"] = compra.Numero,
        ["fornecedorId"] = compra.FornecedorId.ToString("D"),
        ["tipo"] = compra.Tipo,
        ["totalCentavos"] = compra.TotalCentavos,
        ["itens"] = new JsonArray([.. compra.Itens.Select(i => (JsonNode)new JsonObject
        {
            ["insumoId"] = i.InsumoId.ToString("D"),
            ["quantidade"] = i.QuantidadeNaBase,
            ["valorCentavos"] = i.ValorTotalCentavos,
        })]),
    };
}
