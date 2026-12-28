using Flow4Tech.Assistente.Application;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Compras.Application;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Organizacao.Domain;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Relatorios.Application;

namespace Flow4Tech.Api;

/// <summary>
/// The profile keys of an account (ticket 06): the factory profile that follows from the account (the organization owner holds the factory owner profile, any other ACTIVE account
/// the plain account profile), the custom profiles assigned to it, and its private override profile (<see cref="ChavesDePerfil.DoUsuario"/>, whose rules are the individual
/// overrides). An inactive or missing account holds nothing. The only place besides the factory policy that names the factory profiles.
/// </summary>
internal sealed class PerfisDaConta(IUnitOfWork unitOfWork, IContaStore contas, IPerfilStore perfis) : IPerfisDoUsuario
{
    public Task<IReadOnlyList<string>> ListarAsync(OrganizationContext organization, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                var conta = await contas.ObterAsync(organization.OrganizationId, userId, ct);
                if (conta is not { Ativa: true })
                {
                    return (IReadOnlyList<string>)[];
                }

                var keys = new List<string> { conta.Dono ? PerfisDeFabrica.Dono : PerfisDeFabrica.Conta, ChavesDePerfil.DoUsuario(userId) };
                keys.AddRange((await perfis.PerfisDoUsuarioAsync(organization.OrganizationId, userId, ct)).Select(ChavesDePerfil.Personalizado));
                return keys;
            },
            cancellationToken);
    }
}

/// <summary>Adapts the one authorization engine to the question the Organizacao module asks (<c>organizacao:configurar</c>), so that module reads no profile and references no other module.</summary>
internal sealed class PermissaoDoChamador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IPermissaoDoChamador
{
    public async Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), permission, new Scope(organization.OrganizationId, unit), new DecisionContext(), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>Adapts the one authorization engine to the questions the Caixa and Comandas modules ask (<c>caixa:ver-todos</c>, <c>comanda:ver-comandas-de-outros</c>), so those modules read no profile and reference no other module.</summary>
internal sealed class PermissaoDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IPermissaoDoOperador, IPermissaoDaComanda, IPermissaoDaCozinha, IPermissaoDeCliente, IPermissaoDoEstoque, IPermissaoDeCompras, IPermissaoDeRelatorios, IPermissaoDoCalendario, IPermissaoDeImportacao, IPermissaoDoAssistente
{
    public async Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), permission, new Scope(organization.OrganizationId, unit), new DecisionContext(), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question the Cardapio module asks for a price change (<c>cardapio:preco-alterar</c>, percent limited). The percent and the value are
/// computed by the module from the stored price; this only carries them to the engine inside the unit of work in progress (a daily cap, if any, is reserved there).
/// </summary>
internal sealed class DecisaoDePrecoDoCardapio(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDePreco
{
    public async Task<bool> PodeAlterarAsync(IRequestContext request, decimal percentual, long deltaCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), CardapioPermissions.AlterarPreco, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(deltaCentavos, "BRL"), percentual), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Comandas asks for a discount, a courtesy or a gift (<c>comanda:desconto|cortesia|brinde</c>, limited by percent, value and daily cap). The module
/// computes the percent and the value from the stored comanda; this only carries them to the engine inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
internal sealed class DecisaoDeDescontoDaComanda(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeDesconto
{
    public async Task<bool> PodeAsync(IRequestContext request, string permission, decimal percentual, long valorCentavos, long acumuladoCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), permission, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL"), percentual, Accumulated: new Money(acumuladoCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Pagamentos asks for a refund (<c>pagamento:estornar</c>, limited by value and daily cap). The module measures the cents from the stored payments; this only
/// carries them to the engine inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
internal sealed class DecisaoDeEstornoDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeEstorno
{
    public async Task<bool> PodeAsync(IRequestContext request, long valorCentavos, long acumuladoCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), PagamentosPermissions.Estornar, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL"), Accumulated: new Money(acumuladoCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Pagamentos asks for a sale on credit (<c>fiado:vender</c>). The module measures the cents from the planned receipt; this only carries them to the
/// engine inside the unit of work in progress, where a daily cap (if a profile rule has one) is reserved.
/// </summary>
internal sealed class DecisaoDeFiadoDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeFiado
{
    public async Task<bool> PodeVenderAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), FiadoPermissions.Vender, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Caixa asks for a supply, a withdrawal or the approval of a difference (<c>caixa:suprimento|sangria|aprovar-diferenca</c>, limited by amount and daily cap).
/// The module computes the amount from stored data; this only carries it to the engine inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
internal sealed class DecisaoDeCaixaDoOperador(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeCaixa
{
    public async Task<bool> PodeAsync(IRequestContext request, string permission, long valorCentavos, long acumuladoCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), permission, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL"), Accumulated: new Money(acumuladoCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Estoque asks for the adjustment of a count (<c>estoque:ajustar</c>, limited by value and daily cap). The module measures the cents from the movements it
/// wrote; this only carries them to the engine inside the unit of work in progress.
/// </summary>
internal sealed class DecisaoDeAjusteDeEstoque(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeAjuste
{
    public async Task<bool> PodeAjustarAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), EstoquePermissions.Ajustar, new Scope(organization.OrganizationId, unit), new DecisionContext(new Money(valorCentavos, "BRL")), cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// Adapts the one authorization engine to the question Estoque asks for internal consumption (<c>estoque:consumo-interno</c>, limited by cost and daily cap). The module measures the cost from the locked
/// balances (null when unknown); this only carries it to the engine inside the unit of work in progress, where a daily cap is reserved.
/// </summary>
internal sealed class DecisaoDeConsumoInterno(IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IDecisaoDeConsumo
{
    public async Task<bool> PodeAsync(IRequestContext request, long? valorCentavos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var profiles = await perfis.ListarAsync(organization, request.UserId, cancellationToken);
        var unit = organization.UnitId == Guid.Empty ? (Guid?)null : organization.UnitId;
        var context = new DecisionContext(valorCentavos is { } cents ? new Money(cents, "BRL") : null);
        var decision = await engine.DecidirAsync(new Subject(request.UserId, profiles), EstoquePermissions.ConsumoInterno, new Scope(organization.OrganizationId, unit), context, cancellationToken);
        return decision.IsAllowed;
    }
}

/// <summary>
/// The units Estoque may move stock between: those the caller is linked to (Organizacao) and where the one authorization engine grants <c>estoque:transferir</c>. Another organization's unit is never among them (RLS).
/// </summary>
internal sealed class UnidadesDeTransferencia(UnidadesDoUsuario unidades, IAuthorizationEngine engine, IPerfisDoUsuario perfis) : IUnidadesDeTransferencia
{
    public async Task<IReadOnlyList<UnidadeDaTransferencia>> ListarAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var organization = request.Organization;
        var subject = new Subject(request.UserId, await perfis.ListarAsync(organization, request.UserId, cancellationToken));
        var permitidas = new List<UnidadeDaTransferencia>();
        foreach (var unidade in await unidades.ListarAsync(request, cancellationToken))
        {
            var decision = await engine.DecidirAsync(subject, EstoquePermissions.Transferir, new Scope(organization.OrganizationId, unidade.Id), new DecisionContext(), cancellationToken);
            if (decision.IsAllowed)
            {
                permitidas.Add(new UnidadeDaTransferencia(unidade.Id, unidade.Nome));
            }
        }

        return permitidas;
    }
}

/// <summary>Adapts the menu (Cardapio) and the accounts (Identidade) to the two questions the sales reports ask (F4-0228) and the names to the price history of the menu (F4-0355), so neither module references the other: the products of a category and its subcategories, and the names of the accounts.</summary>
internal sealed class ConsultasDosRelatorios(ICardapioStore cardapio, IContaStore contas) : ICategoriasDoRelatorio, INomesDeContas, INomesDeQuemMudouPreco
{
    public async Task<IReadOnlyList<Guid>?> ProdutosDaCategoriaAsync(OrganizationContext organization, Guid categoriaId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var categorias = await cardapio.ListarCategoriasAsync(organization.OrganizationId, cancellationToken);
        if (categorias.All(c => c.Id != categoriaId))
        {
            return null;
        }

        var selecionadas = new HashSet<Guid> { categoriaId };
        int tamanho;
        do
        {
            tamanho = selecionadas.Count;
            selecionadas.UnionWith(categorias.Where(c => c.CategoriaPaiId is { } pai && selecionadas.Contains(pai)).Select(c => c.Id));
        }
        while (selecionadas.Count != tamanho);

        var produtos = await cardapio.ListarProdutosAsync(organization.OrganizationId, organization.UnitId, true, cancellationToken);
        return [.. produtos.Where(p => selecionadas.Contains(p.CategoriaId)).Select(p => p.Id)];
    }

    public async Task<IReadOnlyDictionary<Guid, string>> ListarAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return (await contas.ListarAsync(organization.OrganizationId, cancellationToken)).ToDictionary(c => c.Id, c => c.Nome);
    }
}

/// <summary>Adapts the operating-day resolver (Permissoes) to the port Comandas declares, so display numbers restart with the unit's operating day without Comandas referencing Permissoes.</summary>
internal sealed class DiaOperacionalDaUnidade(IOperatingDayResolver resolver, AgendaDaUnidade agenda, ISettings settings, IConfiguracoesStore versoes) : IDiaOperacional, IDiaDeValidade, IDiaDoRelatorio, IMudancasDoTempoAlvo
{
    Task<DateOnly> IDiaDeValidade.HojeAsync(OrganizationContext organization, CancellationToken cancellationToken) => AtualAsync(organization, cancellationToken);

    public Task<DateOnly> DoInstanteAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return agenda.DiaOperacionalAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, at, cancellationToken);
    }

    public async Task<IClassificadorDeDia> ClassificadorAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var org = organization.OrganizationId;
        Guid? unidade = organization.UnitId == Guid.Empty ? null : organization.UnitId;

        // The rule in force at the start, plus the rule that starts at each version of the zone or the rollover (organization or unit layer) that takes effect inside the window.
        var inicios = new SortedSet<DateTimeOffset> { desde };
        inicios.UnionWith(await MudancasAsync(org, unidade, [OrganizacaoSettings.FusoHorario.Key, OrganizacaoSettings.ViradaDoDia.Key], desde, ate, cancellationToken));

        List<(DateTimeOffset Inicio, TimeZoneInfo Fuso, TimeOnly Virada)> regras = [];
        foreach (var inicio in inicios)
        {
            var fuso = (await settings.ResolveAsync(OrganizacaoSettings.FusoHorario, org, unidade, inicio, cancellationToken)).Value;
            var virada = (await settings.ResolveAsync(OrganizacaoSettings.ViradaDoDia, org, unidade, inicio, cancellationToken)).Value;
            regras.Add((inicio, TimeZoneInfo.FindSystemTimeZoneById(fuso), TimeOnly.ParseExact(virada, "HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        }

        return new ClassificadorDeDiaPorRegras(regras);
    }

    async Task<IReadOnlyCollection<DateTimeOffset>> IMudancasDoTempoAlvo.NoIntervaloAsync(OrganizationContext organization, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken) =>
        await MudancasAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, [CozinhaSettings.TempoAlvoMinutos.Key], desde, ate, cancellationToken);

    /// <summary>When a version of any of the options, of the organization or of the unit, takes effect inside the window.</summary>
    private async Task<HashSet<DateTimeOffset>> MudancasAsync(Guid org, Guid? unidade, string[] chaves, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        HashSet<DateTimeOffset> mudancas = [];
        foreach (var chave in chaves)
        {
            foreach (var escopo in unidade is null ? [(Guid?)null] : new Guid?[] { null, unidade })
            {
                mudancas.UnionWith((await versoes.HistoricoAsync(org, chave, escopo, cancellationToken)).Select(v => v.VigenteAPartirDe).Where(v => v > desde && v < ate));
            }
        }

        return mudancas;
    }

    public Task<DateOnly> AtualAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return resolver.CurrentAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, cancellationToken);
    }
}

/// <summary>Places an instant on its operating day by the zone and rollover that were in force at it (no read: the rules were fetched once for the whole window).</summary>
internal sealed class ClassificadorDeDiaPorRegras(IReadOnlyList<(DateTimeOffset Inicio, TimeZoneInfo Fuso, TimeOnly Virada)> regras) : IClassificadorDeDia
{
    public DateOnly DoInstante(DateTimeOffset at) => AgendaDeFuncionamento.DiaOperacional(HoraLocal(at), RegraEm(at).Virada);

    public DateTime HoraLocal(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, RegraEm(at).Fuso).DateTime;

    private (DateTimeOffset Inicio, TimeZoneInfo Fuso, TimeOnly Virada) RegraEm(DateTimeOffset at)
    {
        var regra = regras[0];
        foreach (var r in regras)
        {
            if (r.Inicio <= at)
            {
                regra = r;
            }
        }

        return regra;
    }
}

/// <summary>
/// The operating-day resolver of the host: the unit's zone and rollover come from the layered <c>dia-operacional.*</c> options (organization, then unit), default America/Sao_Paulo and 05:00,
/// so a cap day, a display number and the opening agenda all agree on which day it is.
/// </summary>
internal sealed class DiaOperacionalConfigurado(IServiceProvider services, IClock clock) : IOperatingDayResolver
{
    // Resolved on use, not injected: the agenda writes through Configuracoes, which asks the authorization engine, which holds this resolver (a construction cycle otherwise).
    public Task<DateOnly> CurrentAsync(Guid organizationId, Guid? unitId, CancellationToken cancellationToken) =>
        services.GetRequiredService<AgendaDaUnidade>().DiaOperacionalAsync(organizationId, unitId, clock.UtcNow, cancellationToken);
}

/// <summary>Adapts the unit's agenda to the port Comandas declares: the instant on the unit's wall clock, for the days and time window of a promotion.</summary>
internal sealed class HoraLocalDaUnidadeDaAgenda(AgendaDaUnidade agenda) : IHoraLocalDaUnidade
{
    public Task<DateTime> LocalAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return agenda.HoraLocalAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, at, cancellationToken);
    }
}

/// <summary>Adapts the unit's agenda to the port Comandas declares: launching is refused outside the opening hours, judged by the server clock.</summary>
internal sealed class HorarioDeFuncionamentoDaUnidade(AgendaDaUnidade agenda) : IHorarioDeFuncionamento
{
    public Task<bool> EstaAbertoAsync(OrganizationContext organization, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return agenda.EstaAbertoAsync(organization.OrganizationId, organization.UnitId == Guid.Empty ? null : organization.UnitId, at, cancellationToken);
    }
}
