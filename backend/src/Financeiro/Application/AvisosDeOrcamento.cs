using System.Globalization;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Events;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Financeiro.Application;

/// <summary>One month (its first day) of one unit.</summary>
public sealed record MesDaUnidade(Guid UnidadeId, DateOnly Mes);

/// <summary>
/// Something moved what was spent or the ceiling of these months: a bill was created, changed, cancelled or split, or a budget was edited. It only says WHERE to look; who hears it reads the numbers as they are now, so
/// order and repetition do not matter. <paramref name="SemOrcamento"/>: the categories whose ceiling was taken away.
/// </summary>
public sealed record DespesasMudaram(Guid EventId, IReadOnlyList<MesDaUnidade> Meses, IReadOnlyList<Guid>? SemOrcamento = null) : IDomainEvent
{
    public const string Type = "financeiro.despesas-mudaram";

    public string EventType => Type;
}

/// <summary>
/// Tells who sees the budget that a category reached 80% or 100% of the month (F4-0371). One notice per band, month and category, whatever is redelivered; reaching 100% replaces the notice of 80%, and going back below a
/// band ends its notice. It never blocks a bill. A unit with the area switched off is not told.
/// </summary>
public sealed class AvisosDeOrcamento(IUnitOfWork unitOfWork, IOrcamentoStore store, ICategoriaDeDespesaStore categorias, IDespesasPagasStore despesas, IAvisos avisos, IFuncionalidades funcionalidades)
{
    /// <summary>The key of the area in the platform's catalog.</summary>
    public const string Area = "orcamento";

    public const string Link = "/financeiro?aba=orcamento";

    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    public static string Fato(Guid unidadeId, DateOnly mes, Guid categoriaId) =>
        string.Create(CultureInfo.InvariantCulture, $"orcamento:{unidadeId:D}:{mes:yyyy-MM}:{categoriaId:D}");

    /// <summary>Judges the given months of the unit against the numbers as they are now. <paramref name="semOrcamento"/>: the categories whose ceiling was taken away.</summary>
    public async Task AvaliarAsync(OrganizationContext unidade, IReadOnlyCollection<DateOnly> meses, IReadOnlyList<Guid> semOrcamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(meses);
        if (!(await funcionalidades.LigadasAsync(unidade.OrganizationId, unidade.UnitId, cancellationToken)).Contains(Area))
        {
            return;
        }

        // Always in the same order: two events about the same months never hold each other's lock.
        foreach (var mes in meses.Distinct().Order())
        {
            await AvaliarAsync(unidade, mes, semOrcamento, cancellationToken);
        }
    }

    private Task AvaliarAsync(OrganizationContext unidade, DateOnly mes, IReadOnlyList<Guid> semOrcamento, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                var (org, unit) = (unidade.OrganizationId, unidade.UnitId);

                // Lock first, read second: of two deliveries at once, the later one sees what the earlier one saw or something newer.
                await store.TravarAsync(org, unit, mes, ct);
                var orcados = await store.ListarAsync(org, unit, mes, ct);
                foreach (var categoria in semOrcamento.Where(c => !orcados.ContainsKey(c)))
                {
                    await EncerrarAsync(unidade, Fato(unit, mes, categoria), ct);
                }

                if (orcados.Count == 0)
                {
                    return;
                }

                var gastos = await despesas.GastosDoMesAsync(org, unit, mes, ct);
                var plano = (await categorias.ListarPlanoAsync(org, ct)).ToDictionary(c => c.Id);
                foreach (var (id, orcado) in orcados)
                {
                    var fato = Fato(unit, mes, id);
                    var gasto = gastos.GetValueOrDefault(id);
                    var categoria = plano[id];
                    var faixa = RegrasDeOrcamento.GrupoOrcavel(categoria.Tipo, categoria.Grupo) ? RegrasDeOrcamento.Faixa(gasto, orcado) : 0;
                    if (faixa == 0)
                    {
                        await EncerrarAsync(unidade, fato, ct);
                        continue;
                    }

                    var (tipo, outro, titulo) = faixa == RegrasDeOrcamento.FaixaDoLimite
                        ? (TiposDoAviso.OrcamentoEstourado, TiposDoAviso.OrcamentoPertoDoLimite, "Orçamento no limite")
                        : (TiposDoAviso.OrcamentoPertoDoLimite, TiposDoAviso.OrcamentoEstourado, "Orçamento perto do limite");
                    await avisos.EncerrarAsync(unidade, outro, fato, ct);
                    await avisos.PublicarAsync(unidade, new PedidoDeAviso(tipo, fato, unit, titulo, Texto(categoria.Nome, gasto, orcado, mes), Link), ct);
                }
            },
            cancellationToken);

    private async Task EncerrarAsync(OrganizationContext unidade, string fato, CancellationToken ct)
    {
        await avisos.EncerrarAsync(unidade, TiposDoAviso.OrcamentoPertoDoLimite, fato, ct);
        await avisos.EncerrarAsync(unidade, TiposDoAviso.OrcamentoEstourado, fato, ct);
    }

    private static string Texto(string categoria, long gasto, long orcado, DateOnly mes) =>
        string.Create(Brasil, $"{categoria}: {gasto / 100m:C} de {orcado / 100m:C} em {mes:MMMM 'de' yyyy} ({RegrasDeOrcamento.Percentual(gasto, orcado)}%)");
}

/// <summary>What each category spent in a month, for the screen and for the notices alike.</summary>
public static class GastosDoOrcamento
{
    /// <summary>The same read as the DRE by accrual, split among units included.</summary>
    public static async Task<IReadOnlyDictionary<Guid, long>> GastosDoMesAsync(this IDespesasPagasStore despesas, Guid organizationId, Guid unitId, DateOnly mes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(despesas);
        return (await despesas.LinhasAsync(organizationId, [unitId], mes, RegrasDeOrcamento.UltimoDia(mes), true, cancellationToken))
            .GroupBy(l => l.CategoriaId).ToDictionary(g => g.Key, g => g.Sum(l => l.ValorCentavos));
    }
}
