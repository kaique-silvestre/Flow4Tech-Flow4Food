using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Comandas.Application;

/// <summary>What one line takes of one stock item, for the quantity frozen with it.</summary>
public sealed record ConsumoCongelado(Guid InsumoId, decimal Quantidade, bool ControlaEstoque);

/// <summary>
/// What a line with a recipe took and cost when it was launched, for <paramref name="Quantidade"/> units; a later quantity scales it. The cost is sensitive: it goes to a client only with
/// <c>cardapio:custo-ver</c> (no route of the comanda sends it).
/// </summary>
public sealed record FichaCongelada(Guid ItemId, int Quantidade, long CustoCentavos, bool CustoCompleto, IReadOnlyList<ConsumoCongelado> Consumos)
{
    /// <summary>The frozen cost scaled to <paramref name="quantidade"/> units, rounded to the cent (halves away from zero).</summary>
    public long CustoPara(int quantidade) => (long)Math.Round((decimal)CustoCentavos * quantidade / Quantidade, MidpointRounding.AwayFromZero);
}

/// <summary>Port: the frozen recipes of the lines of the current organization. Runs inside a unit of work (RLS filters).</summary>
public interface IConsumosStore
{
    Task GravarAsync(Guid organizationId, IReadOnlyList<FichaCongelada> fichas, CancellationToken cancellationToken);

    /// <summary>Only the lines that had a recipe.</summary>
    Task<IReadOnlyList<FichaCongelada>> ListarAsync(Guid organizationId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

/// <summary>Raised inside the unit of work when blocking is on and something is missing: the whole write rolls back. <see cref="Itens"/> are product names (empty: the quantity does not fit the stock).</summary>
public sealed class SemEstoqueException : InvalidOperationException
{
    public SemEstoqueException()
        : this((IReadOnlyList<string>)[])
    {
    }

    public SemEstoqueException(string message)
        : base(message) => Itens = [];

    public SemEstoqueException(string message, Exception innerException)
        : base(message, innerException) => Itens = [];

    public SemEstoqueException(IReadOnlyList<string> itens)
        : base("Sem estoque.") => Itens = itens;

    public IReadOnlyList<string> Itens { get; }
}

public enum ResultadoDaDevolucao
{
    Ok,

    Invalido,

    /// <summary>No line of a comanda of the session's unit with this id.</summary>
    NaoEncontrado,

    /// <summary>The comanda is not closed: nothing was written off (cancel the item to release it).</summary>
    NaoBaixado,

    /// <summary>The line took nothing from stock.</summary>
    NadaADevolver,

    JaDevolvido,
}

/// <summary>
/// The stock side of the comanda (ADR-023): launching reserves and freezes, taking a line away releases, closing turns the reservation into the exit. Every method joins the caller's unit of work, after
/// the comanda row lock. Call it BEFORE any audit record of that unit of work: the balances are always locked before the audit chain, so two writers cannot deadlock.
/// </summary>
public sealed class EstoqueDaComanda(
    IUnitOfWork unitOfWork,
    GestaoDeFichas fichas,
    LivroDeEstoque livro,
    IConsumosStore consumos,
    IComandasStore comandas,
    IRodadasStore rodadas,
    IAuditLog audit,
    ISettings settings,
    IClock clock)
{
    public const string OrigemItem = "item-comanda";

    /// <summary>Reserves what the new lines take. Answers what must be frozen once the lines exist (<see cref="CongelarAsync"/>).</summary>
    public async Task<IReadOnlyList<FichaCongelada>> ReservarAsync(IRequestContext request, IReadOnlyList<ItemDaComanda> itens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(itens);
        var vendas = await fichas.ConsumosAsync(request, [.. itens.Select(i => new ItemVendido(i.ProdutoId, [.. i.Opcoes.Select(o => o.OpcaoId)], i.Quantidade))], cancellationToken);
        var congeladas = itens
            .Select((item, i) => (item, venda: vendas[i]))
            .Where(x => x.venda.TemFicha)
            .Select(x => new FichaCongelada(x.item.Id, x.item.Quantidade, x.venda.CustoCentavos, x.venda.CustoCompleto, [.. x.venda.Consumos.Select(c => new ConsumoCongelado(c.InsumoId, c.Quantidade, c.ControlaEstoque))]))
            .ToList();
        var nomes = itens.ToDictionary(i => i.Id, i => i.ProdutoNome);
        await AplicarAsync(request, [.. congeladas.SelectMany(f => f.Consumos.Where(c => c.ControlaEstoque).Select(c => (nomes[f.ItemId], c.InsumoId, c.Quantidade)))], cancellationToken);
        return congeladas;
    }

    public Task CongelarAsync(IRequestContext request, IReadOnlyList<FichaCongelada> congeladas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return consumos.GravarAsync(request.Organization.OrganizationId, congeladas, cancellationToken);
    }

    /// <summary>The quantity of a launched line changes: reserves or releases the difference, by the recipe frozen with it.</summary>
    public async Task AjustarAsync(IRequestContext request, ItemDaComanda item, int quantidade, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(item);
        var linhas = (await consumos.ListarAsync(request.Organization.OrganizationId, [item.Id], cancellationToken))
            .SelectMany(f => f.Consumos.Where(c => c.ControlaEstoque).Select(c => (item.ProdutoNome, c.InsumoId, Para(f, c, quantidade) - Para(f, c, item.Quantidade))))
            .ToList();
        await AplicarAsync(request, linhas, cancellationToken);
    }

    /// <summary>Lines leave the bill without being sold (cancel, undo, cancelled comanda): what they held is released.</summary>
    public async Task LiberarAsync(IRequestContext request, IReadOnlyList<ItemDaComanda> itens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reservas = await ReservadoAsync(request, itens, cancellationToken);
        await livro.ReservarAsync(request, [.. reservas.Select(r => new AjusteDeReserva(request.Organization.UnitId, r.InsumoId, -r.Quantidade))], cancellationToken);
    }

    /// <summary>The comanda closes: one exit per line and stock item, and the reservation goes away.</summary>
    public async Task BaixarAsync(IRequestContext request, Comanda comanda, IReadOnlyList<ItemDaComanda> itens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(comanda);
        var reservas = await ReservadoAsync(request, itens, cancellationToken);
        if (reservas.Count == 0)
        {
            return;
        }

        var unidade = comanda.UnidadeId;
        await livro.ReservarAsync(request, [.. reservas.Select(r => new AjusteDeReserva(unidade, r.InsumoId, -r.Quantidade))], cancellationToken);
        var motivo = $"Fechamento da comanda {RegrasDeComanda.NumeroDeExibicao(comanda.Numero)}";
        await livro.LancarAsync(
            request,
            [.. reservas.Select(r => new LancamentoDeSaida(unidade, r.InsumoId, ChaveDaBaixa(r.Item.Id, r.InsumoId), motivo, TipoDaSaida(r.Item.Tipo), r.Quantidade) { Origem = new OrigemDoMovimento(OrigemItem, r.Item.Id) })],
            cancellationToken);
    }

    /// <summary>The lines as the reports see them once sold: the cost frozen at launch, scaled to the quantity now (rounded to the cent, halves away from zero); lines without a recipe have none.</summary>
    public async Task<IReadOnlyList<LinhaVendida>> VendidosAsync(IRequestContext request, IReadOnlyList<ItemDaComanda> itens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(itens);
        var fichas = (await consumos.ListarAsync(request.Organization.OrganizationId, [.. itens.Select(i => i.Id)], cancellationToken)).ToDictionary(f => f.ItemId);
        return [.. itens.Select(i =>
        {
            var ficha = fichas.GetValueOrDefault(i.Id);
            var custo = ficha?.CustoPara(i.Quantidade);
            var receita = i.Tipo == TipoDoItem.Normal ? Math.Max(0, i.TotalCentavos - i.PromocaoCentavos) : 0;
            return new LinhaVendida(i.Id, i.ProdutoId, i.ProdutoNome, i.Quantidade, i.Tipo switch { TipoDoItem.Cortesia => "cortesia", TipoDoItem.Brinde => "brinde", _ => "normal" }, receita, custo, ficha?.CustoCompleto ?? true);
        })];
    }

    /// <summary>A sold line comes back to stock: every exit it caused is reversed. The bill does not change (money is refunded by the payment).</summary>
    public Task<ResultadoDaDevolucao> DevolverAsync(IRequestContext request, Guid itemId, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var texto = motivo?.Trim();
        if (texto is not { Length: >= LivroDeEstoque.MinimoDoMotivo and <= LivroDeEstoque.MaximoDoMotivo })
        {
            return Task.FromResult(ResultadoDaDevolucao.Invalido);
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization;
                var item = await rodadas.AcharItemAsync(org.OrganizationId, itemId, ct);
                var comanda = item is null ? null : await comandas.AcharAsync(org.OrganizationId, org.UnitId, item.ComandaId, ct);
                if (item is null || comanda is null)
                {
                    return ResultadoDaDevolucao.NaoEncontrado;
                }

                if (comanda.Estado != EstadoDaComanda.Fechada)
                {
                    return ResultadoDaDevolucao.NaoBaixado;
                }

                var reservas = await ReservadoAsync(request, [item], ct);

                // Locked before reading the exits, so two returns of the same line cannot both pass.
                await livro.TravarAsync(request, reservas.Select(r => new ChaveDoSaldo(comanda.UnidadeId, r.InsumoId)), ct);
                var saidas = new List<Movimento>();
                foreach (var reserva in reservas)
                {
                    if (await livro.PorChaveAsync(request, ChaveDaBaixa(itemId, reserva.InsumoId), ct) is { } saida)
                    {
                        saidas.Add(saida);
                    }
                }

                var pendentes = saidas.Where(m => m.EstornadoPorId is null).ToList();
                if (pendentes.Count == 0)
                {
                    return saidas.Count == 0 ? ResultadoDaDevolucao.NadaADevolver : ResultadoDaDevolucao.JaDevolvido;
                }

                await livro.LancarAsync(
                    request,
                    [.. pendentes.Select(m => new LancamentoDeEstorno(m.UnidadeId, m.InsumoId, $"devolucao:{m.Id:N}", texto, m.Id) { Origem = new OrigemDoMovimento(OrigemItem, itemId) })],
                    ct);
                var depois = new JsonObject { ["comandaNumero"] = comanda.Numero, ["produto"] = item.ProdutoNome, ["quantidade"] = item.Quantidade, ["motivo"] = texto, ["movimentos"] = pendentes.Count };
                await audit.RecordAsync(request, new AuditEntry { Action = ComandasAuditActions.DevolverAoEstoque, ObjectType = OrigemItem, ObjectId = itemId.ToString("D"), After = depois }, ct);
                return ResultadoDaDevolucao.Ok;
            },
            cancellationToken);
    }

    private static string ChaveDaBaixa(Guid itemId, Guid insumoId) => $"venda:{itemId:N}:{insumoId:N}";

    private static string TipoDaSaida(TipoDoItem tipo) => tipo switch
    {
        TipoDoItem.Cortesia => TiposDeMovimento.SaidaCortesia,
        TipoDoItem.Brinde => TiposDeMovimento.SaidaBrinde,
        _ => TiposDeMovimento.SaidaVenda,
    };

    private static decimal Para(FichaCongelada ficha, ConsumoCongelado consumo, int quantidade) => RegrasDeRodada.ConsumoPara(consumo.Quantidade, ficha.Quantidade, quantidade);

    /// <summary>What the lines hold now, per line and controlled stock item.</summary>
    private async Task<List<(ItemDaComanda Item, Guid InsumoId, decimal Quantidade)>> ReservadoAsync(IRequestContext request, IReadOnlyList<ItemDaComanda> itens, CancellationToken ct)
    {
        var porId = itens.ToDictionary(i => i.Id);
        var congeladas = await consumos.ListarAsync(request.Organization.OrganizationId, porId.Keys, ct);
        return [.. congeladas
            .SelectMany(f => f.Consumos.Where(c => c.ControlaEstoque).Select(c => (Item: porId[f.ItemId], c.InsumoId, Quantidade: Para(f, c, porId[f.ItemId].Quantidade))))
            .Where(r => r.Quantidade > 0)];
    }

    /// <summary>Locks every balance first, refuses when blocking is on and something is missing, then reserves.</summary>
    private async Task AplicarAsync(IRequestContext request, List<(string Produto, Guid InsumoId, decimal Quantidade)> linhas, CancellationToken ct)
    {
        if (linhas.Count == 0)
        {
            return;
        }

        if (linhas.Any(l => l.Quantidade > LivroDeEstoque.MaximoPorMovimento))
        {
            throw new SemEstoqueException();
        }

        var org = request.Organization;
        var unidade = org.UnitId;
        var travados = await livro.TravarAsync(request, linhas.Select(l => new ChaveDoSaldo(unidade, l.InsumoId)), ct);
        if ((await settings.ResolveAsync(ReservaSettings.BloquearSemEstoque, org.OrganizationId, unidade, clock.UtcNow, ct)).AsBoolean())
        {
            var faltam = linhas
                .GroupBy(l => l.InsumoId)
                .Where(g => g.Sum(l => l.Quantidade) is var pedido && pedido > 0 && pedido > travados[new ChaveDoSaldo(unidade, g.Key)].Disponivel)
                .Select(g => g.Key)
                .ToHashSet();
            if (faltam.Count > 0)
            {
                throw new SemEstoqueException([.. linhas.Where(l => l.Quantidade > 0 && faltam.Contains(l.InsumoId)).Select(l => l.Produto).Distinct()]);
            }
        }

        await livro.ReservarAsync(request, [.. linhas.Select(l => new AjusteDeReserva(unidade, l.InsumoId, l.Quantidade))], ct);
    }
}
