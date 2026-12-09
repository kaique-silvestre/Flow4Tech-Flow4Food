using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Estoque.Application;

/// <summary>A manual entry as typed: the quantity in <paramref name="Medida"/> (blank = base unit; kg, L or the name of one of the item's packages).</summary>
public sealed record EntradaManual(decimal Quantidade, string? Medida, long? ValorPagoCentavos, string? Motivo, Guid Chave);

public enum ResultadoDoLancamento
{
    Ok,

    /// <summary>The same key again: the first movement, nothing written.</summary>
    Repetido,

    NaoEncontrado,

    Invalido,

    InsumoInativo,

    SemControle,

    ChaveReutilizada,

    JaEstornado,

    NaoEstornavel,
}

public sealed record RespostaDoLancamento(ResultadoDoLancamento Resultado, Movimento? Movimento = null, bool VeCusto = false);

/// <summary>One page of the statement of an item in the session's unit. <paramref name="Proxima"/> asks for the older ones.</summary>
public sealed record Extrato(IReadOnlyList<Movimento> Movimentos, long? Proxima, bool VeCusto);

/// <summary>The stock actions a person takes by hand. Who may call is the route's job; each change, its movement and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeMovimentos(IUnitOfWork unitOfWork, IInsumoStore insumos, IMovimentoStore movimentos, LivroDeEstoque livro, IAuditLog audit, IPermissaoDoEstoque permissoes)
{
    public const int PorPagina = 50;

    public Task<Extrato?> ExtratoAsync(IRequestContext request, Guid insumoId, long? antes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<Extrato?>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await insumos.AcharAsync(org, insumoId, ct) is null)
                {
                    return null;
                }

                var linhas = await movimentos.ExtratoAsync(org, new ChaveDoSaldo(request.Organization.UnitId, insumoId), antes, PorPagina + 1, ct);
                var pagina = linhas.Take(PorPagina).ToList();
                return new Extrato(pagina, linhas.Count > PorPagina ? pagina[^1].Sequencia : null, await VeCustoAsync(request, ct));
            },
            cancellationToken);
    }

    public Task<RespostaDoLancamento> DarEntradaAsync(IRequestContext request, Guid insumoId, EntradaManual entrada, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(entrada);
        var motivo = Motivo(entrada.Motivo);
        if (motivo is null || entrada.Chave == Guid.Empty || !Conversoes.Valida(entrada.Quantidade) || entrada.ValorPagoCentavos is < 0 or > LivroDeEstoque.MaximoDeCentavos)
        {
            return Task.FromResult(new RespostaDoLancamento(ResultadoDoLancamento.Invalido));
        }

        var chave = $"entrada-manual:{entrada.Chave:N}";
        return RecusandoAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await insumos.AcharAsync(org, insumoId, ct) is not { } insumo)
                {
                    return new RespostaDoLancamento(ResultadoDoLancamento.NaoEncontrado);
                }

                var fator = Conversoes.Fator(insumo.UnidadeBase, entrada.Medida)
                    ?? insumo.Embalagens.FirstOrDefault(e => string.Equals(e.Nome, entrada.Medida?.Trim(), StringComparison.OrdinalIgnoreCase))?.Quantidade;
                if (fator is null || Conversoes.ParaBase(entrada.Quantidade, fator.Value) > LivroDeEstoque.MaximoPorMovimento)
                {
                    return new RespostaDoLancamento(ResultadoDoLancamento.Invalido);
                }

                // A repeat answers as the first time did, even if the item was deactivated since.
                if (await movimentos.PorChaveAsync(org, chave, ct) is null)
                {
                    if (!insumo.Ativo)
                    {
                        return new RespostaDoLancamento(ResultadoDoLancamento.InsumoInativo);
                    }

                    if (!insumo.ControlaEstoque)
                    {
                        return new RespostaDoLancamento(ResultadoDoLancamento.SemControle);
                    }
                }

                var lancamento = new LancamentoDeEntrada(request.Organization.UnitId, insumoId, chave, motivo, TiposDeMovimento.EntradaManual, Conversoes.ParaBase(entrada.Quantidade, fator.Value), entrada.ValorPagoCentavos);
                return await LancarAsync(request, lancamento, EstoqueAuditActions.EntradaManual, ct);
            },
            cancellationToken);
    }

    /// <summary>Reverses a manual entry. Movements born of another operation (a purchase, a sale) are undone by that operation.</summary>
    public Task<RespostaDoLancamento> EstornarAsync(IRequestContext request, Guid insumoId, Guid movimentoId, string? motivo, Guid chave, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Motivo(motivo) is not { } texto || chave == Guid.Empty)
        {
            return Task.FromResult(new RespostaDoLancamento(ResultadoDoLancamento.Invalido));
        }

        return RecusandoAsync(
            request,
            async ct =>
            {
                var original = await movimentos.AcharAsync(request.Organization.OrganizationId, movimentoId, ct);
                if (original is null || original.InsumoId != insumoId || original.UnidadeId != request.Organization.UnitId)
                {
                    return new RespostaDoLancamento(ResultadoDoLancamento.NaoEncontrado);
                }

                if (original.Tipo != TiposDeMovimento.EntradaManual)
                {
                    return new RespostaDoLancamento(ResultadoDoLancamento.NaoEstornavel);
                }

                var lancamento = new LancamentoDeEstorno(original.UnidadeId, insumoId, $"estorno-manual:{chave:N}", texto, movimentoId);
                return await LancarAsync(request, lancamento, EstoqueAuditActions.EstornarMovimento, ct);
            },
            cancellationToken);
    }

    private static string? Motivo(string? motivo) =>
        motivo?.Trim() is { Length: >= LivroDeEstoque.MinimoDoMotivo and <= LivroDeEstoque.MaximoDoMotivo } texto ? texto : null;

    private async Task<RespostaDoLancamento> LancarAsync(IRequestContext request, Lancamento lancamento, string acao, CancellationToken ct)
    {
        var (movimento, repetido) = (await livro.LancarAsync(request, [lancamento], ct))[0];
        if (!repetido)
        {
            await audit.RecordAsync(
                request,
                new AuditEntry
                {
                    Action = acao,
                    ObjectType = "movimento-de-estoque",
                    ObjectId = movimento.Id.ToString("D"),
                    After = new JsonObject
                    {
                        ["insumoId"] = movimento.InsumoId.ToString("D"),
                        ["quantidade"] = movimento.Quantidade,
                        ["valorCentavos"] = movimento.ValorCentavos,
                        ["saldoQuantidade"] = movimento.SaldoQuantidade,
                        ["motivo"] = movimento.Motivo,
                        ["estornaId"] = movimento.EstornaId?.ToString("D"),
                    },
                },
                ct);
        }

        return new RespostaDoLancamento(repetido ? ResultadoDoLancamento.Repetido : ResultadoDoLancamento.Ok, movimento, await VeCustoAsync(request, ct));
    }

    private async Task<RespostaDoLancamento> RecusandoAsync(IRequestContext request, Func<CancellationToken, Task<RespostaDoLancamento>> gravar, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(request, gravar, cancellationToken);
        }
        catch (MovimentoRecusadoException ex)
        {
            return new RespostaDoLancamento(ex.Recusa switch
            {
                RecusaDoMovimento.ChaveReutilizada => ResultadoDoLancamento.ChaveReutilizada,
                RecusaDoMovimento.JaEstornado => ResultadoDoLancamento.JaEstornado,
                RecusaDoMovimento.NaoEstornavel => ResultadoDoLancamento.NaoEstornavel,
                _ => ResultadoDoLancamento.NaoEncontrado,
            });
        }
    }

    private Task<bool> VeCustoAsync(IRequestContext request, CancellationToken ct) => permissoes.PodeAsync(request, EstoquePermissions.VerCusto, ct);
}
