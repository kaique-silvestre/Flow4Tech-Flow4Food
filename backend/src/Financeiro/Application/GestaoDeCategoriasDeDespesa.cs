using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>The expense categories. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeCategoriasDeDespesa(IUnitOfWork unitOfWork, ICategoriaDeDespesaStore store, IAuditLog audit, IClock clock)
{
    /// <summary>All of them by name, the initial set created on the first read.</summary>
    public Task<IReadOnlyList<CategoriaDeDespesa>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                return await store.ListarAsync(org, ct);
            },
            cancellationToken);
    }

    public async Task<RespostaDaCategoria> CriarAsync(IRequestContext request, string? nome, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeContaAPagar.NomeDeCategoria(nome) is not { } limpo)
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.Invalido);
        }

        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                    if (await store.NomeEmUsoAsync(org, limpo, ct))
                    {
                        return new RespostaDaCategoria(ResultadoDaCategoria.NomeEmUso);
                    }

                    var nova = new CategoriaDeDespesa(EntityId.New().Value, limpo, true);
                    await store.InserirAsync(org, nova, clock.UtcNow, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry { Action = FinanceiroAuditActions.CriarCategoria, ObjectType = "categoria-despesa", ObjectId = nova.Id.ToString("D"), After = new JsonObject { ["nome"] = nova.Nome } },
                        ct);
                    return new RespostaDaCategoria(ResultadoDaCategoria.Ok, nova);
                },
                cancellationToken);
        }
        catch (NomeRepetidoException)
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.NomeEmUso);
        }
    }
}
