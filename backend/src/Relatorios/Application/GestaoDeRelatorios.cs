using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The reports of the organization (F4-0227). The route has already asked the engine for the permission; the unit is always the session's ACTIVE one (never a client value). Reads answer from the
/// read model only (pre-aggregated by day and unit, fed by events), so a heavy query never touches the tables the salão writes to; the rebuild is one unit of work with its audit record.
/// </summary>
public sealed class GestaoDeRelatorios(IUnitOfWork unitOfWork, IRelatoriosStore store, IReconstrutorDeRelatorios reconstrutor, IDiaDoRelatorio dias, IPermissaoDeRelatorios permissoes, IInsumoStore insumos, IAuditLog audit, IClock clock)
{
    /// <summary>The sales of one operating day (the current one when <paramref name="dia"/> is null) of the active unit.</summary>
    public Task<RespostaDeVendas> VendasDoDiaAsync(IRequestContext request, DateOnly? dia, Guid? operadorId, string? metodo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (metodo is not null && !RegrasDeRelatorio.MetodoValido(metodo))
                {
                    return new RespostaDeVendas(ResultadoDoRelatorio.Invalido);
                }

                var unidade = request.Organization.UnitId;
                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var filtro = new FiltroDeVendas(dia ?? hoje, unidade, operadorId, metodo);
                var org = request.Organization.OrganizationId;
                var porMetodo = await store.VendasPorMetodoAsync(org, filtro, ct);
                var porOperador = await store.VendasPorOperadorAsync(org, filtro, ct);
                var (fechadas, canceladas) = await store.ContarComandasAsync(org, filtro, ct);
                var totais = new TotaisDeVendas(porMetodo.Sum(m => m.AplicadoCentavos), porMetodo.Sum(m => m.EstornadoCentavos), porMetodo.Sum(m => m.GorjetaCentavos), porMetodo.Sum(m => m.Pagamentos), porMetodo.Sum(m => m.Estornos), fechadas, canceladas);
                return new RespostaDeVendas(ResultadoDoRelatorio.Ok, new VendasDoDia(filtro.Dia, unidade, RegrasDeRelatorio.Fechado(filtro.Dia, hoje), totais, porMetodo, porOperador));
            },
            cancellationToken);
    }

    /// <summary>The comandas (open, closed, cancelled) of a period, newest first.</summary>
    public Task<RespostaDoHistorico> HistoricoDeComandasAsync(IRequestContext request, DateOnly? de, DateOnly? ate, Guid? operadorId, string? metodo, string? estado, int? limite, int? deslocamento, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if ((metodo is not null && !RegrasDeRelatorio.MetodoValido(metodo)) || (estado is not null && !RegrasDeRelatorio.EstadoDeComandaValido(estado)) || deslocamento < 0)
                {
                    return new RespostaDoHistorico(ResultadoDoRelatorio.Invalido);
                }

                var unidade = request.Organization.UnitId;
                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var inicio = de ?? ate ?? hoje;
                var fim = ate ?? inicio;
                if (!RegrasDeRelatorio.PeriodoValido(inicio, fim))
                {
                    return new RespostaDoHistorico(ResultadoDoRelatorio.Invalido);
                }

                var filtro = new FiltroDeHistorico(inicio, fim, unidade, operadorId, metodo, estado, RegrasDeRelatorio.Limite(limite), deslocamento ?? 0);
                return new RespostaDoHistorico(ResultadoDoRelatorio.Ok, await store.HistoricoAsync(request.Organization.OrganizationId, filtro, ct));
            },
            cancellationToken);
    }

    /// <summary>The cash shifts closed in a period of the active unit: expected, counted and difference per shift and per operator, as the closing wrote them.</summary>
    public Task<RespostaDeCaixa> FechamentoDeCaixaAsync(IRequestContext request, DateOnly? de, DateOnly? ate, Guid? operadorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await PeriodoAsync(request, de, ate, operadorId, ct) is not { } filtro)
                {
                    return new RespostaDeCaixa(ResultadoDoRelatorio.Invalido);
                }

                var turnos = await store.TurnosFechadosAsync(request.Organization.OrganizationId, filtro, ct);
                var porOperador = turnos
                    .GroupBy(t => t.OperadorId)
                    .Select(g => new CaixaPorOperador(g.Key, g.Count(), g.Sum(t => t.EsperadoCentavos), g.Sum(t => t.ContadoCentavos), g.Sum(t => t.DiferencaCentavos)))
                    .OrderBy(o => o.OperadorId)
                    .ToList();
                return new RespostaDeCaixa(ResultadoDoRelatorio.Ok, new FechamentoDeCaixa(filtro.De, filtro.Ate, filtro.UnidadeId, turnos.Sum(t => t.EsperadoCentavos), turnos.Sum(t => t.ContadoCentavos), turnos.Sum(t => t.DiferencaCentavos), porOperador, turnos));
            },
            cancellationToken);
    }

    /// <summary>Courtesies and gifts (of comandas that were not cancelled) and the losses written off the stock, with reason and responsible. The value of a loss is a cost: it needs <c>relatorio:ver-custos</c>.</summary>
    public Task<RespostaDePerdas> PerdasECortesiasAsync(IRequestContext request, DateOnly? de, DateOnly? ate, Guid? responsavelId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await PeriodoAsync(request, de, ate, responsavelId, ct) is not { } filtro)
                {
                    return new RespostaDePerdas(ResultadoDoRelatorio.Invalido);
                }

                var org = request.Organization.OrganizationId;
                var custos = await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct);
                var (totaisC, cortesias) = await store.CortesiasAsync(org, filtro, ct);
                var (totaisP, perdas) = await store.PerdasAsync(org, filtro, ct);
                var nomes = perdas.Count == 0 ? [] : (await insumos.ListarAsync(org, ct)).ToDictionary(i => i.Id);
                var linhas = perdas.Select(p =>
                {
                    var insumo = nomes.GetValueOrDefault(p.InsumoId);
                    return new PerdaDoRelatorio(p.MovimentoId, p.Dia, p.InsumoId, insumo?.Nome ?? "", insumo?.UnidadeBase, p.Quantidade, custos ? p.ValorCentavos : null, p.Motivo, p.ResponsavelId);
                }).ToList();
                return new RespostaDePerdas(ResultadoDoRelatorio.Ok, new PerdasECortesias(filtro.De, filtro.Ate, filtro.UnidadeId, totaisC.Linhas, totaisC.ValorDeTabelaCentavos, totaisP.Linhas, custos ? totaisP.ValorCentavos : null, cortesias, linhas));
            },
            cancellationToken);
    }

    /// <summary>The products sold in a period with the cost frozen when each line was launched. Without <c>relatorio:ver-custos</c> the answer carries quantity and revenue only.</summary>
    public Task<RespostaDeCmv> CmvPorProdutoAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await PeriodoAsync(request, de, ate, null, ct) is not { } filtro)
                {
                    return new RespostaDeCmv(ResultadoDoRelatorio.Invalido);
                }

                var custos = await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct);
                var linhas = await store.CmvAsync(request.Organization.OrganizationId, filtro, ct);
                var produtos = linhas
                    .Select(l => custos
                        ? new CmvDoProduto(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, l.CustoCentavos, RegrasDeRelatorio.MargemCentavos(l.ReceitaCentavos, l.CustoCentavos, l.CustoCompleto), l.CustoCompleto ? RegrasDeRelatorio.CmvEmPontosBase(l.CustoCentavos, l.ReceitaCentavos) : null, l.CustoCompleto)
                        : new CmvDoProduto(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, null, null, null, null))
                    .ToList();
                var receita = linhas.Sum(l => l.ReceitaCentavos);
                var custo = linhas.Sum(l => l.CustoCentavos);
                var completo = linhas.All(l => l.CustoCompleto);
                var resumo = custos
                    ? new CmvPorProduto(filtro.De, filtro.Ate, filtro.UnidadeId, receita, custo, RegrasDeRelatorio.MargemCentavos(receita, custo, completo), completo ? RegrasDeRelatorio.CmvEmPontosBase(custo, receita) : null, produtos)
                    : new CmvPorProduto(filtro.De, filtro.Ate, filtro.UnidadeId, receita, null, null, null, produtos);
                return new RespostaDeCmv(ResultadoDoRelatorio.Ok, resumo);
            },
            cancellationToken);
    }

    /// <summary>The period of a query (today when none is given) in the active unit, or null when it is not valid.</summary>
    private async Task<FiltroDePeriodo?> PeriodoAsync(IRequestContext request, DateOnly? de, DateOnly? ate, Guid? pessoaId, CancellationToken ct)
    {
        var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
        var inicio = de ?? ate ?? hoje;
        var fim = ate ?? inicio;
        return RegrasDeRelatorio.PeriodoValido(inicio, fim) ? new FiltroDePeriodo(inicio, fim, request.Organization.UnitId, pessoaId) : null;
    }

    /// <summary>Rebuilds the read model of the organization from the events. The figures that come out are the same the live consumers would have written.</summary>
    public Task<ResultadoDaReconstrucao> ReconstruirAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var resultado = await reconstrutor.ReconstruirAsync(request.Organization, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.Reconstruir, ObjectType = "relatorio", ObjectId = request.Organization.OrganizationId.ToString("D"), After = new JsonObject { ["eventos"] = resultado.Eventos, ["ignorados"] = resultado.Ignorados } }, ct);
                return resultado;
            },
            cancellationToken);
    }

}
