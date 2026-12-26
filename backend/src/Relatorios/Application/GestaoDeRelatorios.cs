using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The reports of the organization (F4-0227). The route has already asked the engine for the permission; the unit is always the session's ACTIVE one (never a client value). Reads answer from the
/// read model only (pre-aggregated by day and unit, fed by events), so a heavy query never touches the tables the salão writes to; the rebuild is one unit of work with its audit record.
/// </summary>
public sealed class GestaoDeRelatorios(IUnitOfWork unitOfWork, IRelatoriosStore store, IReconstrutorDeRelatorios reconstrutor, IDiaDoRelatorio dias, IPermissaoDeRelatorios permissoes, IInsumoStore insumos, ICategoriasDoRelatorio categorias, INomesDeContas nomes, IDespesasPagasStore despesas, IAgregadosStore unidadesStore, IHistoricoLegadoStore legado, ILeituraDeCmvReal cmvReal, IAuditLog audit, IClock clock)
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

                // The imported day (F4-0254) is the old system's total of that day; a filter by operator or method cannot cut it, so then it is reported as not covered instead of being dropped silently.
                var estreito = operadorId is not null || metodo is not null;
                var diasImportados = await legado.DiasDoPeriodoAsync(org, unidade, filtro.Dia, filtro.Dia, ct);
                var temNovo = porMetodo.Count > 0 || fechadas + canceladas > 0;
                DiaLegado? importado = null;
                OrigemDoPeriodo origem;
                var ticketIndisponivel = false;
                if (estreito)
                {
                    origem = OrigemDoPeriodo.NaoCobre(diasImportados, MotivosDeLegado.Filtro);
                }
                else
                {
                    // A day the new system also has sales on counts only those: the imported total stays out and the answer lists the day.
                    var dia = diasImportados.SingleOrDefault();
                    var motivos = new List<string>();
                    if (dia is { EmConflito: false })
                    {
                        importado = await legado.DiaAsync(org, unidade, filtro.Dia, ct);
                        ticketIndisponivel = dia.Comandas is null;
                        if (ticketIndisponivel)
                        {
                            motivos.Add(MotivosDeLegado.SemComandas);
                        }

                        if (DimensoesDoLegado.Todas.Any(d => !dia.Tem(d)))
                        {
                            motivos.Add(MotivosDeLegado.SemAbertura);
                        }
                    }

                    origem = OrigemDoPeriodo.Incluido(diasImportados, temNovo, motivos);
                }

                var totais = new TotaisDeVendas(porMetodo.Sum(m => m.AplicadoCentavos) + (importado?.TotalCentavos ?? 0), porMetodo.Sum(m => m.EstornadoCentavos), porMetodo.Sum(m => m.GorjetaCentavos), porMetodo.Sum(m => m.Pagamentos), porMetodo.Sum(m => m.Estornos), fechadas + (importado?.Comandas ?? 0), canceladas, ticketIndisponivel);
                var detalhe = importado is null ? null : new VendasLegadasDoDia(importado.TotalCentavos, importado.Comandas, Ordenadas(importado, DimensoesDoLegado.Produto), Ordenadas(importado, DimensoesDoLegado.Metodo), Ordenadas(importado, DimensoesDoLegado.Garcom), [.. DimensoesDoLegado.Todas.Where(d => importado.Linhas.All(l => l.Dimensao != d))]);
                return new RespostaDeVendas(ResultadoDoRelatorio.Ok, new VendasDoDia(filtro.Dia, unidade, RegrasDeRelatorio.Fechado(filtro.Dia, hoje), totais, porMetodo, porOperador, origem, detalhe));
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
                var pagina = await store.HistoricoAsync(request.Organization.OrganizationId, filtro, ct);
                var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(request.Organization.OrganizationId, unidade, inicio, fim, ct), MotivosDeLegado.SemDados);
                return new RespostaDoHistorico(ResultadoDoRelatorio.Ok, pagina with { Origem = origem });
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
                var origem = await SemDadosLegadosAsync(request, filtro, ct);
                return new RespostaDeCaixa(ResultadoDoRelatorio.Ok, new FechamentoDeCaixa(filtro.De, filtro.Ate, filtro.UnidadeId, turnos.Sum(t => t.EsperadoCentavos), turnos.Sum(t => t.ContadoCentavos), turnos.Sum(t => t.DiferencaCentavos), porOperador, turnos, origem));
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
                return new RespostaDePerdas(ResultadoDoRelatorio.Ok, new PerdasECortesias(filtro.De, filtro.Ate, filtro.UnidadeId, totaisC.Linhas, totaisC.ValorDeTabelaCentavos, totaisP.Linhas, custos ? totaisP.ValorCentavos : null, cortesias, linhas, await SemDadosLegadosAsync(request, filtro, ct)));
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
                var origem = await SemDadosLegadosAsync(request, filtro, ct);
                var resumo = custos
                    ? new CmvPorProduto(filtro.De, filtro.Ate, filtro.UnidadeId, receita, custo, RegrasDeRelatorio.MargemCentavos(receita, custo, completo), completo ? RegrasDeRelatorio.CmvEmPontosBase(custo, receita) : null, produtos, origem)
                    : new CmvPorProduto(filtro.De, filtro.Ate, filtro.UnidadeId, receita, null, null, null, produtos, origem);
                return new RespostaDeCmv(ResultadoDoRelatorio.Ok, resumo);
            },
            cancellationToken);
    }

    /// <summary>The CMV theoretical x real per item between two approved counts of the active unit (the end is today when there is no final count). The route asked for <c>relatorio:ver-custos</c>.</summary>
    public Task<RespostaDoCmvTeoricoXReal> CmvTeoricoXRealAsync(IRequestContext request, Guid contagemInicialId, Guid? contagemFinalId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization;
                if (await cmvReal.LerAsync(org.OrganizationId, org.UnitId, contagemInicialId, contagemFinalId, ct) is not { } leitura)
                {
                    return new RespostaDoCmvTeoricoXReal(ResultadoDoRelatorio.Invalido);
                }

                var catalogo = (await insumos.ListarAsync(org.OrganizationId, ct)).ToDictionary(i => i.Id);
                var linhas = leitura.Linhas
                    .Select(l =>
                    {
                        var insumo = catalogo.GetValueOrDefault(l.InsumoId);
                        var (nome, categoria, unidade) = (insumo?.Nome ?? "", insumo?.Categoria ?? "", insumo?.UnidadeBase);
                        if (!l.ComContagemInicial || !l.ComContagemFinal)
                        {
                            return new InsumoNoCmvReal(l.InsumoId, nome, categoria, unidade, true, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
                        }

                        var r = RegrasDeCmvReal.Calcular(new BaseDoCmvReal(l.SaldoInicialQuantidade, l.SaldoInicialCentavos, l.EntradasQuantidade, l.EntradasCentavos, l.SaldoFinalQuantidade, l.SaldoFinalCentavos, l.TeoricoQuantidade, l.TeoricoCentavos, l.PerdasQuantidade, l.PerdasCentavos));
                        return new InsumoNoCmvReal(l.InsumoId, nome, categoria, unidade, false, l.SaldoInicialQuantidade, l.SaldoInicialCentavos, l.EntradasQuantidade, l.EntradasCentavos, l.SaldoFinalQuantidade, l.SaldoFinalCentavos, l.TeoricoQuantidade, l.TeoricoCentavos, r.RealQuantidade, r.RealCentavos, l.PerdasQuantidade, l.PerdasCentavos, r.NaoExplicadaQuantidade, r.NaoExplicadaCentavos);
                    })
                    .OrderBy(i => i.SemContagem).ThenBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.InsumoId)
                    .ToList();
                var contados = linhas.Where(i => !i.SemContagem).ToList();
                var categorias = contados
                    .GroupBy(i => i.Categoria)
                    .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                    .Select(g => new CategoriaNoCmvReal(g.Key, g.Count(), g.Sum(i => i.TeoricoCentavos!.Value), g.Sum(i => i.RealCentavos!.Value), g.Sum(i => i.PerdasCentavos!.Value), g.Sum(i => i.NaoExplicadaCentavos!.Value)))
                    .ToList();
                return new RespostaDoCmvTeoricoXReal(ResultadoDoRelatorio.Ok, new CmvTeoricoXReal(org.UnitId, contagemInicialId, contagemFinalId, leitura.Inicio, leitura.Fim, categorias.Sum(c => c.TeoricoCentavos), categorias.Sum(c => c.RealCentavos), categorias.Sum(c => c.PerdasCentavos), categorias.Sum(c => c.NaoExplicadaCentavos), categorias, linhas));
            },
            cancellationToken);
    }

    /// <summary>Menu engineering (popularity x margin) over the CMV lines of the period; products without a complete cost go to a separate list. Refused without <c>relatorio:ver-custos</c>.</summary>
    public Task<RespostaDeEngenhariaDeCardapio> EngenhariaDeCardapioAsync(IRequestContext request, DateOnly? de, DateOnly? ate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct))
                {
                    return new RespostaDeEngenhariaDeCardapio(ResultadoDoRelatorio.Negado);
                }

                if (await PeriodoAsync(request, de, ate, null, ct) is not { } filtro)
                {
                    return new RespostaDeEngenhariaDeCardapio(ResultadoDoRelatorio.Invalido);
                }

                var linhas = await store.CmvAsync(request.Organization.OrganizationId, filtro, ct);
                var matriz = EngenhariaDeCardapio.Classificar(linhas.Select(l => new EntradaDeCardapio(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, l.CustoCentavos, l.CustoCompleto)));
                var origem = await SemDadosLegadosAsync(request, filtro, ct);
                return new RespostaDeEngenhariaDeCardapio(ResultadoDoRelatorio.Ok, new EngenhariaDeCardapioDoPeriodo(filtro.De, filtro.Ate, filtro.UnidadeId, matriz, origem));
            },
            cancellationToken);
    }

    /// <summary>The sales per waiter of a period with the same-length period before it, for the comparison.</summary>
    public Task<RespostaDeVendasPorGarcom> VendasPorGarcomAsync(IRequestContext request, ConsultaDeVendas consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await FiltroDeVendasAsync(request, consulta, ct) is { } filtro
                ? new RespostaDeVendasPorGarcom(ResultadoDoRelatorio.Ok, await PorGarcomAsync(request, filtro, ct))
                : new RespostaDeVendasPorGarcom(ResultadoDoRelatorio.Invalido),
            cancellationToken);
    }

    /// <summary>The products sold in a period, ranked by quantity or by revenue, with the same-length period before it.</summary>
    public Task<RespostaDeVendasPorProduto> VendasPorProdutoAsync(IRequestContext request, ConsultaDeVendas consulta, string? ordem, int? limite, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => (ordem is null || RegrasDeRelatorio.OrdemDeProdutoValida(ordem)) && await FiltroDeVendasAsync(request, consulta, ct) is { } filtro
                ? new RespostaDeVendasPorProduto(ResultadoDoRelatorio.Ok, await PorProdutoAsync(request, filtro, ordem ?? RegrasDeRelatorio.OrdemPorQuantidade, RegrasDeRelatorio.Limite(limite), ct))
                : new RespostaDeVendasPorProduto(ResultadoDoRelatorio.Invalido),
            cancellationToken);
    }

    /// <summary>The comandas closed by weekday and hour, and the busiest slot.</summary>
    public Task<RespostaDePico> PicoDeVendasAsync(IRequestContext request, ConsultaDeVendas consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await FiltroDeVendasAsync(request, consulta, ct) is { } filtro
                ? new RespostaDePico(ResultadoDoRelatorio.Ok, await PicoAsync(request, filtro, ct))
                : new RespostaDePico(ResultadoDoRelatorio.Invalido),
            cancellationToken);
    }

    /// <summary>
    /// A sales report as CSV. Needs <c>relatorio:exportar</c> (the route) AND the permission to see the report (here). The audit record is written FIRST, in the same unit of work: the reads that follow put the
    /// transaction in read-only mode, so nothing could be written after them; if a read fails the record rolls back with the rest, so only an export that was delivered is on the trail.
    /// </summary>
    public Task<RespostaDeExportacao> ExportarAsync(IRequestContext request, string? relatorio, ConsultaDeVendas consulta, string? ordem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (relatorio is not (RelatoriosExportaveis.VendasPorGarcom or RelatoriosExportaveis.VendasPorProduto or RelatoriosExportaveis.PicoDeVendas) || (ordem is not null && !RegrasDeRelatorio.OrdemDeProdutoValida(ordem)))
                {
                    return new RespostaDeExportacao(ResultadoDoRelatorio.Invalido);
                }

                if (!await permissoes.PodeAsync(request, RelatoriosPermissions.VerVendas, ct))
                {
                    return new RespostaDeExportacao(ResultadoDoRelatorio.Negado);
                }

                if (await FiltroDeVendasAsync(request, consulta, ct) is not { } filtro)
                {
                    return new RespostaDeExportacao(ResultadoDoRelatorio.Invalido);
                }

                var depois = new JsonObject { ["relatorio"] = relatorio, ["de"] = filtro.De.ToString("O", CultureInfo.InvariantCulture), ["ate"] = filtro.Ate.ToString("O", CultureInfo.InvariantCulture), ["unidadeId"] = filtro.UnidadeId.ToString("D") };
                if (filtro.GarcomId is { } garcom)
                {
                    depois["garcomId"] = garcom.ToString("D");
                }

                if (filtro.Metodo is { } metodo)
                {
                    depois["metodo"] = metodo;
                }

                if (consulta.CategoriaId is { } categoria)
                {
                    depois["categoriaId"] = categoria.ToString("D");
                }

                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.Exportar, ObjectType = "relatorio", ObjectId = request.Organization.OrganizationId.ToString("D"), After = depois }, ct);
                var contas = await nomes.ListarAsync(request.Organization, ct);
                var csv = relatorio switch
                {
                    RelatoriosExportaveis.VendasPorGarcom => CsvDeGarcons(await PorGarcomAsync(request, filtro, ct), contas),
                    RelatoriosExportaveis.VendasPorProduto => CsvDeProdutos(await PorProdutoAsync(request, filtro, ordem ?? RegrasDeRelatorio.OrdemPorQuantidade, int.MaxValue, ct)),
                    _ => CsvDePico(await PicoAsync(request, filtro, ct)),
                };
                return new RespostaDeExportacao(ResultadoDoRelatorio.Ok, new ArquivoCsv(string.Create(CultureInfo.InvariantCulture, $"{relatorio}_{filtro.De:yyyy-MM-dd}_{filtro.Ate:yyyy-MM-dd}.csv"), csv));
            },
            cancellationToken);
    }


    /// <summary>
    /// The management income statement of a period (default today) with the period just before it and the same dates a year before (F4-0230, F4-0304). Revenue is accrual (closed comandas by closing day, less the refunds of the
    /// period), CMV the frozen cost of the CMV report; the expenses follow the regime of the query (cash by default: paid in the period, reversed payments out; or the accrual date of the bill), split among the units by each bill's split.
    /// The route asked for <c>financeiro:ver-dre</c>; CMV, margin and result also need <c>relatorio:ver-custos</c>; more than the session's unit needs <c>relatorio:ver-todas-unidades</c>.
    /// </summary>
    public Task<RespostaDoDre> DreAsync(IRequestContext request, DateOnly? de, DateOnly? ate, ConsultaDoDre consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(consulta);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await PeriodoAsync(request, de, ate, null, ct) is not { } filtro || !RegrasDeDre.RegimeValido(consulta.Regime))
                {
                    return new RespostaDoDre(ResultadoDoRelatorio.Invalido);
                }

                var (unidades, resultado) = await UnidadesDoDreAsync(request, consulta, ct);
                if (resultado != ResultadoDoRelatorio.Ok)
                {
                    return new RespostaDoDre(resultado);
                }

                var competencia = consulta.Regime == RegrasDeDre.Competencia;
                var custos = await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct);
                var (deAnt, ateAnt) = RegrasDeRelatorio.PeriodoAnterior(filtro.De, filtro.Ate);
                var (deAno, ateAno) = RegrasDeDre.PeriodoDoAnoAnterior(filtro.De, filtro.Ate);
                var atual = await PeriodosDoDreAsync(request, unidades.Keys.ToList(), filtro.De, filtro.Ate, competencia, custos, ct);
                var anterior = await PeriodosDoDreAsync(request, unidades.Keys.ToList(), deAnt, ateAnt, competencia, custos, ct);
                var anoAnterior = await PeriodosDoDreAsync(request, unidades.Keys.ToList(), deAno, ateAno, competencia, custos, ct);
                var porUnidade = unidades.Count > 1 ? unidades.Select(u => new UnidadeNoDre(u.Key, u.Value, atual[u.Key])).OrderBy(u => u.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.UnidadeId).ToList() : [];
                return new RespostaDoDre(
                    ResultadoDoRelatorio.Ok,
                    new DreGerencial(filtro.UnidadeId, "competencia", competencia ? RegrasDeDre.Competencia : RegrasDeDre.Caixa, Somar(filtro.De, filtro.Ate, atual.Values), Somar(deAnt, ateAnt, anterior.Values), Somar(deAno, ateAno, anoAnterior.Values), [.. unidades.Keys.Order()], porUnidade));
            },
            cancellationToken);
    }

    /// <summary>What one line of the DRE is made of: the entries that add up to the value it shows. <paramref name="linha"/> is <c>despesas:&lt;grupo&gt;</c>, <c>taxas-de-operadora</c> or <c>cmv</c> (the last needs <c>relatorio:ver-custos</c>).</summary>
    public Task<RespostaDaComposicao> ComposicaoDoDreAsync(IRequestContext request, DateOnly? de, DateOnly? ate, ConsultaDoDre consulta, string? linha, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(consulta);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await PeriodoAsync(request, de, ate, null, ct) is not { } filtro || !RegrasDeDre.RegimeValido(consulta.Regime) || string.IsNullOrWhiteSpace(linha))
                {
                    return new RespostaDaComposicao(ResultadoDoRelatorio.Invalido);
                }

                var (unidades, resultado) = await UnidadesDoDreAsync(request, consulta, ct);
                if (resultado != ResultadoDoRelatorio.Ok)
                {
                    return new RespostaDaComposicao(resultado);
                }

                var org = request.Organization.OrganizationId;
                var ids = unidades.Keys.ToList();
                List<ItemDaComposicao> itens;
                if (linha.StartsWith("despesas:", StringComparison.Ordinal))
                {
                    var grupo = linha["despesas:".Length..];
                    var linhas = await despesas.LinhasAsync(org, ids, filtro.De, filtro.Ate, consulta.Regime == RegrasDeDre.Competencia, ct);
                    itens = [.. linhas.Where(l => l.Grupo == grupo).OrderBy(l => l.Data).ThenBy(l => l.ContaId).Select(l => new ItemDaComposicao(l.UnidadeId, l.Descricao, l.Categoria, l.Data, l.ValorCentavos))];
                }
                else if (linha == "taxas-de-operadora")
                {
                    itens = [.. (await despesas.TaxasAsync(org, ids, filtro.De, filtro.Ate, ct)).Select(t => new ItemDaComposicao(t.UnidadeId, t.Operadora, t.Metodo, t.Dia, t.TaxaCentavos))];
                }
                else if (linha == "cmv" && await permissoes.PodeAsync(request, RelatoriosPermissions.VerCustos, ct))
                {
                    itens = [];
                    foreach (var unidade in ids)
                    {
                        itens.AddRange((await store.CmvAsync(org, filtro with { UnidadeId = unidade }, ct)).Where(l => l.CustoCentavos != 0).Select(l => new ItemDaComposicao(unidade, l.ProdutoNome, null, null, l.CustoCentavos)));
                    }
                }
                else
                {
                    return new RespostaDaComposicao(linha == "cmv" ? ResultadoDoRelatorio.Negado : ResultadoDoRelatorio.Invalido);
                }

                return new RespostaDaComposicao(ResultadoDoRelatorio.Ok, new ComposicaoDaLinha(linha, itens.Sum(i => i.ValorCentavos), itens));
            },
            cancellationToken);
    }

    /// <summary>The units of a DRE query with their names: the session's unit when none is asked; any other needs <c>relatorio:ver-todas-unidades</c> and must belong to the organization.</summary>
    private async Task<(Dictionary<Guid, string> Unidades, ResultadoDoRelatorio Resultado)> UnidadesDoDreAsync(IRequestContext request, ConsultaDoDre consulta, CancellationToken ct)
    {
        var propria = request.Organization.UnitId;
        var pedidas = consulta.Unidades is { Count: > 0 } ? consulta.Unidades.Distinct().ToList() : [propria];
        if (pedidas.Count > 1 || pedidas[0] != propria)
        {
            if (!await permissoes.PodeAsync(request, RelatoriosPermissions.VerTodasUnidades, ct))
            {
                return ([], ResultadoDoRelatorio.Negado);
            }
        }

        var todas = (await unidadesStore.UnidadesAsync(request.Organization.OrganizationId, ct)).ToDictionary(u => u.UnidadeId, u => u.Nome);
        return pedidas.All(todas.ContainsKey) ? (pedidas.ToDictionary(u => u, u => todas[u]), ResultadoDoRelatorio.Ok) : ([], ResultadoDoRelatorio.Invalido);
    }

    /// <summary>The filter of a sales report in the active unit, or null when it is not valid (a method that is not a key, a period out of bounds, a category that does not exist).</summary>
    private async Task<FiltroDeVendasDoPeriodo?> FiltroDeVendasAsync(IRequestContext request, ConsultaDeVendas consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        if (consulta.Metodo is not null && !RegrasDeRelatorio.MetodoValido(consulta.Metodo))
        {
            return null;
        }

        var periodo = await PeriodoAsync(request, consulta.De, consulta.Ate, consulta.GarcomId, ct);
        if (periodo is null)
        {
            return null;
        }

        IReadOnlyList<Guid>? produtos = null;
        if (consulta.CategoriaId is { } categoria)
        {
            produtos = await categorias.ProdutosDaCategoriaAsync(request.Organization, categoria, ct);
            if (produtos is null)
            {
                return null;
            }
        }

        return new FiltroDeVendasDoPeriodo(periodo.De, periodo.Ate, periodo.UnidadeId, consulta.GarcomId, consulta.Metodo, produtos);
    }

    private static FiltroDeVendasDoPeriodo Anterior(FiltroDeVendasDoPeriodo filtro)
    {
        var (de, ate) = RegrasDeRelatorio.PeriodoAnterior(filtro.De, filtro.Ate);
        return filtro with { De = de, Ate = ate };
    }

    /// <summary>The report cannot carry the days imported from the old system (cash shifts, frozen cost and paid expenses are not in its summary): says so when the period has any, so the figures are not read as complete.</summary>
    private async Task<OrigemDoPeriodo> SemDadosLegadosAsync(IRequestContext request, FiltroDePeriodo filtro, CancellationToken ct) =>
        OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(request.Organization.OrganizationId, filtro.UnidadeId, filtro.De, filtro.Ate, ct), MotivosDeLegado.SemDados);

    /// <summary>A filter by waiter, method or category cuts the report by something the imported daily totals cannot be cut by.</summary>
    private static bool Estreita(FiltroDeVendasDoPeriodo filtro) => filtro.GarcomId is not null || filtro.Metodo is not null || filtro.ProdutoIds is not null;

    private static List<LinhaLegada> Ordenadas(DiaLegado dia, string dimensao) => [.. dia.Linhas.Where(l => l.Dimensao == dimensao).OrderByDescending(l => l.ValorCentavos).ThenBy(l => l.NomeChave, StringComparer.Ordinal)];

    private sealed record GarcomMesclado(Guid? GarcomId, string? Nome, int Comandas, long TotalCentavos, long Itens, long ReceitaDosItensCentavos, int ComandasLegado, long TotalLegadoCentavos, bool TemNovo, bool TemLegado);

    private sealed record ProdutoMesclado(Guid ProdutoId, string ProdutoNome, long Quantidade, long ReceitaCentavos, long QuantidadeLegado, long ReceitaLegadoCentavos, bool TemNovo, bool TemLegado);

    /// <summary>The waiters of a period: the new system's and, when the period has imported days and the filter allows, the old system's (a waiter that both know is ONE line; a name that matched no account stays a text line).</summary>
    private async Task<(List<GarcomMesclado> Linhas, OrigemDoPeriodo Origem)> GarconsDoPeriodoAsync(Guid org, FiltroDeVendasDoPeriodo filtro, CancellationToken ct)
    {
        var novos = await store.VendasPorGarcomAsync(org, filtro, ct);
        var linhas = novos.Select(l => new GarcomMesclado(l.GarcomId, null, l.Comandas, l.TotalCentavos, l.Itens, l.ReceitaDosItensCentavos, 0, 0, true, false)).ToList();
        var dias = await legado.DiasDoPeriodoAsync(org, filtro.UnidadeId, filtro.De, filtro.Ate, ct);
        if (dias.Count == 0)
        {
            return (linhas, OrigemDoPeriodo.Sem);
        }

        if (Estreita(filtro))
        {
            return (linhas, OrigemDoPeriodo.NaoCobre(dias, MotivosDeLegado.Filtro));
        }

        var incluidos = dias.Where(d => !d.EmConflito).ToList();
        var motivos = new List<string>();
        if (incluidos.Any(d => !d.TemGarcons))
        {
            motivos.Add(MotivosDeLegado.SemAbertura);
        }

        // Imported money of a waiter without a number of comandas: neither the line nor the total has an average ticket.
        var semComandas = incluidos.Any(d => d.GarconsSemComandas);
        if (semComandas)
        {
            motivos.Add(MotivosDeLegado.SemComandas);
        }

        foreach (var l in await legado.SomaPorDimensaoAsync(org, filtro.UnidadeId, filtro.De, filtro.Ate, DimensoesDoLegado.Garcom, ct))
        {
            var comandas = checked((int)l.Quantidade);
            var i = l.ReferenciaId is { } id ? linhas.FindIndex(x => x.GarcomId == id) : -1;
            if (i >= 0)
            {
                var x = linhas[i];
                linhas[i] = x with { Comandas = x.Comandas + comandas, TotalCentavos = x.TotalCentavos + l.ValorCentavos, ComandasLegado = comandas, TotalLegadoCentavos = l.ValorCentavos, TemLegado = true };
            }
            else
            {
                linhas.Add(new GarcomMesclado(l.ReferenciaId, l.Nome, comandas, l.ValorCentavos, 0, 0, comandas, l.ValorCentavos, false, true));
            }
        }

        return ([.. linhas.OrderByDescending(l => l.TotalCentavos)], OrigemDoPeriodo.Incluido(dias, novos.Count > 0, motivos));
    }

    private async Task<(List<ProdutoMesclado> Linhas, OrigemDoPeriodo Origem)> ProdutosDoPeriodoAsync(Guid org, FiltroDeVendasDoPeriodo filtro, CancellationToken ct)
    {
        var novos = await store.VendasPorProdutoAsync(org, filtro, ct);
        var linhas = novos.Select(l => new ProdutoMesclado(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, 0, 0, true, false)).ToList();
        var dias = await legado.DiasDoPeriodoAsync(org, filtro.UnidadeId, filtro.De, filtro.Ate, ct);
        if (dias.Count == 0)
        {
            return (linhas, OrigemDoPeriodo.Sem);
        }

        if (Estreita(filtro))
        {
            return (linhas, OrigemDoPeriodo.NaoCobre(dias, MotivosDeLegado.Filtro));
        }

        var motivos = dias.Any(d => !d.EmConflito && !d.TemProdutos) ? new List<string> { MotivosDeLegado.SemAbertura } : [];
        foreach (var l in await legado.SomaPorDimensaoAsync(org, filtro.UnidadeId, filtro.De, filtro.Ate, DimensoesDoLegado.Produto, ct))
        {
            var i = l.ReferenciaId is { } id ? linhas.FindIndex(x => x.ProdutoId == id) : -1;
            if (i >= 0)
            {
                var x = linhas[i];
                linhas[i] = x with { Quantidade = x.Quantidade + l.Quantidade, ReceitaCentavos = x.ReceitaCentavos + l.ValorCentavos, QuantidadeLegado = l.Quantidade, ReceitaLegadoCentavos = l.ValorCentavos, TemLegado = true };
            }
            else
            {
                linhas.Add(new ProdutoMesclado(l.ReferenciaId ?? Guid.Empty, l.Nome, l.Quantidade, l.ValorCentavos, l.Quantidade, l.ValorCentavos, false, true));
            }
        }

        return (linhas, OrigemDoPeriodo.Incluido(dias, novos.Count > 0, motivos));
    }

    private async Task<VendasPorGarcom> PorGarcomAsync(IRequestContext request, FiltroDeVendasDoPeriodo filtro, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var (atuais, origem) = await GarconsDoPeriodoAsync(org, filtro, ct);
        var anteriorFiltro = Anterior(filtro);
        var (anteriores, origemAnterior) = await GarconsDoPeriodoAsync(org, anteriorFiltro, ct);
        var (comandas, total, itens, receita) = (atuais.Sum(l => l.Comandas), atuais.Sum(l => l.TotalCentavos), atuais.Sum(l => l.Itens), atuais.Sum(l => l.ReceitaDosItensCentavos));
        var (comandasAntes, totalAntes, itensAntes, receitaAntes) = (anteriores.Sum(l => l.Comandas), anteriores.Sum(l => l.TotalCentavos), anteriores.Sum(l => l.Itens), anteriores.Sum(l => l.ReceitaDosItensCentavos));
        var anterior = new AnteriorPorGarcom(anteriorFiltro.De, anteriorFiltro.Ate, comandasAntes, totalAntes, itensAntes, receitaAntes, RegrasDeRelatorio.VariacaoEmPontosBase(total, totalAntes), RegrasDeRelatorio.VariacaoEmPontosBase(itens, itensAntes), origemAnterior);
        var semComandas = origem.Motivos.Contains(MotivosDeLegado.SemComandas);
        var garcons = atuais.Select(l => new VendaDoGarcom(l.GarcomId, l.Comandas, l.TotalCentavos, l.TemLegado && semComandas ? null : RegrasDeRelatorio.TicketMedio(l.TotalCentavos, l.Comandas), l.Itens, l.ReceitaDosItensCentavos, OrigensDeRelatorio.De(l.TemNovo, l.TemLegado), l.Nome, l.ComandasLegado, l.TotalLegadoCentavos)).ToList();
        return new VendasPorGarcom(filtro.De, filtro.Ate, filtro.UnidadeId, comandas, total, semComandas ? null : RegrasDeRelatorio.TicketMedio(total, comandas), itens, receita, anterior, garcons, origem);
    }

    private async Task<VendasPorProduto> PorProdutoAsync(IRequestContext request, FiltroDeVendasDoPeriodo filtro, string ordem, int limite, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var (atuais, origem) = await ProdutosDoPeriodoAsync(org, filtro, ct);
        var anteriorFiltro = Anterior(filtro);
        var (anteriores, origemAnterior) = await ProdutosDoPeriodoAsync(org, anteriorFiltro, ct);
        var (quantidade, receita) = (atuais.Sum(l => l.Quantidade), atuais.Sum(l => l.ReceitaCentavos));
        var (quantidadeAntes, receitaAntes) = (anteriores.Sum(l => l.Quantidade), anteriores.Sum(l => l.ReceitaCentavos));
        var anterior = new AnteriorPorProduto(anteriorFiltro.De, anteriorFiltro.Ate, quantidadeAntes, receitaAntes, RegrasDeRelatorio.VariacaoEmPontosBase(quantidade, quantidadeAntes), RegrasDeRelatorio.VariacaoEmPontosBase(receita, receitaAntes), origemAnterior);
        var ordenados = ordem == RegrasDeRelatorio.OrdemPorReceita
            ? atuais.OrderByDescending(l => l.ReceitaCentavos).ThenByDescending(l => l.Quantidade)
            : atuais.OrderByDescending(l => l.Quantidade).ThenByDescending(l => l.ReceitaCentavos);
        var produtos = ordenados
            .ThenBy(l => l.ProdutoNome, StringComparer.Ordinal)
            .ThenBy(l => l.ProdutoId)
            .Take(limite)
            .Select(l => new VendaDoProduto(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, RegrasDeRelatorio.ParticipacaoEmPontosBase(l.ReceitaCentavos, receita), OrigensDeRelatorio.De(l.TemNovo, l.TemLegado), l.QuantidadeLegado, l.ReceitaLegadoCentavos))
            .ToList();
        return new VendasPorProduto(filtro.De, filtro.Ate, filtro.UnidadeId, ordem, atuais.Count, quantidade, receita, anterior, produtos, origem);
    }

    private async Task<PicoDeVendas> PicoAsync(IRequestContext request, FiltroDeVendasDoPeriodo filtro, CancellationToken ct)
    {
        var linhas = await store.PicoAsync(request.Organization.OrganizationId, filtro, ct);
        var comHora = linhas.Where(l => l.Hora is not null).ToList();
        var celulas = comHora.Select(l => new CelulaDePico(l.DiaDaSemana, l.Hora!.Value, l.Comandas, l.TotalCentavos)).OrderBy(c => c.DiaDaSemana).ThenBy(c => c.Hora).ToList();
        var porHora = Enumerable.Range(0, 24).Select(h => new PicoPorHora(h, celulas.Where(c => c.Hora == h).Sum(c => c.Comandas), celulas.Where(c => c.Hora == h).Sum(c => c.TotalCentavos))).ToList();
        var porDia = Enumerable.Range(0, 7).Select(d => new PicoPorDiaDaSemana(d, celulas.Where(c => c.DiaDaSemana == d).Sum(c => c.Comandas), celulas.Where(c => c.DiaDaSemana == d).Sum(c => c.TotalCentavos))).ToList();
        var pico = celulas.OrderByDescending(c => c.Comandas).ThenByDescending(c => c.TotalCentavos).ThenBy(c => c.DiaDaSemana).ThenBy(c => c.Hora).FirstOrDefault();
        var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(request.Organization.OrganizationId, filtro.UnidadeId, filtro.De, filtro.Ate, ct), MotivosDeLegado.SemDados);
        return new PicoDeVendas(filtro.De, filtro.Ate, filtro.UnidadeId, linhas.Sum(l => l.Comandas), linhas.Where(l => l.Hora is null).Sum(l => l.Comandas), pico, celulas, porHora, porDia, origem);
    }

    private static readonly string[] DiasDaSemana = ["domingo", "segunda", "terca", "quarta", "quinta", "sexta", "sabado"];

    private static string CsvDeGarcons(VendasPorGarcom r, IReadOnlyDictionary<Guid, string> contas)
    {
        // The Origem column only exists when imported history is in the figures and the Aviso column only when the report is not whole, so a plain report keeps its columns.
        var (origem, aviso) = (r.Origem.IncluiLegado, r.Origem.Motivo);
        List<IReadOnlyList<string>> linhas = [Com(["Garcom", "Comandas", "Total", "Ticket medio", "Itens", "Receita dos itens"], origem, "Origem", aviso is not null, "Aviso")];
        linhas.AddRange(r.Garcons.Select(g => Com([CsvDeRelatorio.Texto(g.GarcomId is { } id && contas.TryGetValue(id, out var nome) ? nome : g.Nome ?? ""), CsvDeRelatorio.Numero(g.Comandas), CsvDeRelatorio.Dinheiro(g.TotalCentavos), g.TicketMedioCentavos is { } t ? CsvDeRelatorio.Dinheiro(t) : "", CsvDeRelatorio.Numero(g.Itens), CsvDeRelatorio.Dinheiro(g.ReceitaDosItensCentavos)], origem, g.Origem, aviso is not null, aviso ?? "")));
        linhas.Add(Com([CsvDeRelatorio.Texto("Total"), CsvDeRelatorio.Numero(r.Comandas), CsvDeRelatorio.Dinheiro(r.TotalCentavos), r.TicketMedioCentavos is { } m ? CsvDeRelatorio.Dinheiro(m) : "", CsvDeRelatorio.Numero(r.Itens), CsvDeRelatorio.Dinheiro(r.ReceitaDosItensCentavos)], origem, r.Origem.Origem, aviso is not null, aviso ?? ""));
        return CsvDeRelatorio.Documento(linhas);
    }

    private static string CsvDeProdutos(VendasPorProduto r)
    {
        var (origem, aviso) = (r.Origem.IncluiLegado, r.Origem.Motivo);
        List<IReadOnlyList<string>> linhas = [Com(["Produto", "Quantidade", "Receita", "Participacao (%)"], origem, "Origem", aviso is not null, "Aviso")];
        linhas.AddRange(r.Produtos.Select(p => Com([CsvDeRelatorio.Texto(p.ProdutoNome), CsvDeRelatorio.Numero(p.Quantidade), CsvDeRelatorio.Dinheiro(p.ReceitaCentavos), p.ParticipacaoPontosBase is { } x ? CsvDeRelatorio.Percentual(x) : ""], origem, p.Origem, aviso is not null, aviso ?? "")));
        linhas.Add(Com([CsvDeRelatorio.Texto("Total"), CsvDeRelatorio.Numero(r.Quantidade), CsvDeRelatorio.Dinheiro(r.ReceitaCentavos), ""], origem, r.Origem.Origem, aviso is not null, aviso ?? ""));
        return CsvDeRelatorio.Documento(linhas);
    }

    private static string CsvDePico(PicoDeVendas r)
    {
        var aviso = r.Origem.Motivo;
        List<IReadOnlyList<string>> linhas = [Com(["Dia da semana", "Hora", "Comandas", "Total"], false, "", aviso is not null, "Aviso")];
        linhas.AddRange(r.Celulas.Select(c => Com([CsvDeRelatorio.Texto(DiasDaSemana[c.DiaDaSemana]), CsvDeRelatorio.Numero(c.Hora), CsvDeRelatorio.Numero(c.Comandas), CsvDeRelatorio.Dinheiro(c.TotalCentavos)], false, "", aviso is not null, aviso ?? "")));
        return CsvDeRelatorio.Documento(linhas);
    }

    private static string[] Com(string[] celulas, bool comOrigem, string origem, bool comAviso, string aviso) => [.. celulas, .. comOrigem ? (string[])[origem] : [], .. comAviso ? (string[])[aviso] : []];

    /// <summary>The DRE of each unit in a period. Expenses and fees are read once for all the units; revenue and cost per unit.</summary>
    private async Task<Dictionary<Guid, PeriodoDoDre>> PeriodosDoDreAsync(IRequestContext request, IReadOnlyList<Guid> unidades, DateOnly de, DateOnly ate, bool competencia, bool custos, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var linhas = await despesas.LinhasAsync(org, unidades, de, ate, competencia, ct);
        var taxas = await despesas.TaxasAsync(org, unidades, de, ate, ct);
        var saida = new Dictionary<Guid, PeriodoDoDre>();
        foreach (var unidade in unidades)
        {
            var filtro = new FiltroDePeriodo(de, ate, unidade, null);
            var receita = await store.ReceitaAsync(org, filtro, ct);
            var liquida = RegrasDeRelatorio.ReceitaLiquida(receita.BrutaCentavos, receita.EstornosCentavos);
            var daUnidade = linhas.Where(l => l.UnidadeId == unidade).ToList();
            var lista = daUnidade.GroupBy(l => (l.CategoriaId, l.Categoria)).Select(g => new DespesaDoDre(g.Key.CategoriaId, g.Key.Categoria, g.Sum(l => l.ValorCentavos), g.Count()))
                .OrderByDescending(d => d.TotalCentavos).ThenBy(d => d.Categoria, StringComparer.Ordinal).ThenBy(d => d.CategoriaId).ToList();
            var totalDespesas = lista.Sum(d => d.TotalCentavos);
            var origem = await SemDadosLegadosAsync(request, filtro, ct);
            var cortesias = (await store.CortesiasAsync(org, filtro, ct)).Totais.ValorDeTabelaCentavos;
            var taxasDaUnidade = taxas.Where(t => t.UnidadeId == unidade).Sum(t => t.TaxaCentavos);
            var outras = daUnidade.Where(l => l.Grupo == RegrasDeDre.GrupoDeDeducoes).Sum(l => l.ValorCentavos);
            var deducoes = receita.DescontosCentavos + cortesias + receita.EstornosCentavos + taxasDaUnidade + outras;
            var bruta = RegrasDeDre.ReceitaBruta(receita.BrutaCentavos, receita.DescontosCentavos, cortesias);
            var grupos = daUnidade.Where(l => RegrasDeDre.EhDespesaOperacional(l.Grupo)).GroupBy(l => l.Grupo).Select(g => new GrupoDeDespesaDoDre(
                g.Key,
                g.Sum(l => l.ValorCentavos),
                [.. g.GroupBy(l => (l.CategoriaId, l.Categoria)).Select(c => new DespesaDoDre(c.Key.CategoriaId, c.Key.Categoria, c.Sum(l => l.ValorCentavos), c.Count())).OrderByDescending(d => d.TotalCentavos).ThenBy(d => d.Categoria, StringComparer.Ordinal)]))
                .OrderByDescending(g => g.TotalCentavos).ThenBy(g => g.Grupo, StringComparer.Ordinal).ToList();
            var operacionais = grupos.Sum(g => g.TotalCentavos);
            var liquidaDoPlano = bruta - deducoes;
            if (!custos)
            {
                saida[unidade] = new PeriodoDoDre(de, ate, receita.BrutaCentavos, receita.EstornosCentavos, liquida, receita.ComandasFechadas, null, null, null, totalDespesas, lista, null, origem,
                    new PlanoDoDre(bruta, receita.DescontosCentavos, cortesias, receita.EstornosCentavos, taxasDaUnidade, outras, deducoes, liquidaDoPlano, null, null, operacionais, grupos, null));
                continue;
            }

            var custo = await store.CmvAsync(org, filtro, ct);
            var cmv = custo.Sum(l => l.CustoCentavos);
            var completo = custo.All(l => l.CustoCompleto);
            long? margem = completo ? liquidaDoPlano - cmv : null;
            saida[unidade] = new PeriodoDoDre(de, ate, receita.BrutaCentavos, receita.EstornosCentavos, liquida, receita.ComandasFechadas, cmv, completo, completo ? liquida - cmv : null, totalDespesas, lista, RegrasDeRelatorio.Resultado(liquida, cmv, completo, totalDespesas), origem,
                new PlanoDoDre(bruta, receita.DescontosCentavos, cortesias, receita.EstornosCentavos, taxasDaUnidade, outras, deducoes, liquidaDoPlano, cmv, margem, operacionais, grupos, margem - operacionais));
        }

        return saida;
    }

    /// <summary>The consolidation of the units of one period: every figure is the sum of the units; a cost figure is absent when any unit's is.</summary>
    private static PeriodoDoDre Somar(DateOnly de, DateOnly ate, IEnumerable<PeriodoDoDre> periodos)
    {
        var ps = periodos.ToList();
        if (ps.Count == 1)
        {
            return ps[0];
        }

        long? Soma(Func<PeriodoDoDre, long?> f) => ps.Any(p => f(p) is null) ? null : ps.Sum(p => f(p)!.Value);
        List<DespesaDoDre> Mesclar(IEnumerable<DespesaDoDre> itens) => [.. itens.GroupBy(d => (d.CategoriaId, d.Categoria)).Select(g => new DespesaDoDre(g.Key.CategoriaId, g.Key.Categoria, g.Sum(d => d.TotalCentavos), g.Sum(d => d.Pagamentos)))
            .OrderByDescending(d => d.TotalCentavos).ThenBy(d => d.Categoria, StringComparer.Ordinal).ThenBy(d => d.CategoriaId)];
        var planos = ps.Select(p => p.Plano).ToList();
        var grupos = planos.SelectMany(p => p.Grupos).GroupBy(g => g.Grupo).Select(g => new GrupoDeDespesaDoDre(g.Key, g.Sum(x => x.TotalCentavos), Mesclar(g.SelectMany(x => x.Categorias))))
            .OrderByDescending(g => g.TotalCentavos).ThenBy(g => g.Grupo, StringComparer.Ordinal).ToList();
        long? PlanoSoma(Func<PlanoDoDre, long?> f) => planos.Any(p => f(p) is null) ? null : planos.Sum(p => f(p)!.Value);
        var plano = new PlanoDoDre(
            planos.Sum(p => p.ReceitaBrutaCentavos), planos.Sum(p => p.DescontosCentavos), planos.Sum(p => p.CortesiasCentavos), planos.Sum(p => p.EstornosCentavos), planos.Sum(p => p.TaxasDeOperadoraCentavos), planos.Sum(p => p.OutrasDeducoesCentavos),
            planos.Sum(p => p.DeducoesCentavos), planos.Sum(p => p.ReceitaLiquidaCentavos), PlanoSoma(p => p.CmvCentavos), PlanoSoma(p => p.MargemDeContribuicaoCentavos), planos.Sum(p => p.DespesasCentavos), grupos, PlanoSoma(p => p.ResultadoCentavos));
        return new PeriodoDoDre(
            de, ate, ps.Sum(p => p.ReceitaBrutaCentavos), ps.Sum(p => p.EstornosCentavos), ps.Sum(p => p.ReceitaLiquidaCentavos), ps.Sum(p => p.ComandasFechadas), Soma(p => p.CmvCentavos), ps.Any(p => p.CustoCompleto is null) ? null : ps.All(p => p.CustoCompleto == true),
            Soma(p => p.LucroBrutoCentavos), ps.Sum(p => p.DespesasCentavos), Mesclar(ps.SelectMany(p => p.Despesas)), Soma(p => p.ResultadoCentavos), ps.FirstOrDefault(p => !p.Origem.Completo)?.Origem ?? ps[0].Origem, plano);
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
                if (resultado.Recusada)
                {
                    return resultado;
                }

                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.Reconstruir, ObjectType = "relatorio", ObjectId = request.Organization.OrganizationId.ToString("D"), After = new JsonObject { ["eventos"] = resultado.Eventos, ["ignorados"] = resultado.Ignorados } }, ct);
                return resultado;
            },
            cancellationToken);
    }

}

/// <summary>The report names the export accepts (the same as the route segments of the reports).</summary>
public static class RelatoriosExportaveis
{
    public const string VendasPorGarcom = "vendas-por-garcom";

    public const string VendasPorProduto = "vendas-por-produto";

    public const string PicoDeVendas = "pico-de-vendas";

    /// <summary>Exported by <see cref="GestaoDosTemposDaCozinha"/>, which asks for its own permission.</summary>
    public const string TemposDaCozinha = "tempos-da-cozinha";
}
