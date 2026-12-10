using System.Collections.Concurrent;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The live panel (F4-0237). Read only (no audit), from the read model: the sales and the comandas from the report tables, the shifts from the shift table of the read model, the stock warnings from the stock module's
/// public port. The unit comes from the session; the consolidated view sums every unit and needs its own permission. A panel computed for one kind of viewer (<see cref="VarianteDoPainel"/>) in one unit is shared by every
/// open screen of that kind for <see cref="PainelAoVivoOptions.Validade"/>, so the cost of reading does not grow with the screens.
/// </summary>
public sealed class GestaoDoPainelAoVivo(
    IUnitOfWork unitOfWork,
    IPainelAoVivoStore store,
    IAlertaStore alertas,
    IDiaDoRelatorio dias,
    IHoraLocalDoRelatorio horas,
    IPermissaoDeRelatorios permissoes,
    IClock clock,
    PainelAoVivoOptions options)
{
    private const int LinhasDeLista = 5;

    private const int LimiteDoCache = 256;

    private readonly ConcurrentDictionary<(Guid Organizacao, Guid Unidade, VarianteDoPainel Variante), (DateTimeOffset Em, Lazy<Task<PainelAoVivo>> Painel)> _compartilhados = new();

    /// <summary>What the caller may see. Null when the consolidated view was asked and the caller may not have it.</summary>
    public Task<VarianteDoPainel?> VarianteAsync(IRequestContext request, bool consolidado, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<VarianteDoPainel?>(
            request,
            async ct =>
            {
                if (consolidado && !await permissoes.PodeAsync(request, PainelAoVivoPermissions.VerConsolidado, ct))
                {
                    return null;
                }

                return new VarianteDoPainel(
                    consolidado,
                    await permissoes.PodeAsync(request, RelatoriosPermissions.VerVendas, ct),
                    await permissoes.PodeAsync(request, CaixaPermissions.VerTodos, ct),
                    await permissoes.PodeAsync(request, AlertaPermissions.Receber, ct),
                    await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct),
                    await permissoes.PodeAsync(request, ComandaPermissions.Ver, ct),
                    await permissoes.PodeAsync(request, CaixaPermissions.Ver, ct),
                    await permissoes.PodeAsync(request, EstoquePermissions.Ver, ct));
            },
            cancellationToken);
    }

    /// <summary>The panel for that kind of viewer, as computed at most <see cref="PainelAoVivoOptions.Validade"/> ago.</summary>
    public Task<PainelAoVivo> LerAsync(IRequestContext request, VarianteDoPainel variante, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(variante);
        var agora = clock.UtcNow;
        var chave = (request.Organization.OrganizationId, request.Organization.UnitId, variante);
        if (_compartilhados.Count >= LimiteDoCache)
        {
            foreach (var velha in _compartilhados.Where(e => agora - e.Value.Em >= options.Validade).Select(e => e.Key))
            {
                _ = _compartilhados.TryRemove(velha, out _);
            }
        }

        // One computation per key and validity window: the Lazy is forced by whoever wins the dictionary, so a burst of screens (or of AddOrUpdate retries) never reads twice. It is computed on its own (not tied to
        // the first caller's token): the others share the result. A failed or canceled one is replaced by the next call.
        var entrada = _compartilhados.AddOrUpdate(
            chave,
            _ => Nova(request, variante, agora),
            (_, atual) => agora - atual.Em < options.Validade && !(atual.Painel.IsValueCreated && (atual.Painel.Value.IsFaulted || atual.Painel.Value.IsCanceled)) ? atual : Nova(request, variante, agora));
        return entrada.Painel.Value.WaitAsync(cancellationToken);
    }

    private (DateTimeOffset Em, Lazy<Task<PainelAoVivo>> Painel) Nova(IRequestContext request, VarianteDoPainel variante, DateTimeOffset agora) =>
        (agora, new Lazy<Task<PainelAoVivo>>(() => unitOfWork.ExecuteAsync(request, ct => MontarAsync(request, variante, agora, ct), CancellationToken.None), LazyThreadSafetyMode.ExecutionAndPublication));

    private async Task<PainelAoVivo> MontarAsync(IRequestContext request, VarianteDoPainel variante, DateTimeOffset agora, CancellationToken ct)
    {
        var organization = request.Organization;
        var org = organization.OrganizationId;
        Guid? unidade = variante.Consolidado ? null : organization.UnitId;
        var hoje = await dias.DoInstanteAsync(organization, agora, ct);

        FaturamentoDoPainel? faturamento = null;
        ComandasDoPainel? comandas = null;
        if (variante.Vendas)
        {
            var inicioDaHora = RegrasDoPainel.InicioDaHora(agora, await horas.DeslocamentoAsync(organization, agora, ct));
            var lido = await store.FaturamentoAsync(org, unidade, hoje, inicioDaHora, ct);
            faturamento = new FaturamentoDoPainel(lido.DiaCentavos, lido.HoraCentavos, lido.ComandasDaHora, RegrasDeRelatorio.TicketMedio(lido.DiaCentavos, lido.FechadasHoje), null, null, null, null);
            if (variante.Custos)
            {
                var (receita, custo, completo) = await store.CustoDoDiaAsync(org, unidade, hoje, ct);
                faturamento = faturamento with { CustoCentavos = custo, CustoCompleto = completo, CmvPontosBase = completo ? RegrasDeRelatorio.CmvEmPontosBase(custo, receita) : null, LucroEstimadoCentavos = RegrasDeRelatorio.MargemCentavos(receita, custo, completo) };
            }

            var abertas = await store.ComandasAsync(org, unidade, RegrasDoPainel.ParadaAntesDe(agora), LinhasDeLista, ct);
            comandas = new ComandasDoPainel(abertas.Abertas, abertas.Paradas, lido.FechadasHoje, [.. abertas.MaisAntigas.Select(l => new ComandaDoPainel(l.ComandaId, l.Numero, l.GarcomId, l.AbertaEm, RegrasDeDashboard.Minutos(l.AbertaEm, agora)))], variante.AtalhoComandas ? "/salao" : null);
        }

        CaixaDoPainel? caixa = null;
        if (variante.Caixa)
        {
            var lido = await store.CaixaAsync(org, unidade, ct);
            caixa = new CaixaDoPainel(lido.Abertos, lido.DivergenciasPendentes, lido.AbertoDesde, variante.AtalhoCaixa ? "/salao/caixa" : null);
        }

        EstoqueCriticoDoPainel? estoque = null;
        if (variante.Estoque)
        {
            var avisos = unidade is { } u ? [.. (await alertas.AvisosAsync(org, u, ct)).Select(a => new AvisoDaUnidade(u, a))] : await alertas.AvisosDaOrganizacaoAsync(org, ct);
            estoque = new EstoqueCriticoDoPainel(avisos.Count, [.. avisos.Take(LinhasDeLista).Select(a => new ItemCriticoDoPainel(a.UnidadeId, a.Aviso.InsumoId, a.Aviso.Nome, a.Aviso.UnidadeBase, a.Aviso.Disponivel, a.Aviso.Limite))], variante.AtalhoEstoque ? "/gestao/estoque" : null);
        }

        return new PainelAoVivo(agora, hoje, variante.Consolidado, unidade, faturamento, comandas, caixa, estoque);
    }
}
