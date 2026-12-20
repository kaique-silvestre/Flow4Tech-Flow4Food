using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;

namespace Flow4Tech.Estoque.Application;

/// <summary>The kinds of movement written so far. A later ticket adds its own constant (lower case and hyphens); never rename one.</summary>
public static class TiposDeMovimento
{
    public const string EntradaManual = "entrada-manual";

    public const string Estorno = "estorno";

    /// <summary>Goods of a purchase received (module Compras).</summary>
    public const string EntradaCompra = "entrada-compra";

    /// <summary>Written off by the closing of a comanda; courtesy and gift lines keep their own kind.</summary>
    public const string SaidaVenda = "saida-venda";

    public const string SaidaCortesia = "saida-cortesia";

    public const string SaidaBrinde = "saida-brinde";

    /// <summary>The difference of an approved count, in either direction.</summary>
    public const string AjusteDeInventario = "ajuste-inventario";

    /// <summary>The two sides of a transfer between units, written together.</summary>
    public const string TransferenciaSaida = "transferencia-saida";

    public const string TransferenciaEntrada = "transferencia-entrada";

    /// <summary>The balance a spreadsheet import gives an item that never moved in the unit.</summary>
    public const string SaldoInicial = "saldo-inicial";

    public const string SaidaPerda = "saida-perda";

    public const string SaidaConsumo = "saida-consumo";
}

/// <summary>The object that caused a movement (a purchase, a comanda item, a count, a transfer).</summary>
public sealed record OrigemDoMovimento(string Tipo, Guid Id);

/// <summary>
/// One change of the stock to be written. <paramref name="Chave"/> is the idempotency key, unique in the organization: writing it again returns the first movement and changes nothing (a caller with
/// several lines puts the line in the key). Quantities are positive and in the item's base unit.
/// </summary>
public abstract record Lancamento(Guid UnidadeId, Guid InsumoId, string Chave, string Motivo)
{
    public OrigemDoMovimento? Origem { get; init; }
}

/// <summary>Stock comes in. <paramref name="ValorPagoCentavos"/> is the total paid for the whole quantity; null comes in at the average cost.</summary>
public sealed record LancamentoDeEntrada(Guid UnidadeId, Guid InsumoId, string Chave, string Motivo, string Tipo, decimal Quantidade, long? ValorPagoCentavos = null)
    : Lancamento(UnidadeId, InsumoId, Chave, Motivo);

/// <summary>Stock goes out at the average cost. The balance may become negative: a caller that must refuse locks the balance first and looks.</summary>
public sealed record LancamentoDeSaida(Guid UnidadeId, Guid InsumoId, string Chave, string Motivo, string Tipo, decimal Quantidade)
    : Lancamento(UnidadeId, InsumoId, Chave, Motivo);

/// <summary>Undoes a movement of the same unit and item, whole and at most once. A reversal is not reversed. The movement must have been written by an EARLIER call: one of the same call is not stored yet, so it is refused as not found.</summary>
public sealed record LancamentoDeEstorno(Guid UnidadeId, Guid InsumoId, string Chave, string Motivo, Guid MovimentoId)
    : Lancamento(UnidadeId, InsumoId, Chave, Motivo);

/// <summary>Raises (positive) or releases (negative) what is held of one item in one unit. It is not a movement: the balance does not change.</summary>
public sealed record AjusteDeReserva(Guid UnidadeId, Guid InsumoId, decimal Quantidade);

/// <summary>A written movement. <paramref name="Quantidade"/> and <paramref name="ValorCentavos"/> are the signed change; <c>Saldo*</c> is the balance right after.</summary>
public sealed record Movimento(
    Guid Id,
    Guid UnidadeId,
    Guid InsumoId,
    long Sequencia,
    string Tipo,
    decimal Quantidade,
    long ValorCentavos,
    long? ValorPagoCentavos,
    decimal SaldoQuantidade,
    long SaldoValorCentavos,
    string Motivo,
    string Chave,
    Guid UsuarioId,
    DateTimeOffset CriadoEm,
    Guid? EstornaId,
    OrigemDoMovimento? Origem,
    Guid? EstornadoPorId = null);

/// <summary><paramref name="Repetido"/>: the key had already been written; nothing changed, so the caller records nothing.</summary>
public sealed record MovimentoLancado(Movimento Movimento, bool Repetido);

public enum RecusaDoMovimento
{
    /// <summary>The key exists with other content.</summary>
    ChaveReutilizada,

    /// <summary>The movement to reverse is not one of this unit and item.</summary>
    NaoEncontrado,

    JaEstornado,

    /// <summary>A reversal is not reversed.</summary>
    NaoEstornavel,
}

/// <summary>The book refuses a movement. It aborts the unit of work: nothing of the batch is written.</summary>
public sealed class MovimentoRecusadoException : Exception
{
    public MovimentoRecusadoException()
    {
    }

    public MovimentoRecusadoException(string message)
        : base(message)
    {
    }

    public MovimentoRecusadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public MovimentoRecusadoException(RecusaDoMovimento recusa, Exception? innerException = null)
        : base($"Stock movement refused: {recusa}.", innerException) => Recusa = recusa;

    public RecusaDoMovimento Recusa { get; }
}

/// <summary>A balance as locked by <see cref="LivroDeEstoque.TravarAsync"/>.</summary>
public sealed record SaldoTravado(decimal Quantidade, long ValorCentavos, decimal Reservado, long UltimaSequencia)
{
    public decimal Disponivel => Quantidade - Reservado;
}

/// <summary>A balance of one item in one unit.</summary>
public sealed record ChaveDoSaldo(Guid UnidadeId, Guid InsumoId);

/// <summary>Port: movements and balances of the current organization. Runs inside a unit of work.</summary>
public interface IMovimentoStore
{
    /// <summary>Creates the balances that are absent and locks them all until the unit of work ends, in the order of unit and item whatever the order given. A fixed number of statements.</summary>
    Task<IReadOnlyDictionary<ChaveDoSaldo, SaldoTravado>> TravarAsync(Guid organizationId, IReadOnlyCollection<ChaveDoSaldo> saldos, CancellationToken cancellationToken);

    /// <summary>The movements written under these idempotency keys, by key; the keys never used are absent.</summary>
    Task<IReadOnlyDictionary<string, Movimento>> PorChavesAsync(Guid organizationId, IReadOnlyCollection<string> chaves, CancellationToken cancellationToken);

    /// <summary>Adds to the reserved quantity of a balance already locked.</summary>
    Task ReservarAsync(Guid organizationId, ChaveDoSaldo saldo, decimal quantidade, CancellationToken cancellationToken);

    Task<Movimento?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Appends the movements and moves each balance, already locked, by what its movements say. A key taken meanwhile throws <see cref="MovimentoRecusadoException"/>.</summary>
    Task GravarAsync(Guid organizationId, IReadOnlyList<Movimento> movimentos, CancellationToken cancellationToken);

    /// <summary>Newest first, those before <paramref name="antesDaSequencia"/> when given.</summary>
    Task<IReadOnlyList<Movimento>> ExtratoAsync(Guid organizationId, ChaveDoSaldo saldo, long? antesDaSequencia, int limite, CancellationToken cancellationToken);

    /// <summary>The items that ever moved in the unit.</summary>
    Task<IReadOnlySet<Guid>> InsumosMovidosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> UnidadesComMovimentoAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Port: stock events through the outbox, on the unit of work in progress.</summary>
public interface IEventosDoEstoque
{
    Task PublicarAsync(OrganizationContext organization, IDomainEvent evento, CancellationToken cancellationToken);

    /// <summary>The same as publishing them one by one, in this order, in one command.</summary>
    Task PublicarVariosAsync(OrganizationContext organization, IReadOnlyList<IDomainEvent> eventos, CancellationToken cancellationToken);
}

/// <summary>
/// One per written movement. The balance check listens to it; alerts and availability too. The trailing fields (F4-0229, for the loss report) carry what the movement says, so a listener of another
/// module never reads the movements table; events written before they existed deserialize with the defaults. <paramref name="Quantidade"/> and <paramref name="ValorCentavos"/> are the signed change.
/// </summary>
public sealed record EstoqueMovimentado(Guid EventId, Guid UnidadeId, Guid InsumoId, Guid MovimentoId, string Tipo = "", decimal Quantidade = 0, long ValorCentavos = 0, string Motivo = "", Guid? UsuarioId = null, Guid? EstornaId = null) : IDomainEvent
{
    public const string Type = "estoque.movimentado";

    public string EventType => Type;
}

/// <summary>What is available of an item changed without a movement (a reservation was made or released).</summary>
public sealed record ReservaDeEstoqueAlterada(Guid EventId, Guid UnidadeId, Guid InsumoId) : IDomainEvent
{
    public const string Type = "estoque.reserva-alterada";

    public string EventType => Type;
}

/// <summary>The automatic check found a balance different from the sum of its movements.</summary>
public sealed record SaldoDivergente(Guid EventId, Guid UnidadeId, Guid InsumoId) : IDomainEvent
{
    public const string Type = "estoque.saldo-divergente";

    public string EventType => Type;
}

/// <summary>
/// The only writer of stock movements, balances and reservations (ADR-023). Every call joins the caller's unit of work, so the movement commits or rolls back with what caused it. It checks no permission, no item
/// flag (inactive, without stock control) and writes no audit record: that is the calling action's job.
/// </summary>
public sealed class LivroDeEstoque(IUnitOfWork unitOfWork, IMovimentoStore store, IEventosDoEstoque eventos, IClock clock)
{
    public const int MinimoDoMotivo = 3;

    public const int MaximoDoMotivo = 200;

    /// <summary>Base units in one movement (a million kilos).</summary>
    public const decimal MaximoPorMovimento = 1_000_000_000m;

    public const long MaximoDeCentavos = 1_000_000_000;

    /// <summary>Locks the balances in a stable order (unit, item), so concurrent operations on the same items wait instead of deadlocking.</summary>
    public Task<IReadOnlyDictionary<ChaveDoSaldo, SaldoTravado>> TravarAsync(IRequestContext request, IEnumerable<ChaveDoSaldo> saldos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(saldos);
        var distintos = saldos.Distinct().ToList();
        return unitOfWork.ExecuteAsync(request, ct => store.TravarAsync(request.Organization.OrganizationId, distintos, ct), cancellationToken);
    }

    /// <summary>Applies the reservations of one operation, all or none, locking the balances in the same stable order. Whether there is enough is the caller's question: lock first and look.</summary>
    public Task ReservarAsync(IRequestContext request, IReadOnlyList<AjusteDeReserva> ajustes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ajustes);
        var somas = ajustes
            .GroupBy(a => new ChaveDoSaldo(a.UnidadeId, a.InsumoId))
            .Select(g => (Saldo: g.Key, Quantidade: g.Sum(a => a.Quantidade)))
            .Where(s => s.Quantidade != 0)
            .OrderBy(s => s.Saldo.UnidadeId)
            .ThenBy(s => s.Saldo.InsumoId)
            .ToList();
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await TravarAsync(request, somas.Select(s => s.Saldo), ct);
                foreach (var (saldo, quantidade) in somas)
                {
                    await store.ReservarAsync(request.Organization.OrganizationId, saldo, quantidade, ct);
                    await eventos.PublicarAsync(request.Organization, new ReservaDeEstoqueAlterada(EntityId.New().Value, saldo.UnidadeId, saldo.InsumoId), ct);
                }

                return true;
            },
            cancellationToken);
    }

    /// <summary>The items that ever moved in the session's unit.</summary>
    public Task<IReadOnlySet<Guid>> InsumosMovidosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.InsumosMovidosAsync(request.Organization.OrganizationId, request.Organization.UnitId, ct), cancellationToken);
    }

    /// <summary>The movement written under an idempotency key, if any.</summary>
    public async Task<Movimento?> PorChaveAsync(IRequestContext request, string chave, CancellationToken cancellationToken = default) =>
        (await PorChavesAsync(request, [chave], cancellationToken)).GetValueOrDefault(chave);

    /// <summary>The movements written under these idempotency keys, by key.</summary>
    public Task<IReadOnlyDictionary<string, Movimento>> PorChavesAsync(IRequestContext request, IReadOnlyCollection<string> chaves, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.PorChavesAsync(request.Organization.OrganizationId, chaves, ct), cancellationToken);
    }

    /// <summary>Writes the batch whole or not at all; the answers are in the order given. An operation with several items gives them in ONE call (or locks them all first).</summary>
    public Task<IReadOnlyList<MovimentoLancado>> LancarAsync(IRequestContext request, IReadOnlyList<Lancamento> lancamentos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lancamentos);
        foreach (var lancamento in lancamentos)
        {
            Conferir(lancamento);
        }

        return unitOfWork.ExecuteAsync<IReadOnlyList<MovimentoLancado>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var saldos = new Dictionary<ChaveDoSaldo, SaldoTravado>(await TravarAsync(request, lancamentos.Select(l => new ChaveDoSaldo(l.UnidadeId, l.InsumoId)), ct));
                var gravados = new Dictionary<string, Movimento>(await store.PorChavesAsync(org, [.. lancamentos.Select(l => l.Chave).Distinct()], ct));
                var feitos = new List<MovimentoLancado>(lancamentos.Count);
                foreach (var lancamento in lancamentos)
                {
                    var feito = await UmAsync(request, lancamento, saldos, gravados, ct);
                    gravados[lancamento.Chave] = feito.Movimento;
                    feitos.Add(feito);
                }

                var novos = feitos.Where(f => !f.Repetido).Select(f => f.Movimento).ToList();
                await store.GravarAsync(org, novos, ct);
                await eventos.PublicarVariosAsync(request.Organization, [.. novos.Select(m => new EstoqueMovimentado(EntityId.New().Value, m.UnidadeId, m.InsumoId, m.Id, m.Tipo, m.Quantidade, m.ValorCentavos, m.Motivo, m.UsuarioId, m.EstornaId))], ct);

                return feitos;
            },
            cancellationToken);
    }

    private static void Conferir(Lancamento lancamento)
    {
        ArgumentNullException.ThrowIfNull(lancamento);
        var motivo = lancamento.Motivo?.Trim().Length ?? 0;
        var certo = motivo is >= MinimoDoMotivo and <= MaximoDoMotivo && lancamento.Chave is { Length: > 0 and <= 100 } && lancamento switch
        {
            LancamentoDeEntrada e => Quantidade(e.Quantidade) && e.ValorPagoCentavos is null or (>= 0 and <= MaximoDeCentavos),
            LancamentoDeSaida s => Quantidade(s.Quantidade),
            _ => true,
        };
        if (!certo)
        {
            throw new ArgumentException("Invalid stock movement.", nameof(lancamento));
        }

        static bool Quantidade(decimal q) => q > 0 && q <= MaximoPorMovimento && decimal.Round(q, 6) == q;
    }

    /// <summary>The movement of one line, not yet stored. <paramref name="saldos"/> and <paramref name="gravados"/> carry what the earlier lines of the batch did: it may move the same balance twice.</summary>
    private async Task<MovimentoLancado> UmAsync(IRequestContext request, Lancamento lancamento, Dictionary<ChaveDoSaldo, SaldoTravado> saldos, Dictionary<string, Movimento> gravados, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var chaveDoSaldo = new ChaveDoSaldo(lancamento.UnidadeId, lancamento.InsumoId);
        var motivo = lancamento.Motivo.Trim();
        if (gravados.TryGetValue(lancamento.Chave, out var gravado))
        {
            return Repete(gravado, lancamento, motivo)
                ? new MovimentoLancado(gravado, true)
                : throw new MovimentoRecusadoException(RecusaDoMovimento.ChaveReutilizada);
        }

        var saldo = saldos[chaveDoSaldo];
        var antes = new Posicao(saldo.Quantidade, saldo.ValorCentavos);
        var (tipo, depois, pago, estorna) = lancamento switch
        {
            LancamentoDeEntrada e => (e.Tipo, RegrasDeSaldo.Entrar(antes, e.Quantidade, e.ValorPagoCentavos), e.ValorPagoCentavos, (Guid?)null),
            LancamentoDeSaida s => (s.Tipo, RegrasDeSaldo.Sair(antes, s.Quantidade), null, null),
            LancamentoDeEstorno e => (TiposDeMovimento.Estorno, await EstornadoAsync(org, e, antes, gravados, ct), null, e.MovimentoId),
            _ => throw new ArgumentException("Unknown stock movement.", nameof(lancamento)),
        };

        var movimento = new Movimento(
            EntityId.New().Value,
            lancamento.UnidadeId,
            lancamento.InsumoId,
            saldo.UltimaSequencia + 1,
            tipo,
            depois.Quantidade - antes.Quantidade,
            depois.ValorCentavos - antes.ValorCentavos,
            pago,
            depois.Quantidade,
            depois.ValorCentavos,
            motivo,
            lancamento.Chave,
            request.UserId,
            clock.UtcNow,
            estorna,
            lancamento.Origem);
        saldos[chaveDoSaldo] = saldo with { Quantidade = depois.Quantidade, ValorCentavos = depois.ValorCentavos, UltimaSequencia = movimento.Sequencia };
        return new MovimentoLancado(movimento, false);
    }

    private async Task<Posicao> EstornadoAsync(Guid org, LancamentoDeEstorno estorno, Posicao antes, Dictionary<string, Movimento> gravados, CancellationToken ct)
    {
        var original = await store.AcharAsync(org, estorno.MovimentoId, ct);
        if (original is null || original.UnidadeId != estorno.UnidadeId || original.InsumoId != estorno.InsumoId)
        {
            throw new MovimentoRecusadoException(RecusaDoMovimento.NaoEncontrado);
        }

        if (original.EstornaId is not null)
        {
            throw new MovimentoRecusadoException(RecusaDoMovimento.NaoEstornavel);
        }

        return original.EstornadoPorId is null && !gravados.Values.Any(m => m.EstornaId == original.Id)
            ? RegrasDeSaldo.Estornar(antes, original.Quantidade, original.ValorCentavos)
            : throw new MovimentoRecusadoException(RecusaDoMovimento.JaEstornado);
    }

    /// <summary>Is this the same request as the one stored under its key?</summary>
    private static bool Repete(Movimento gravado, Lancamento lancamento, string motivo) =>
        gravado.UnidadeId == lancamento.UnidadeId && gravado.InsumoId == lancamento.InsumoId && gravado.Motivo == motivo && lancamento switch
        {
            LancamentoDeEntrada e => gravado.Tipo == e.Tipo && gravado.Quantidade == e.Quantidade && gravado.ValorPagoCentavos == e.ValorPagoCentavos,
            LancamentoDeSaida s => gravado.Tipo == s.Tipo && gravado.Quantidade == -s.Quantidade,
            LancamentoDeEstorno e => gravado.EstornaId == e.MovimentoId,
            _ => false,
        };
}
