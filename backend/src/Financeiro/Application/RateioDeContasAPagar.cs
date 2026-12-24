using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>
/// The split of a bill of the organization among its units by percentage (F4-0297): the cost center is the unit. The shares are kept as basis points and add up to 100%; the amount of each is computed from the
/// amount of the bill (the remainder, in cents, goes to the first shares), so a bill whose amount changes never leaves a stale split. Who may call is the route's job; each change and its audit record are ONE unit of work.
/// </summary>
public sealed class RateioDeContasAPagar(IUnitOfWork unitOfWork, IContaPagarStore contas, IRateioDeContaStore rateios, IAuditLog audit)
{
    public Task<RespostaDoRateio> ListarAsync(IRequestContext request, Guid contaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization;
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await contas.AcharAsync(org.OrganizationId, contaId, ct) is { } conta && conta.UnidadeId == org.UnitId
                ? new RespostaDoRateio(ResultadoDoRateio.Ok, Valorizar(conta, await rateios.ListarAsync(org.OrganizationId, contaId, ct)))
                : new RespostaDoRateio(ResultadoDoRateio.NaoEncontrado),
            cancellationToken);
    }

    /// <summary>Replaces the split of an open bill. Every unit must exist in the organization, no unit twice, and the percentages must add up to exactly 100%.</summary>
    public async Task<RespostaDoRateio> DefinirAsync(IRequestContext request, Guid contaId, IReadOnlyList<PartilhaDoRateio> partilhas, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(partilhas);
        var unidades = partilhas.Select(p => p.UnidadeId).Distinct().ToList();
        if (!RateioDeConta.Valido([.. partilhas.Select(p => p.PercentualBp)]) || unidades.Count != partilhas.Count)
        {
            return new RespostaDoRateio(ResultadoDoRateio.Invalido);
        }

        var org = request.Organization;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await contas.TravarAsync(org.OrganizationId, contaId, ct) || await contas.AcharAsync(org.OrganizationId, contaId, ct) is not { } conta || conta.UnidadeId != org.UnitId)
                {
                    return new RespostaDoRateio(ResultadoDoRateio.NaoEncontrado);
                }

                if (conta.Situacao != ContaAPagar.Aberta)
                {
                    return new RespostaDoRateio(ResultadoDoRateio.Encerrada);
                }

                if (await rateios.UnidadesExistentesAsync(org.OrganizationId, unidades, ct) != unidades.Count)
                {
                    return new RespostaDoRateio(ResultadoDoRateio.Invalido);
                }

                var antes = await rateios.ListarAsync(org.OrganizationId, contaId, ct);
                await rateios.SubstituirAsync(org.OrganizationId, contaId, partilhas, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry { Action = FinanceiroAuditActions.RatearConta, ObjectType = "conta-pagar", ObjectId = contaId.ToString("D"), Before = Retrato(antes), After = Retrato(partilhas) },
                    ct);
                return new RespostaDoRateio(ResultadoDoRateio.Ok, Valorizar(conta, partilhas));
            },
            cancellationToken);
    }

    private static IReadOnlyList<ValorDoRateio> Valorizar(ContaAPagar conta, IReadOnlyList<PartilhaDoRateio> partilhas)
    {
        if (partilhas.Count == 0)
        {
            return [];
        }

        var valores = RateioDeConta.Ratear(conta.ValorCentavos, [.. partilhas.Select(p => p.PercentualBp)])!;
        return [.. partilhas.Select((p, i) => new ValorDoRateio(p.UnidadeId, p.PercentualBp, valores[i]))];
    }

    private static JsonObject Retrato(IReadOnlyList<PartilhaDoRateio> partilhas) =>
        new() { ["partilhas"] = new JsonArray([.. partilhas.Select(p => (JsonNode)new JsonObject { ["unidadeId"] = p.UnidadeId.ToString("D"), ["percentualBp"] = p.PercentualBp })]) };
}
