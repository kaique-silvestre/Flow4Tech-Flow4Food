using Flow4Tech.Cardapio.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Cardapio.Application;

public sealed record PrecoMudado(Guid Id, MudancaDePreco Mudanca, string Origem, Guid UsuarioId, DateTimeOffset Em);

/// <summary>A change with the name of who made it (null when the account is not in the organization any more).</summary>
public sealed record PrecoMudadoPor(PrecoMudado Preco, string? Quem);

/// <summary>Port: the price history, append-only. Runs inside the unit of work of the change it records.</summary>
public interface IHistoricoDePrecosStore
{
    Task RegistrarAsync(Guid organizationId, Guid produtoId, IReadOnlyList<MudancaDePreco> mudancas, string origem, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Newest first: the changes that hold for the whole organization and those of <paramref name="unitId"/>, never those of another unit.</summary>
    Task<IReadOnlyList<PrecoMudado>> ListarAsync(Guid organizationId, Guid unitId, Guid produtoId, int limite, CancellationToken cancellationToken);
}

/// <summary>Port: the display names of the accounts of the organization, adapted by the host. Runs inside a unit of work.</summary>
public interface INomesDeQuemMudouPreco
{
    Task<IReadOnlyDictionary<Guid, string>> ListarAsync(OrganizationContext organization, CancellationToken cancellationToken);
}

/// <summary>Reads the price history of one product (F4-0355). Who may call is the route's job (<c>produto:gerenciar</c>).</summary>
public sealed class HistoricoDePrecos(IUnitOfWork unitOfWork, ICardapioStore cardapio, IHistoricoDePrecosStore store, INomesDeQuemMudouPreco nomes)
{
    /// <summary>The screen shows the most recent changes only and says so when it gets this many.</summary>
    public const int Limite = 100;

    /// <summary>Null when the product does not exist in the organization.</summary>
    public Task<IReadOnlyList<PrecoMudadoPor>?> ListarAsync(IRequestContext request, Guid produtoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync<IReadOnlyList<PrecoMudadoPor>?>(
            request,
            async ct =>
            {
                if (await cardapio.AcharProdutoAsync(org, unidade, produtoId, ct) is null)
                {
                    return null;
                }

                var mudancas = await store.ListarAsync(org, unidade, produtoId, Limite, ct);
                if (mudancas.Count == 0)
                {
                    return [];
                }

                var contas = await nomes.ListarAsync(request.Organization, ct);
                return [.. mudancas.Select(m => new PrecoMudadoPor(m, contas.GetValueOrDefault(m.UsuarioId)))];
            },
            cancellationToken);
    }
}
