using Flow4Tech.Cardapio.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Cardapio.Application;

/// <summary>A price to put in force in the active unit. <paramref name="Versao"/> and <paramref name="PrecoAtualCentavos"/> are what the person saw: the price of the unit has no version of its own.</summary>
public sealed record PrecoAAplicar(Guid ProdutoId, int Versao, long PrecoAtualCentavos, long PrecoCentavos);

public sealed record PrecoRecusado(Guid ProdutoId, ResultadoDoCardapio Motivo);

/// <summary><paramref name="Resultado"/> other than Ok: nothing changed, and <paramref name="Recusados"/> says which products and why (empty when the request itself is not acceptable).</summary>
public sealed record PrecosAplicados(ResultadoDoCardapio Resultado, int Alterados, IReadOnlyList<PrecoRecusado> Recusados);

/// <summary>
/// Puts many prices in force at once (F4-0359, ADR-040): ONE unit of work, all or nothing. Each product goes through the same path as the product form (<see cref="GestaoDoCardapio"/>), so permission, percent limit,
/// history, audit and events are the same, with the origin <see cref="OrigensDoPreco.Simulador"/>. Where the unit has a price of its own, that is the one that changes; otherwise the base price.
/// </summary>
public sealed class AplicacaoDePrecos(IUnitOfWork unitOfWork, ICardapioStore store, GestaoDoCardapio cardapio)
{
    public const int Maximo = 100;

    /// <summary>The first of these found names the whole refusal: what the person has to look at before the rest.</summary>
    private static readonly ResultadoDoCardapio[] Prioridade = [ResultadoDoCardapio.NaoEncontrado, ResultadoDoCardapio.VersaoDesatualizada, ResultadoDoCardapio.Negado];

    public async Task<PrecosAplicados> AplicarAsync(IRequestContext request, IReadOnlyList<PrecoAAplicar>? precos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (precos is null || precos.Count is 0 or > Maximo || precos.Any(p => p is null || !RegrasDoCardapio.PrecoValido(p.PrecoCentavos)) || precos.DistinctBy(p => p.ProdutoId).Count() != precos.Count)
        {
            return new PrecosAplicados(ResultadoDoCardapio.Invalido, 0, []);
        }

        var recusados = new List<PrecoRecusado>();
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    // Always in the same order, so two people applying to the same products wait for each other instead of deadlocking.
                    var emOrdem = precos.OrderBy(p => p.ProdutoId).ToList();
                    foreach (var preco in emOrdem)
                    {
                        await store.TravarProdutoAsync(request.Organization.OrganizationId, preco.ProdutoId, ct);
                    }

                    var alterados = 0;
                    foreach (var preco in emOrdem)
                    {
                        var (resultado, mudou) = await AplicarAsync(request, preco, ct);
                        if (resultado != ResultadoDoCardapio.Ok)
                        {
                            recusados.Add(new PrecoRecusado(preco.ProdutoId, resultado));
                        }
                        else if (mudou)
                        {
                            alterados++;
                        }
                    }

                    // Thrown, not returned: the prices already written have to roll back.
                    return recusados.Count == 0 ? new PrecosAplicados(ResultadoDoCardapio.Ok, alterados, []) : throw new PrecoNegadoException();
                },
                cancellationToken);
        }
        catch (PrecoNegadoException)
        {
            var geral = Prioridade.FirstOrDefault(m => recusados.Any(r => r.Motivo == m), ResultadoDoCardapio.Invalido);
            return new PrecosAplicados(geral, 0, recusados);
        }
    }

    private async Task<(ResultadoDoCardapio Resultado, bool Mudou)> AplicarAsync(IRequestContext request, PrecoAAplicar preco, CancellationToken ct)
    {
        if (await store.AcharProdutoAsync(request.Organization.OrganizationId, request.Organization.UnitId, preco.ProdutoId, ct) is not { } atual)
        {
            return (ResultadoDoCardapio.NaoEncontrado, false);
        }

        if (atual.Versao != preco.Versao || (atual.PrecoDaUnidadeCentavos ?? atual.PrecoCentavos) != preco.PrecoAtualCentavos)
        {
            return (ResultadoDoCardapio.VersaoDesatualizada, false);
        }

        if (preco.PrecoCentavos == preco.PrecoAtualCentavos)
        {
            return (ResultadoDoCardapio.Ok, false);
        }

        var r = atual.PrecoDaUnidadeCentavos is not null
            ? await cardapio.AlterarPrecoDaUnidadeAsync(request, atual.Id, preco.PrecoCentavos, OrigensDoPreco.Simulador, ct)
            : await cardapio.AlterarProdutoAsync(
                request,
                atual.Id,
                new AlteracaoDeProduto(atual.Codigo, atual.Nome, preco.PrecoCentavos, atual.CategoriaId, atual.Ativo, atual.Versao, atual.Indisponivel, atual.Promocao),
                OrigensDoPreco.Simulador,
                ct);
        return (r.Resultado, true);
    }
}
