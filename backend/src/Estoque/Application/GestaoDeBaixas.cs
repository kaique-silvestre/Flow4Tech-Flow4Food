using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Estoque.Application;

public static class TiposDeBaixa
{
    public const string Perda = "perda";

    public const string ConsumoInterno = "consumo-interno";
}

/// <summary>
/// A registered loss or internal consumption of an item (<paramref name="Quantidade"/> in its base unit) or of a product with a recipe (portions). <paramref name="CustoCentavos"/> is frozen at the
/// average cost of that moment.
/// </summary>
public sealed record Baixa(
    Guid Id,
    Guid UnidadeId,
    string Tipo,
    Guid? InsumoId,
    Guid? ProdutoId,
    decimal Quantidade,
    string Motivo,
    string? Consumidor,
    long CustoCentavos,
    bool CustoCompleto,
    Guid UsuarioId,
    DateTimeOffset CriadaEm,
    Guid Chave,
    Guid? ChaveDoEstorno = null);

/// <summary>What is typed: exactly one of item (with <paramref name="Medida"/>, as in an entry) or product.</summary>
public sealed record DadosDaBaixa(Guid? InsumoId, Guid? ProdutoId, decimal Quantidade, string? Medida, string? Motivo, string? Consumidor, Guid Chave);

public enum ResultadoDaBaixa
{
    Ok,

    /// <summary>The same key again: the first registration, nothing written.</summary>
    Repetida,

    SemPermissao,
    NaoEncontrado,
    Invalido,
    InsumoInativo,
    SemControle,
    SemFicha,
    ChaveReutilizada,
    JaEstornada,
}

public sealed record RespostaDaBaixa(ResultadoDaBaixa Resultado, Baixa? Baixa = null, bool VeCusto = false);

/// <summary>Another write took the key (or the reversal) meanwhile.</summary>
public sealed class BaixaEmConflitoException : Exception
{
    public BaixaEmConflitoException()
    {
    }

    public BaixaEmConflitoException(string message)
        : base(message)
    {
    }

    public BaixaEmConflitoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Port: the write-offs of the current organization. Runs inside a unit of work; insert only.</summary>
public interface IBaixaStore
{
    Task<Baixa?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task<Baixa?> PorChaveAsync(Guid organizationId, Guid chave, CancellationToken cancellationToken);

    /// <summary>The movements the registration wrote.</summary>
    Task<IReadOnlyList<(Guid MovimentoId, Guid InsumoId)>> MovimentosAsync(Guid organizationId, Guid baixaId, CancellationToken cancellationToken);

    /// <summary>A key taken meanwhile throws <see cref="BaixaEmConflitoException"/>.</summary>
    Task GravarAsync(Guid organizationId, Baixa baixa, CancellationToken cancellationToken);

    /// <summary>A reversal taken meanwhile throws <see cref="BaixaEmConflitoException"/>.</summary>
    Task GravarEstornoAsync(Guid organizationId, Guid baixaId, string motivo, Guid usuarioId, DateTimeOffset criadoEm, Guid chave, CancellationToken cancellationToken);
}

/// <summary>
/// Port: asks the engine for <see cref="EstoquePermissions.ConsumoInterno"/> (limited by value and daily cap) with the cost the server measured; null when the cost is not known, which a limited rule refuses.
/// Runs inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
public interface IDecisaoDeConsumo
{
    Task<bool> PodeAsync(IRequestContext request, long? valorCentavos, CancellationToken cancellationToken);
}

/// <summary>Losses and internal consumption (F4-0205). Each registration or reversal, its movements, its audit record and the cap reservation are ONE unit of work.</summary>
public sealed class GestaoDeBaixas(
    IUnitOfWork unitOfWork,
    IBaixaStore store,
    IInsumoStore insumos,
    GestaoDeFichas fichas,
    LivroDeEstoque livro,
    IAuditLog audit,
    IPermissaoDoEstoque permissoes,
    IDecisaoDeConsumo consumo,
    IClock clock)
{
    public const int MaximoDoMotivo = 150;

    public const int MaximoDoConsumidor = 40;

    public const int MaximoDePorcoes = 999;

    private const string Origem = "baixa";

    /// <summary><paramref name="tipo"/> is one of <see cref="TiposDeBaixa"/>. The permission of a loss is the route's; the one of consumption is asked here, with the cost.</summary>
    public Task<RespostaDaBaixa> RegistrarAsync(IRequestContext request, string tipo, DadosDaBaixa dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        var motivo = dados.Motivo?.Trim() ?? "";
        var consumidor = string.IsNullOrWhiteSpace(dados.Consumidor) ? null : dados.Consumidor.Trim();
        var quantidadeValida = dados.ProdutoId is null
            ? Conversoes.Valida(dados.Quantidade)
            : dados.Quantidade is >= 1 and <= MaximoDePorcoes && decimal.Truncate(dados.Quantidade) == dados.Quantidade;
        if (motivo.Length is < LivroDeEstoque.MinimoDoMotivo or > MaximoDoMotivo
            || consumidor?.Length > MaximoDoConsumidor
            || dados.Chave == Guid.Empty
            || (dados.InsumoId is null) == (dados.ProdutoId is null)
            || !quantidadeValida)
        {
            return Task.FromResult(new RespostaDaBaixa(ResultadoDaBaixa.Invalido));
        }

        return RepetindoAsync(request, ct => GravarAsync(request, tipo, dados with { Motivo = motivo, Consumidor = consumidor }, ct), cancellationToken);
    }

    /// <summary>Gives back everything the registration took. The daily cap already used is not given back.</summary>
    public Task<RespostaDaBaixa> EstornarAsync(IRequestContext request, Guid baixaId, string? motivo, Guid chave, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (motivo?.Trim() is not { Length: >= LivroDeEstoque.MinimoDoMotivo and <= LivroDeEstoque.MaximoDoMotivo } texto || chave == Guid.Empty)
        {
            return Task.FromResult(new RespostaDaBaixa(ResultadoDaBaixa.Invalido));
        }

        return RepetindoAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await store.AcharAsync(org, baixaId, ct) is not { } baixa || baixa.UnidadeId != request.Organization.UnitId)
                {
                    return new RespostaDaBaixa(ResultadoDaBaixa.NaoEncontrado);
                }

                var consumoInterno = baixa.Tipo == TiposDeBaixa.ConsumoInterno;
                if (!await permissoes.PodeAsync(request, consumoInterno ? EstoquePermissions.EstornarConsumo : EstoquePermissions.EstornarMovimento, ct))
                {
                    return new RespostaDaBaixa(ResultadoDaBaixa.SemPermissao);
                }

                if (baixa.ChaveDoEstorno is { } feito)
                {
                    return feito == chave
                        ? new RespostaDaBaixa(ResultadoDaBaixa.Repetida, baixa, await VeCustoAsync(request, ct))
                        : new RespostaDaBaixa(ResultadoDaBaixa.JaEstornada);
                }

                await store.GravarEstornoAsync(org, baixa.Id, texto, request.UserId, clock.UtcNow, chave, ct);
                var movimentos = await store.MovimentosAsync(org, baixa.Id, ct);
                await livro.LancarAsync(
                    request,
                    [.. movimentos.Select(m => new LancamentoDeEstorno(baixa.UnidadeId, m.InsumoId, $"estorno-baixa:{m.MovimentoId:N}", texto, m.MovimentoId))],
                    ct);
                await AuditarAsync(request, consumoInterno ? EstoqueAuditActions.EstornarConsumo : EstoqueAuditActions.EstornarPerda, baixa, texto, ct);
                return new RespostaDaBaixa(ResultadoDaBaixa.Ok, baixa with { ChaveDoEstorno = chave }, await VeCustoAsync(request, ct));
            },
            cancellationToken);
    }

    private async Task<RespostaDaBaixa> GravarAsync(IRequestContext request, string tipo, DadosDaBaixa dados, CancellationToken ct)
    {
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var quantidade = dados.Quantidade;
        Insumo? insumo = null;
        IReadOnlyList<ConsumoDeInsumo> consumos;
        if (dados.InsumoId is { } insumoId)
        {
            insumo = await insumos.AcharAsync(org, insumoId, ct);
            if (insumo is null)
            {
                return new RespostaDaBaixa(ResultadoDaBaixa.NaoEncontrado);
            }

            if (CatalogoDeInsumos.Mapa(insumo).NaBase(quantidade, dados.Medida) is not { } naBase)
            {
                return new RespostaDaBaixa(ResultadoDaBaixa.Invalido);
            }

            quantidade = naBase;
            consumos = [new ConsumoDeInsumo(insumo.Id, naBase, insumo.ControlaEstoque)];
        }
        else
        {
            var produtoId = dados.ProdutoId!.Value;
            var vendido = (await fichas.ConsumosAsync(request, [new ItemVendido(produtoId, [], (int)quantidade)], ct))[0];
            if (!vendido.TemFicha)
            {
                return new RespostaDaBaixa(await fichas.ProdutoExisteAsync(request, produtoId, ct) ? ResultadoDaBaixa.SemFicha : ResultadoDaBaixa.NaoEncontrado);
            }

            consumos = vendido.Consumos;
        }

        if (consumos.Any(c => c.Quantidade > LivroDeEstoque.MaximoPorMovimento))
        {
            return new RespostaDaBaixa(ResultadoDaBaixa.Invalido);
        }

        // Lock before looking: repeats of one key wait for each other here, and the cost cannot move under the decision.
        var controlados = consumos.Where(c => c.ControlaEstoque).ToList();
        var travados = await livro.TravarAsync(request, controlados.Select(c => new ChaveDoSaldo(unit, c.InsumoId)), ct);
        if (await store.PorChaveAsync(org, dados.Chave, ct) is { } gravada)
        {
            // Someone else's consumption is not handed back: the caller was not measured for it.
            var igual = (gravada.UnidadeId, gravada.Tipo, gravada.InsumoId, gravada.ProdutoId, gravada.Quantidade, gravada.Motivo, gravada.Consumidor, gravada.UsuarioId)
                == (unit, tipo, dados.InsumoId, dados.ProdutoId, quantidade, dados.Motivo, dados.Consumidor, request.UserId);
            return igual
                ? new RespostaDaBaixa(ResultadoDaBaixa.Repetida, gravada, await VeCustoAsync(request, ct))
                : new RespostaDaBaixa(ResultadoDaBaixa.ChaveReutilizada);
        }

        if (insumo is { Ativo: false })
        {
            return new RespostaDaBaixa(ResultadoDaBaixa.InsumoInativo);
        }

        if (insumo is { ControlaEstoque: false })
        {
            return new RespostaDaBaixa(ResultadoDaBaixa.SemControle);
        }

        var estoque = consumos.ToDictionary(
            c => c.InsumoId,
            c => travados.GetValueOrDefault(new ChaveDoSaldo(unit, c.InsumoId)) is { } s
                ? new EstoqueDoInsumo(true, s.Quantidade, s.ValorCentavos, s.Reservado)
                : new EstoqueDoInsumo(false, 0, 0, 0));
        var custo = RegrasDeFicha.Custo(consumos.ToDictionary(c => c.InsumoId, c => c.Quantidade), estoque);

        // A balance with no value (entries without a price) has no cost to measure either: a limit must not read it as free.
        var completo = custo.Completo && controlados.All(c => estoque[c.InsumoId].ValorCentavos > 0);
        if (tipo == TiposDeBaixa.ConsumoInterno && !await consumo.PodeAsync(request, completo ? custo.Centavos : null, ct))
        {
            return new RespostaDaBaixa(ResultadoDaBaixa.SemPermissao);
        }

        var baixa = new Baixa(EntityId.New().Value, unit, tipo, dados.InsumoId, dados.ProdutoId, quantidade, dados.Motivo!, dados.Consumidor, custo.Centavos, completo, request.UserId, clock.UtcNow, dados.Chave);
        await store.GravarAsync(org, baixa, ct);
        var movimento = tipo == TiposDeBaixa.Perda ? TiposDeMovimento.SaidaPerda : TiposDeMovimento.SaidaConsumo;
        var texto = dados.Consumidor is null ? baixa.Motivo : $"{baixa.Motivo} (para {dados.Consumidor})";
        await livro.LancarAsync(
            request,
            [.. controlados.Select(c => new LancamentoDeSaida(unit, c.InsumoId, $"baixa:{baixa.Id:N}:{c.InsumoId:N}", texto, movimento, c.Quantidade) { Origem = new OrigemDoMovimento(Origem, baixa.Id) })],
            ct);
        await AuditarAsync(request, tipo == TiposDeBaixa.Perda ? EstoqueAuditActions.RegistrarPerda : EstoqueAuditActions.ConsumoInterno, baixa, baixa.Motivo, ct);
        return new RespostaDaBaixa(ResultadoDaBaixa.Ok, baixa, await VeCustoAsync(request, ct));
    }

    /// <summary>A write that lost a race on a unique index was rolled back whole (cap included): once more, it finds what the winner wrote.</summary>
    private async Task<RespostaDaBaixa> RepetindoAsync(IRequestContext request, Func<CancellationToken, Task<RespostaDaBaixa>> gravar, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(request, gravar, cancellationToken);
        }
        catch (BaixaEmConflitoException)
        {
            return await unitOfWork.ExecuteAsync(request, gravar, cancellationToken);
        }
    }

    /// <summary>The consumer's name stays out of the trail (personal data).</summary>
    private Task AuditarAsync(IRequestContext request, string acao, Baixa baixa, string motivo, CancellationToken ct) => audit.RecordAsync(
        request,
        new AuditEntry
        {
            Action = acao,
            ObjectType = "baixa-de-estoque",
            ObjectId = baixa.Id.ToString("D"),
            After = new JsonObject
            {
                ["insumoId"] = baixa.InsumoId?.ToString("D"),
                ["produtoId"] = baixa.ProdutoId?.ToString("D"),
                ["quantidade"] = baixa.Quantidade,
                ["custoCentavos"] = baixa.CustoCentavos,
                ["custoCompleto"] = baixa.CustoCompleto,
                ["motivo"] = motivo,
            },
        },
        ct);

    private Task<bool> VeCustoAsync(IRequestContext request, CancellationToken ct) => permissoes.PodeAsync(request, EstoquePermissions.VerCusto, ct);
}
