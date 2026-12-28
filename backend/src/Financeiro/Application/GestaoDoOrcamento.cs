using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>Port: the budgets of the current organization. Every method runs inside a unit of work; RLS scopes the organization.</summary>
public interface IOrcamentoStore
{
    /// <summary>Takes a transaction-scoped lock on the budget of the unit and month: two writes take turns, so a copy never overwrites what someone is filling in.</summary>
    Task TravarAsync(Guid organizationId, Guid unitId, DateOnly mes, CancellationToken cancellationToken);

    /// <summary>The amount of each category that has a budget in the unit and month.</summary>
    Task<IReadOnlyDictionary<Guid, long>> ListarAsync(Guid organizationId, Guid unitId, DateOnly mes, CancellationToken cancellationToken);

    Task GravarAsync(Guid organizationId, Guid unitId, DateOnly mes, Guid categoriaId, long valorCentavos, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    Task RemoverAsync(Guid organizationId, Guid unitId, DateOnly mes, Guid categoriaId, CancellationToken cancellationToken);

    /// <summary>Announces, in the same unit of work, that the ceilings of the month changed (<see cref="DespesasMudaram"/>). <paramref name="retiradas"/>: the categories that have none any more.</summary>
    Task AnunciarAsync(Guid organizationId, Guid unitId, DateOnly mes, IReadOnlyList<Guid> retiradas, CancellationToken cancellationToken);
}

/// <summary>The budget of a unit in a month. <c>CopiaveisDoMesAnterior</c>: how many categories a copy would fill.</summary>
public sealed record OrcamentoDoMes(DateOnly Mes, IReadOnlyList<LinhaDoOrcamento> Linhas, int CopiaveisDoMesAnterior);

/// <summary>The new ceiling of a category; null takes it away.</summary>
public sealed record MudancaDoOrcamento(Guid CategoriaId, long? ValorCentavos);

public enum ResultadoDoOrcamento
{
    Ok,

    Invalido,

    /// <summary>A category that does not exist, is another organization's or is not an expense that takes a budget.</summary>
    NaoEncontrada,
}

public sealed record RespostaDoOrcamento(ResultadoDoOrcamento Resultado, OrcamentoDoMes? Orcamento = null);

public sealed record RespostaDaCopia(ResultadoDoOrcamento Resultado, int Copiadas = 0);

/// <summary>
/// Budget by expense category of the active unit (F4-0370). What was spent comes from the same read as the DRE by accrual (<see cref="IDespesasPagasStore.LinhasAsync"/>), split among units included, so the two screens
/// always agree. It never blocks a bill. Who may call is the route's job; each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDoOrcamento(IUnitOfWork unitOfWork, IOrcamentoStore store, ICategoriaDeDespesaStore categorias, IDespesasPagasStore despesas, IAuditLog audit, IClock clock)
{
    public const int MaximoDeMudancas = 200;

    /// <summary>The month of the active unit: each category with its ceiling and what was spent.</summary>
    /// <param name="request">The caller, with the active unit.</param>
    /// <param name="mes">Any day of the month; null is the current month.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public Task<RespostaDoOrcamento> ConsultarAsync(IRequestContext request, DateOnly? mes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var inicio = RegrasDeOrcamento.Mes(mes ?? RegrasDeContaAPagar.Hoje(clock.UtcNow));
        if (unit == Guid.Empty || !RegrasDeOrcamento.MesValido(inicio))
        {
            return Task.FromResult(new RespostaDoOrcamento(ResultadoDoOrcamento.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var plano = await PlanoAsync(org, ct);
                var orcados = await store.ListarAsync(org, unit, inicio, ct);
                var gastos = await despesas.GastosDoMesAsync(org, unit, inicio, ct);
                List<LinhaDoOrcamento> linhas =
                [
                    .. plano.Where(c => c.Ativo || orcados.ContainsKey(c.Id) || gastos.ContainsKey(c.Id))
                        .Select(c => new LinhaDoOrcamento(c.Id, c.Nome, c.Grupo, c.Ativo, orcados.TryGetValue(c.Id, out var valor) ? valor : null, gastos.GetValueOrDefault(c.Id))),
                ];
                var copiaveis = Copiaveis(plano, await store.ListarAsync(org, unit, inicio.AddMonths(-1), ct), orcados).Count;
                return new RespostaDoOrcamento(ResultadoDoOrcamento.Ok, new OrcamentoDoMes(inicio, linhas, copiaveis));
            },
            cancellationToken);
    }

    /// <summary>Sets or takes away the ceiling of the categories sent; the others stay as they are. All or nothing.</summary>
    public Task<ResultadoDoOrcamento> DefinirAsync(IRequestContext request, DateOnly mes, IReadOnlyList<MudancaDoOrcamento> mudancas, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(mudancas);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var inicio = RegrasDeOrcamento.Mes(mes);
        if (unit == Guid.Empty || !RegrasDeOrcamento.MesValido(inicio) || mudancas.Count is 0 or > MaximoDeMudancas
            || mudancas.Any(m => m.ValorCentavos is { } v && !RegrasDeContaAPagar.ValorValido(v))
            || mudancas.DistinctBy(m => m.CategoriaId).Count() != mudancas.Count)
        {
            return Task.FromResult(ResultadoDoOrcamento.Invalido);
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var plano = (await PlanoAsync(org, ct)).ToDictionary(c => c.Id);
                if (mudancas.Any(m => !plano.ContainsKey(m.CategoriaId)))
                {
                    return ResultadoDoOrcamento.NaoEncontrada;
                }

                await store.TravarAsync(org, unit, inicio, ct);
                var atuais = await store.ListarAsync(org, unit, inicio, ct);
                long? Atual(Guid id) => atuais.TryGetValue(id, out var valor) ? valor : null;
                var reais = mudancas.Where(m => Atual(m.CategoriaId) != m.ValorCentavos).ToList();
                if (reais.Count == 0)
                {
                    return ResultadoDoOrcamento.Ok;
                }

                foreach (var m in reais)
                {
                    if (m.ValorCentavos is { } valor)
                    {
                        await store.GravarAsync(org, unit, inicio, m.CategoriaId, valor, request.UserId, clock.UtcNow, ct);
                    }
                    else
                    {
                        await store.RemoverAsync(org, unit, inicio, m.CategoriaId, ct);
                    }
                }

                await store.AnunciarAsync(org, unit, inicio, [.. reais.Where(m => m.ValorCentavos is null).Select(m => m.CategoriaId)], ct);
                await AuditarAsync(
                    request,
                    FinanceiroAuditActions.DefinirOrcamento,
                    inicio,
                    Retrato(reais.Select(m => (plano[m.CategoriaId].Nome, Atual(m.CategoriaId)))),
                    Retrato(reais.Select(m => (plano[m.CategoriaId].Nome, m.ValorCentavos))),
                    ct);
                return ResultadoDoOrcamento.Ok;
            },
            cancellationToken);
    }

    /// <summary>Brings the ceilings of the month before to the categories that have none in <paramref name="mes"/>; what is already filled in is never touched, so repeating it is harmless.</summary>
    public Task<RespostaDaCopia> CopiarDoMesAnteriorAsync(IRequestContext request, DateOnly mes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        var inicio = RegrasDeOrcamento.Mes(mes);
        if (unit == Guid.Empty || !RegrasDeOrcamento.MesValido(inicio))
        {
            return Task.FromResult(new RespostaDaCopia(ResultadoDoOrcamento.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var plano = await PlanoAsync(org, ct);
                await store.TravarAsync(org, unit, inicio, ct);
                var copiar = Copiaveis(plano, await store.ListarAsync(org, unit, inicio.AddMonths(-1), ct), await store.ListarAsync(org, unit, inicio, ct));
                if (copiar.Count == 0)
                {
                    return new RespostaDaCopia(ResultadoDoOrcamento.Ok);
                }

                foreach (var (categoria, valor) in copiar)
                {
                    await store.GravarAsync(org, unit, inicio, categoria.Id, valor, request.UserId, clock.UtcNow, ct);
                }

                await store.AnunciarAsync(org, unit, inicio, [], ct);
                await AuditarAsync(request, FinanceiroAuditActions.CopiarOrcamento, inicio, null, Retrato(copiar.Select(c => (c.Categoria.Nome, (long?)c.Valor))), ct);
                return new RespostaDaCopia(ResultadoDoOrcamento.Ok, copiar.Count);
            },
            cancellationToken);
    }

    private static List<(CategoriaDeDespesa Categoria, long Valor)> Copiaveis(IReadOnlyList<CategoriaDeDespesa> plano, IReadOnlyDictionary<Guid, long> anteriores, IReadOnlyDictionary<Guid, long> atuais) =>
        [.. plano.Where(c => c.Ativo && anteriores.ContainsKey(c.Id) && !atuais.ContainsKey(c.Id)).Select(c => (c, anteriores[c.Id]))];

    private static JsonArray Retrato(IEnumerable<(string Categoria, long? Valor)> itens) =>
        [.. itens.Select(i => (JsonNode)new JsonObject { ["categoria"] = i.Categoria, ["valorCentavos"] = i.Valor })];

    private async Task<IReadOnlyList<CategoriaDeDespesa>> PlanoAsync(Guid org, CancellationToken ct)
    {
        await categorias.GarantirPadroesAsync(org, clock.UtcNow, ct);
        return [.. (await categorias.ListarPlanoAsync(org, ct)).Where(c => RegrasDeOrcamento.GrupoOrcavel(c.Tipo, c.Grupo))];
    }

    private Task AuditarAsync(IRequestContext request, string acao, DateOnly mes, JsonArray? antes, JsonArray depois, CancellationToken ct) =>
        audit.RecordAsync(
            request,
            new AuditEntry
            {
                Action = acao,
                ObjectType = "orcamento",
                ObjectId = mes.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                Before = antes is null ? null : new JsonObject { ["itens"] = antes },
                After = new JsonObject { ["itens"] = depois },
            },
            ct);
}
