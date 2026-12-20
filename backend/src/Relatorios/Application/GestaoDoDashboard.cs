using System.Text.Json.Nodes;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Compras.Application;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The dashboard (F4-0231). Read only: the sales figures come from the read model (the same rows the sales report reads, so the numbers agree), the other modules answer through their public ports, and every
/// section and every to-do item is shown only to someone who holds the permission of what it shows. Cost figures need <c>relatorio:ver-custos</c> and are ABSENT without it. The widget choice per profile is the only
/// state it writes; each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDoDashboard(
    IUnitOfWork unitOfWork,
    IRelatoriosStore relatorios,
    IDashboardStore store,
    IDiaDoRelatorio dias,
    IHoraLocalDoRelatorio horas,
    IPermissaoDeRelatorios permissoes,
    IPerfisDoDashboard perfis,
    IAlertaStore alertas,
    IContaPagarStore contas,
    ICompraStore compras,
    IComissoesStore comissoes,
    IHistoricoLegadoStore legado,
    IAuditLog audit,
    IClock clock)
{
    private const int LimiteDeBusca = 200;

    /// <summary>What each widget needs from the caller to be shown at all.</summary>
    public static IReadOnlyList<WidgetDoCatalogo> Catalogo { get; } =
    [
        new(RegrasDeDashboard.Placar, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.SaudeDoDia, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.ComandasAbertas, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.PorHora, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.MapaDeCalor, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.FormasDePagamento, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.Garcons, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.TopProdutos, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.EstoqueEmAtencao, AlertaPermissions.Receber),
        new(RegrasDeDashboard.ComprasAgendadas, ComprasPermissions.Receber),
        new(RegrasDeDashboard.CortesiasEPerdas, RelatoriosPermissions.VerPerdas),
        new(RegrasDeDashboard.Comissoes, EquipePermissions.VerComissoes),
        new(RegrasDeDashboard.HistoricoDiario, RelatoriosPermissions.VerVendas),
        new(RegrasDeDashboard.ResumoAnual, RelatoriosPermissions.VerVendas),
    ];

    public Task<Dashboard> VerAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => MontarAsync(request, ct), cancellationToken);
    }

    public Task<ConfiguracaoDoDashboard> ConfiguracaoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, async ct => new ConfiguracaoDoDashboard(Catalogo, await store.ConfiguracoesAsync(request.Organization.OrganizationId, ct)), cancellationToken);
    }

    /// <summary>Stores which widgets the custom profile sees (an empty list shows none). Unknown widget: invalid; unknown profile: not found.</summary>
    public Task<RespostaDaConfiguracao> DefinirAsync(IRequestContext request, Guid perfilId, IEnumerable<string>? widgets, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (RegrasDeDashboard.Normalizar(widgets) is not { } normalizados)
                {
                    return new RespostaDaConfiguracao(ResultadoDoDashboard.Invalido);
                }

                var org = request.Organization;
                if (!await perfis.PerfilExisteAsync(org, perfilId, ct))
                {
                    return new RespostaDaConfiguracao(ResultadoDoDashboard.NaoEncontrado);
                }

                var agora = clock.UtcNow;
                var antes = (await store.ConfiguracoesDosPerfisAsync(org.OrganizationId, [perfilId], ct)).SingleOrDefault();
                await store.DefinirAsync(org.OrganizationId, perfilId, normalizados, request.UserId, agora, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = DashboardAuditActions.DefinirWidgets, ObjectType = "perfil", ObjectId = perfilId.ToString("D"), Before = antes is null ? null : Widgets(antes.Widgets), After = Widgets(normalizados) }, ct);
                return new RespostaDaConfiguracao(ResultadoDoDashboard.Ok, new ConfiguracaoDeWidgets(perfilId, normalizados, agora));
            },
            cancellationToken);
    }

    /// <summary>Back to the default (every widget the person may see). Not found when the profile had no choice.</summary>
    public Task<ResultadoDoDashboard> RestaurarAsync(IRequestContext request, Guid perfilId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var antes = (await store.ConfiguracoesDosPerfisAsync(org, [perfilId], ct)).SingleOrDefault();
                if (!await store.RestaurarAsync(org, perfilId, ct))
                {
                    return ResultadoDoDashboard.NaoEncontrado;
                }

                await audit.RecordAsync(request, new AuditEntry { Action = DashboardAuditActions.RestaurarWidgets, ObjectType = "perfil", ObjectId = perfilId.ToString("D"), Before = antes is null ? null : Widgets(antes.Widgets) }, ct);
                return ResultadoDoDashboard.Ok;
            },
            cancellationToken);
    }

    private static JsonObject Widgets(IEnumerable<string> widgets) => new() { ["widgets"] = new JsonArray([.. widgets.Select(w => (JsonNode?)JsonValue.Create(w))]) };

    private async Task<Dashboard> MontarAsync(IRequestContext request, CancellationToken ct)
    {
        var organization = request.Organization;
        var org = organization.OrganizationId;
        var unidade = organization.UnitId;
        var agora = clock.UtcNow;
        var hoje = await dias.DoInstanteAsync(organization, agora, ct);
        var janelas = RegrasDeDashboard.Janelas(hoje);

        var respostas = new Dictionary<string, bool>();

        async Task<bool> PodeAsync(string permissao)
        {
            if (!respostas.TryGetValue(permissao, out var pode))
            {
                pode = await permissoes.PodeAsync(request, permissao, ct);
                respostas[permissao] = pode;
            }

            return pode;
        }

        var perfisDoChamador = await perfis.PerfisDoChamadorAsync(request, ct);
        var escolhidos = RegrasDeDashboard.Configurados(perfisDoChamador.Count, (await store.ConfiguracoesDosPerfisAsync(org, perfisDoChamador, ct)).Select(c => c.Widgets));
        var ligados = new List<string>();
        foreach (var widget in escolhidos)
        {
            if (await PodeAsync(Catalogo.Single(c => c.Id == widget).Permissao))
            {
                ligados.Add(widget);
            }
        }

        bool Ligado(string widget) => ligados.Contains(widget);
        var custos = await PodeAsync(RelatoriosPermissions.VerCustos);

        // Net sales per day, read once for the scoreboard, the day's health, the daily history and the annual summary.
        IReadOnlyList<LiquidoDoDia> diario = [];
        if (Ligado(RegrasDeDashboard.Placar) || Ligado(RegrasDeDashboard.SaudeDoDia) || Ligado(RegrasDeDashboard.HistoricoDiario) || Ligado(RegrasDeDashboard.ResumoAnual))
        {
            var inicio = new[] { janelas.MesAnteriorDe, new DateOnly(hoje.Year, 1, 1), hoje.AddDays(-29) }.Min();
            diario = await store.LiquidoPorDiaAsync(org, unidade, inicio, hoje, ct);
        }

        // The series read the new system only: an imported day of the old system inside their window is not a day of zero sales, it is a day they do not cover.
        var janelaDasSeries = new[] { janelas.MesAnteriorDe, new DateOnly(hoje.Year, 1, 1), hoje.AddDays(-29) }.Min();
        var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(org, unidade, janelaDasSeries, hoje, ct), MotivosDeLegado.SemDados);

        long Soma(DateOnly de, DateOnly ate) => diario.Where(d => d.Dia >= de && d.Dia <= ate).Sum(d => d.LiquidoCentavos);

        var filtroDeHoje = new FiltroDeVendas(hoje, unidade, null, null);
        var periodoDeHoje = new FiltroDePeriodo(hoje, hoje, unidade, null);
        var periodoDoMes = new FiltroDePeriodo(janelas.MesDe, hoje, unidade, null);

        (int Fechadas, int Canceladas)? contagem = null;

        async Task<int> FechadasHojeAsync()
        {
            contagem ??= await relatorios.ContarComandasAsync(org, filtroDeHoje, ct);
            return contagem.Value.Fechadas;
        }

        IReadOnlyList<Aviso>? avisos = null;

        async Task<IReadOnlyList<Aviso>> AvisosAsync() => avisos ??= await alertas.AvisosAsync(org, unidade, ct);

        (int Total, IReadOnlyList<CompraRegistrada> Primeiras)? aReceber = null;

        async Task<(int Total, IReadOnlyList<CompraRegistrada> Primeiras)> AReceberAsync() =>
            aReceber ??= await compras.AReceberAsync(org, unidade, RegrasDeDashboard.LinhasDeRanking, ct);

        IReadOnlyList<ResumoDoGarcom>? comissoesAbertas = null;

        async Task<IReadOnlyList<ResumoDoGarcom>> ComissoesAsync() =>
            comissoesAbertas ??= [.. (await comissoes.ResumirAsync(org, new FiltroDeComissoes(UnidadeId: unidade), ct)).Where(r => r.AbertaCentavos > 0)];

        PlacarDoDashboard? placar = null;
        if (Ligado(RegrasDeDashboard.Placar))
        {
            placar = new PlacarDoDashboard(Soma(hoje, hoje), Soma(janelas.Ontem, janelas.Ontem), Soma(janelas.MesDe, hoje), Soma(janelas.MesAnteriorDe, janelas.MesAnteriorAte));
        }

        SaudeDoDia? saude = null;
        if (Ligado(RegrasDeDashboard.SaudeDoDia))
        {
            var liquido = Soma(hoje, hoje);
            var fechadas = await FechadasHojeAsync();
            saude = new SaudeDoDia(liquido, fechadas, RegrasDeRelatorio.TicketMedio(liquido, fechadas), null, null, null, null);
            if (custos)
            {
                var vendidos = await relatorios.CmvAsync(org, periodoDeHoje, ct);
                var (receita, custo, completo) = (vendidos.Sum(l => l.ReceitaCentavos), vendidos.Sum(l => l.CustoCentavos), vendidos.All(l => l.CustoCompleto));
                saude = saude with { CustoCentavos = custo, CustoCompleto = completo, CmvPontosBase = completo ? RegrasDeRelatorio.CmvEmPontosBase(custo, receita) : null, LucroEstimadoCentavos = RegrasDeRelatorio.MargemCentavos(receita, custo, completo) };
            }
        }

        ComandasDoDashboard? comandas = null;
        if (Ligado(RegrasDeDashboard.ComandasAbertas))
        {
            var (total, linhas) = await store.ComandasAbertasAsync(org, unidade, RegrasDeDashboard.LinhasDeRanking, ct);
            comandas = new ComandasDoDashboard(total, await FechadasHojeAsync(), [.. linhas.Select(l => new ComandaAbertaDoDashboard(l.ComandaId, l.Numero, l.GarcomId, l.AbertaEm, RegrasDeDashboard.Minutos(l.AbertaEm, agora)))]);
        }

        IReadOnlyList<PontoPorHora>? porHora = null;
        IReadOnlyList<FechadasPorHora>? mapa = null;
        if (Ligado(RegrasDeDashboard.PorHora) || Ligado(RegrasDeDashboard.MapaDeCalor))
        {
            var deslocamento = await horas.DeslocamentoAsync(organization, agora, ct);
            if (Ligado(RegrasDeDashboard.PorHora))
            {
                porHora = [.. (await store.FechadasPorHoraAsync(org, unidade, hoje, hoje, deslocamento, ct)).GroupBy(p => p.Hora).Select(g => new PontoPorHora(g.Key, g.Sum(p => p.Comandas), g.Sum(p => p.TotalCentavos))).OrderBy(p => p.Hora)];
            }

            if (Ligado(RegrasDeDashboard.MapaDeCalor))
            {
                mapa = await store.FechadasPorHoraAsync(org, unidade, janelas.MesDe, hoje, deslocamento, ct);
            }
        }

        var formas = Ligado(RegrasDeDashboard.FormasDePagamento) ? await relatorios.VendasPorMetodoAsync(org, filtroDeHoje, ct) : null;

        GarconsDoDashboard? garcons = null;
        if (Ligado(RegrasDeDashboard.Garcons))
        {
            garcons = new GarconsDoDashboard(
                [.. (await store.FechadasPorGarcomAsync(org, unidade, hoje, hoje, LimiteDeBusca, ct)).Select(g => new GarcomDoDashboard(g.GarcomId, g.Comandas, g.TotalCentavos))],
                [.. (await store.FechadasPorGarcomAsync(org, unidade, janelas.MesDe, hoje, RegrasDeDashboard.LinhasDeRanking, ct)).Select(g => new GarcomDoDashboard(g.GarcomId, g.Comandas, g.TotalCentavos))]);
        }

        IReadOnlyList<ProdutoDoDashboard>? produtos = null;
        if (Ligado(RegrasDeDashboard.TopProdutos))
        {
            produtos = [.. (await relatorios.CmvAsync(org, periodoDoMes, ct)).Take(RegrasDeDashboard.LinhasDeRanking).Select(l => new ProdutoDoDashboard(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.ReceitaCentavos, custos && l.CustoCompleto ? RegrasDeRelatorio.CmvEmPontosBase(l.CustoCentavos, l.ReceitaCentavos) : null))];
        }

        EstoqueEmAtencao? estoque = null;
        if (Ligado(RegrasDeDashboard.EstoqueEmAtencao))
        {
            var lista = await AvisosAsync();
            estoque = new EstoqueEmAtencao(lista.Count, [.. lista.Take(RegrasDeDashboard.LinhasDeRanking).Select(a => new ItemEmAtencao(a.InsumoId, a.Nome, a.UnidadeBase, a.Disponivel, a.Limite))]);
        }

        ComprasAgendadasDoDashboard? agendadas = null;
        if (Ligado(RegrasDeDashboard.ComprasAgendadas))
        {
            var (total, primeiras) = await AReceberAsync();
            agendadas = new ComprasAgendadasDoDashboard(total, [.. primeiras.Select(c => new CompraAgendada(c.Id, c.Numero, c.FornecedorId, c.PrevistoPara))]);
        }

        CortesiasEPerdasDoMes? cortesiasEPerdas = null;
        if (Ligado(RegrasDeDashboard.CortesiasEPerdas))
        {
            var (totaisC, _) = await relatorios.CortesiasAsync(org, periodoDoMes, ct);
            var (totaisP, _) = await relatorios.PerdasAsync(org, periodoDoMes, ct);
            cortesiasEPerdas = new CortesiasEPerdasDoMes(totaisC.Linhas, totaisC.ValorDeTabelaCentavos, totaisP.Linhas, custos ? totaisP.ValorCentavos : null);
        }

        ComissoesDoDashboard? comissoesDoMes = null;
        if (Ligado(RegrasDeDashboard.Comissoes))
        {
            var lista = await ComissoesAsync();
            comissoesDoMes = new ComissoesDoDashboard(lista.Sum(r => r.AbertaCentavos), lista.Count);
        }

        IReadOnlyList<LiquidoDoDia>? historico = null;
        if (Ligado(RegrasDeDashboard.HistoricoDiario))
        {
            historico = [.. Enumerable.Range(0, 30).Select(i => hoje.AddDays(i - 29)).Select(d => new LiquidoDoDia(d, Soma(d, d)))];
        }

        IReadOnlyList<MesDoResumo>? anual = null;
        if (Ligado(RegrasDeDashboard.ResumoAnual))
        {
            anual = [.. Enumerable.Range(1, 12).Select(m => new MesDoResumo(m, diario.Where(d => d.Dia.Year == hoje.Year && d.Dia.Month == m).Sum(d => d.LiquidoCentavos)))];
        }

        var pendencias = new List<Pendencia>();
        if (await PodeAsync(AlertaPermissions.Receber) && await AvisosAsync() is { Count: > 0 } baixos)
        {
            pendencias.Add(new Pendencia("estoque-baixo", baixos.Count, null, "/gestao/estoque", baixos.Min(a => a.Desde)));
        }

        if (await PodeAsync(FinanceiroPermissions.VerContas))
        {
            var atrasadas = await contas.TotaisAsync(org, unidade, new FiltroDeContas("atrasada"), hoje, ct);
            if (atrasadas.Quantidade > 0)
            {
                pendencias.Add(new Pendencia("contas-atrasadas", atrasadas.Quantidade, atrasadas.SaldoCentavos, "/gestao/financeiro", null));
            }

            var vencendo = await contas.TotaisAsync(org, unidade, new FiltroDeContas("aberta", hoje, hoje.AddDays(RegrasDeDashboard.DiasParaVencer)), hoje, ct);
            if (vencendo.Quantidade > 0)
            {
                pendencias.Add(new Pendencia("contas-vencendo", vencendo.Quantidade, vencendo.SaldoCentavos, "/gestao/financeiro", null));
            }
        }

        if (await PodeAsync(CaixaPermissions.VerTodos))
        {
            var antigos = (await store.CaixasAbertosAsync(org, unidade, ct)).Where(t => RegrasDeDashboard.CaixaAntigo(t.AbertoEm, agora)).ToList();
            if (antigos.Count > 0)
            {
                pendencias.Add(new Pendencia("caixa-aberto-ha-muito-tempo", antigos.Count, null, "/salao/caixa", antigos.Min(t => t.AbertoEm)));
            }
        }

        if (await PodeAsync(CaixaPermissions.AprovarDiferenca) && await store.DivergenciasPendentesAsync(org, unidade, ct) is { Quantidade: > 0 } divergencias)
        {
            pendencias.Add(new Pendencia("divergencias-a-aprovar", divergencias.Quantidade, divergencias.DiferencaAbsolutaCentavos, "/salao/caixa", divergencias.Desde));
        }

        if (await PodeAsync(ComprasPermissions.Receber) && await AReceberAsync() is { Total: > 0 } receber)
        {
            pendencias.Add(new Pendencia("compras-a-receber", receber.Total, null, "/gestao/compras", receber.Primeiras.Min(c => c.PrevistoPara)));
        }

        if (await PodeAsync(EquipePermissions.PagarComissao) && await ComissoesAsync() is { Count: > 0 } abertas)
        {
            pendencias.Add(new Pendencia("comissoes-a-pagar", abertas.Count, abertas.Sum(r => r.AbertaCentavos), "/gestao/equipe", null));
        }

        return new Dashboard(hoje, unidade, ligados, placar, saude, comandas, porHora, mapa, formas, garcons, produtos, estoque, agendadas, cortesiasEPerdas, comissoesDoMes, historico, anual, pendencias, origem);
    }
}
