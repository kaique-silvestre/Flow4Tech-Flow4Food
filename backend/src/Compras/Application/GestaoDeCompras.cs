using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Events;

namespace Flow4Tech.Compras.Application;

/// <summary>The kinds and states written so far. A later ticket adds its own constants; never rename one.</summary>
public static class Compra
{
    public const string AVista = "vista";

    public const string Agendada = "agendada";

    public const string APrazo = "prazo";

    /// <summary>An order to the supplier still being written: not expected, not received and not matched with a note.</summary>
    public const string Rascunho = "rascunho";

    /// <summary>Scheduled, nothing came in yet.</summary>
    public const string Aguardando = "aguardando";

    public const string Parcial = "parcial";

    public const string Recebida = "recebida";

    public const string Cancelada = "cancelada";

    public const string Estornada = "estornada";

    /// <summary>The <c>OrigemDoMovimento.Tipo</c> of a movement born of a purchase.</summary>
    public const string Origem = "compra";

    public const int MaximoDeItens = 100;

    /// <summary>Of the note to the supplier.</summary>
    public const int MaximoDaObservacao = 500;

    /// <summary>The idempotency key of the stock entry of one line (1-based).</summary>
    public static string ChaveDoMovimento(Guid compraId, int linha) => $"compra:{compraId:N}:{linha}";

    /// <summary>The key of the entry of one line of one later receipt, named by the receipt's own key.</summary>
    public static string ChaveDoRecebimento(Guid compraId, Guid chave, int linha) => $"compra:{compraId:N}:{chave:N}:{linha}";

    /// <summary>A movement is reversed at most once, so it names the key.</summary>
    public static string ChaveDoEstorno(Guid movimentoId) => $"compra-estorno:{movimentoId:N}";
}

/// <summary>The states of an order to the supplier (F4-0368, ADR-042). Null in a purchase: it is not an order.</summary>
public static class EstadoDoPedido
{
    public const string Rascunho = "rascunho";

    public const string Enviado = "enviado";

    public const string Confirmado = "confirmado";
}

/// <summary>A line as typed: the quantity in <paramref name="Medida"/> and what the whole line cost. Null only in an order: worked out from the last price.</summary>
public sealed record LinhaPedida(Guid InsumoId, decimal Quantidade, string? Medida, long? ValorTotalCentavos);

/// <summary><paramref name="PrevistoPara"/> only for a scheduled purchase (required); <paramref name="VenceEm"/> required on credit, optional when scheduled.</summary>
public sealed record PedidoDeCompra(Guid FornecedorId, IReadOnlyList<LinhaPedida>? Itens, Guid Chave, string Tipo = Compra.AVista, DateTimeOffset? PrevistoPara = null, DateOnly? VenceEm = null)
{
    /// <summary>An order to the supplier, born as a draft (always scheduled; the date may come later).</summary>
    public bool Rascunho { get; init; }

    /// <summary>What the supplier reads in the order.</summary>
    public string? Observacao { get; init; }
}

/// <summary>What came of one line, in the measure the line was bought in. <paramref name="ValorTotalCentavos"/> null: the ordered price of that quantity.</summary>
public sealed record LinhaRecebida(int Linha, decimal Quantidade, long? ValorTotalCentavos = null);

/// <summary><paramref name="Encerrar"/>: nothing else will come. <paramref name="Versao"/>: the contents the lines were read from; null: not checked.</summary>
public sealed record PedidoDeRecebimento(Guid Chave, IReadOnlyList<LinhaRecebida>? Itens, string? Observacao = null, bool Encerrar = false, int? Versao = null);

/// <summary>A stored line. <paramref name="MovimentoId"/> is null for an item without stock control.</summary>
public sealed record LinhaDaCompra(int Linha, Guid InsumoId, decimal Quantidade, string? Medida, decimal QuantidadeNaBase, long ValorTotalCentavos, Guid? MovimentoId)
{
    /// <summary>What really came in so far, in the base unit.</summary>
    public decimal QuantidadeRecebida { get; init; }

    public long ValorRecebidoCentavos { get; init; }
}

public sealed record ItemRecebido(int Linha, decimal QuantidadeNaBase, long ValorCentavos, Guid? MovimentoId);

public sealed record Recebimento(Guid Id, Guid Chave, Guid UsuarioId, DateTimeOffset Quando, string? Observacao, bool Encerrou, IReadOnlyList<ItemRecebido> Itens);

/// <summary>Who cancelled or reversed, when and why.</summary>
public sealed record FimDaCompra(string Motivo, Guid UsuarioId, DateTimeOffset Quando);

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
    public DateTimeOffset? PrevistoPara { get; init; }

    public DateOnly? VenceEm { get; init; }

    /// <summary>Last time goods came in; null: never.</summary>
    public DateTimeOffset? RecebidaEm { get; init; }

    public FimDaCompra? Fim { get; init; }

    /// <summary>One of <see cref="EstadoDoPedido"/>; null: not an order to the supplier.</summary>
    public string? Pedido { get; init; }

    /// <summary>Of the contents (lines, dates and note to the supplier).</summary>
    public int Versao { get; init; } = 1;

    /// <summary>Last time it was marked as sent; in a draft, the supplier still holds that version.</summary>
    public DateTimeOffset? EnviadoEm { get; init; }

    /// <summary>What the supplier reads in the order.</summary>
    public string? Observacao { get; init; }

    /// <summary>The order went out without a price for this line, so whoever receives it says what was charged.</summary>
    public bool SemPreco(LinhaDaCompra linha)
    {
        ArgumentNullException.ThrowIfNull(linha);
        return Pedido is not null && linha.ValorTotalCentavos == 0;
    }

    /// <summary>The later receipts, oldest first. A purchase received as registered has none.</summary>
    public IReadOnlyList<Recebimento> Recebimentos { get; init; } = [];

    /// <summary>What was ordered.</summary>
    public long TotalCentavos => Itens.Sum(i => i.ValorTotalCentavos);

    public long RecebidoCentavos => Itens.Sum(i => i.ValorRecebidoCentavos);

    /// <summary>The stock entries this purchase wrote.</summary>
    public IEnumerable<(int Linha, Guid MovimentoId)> Movimentos =>
        Itens.Where(i => i.MovimentoId is not null).Select(i => (i.Linha, i.MovimentoId!.Value))
            .Concat(Recebimentos.SelectMany(r => r.Itens).Where(i => i.MovimentoId is not null).Select(i => (i.Linha, i.MovimentoId!.Value)));
}

/// <summary>Port: the purchases of the current organization. Runs inside a unit of work.</summary>
public interface ICompraStore
{
    /// <summary>The next number of the organization; concurrent purchases wait for each other.</summary>
    Task<long> ProximoNumeroAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<CompraRegistrada?> PorChaveAsync(Guid organizationId, Guid chave, CancellationToken cancellationToken);

    /// <summary>A key taken meanwhile throws <see cref="RegistroRepetidoException"/>.</summary>
    Task InserirAsync(Guid organizationId, CompraRegistrada compra, CancellationToken cancellationToken);

    /// <summary>The purchases of one unit, newest first, those before <paramref name="antesDoNumero"/> and of <paramref name="fornecedorId"/> when given.</summary>
    Task<IReadOnlyList<CompraRegistrada>> ListarAsync(Guid organizationId, Guid unitId, long? antesDoNumero, Guid? fornecedorId, int limite, CancellationToken cancellationToken);

    /// <summary>The purchases of one unit still waiting for goods (nothing came in, or only part), how many there are and the first <paramref name="limite"/> by expected date; the count is not capped by the list.</summary>
    Task<(int Total, IReadOnlyList<CompraRegistrada> Primeiras)> AReceberAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);

    /// <summary>The scheduled purchases of one unit still waiting (aguardando or parcial) whose expected instant falls in [<paramref name="de"/>, <paramref name="ate"/>), oldest first.</summary>
    Task<IReadOnlyList<CompraRegistrada>> AgendadasAsync(Guid organizationId, Guid unitId, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken);

    /// <summary>One purchase, locked until the unit of work ends: receipt, cancel and reversal wait for each other.</summary>
    Task<CompraRegistrada?> TravarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Writes the state of an order, its version, dates, note and lines (replaced only while it is a draft).</summary>
    Task AtualizarPedidoAsync(Guid organizationId, CompraRegistrada compra, bool trocaItens, CancellationToken cancellationToken);

    /// <summary>The last price above zero paid for each item at one unit, the one of <paramref name="fornecedorId"/> first; reversed purchases left out. An item never paid is not there.</summary>
    Task<IReadOnlyDictionary<Guid, PrecoDeReferencia>> UltimosPrecosAsync(Guid organizationId, Guid unitId, Guid fornecedorId, IReadOnlyCollection<Guid> insumoIds, CancellationToken cancellationToken);

    /// <summary>The purchase a receipt key was used on.</summary>
    Task<Guid?> CompraDoRecebimentoAsync(Guid organizationId, Guid chave, CancellationToken cancellationToken);

    /// <summary>Writes the state, the received totals and, when given, the new receipt. A key taken meanwhile throws <see cref="RegistroRepetidoException"/>.</summary>
    Task AtualizarAsync(Guid organizationId, CompraRegistrada compra, Recebimento? novo, CancellationToken cancellationToken);

    /// <summary>The lines that came in (reversed purchases left out) of one unit, newest first, by item and/or supplier.</summary>
    Task<IReadOnlyList<PrecoPago>> PrecosAsync(Guid organizationId, Guid unitId, Guid? insumoId, Guid? fornecedorId, int limite, CancellationToken cancellationToken);

    /// <summary>What is still to arrive of these items in the open purchases (aguardando or parcial) and the draft orders of one unit, one per item and purchase, the first expected first.</summary>
    Task<IReadOnlyList<ItemAChegar>> AChegarAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumoIds, CancellationToken cancellationToken);

    /// <summary>The measure each item was last bought in at one unit (null: the base unit), cancelled and reversed purchases left out. An item never bought is not there.</summary>
    Task<IReadOnlyDictionary<Guid, string?>> UltimasMedidasAsync(Guid organizationId, Guid unitId, IReadOnlyCollection<Guid> insumoIds, CancellationToken cancellationToken);

    /// <summary>What each purchase of the unit paid for each item that came in (reversed purchases left out), one row per purchase and item, in no order; narrowed by item, by supplier and to those received since <paramref name="desde"/>.</summary>
    Task<IReadOnlyList<PrecoDaCompra>> PrecosPorCompraAsync(Guid organizationId, Guid unitId, Guid? insumoId, Guid? fornecedorId, DateTimeOffset? desde, CancellationToken cancellationToken);
}

/// <summary>What was paid for a quantity in the base unit: the price of an order line nobody priced.</summary>
public sealed record PrecoDeReferencia(long ValorCentavos, decimal QuantidadeNaBase);

/// <summary>A scheduled delivery as other modules read it (no prices): the purchase, who delivers and when it is expected.</summary>
public sealed record EntregaAgendada(Guid CompraId, long Numero, string Fornecedor, DateTimeOffset PrevistoPara, string Situacao);

/// <summary>Port: purchase events through the outbox, on the unit of work in progress.</summary>
public interface IEventosDeCompras
{
    Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken);
}

/// <summary>One line of one purchase as it came in.</summary>
public sealed record PrecoPago(long Numero, Guid FornecedorId, Guid InsumoId, DateTimeOffset Quando, decimal QuantidadeNaBase, long ValorCentavos);

/// <summary>Goods of a purchase came in: one per receipt, with the value of that receipt. Finance turns it into a bill to pay (<paramref name="Numero"/> is the number the person sees).</summary>
public sealed record CompraRecebida(Guid EventId, Guid CompraId, Guid UnidadeId, Guid FornecedorId, string Tipo, long TotalCentavos, DateOnly? VenceEm = null, long Numero = 0) : IDomainEvent
{
    public const string Type = "compra.recebida";

    public string EventType => Type;
}

/// <summary>A received purchase was undone; <paramref name="TotalCentavos"/> is everything that had come in.</summary>
public sealed record CompraEstornada(Guid EventId, Guid CompraId, Guid UnidadeId, Guid FornecedorId, string Tipo, long TotalCentavos) : IDomainEvent
{
    public const string Type = "compra.estornada";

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

    /// <summary>The state of the purchase does not accept the action.</summary>
    SituacaoNaoPermite,

    /// <summary>Goods came in: it is reversed, not cancelled.</summary>
    JaRecebida,

    /// <summary>Somebody changed the order meanwhile.</summary>
    VersaoDesatualizada,

    /// <summary>The order has no price for a line that arrived, and nobody said what was charged.</summary>
    ValorNaoInformado,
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
/// Purchases of the session's unit. Immediate and on-credit purchases are received as registered; a scheduled one waits. Each action, its stock movements, its audit record and its event are ONE unit of work.
/// </summary>
public sealed partial class GestaoDeCompras(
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

    public Task<ComprasComNomes> ListarAsync(IRequestContext request, long? antes, Guid? fornecedorId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var linhas = await store.ListarAsync(request.Organization.OrganizationId, request.Organization.UnitId, antes, fornecedorId, PorPagina + 1, ct);
                var pagina = linhas.Take(PorPagina).ToList();
                return await ComNomesAsync(request, pagina, linhas.Count > PorPagina ? pagina[^1].Numero : null, ct);
            },
            cancellationToken);
    }

    /// <summary>Public read contract (the calendar layer): the session unit's scheduled purchases still waiting, expected in [<paramref name="de"/>, <paramref name="ate"/>). The caller decides who may see it.</summary>
    public Task<IReadOnlyList<EntregaAgendada>> EntregasAgendadasAsync(IRequestContext request, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<EntregaAgendada>>(
            request,
            async ct =>
            {
                var org = request.Organization;
                var compras = await store.AgendadasAsync(org.OrganizationId, org.UnitId, de, ate, ct);
                var nomes = (await fornecedores.ListarAsync(org.OrganizationId, ct)).ToDictionary(f => f.Id, f => f.Nome);
                return [.. compras.Select(c => new EntregaAgendada(c.Id, c.Numero, nomes.GetValueOrDefault(c.FornecedorId, string.Empty), c.PrevistoPara!.Value, c.Situacao))];
            },
            cancellationToken);
    }

    /// <summary>One purchase of the session's unit, locked until the unit of work ends; null: unknown or of another unit.</summary>
    public Task<ComprasComNomes?> AcharAsync(IRequestContext request, Guid compraId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await DaUnidadeAsync(request, compraId, ct) is { } compra ? await ComNomesAsync(request, [compra], null, ct) : null,
            cancellationToken);
    }

    public async Task<RespostaDaCompra> RegistrarAsync(IRequestContext request, PedidoDeCompra pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Chave == Guid.Empty
            || pedido.Itens is not { Count: > 0 and <= Compra.MaximoDeItens }
            || pedido.Itens.Any(i => i is null || i.ValorTotalCentavos is < 0 or > LivroDeEstoque.MaximoDeCentavos || (i.ValorTotalCentavos is null && !pedido.Rascunho))
            || !DatasValidas(pedido)
            || !RegrasDeFornecedor.Opcional(pedido.Observacao, Compra.MaximoDaObservacao, out var observacao))
        {
            return new RespostaDaCompra(ResultadoDaCompra.Invalido);
        }

        // The database keeps microseconds: drop what would make a repeat look different.
        pedido = pedido with { PrevistoPara = EmSegundos(pedido.PrevistoPara), Observacao = observacao };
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
        var recebe = pedido.Tipo != Compra.Agendada;
        if (recebe && !await permissoes.PodeAsync(request, ComprasPermissions.Receber, ct))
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
        var (recusa, itens) = await LinhasAsync(request, fornecedor.Id, pedido.Itens!, catalogo, [], ct);
        if (recusa != ResultadoDaCompra.Ok)
        {
            return new RespostaDaCompra(recusa);
        }

        var entradas = Enumerable.Range(0, itens.Count).Where(i => recebe && catalogo[itens[i].InsumoId].ControlaEstoque).ToList();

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

        var agora = clock.UtcNow;
        if (recebe)
        {
            itens = [.. itens.Select(i => i with { QuantidadeRecebida = i.QuantidadeNaBase, ValorRecebidoCentavos = i.ValorTotalCentavos })];
        }

        var compra = new CompraRegistrada(id, numero, request.Organization.UnitId, fornecedor.Id, pedido.Tipo, recebe ? Compra.Recebida : pedido.Rascunho ? Compra.Rascunho : Compra.Aguardando, pedido.Chave, request.UserId, agora, itens)
        {
            Pedido = pedido.Rascunho ? EstadoDoPedido.Rascunho : null,
            PrevistoPara = pedido.PrevistoPara,
            VenceEm = pedido.VenceEm,
            Observacao = pedido.Observacao,
            RecebidaEm = recebe ? agora : null,
        };
        await store.InserirAsync(org, compra, ct);
        await audit.RecordAsync(request, new AuditEntry { Action = pedido.Rascunho ? ComprasAuditActions.PedidoCriar : ComprasAuditActions.Registrar, ObjectType = "compra", ObjectId = id.ToString("D"), After = Retrato(compra) }, ct);
        if (recebe)
        {
            await eventos.PublicarAsync(request.Organization, new CompraRecebida(EntityId.New().Value, id, compra.UnidadeId, fornecedor.Id, compra.Tipo, compra.TotalCentavos, compra.VenceEm, numero), ct);
        }

        return new RespostaDaCompra(ResultadoDaCompra.Ok, await ComNomesAsync(request, [compra], null, ct));
    }

    /// <summary>Is this the same request as the purchase stored under its key?</summary>
    private static bool Mesma(CompraRegistrada gravada, IRequestContext request, PedidoDeCompra pedido) =>
        gravada.UnidadeId == request.Organization.UnitId
        && gravada.FornecedorId == pedido.FornecedorId
        && gravada.Tipo == pedido.Tipo
        && (gravada.Pedido is not null) == pedido.Rascunho
        && gravada.PrevistoPara == pedido.PrevistoPara
        && gravada.VenceEm == pedido.VenceEm
        && gravada.Observacao == pedido.Observacao
        && gravada.Itens.Count == pedido.Itens!.Count
        && gravada.Itens.Zip(pedido.Itens, (g, p) => p with { Medida = Medida(p.Medida), ValorTotalCentavos = p.ValorTotalCentavos ?? g.ValorTotalCentavos } == new LinhaPedida(g.InsumoId, g.Quantidade, g.Medida, g.ValorTotalCentavos)).All(igual => igual);

    private static bool AnoValido(DateTimeOffset? previstoPara, DateOnly? venceEm) =>
        venceEm is not { Year: < 2000 or > 2100 } && previstoPara is not { Year: < 2000 or > 2100 };

    private static DateTimeOffset? EmSegundos(DateTimeOffset? instante) => instante is { } i ? DateTimeOffset.FromUnixTimeSeconds(i.ToUnixTimeSeconds()) : null;

    private static bool DatasValidas(PedidoDeCompra pedido) =>
        AnoValido(pedido.PrevistoPara, pedido.VenceEm)
        && pedido.Tipo switch
        {
            Compra.AVista => pedido.PrevistoPara is null && pedido.VenceEm is null,
            Compra.APrazo => pedido.PrevistoPara is null && pedido.VenceEm is not null,
            Compra.Agendada => pedido.PrevistoPara is not null || pedido.Rascunho,
            _ => false,
        };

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
        ["previstoPara"] = compra.PrevistoPara?.ToString("O", CultureInfo.InvariantCulture),
        ["venceEm"] = compra.VenceEm?.ToString("O", CultureInfo.InvariantCulture),
        ["observacao"] = compra.Observacao,
        ["totalCentavos"] = compra.TotalCentavos,
        ["itens"] = new JsonArray([.. compra.Itens.Select(i => (JsonNode)new JsonObject
        {
            ["insumoId"] = i.InsumoId.ToString("D"),
            ["quantidade"] = i.QuantidadeNaBase,
            ["valorCentavos"] = i.ValorTotalCentavos,
        })]),
    };
}
