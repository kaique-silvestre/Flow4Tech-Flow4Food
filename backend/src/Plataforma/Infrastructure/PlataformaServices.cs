using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Plataforma.Infrastructure;

public static class PlataformaServices
{
    /// <summary>
    /// Registers the Control Tower module. <paramref name="connectionString"/> is the PLATFORM role's credential (<c>PLATFORM_DATABASE_URL</c>), read when a platform table is first touched; the
    /// application credential never sees these tables. <paramref name="opcoes"/> is read once, when the first service needs it (after every configuration source is loaded). Requires the Identidade
    /// module (hashing, tokens, e-mail, response-time floor).
    /// </summary>
    public static IServiceCollection AddPlataforma(this IServiceCollection services, Func<IServiceProvider, string?> connectionString, Func<IServiceProvider, OpcoesDoControl> opcoes, bool viaCredencialDaPlataforma = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(opcoes);
        services.AddPlatformData(connectionString);
        services.AddSingleton(opcoes);
        // The acts across organizations (F4-0277) run on the PLATFORM credential with its narrow privilege (migration 0361); the operator credential never enters the web host.
        services.AddSingleton<CrossTenantDatabase>();
        services.AddSingleton<IOperadorDaPlataforma, OperadorDaPlataforma>();
        services.AddSingleton<IConsultaDeOrganizacoes, PostgresConsultaDeOrganizacoes>();
        services.AddSingleton<IDadosDaOrganizacao, PostgresDadosDaOrganizacao>();
        services.AddSingleton<IHistoricoDaOrganizacao, PostgresHistoricoDaOrganizacao>();
        services.AddSingleton<IEscopoDosAdministradores, PostgresEscopoDosAdministradores>();
        services.AddSingleton<ICatalogoDePlanos, PostgresCatalogoDePlanos>();
        services.AddSingleton<PlanosDaPlataforma>();
        services.AddSingleton<IRetencaoDosPlanos, PostgresRetencaoDosPlanos>();
        services.AddSingleton<PrazosQuentesDasOrganizacoes>();
        services.AddSingleton<RetencaoDaPlataforma>();
        services.AddSingleton<OrganizacoesDaPlataforma>();
        services.AddSingleton<IAssinaturasDaOrganizacao, PostgresAssinaturasDaOrganizacao>();
        services.AddSingleton<IAgendamentosDaAssinatura, PostgresAgendamentosDaAssinatura>();
        services.AddSingleton<IHistoricoDaAssinatura, PostgresHistoricoDaAssinatura>();
        services.AddSingleton<AssinaturasDaPlataforma>();
        services.AddSingleton<RotinaDaAssinatura>();
        services.AddSingleton<IPortaDeCobranca, CobrancaManual>();
        services.AddSingleton<IAjustesDeCobranca, PostgresAjustesDeCobranca>();
        services.AddSingleton<CobrancaDaPlataforma>();
        services.AddSingleton<IUsuariosDaOrganizacao, PostgresUsuariosDaOrganizacao>();
        services.AddSingleton<Flow4Tech.Permissoes.Application.PerfisPelaPlataforma>();
        services.AddSingleton<UsuariosDasOrganizacoes>();
        services.AddSingleton<RestauracoesDasOrganizacoes>();
        services.AddSingleton<ILeituraAgregada, LeituraAgregada>();
        services.AddSingleton<IChavesGlobais, PostgresChavesGlobais>();
        services.AddSingleton<IPoliticasDeImpersonacao, PostgresPoliticasDeImpersonacao>();
        services.AddSingleton<IChaveDeImpersonacao, ChaveDeImpersonacaoDaPlataforma>();
        services.AddSingleton<IRastroDaImpersonacao, RastroDaImpersonacao>();
        services.AddSingleton<ImpersonacaoDaPlataforma>();
        services.AddSingleton<PainelDeOperacao>();
        services.AddSingleton<EmergenciaDaPlataforma>();
        services.AddSingleton<CockpitDaPlataforma>();
        services.AddSingleton<IUnidadeDaPlataforma, UnidadeDaPlataforma>();
        services.AddSingleton<IAdministradores, PostgresAdministradores>();
        services.AddSingleton<ISessoesDoControl, PostgresSessoesDoControl>();
        services.AddSingleton<IAuditoriaDaPlataforma, PostgresAuditoriaDaPlataforma>();
        services.AddSingleton<IConsultaDaAuditoria, PostgresConsultaDaAuditoria>();
        services.AddSingleton(provider =>
        {
            var o = provider.GetRequiredService<OpcoesDoControl>();
            return new TentativasDeLogin(o.TentativasPorEmail, o.BloqueioDeLogin, TimeSpan.FromMinutes(30));
        });
        services.AddSingleton<IVersoesDeParametros, PostgresVersoesDeParametros>();
        services.AddSingleton<ConfiguracaoDaPlataforma>();
        services.AddSingleton<ILeitorDeParametros>(provider => provider.GetRequiredService<ConfiguracaoDaPlataforma>());
        services.AddSingleton<IRegrasDeFuncionalidade, PostgresRegrasDeFuncionalidade>();
        services.AddSingleton<FuncionalidadesDaPlataforma>();
        services.AddSingleton<Flow4Tech.Kernel.Plataforma.IFuncionalidades, FuncionalidadesParaOApp>();
        services.AddSingleton<IComunicados, PostgresComunicados>();
        services.AddSingleton<ILeiturasDosComunicados, LeiturasDosComunicados>();
        services.AddSingleton<IRecibosDeLeitura, RecibosDeLeitura>();
        services.AddSingleton<ComunicadosDaPlataforma>();
        services.AddSingleton<Flow4Tech.Kernel.Plataforma.IComunicadosDoApp, ComunicadosParaOApp>();
        services.AddSingleton<AcessoDoControl>();
        services.AddSingleton<CriacaoDoSuperAdmin>();
        services.AddSingleton<GestaoDeAdministradores>();
        // The platform engine is registered as itself, NOT as IAuthorizationEngine: the organizations' engine keeps that registration.
        services.AddSingleton<AutorizacaoDaPlataforma>();
        if (viaCredencialDaPlataforma)
        {
            // In the web host the suspension of the console's service goes through the platform role's function, not an UPDATE the application credential cannot do.
            var original = services.LastOrDefault(d => d.ServiceType == typeof(IOrganizacoesDaPlataforma)) ?? throw new InvalidOperationException("AddPlataforma needs the Identidade module registered before it.");
            services.Remove(original);
            services.Add(new ServiceDescriptor(
                typeof(IOrganizacoesDaPlataforma),
                provider => new OrganizacoesDaPlataformaPelaCredencialDaPlataforma(
                    (IOrganizacoesDaPlataforma)(original.ImplementationFactory?.Invoke(provider) ?? ActivatorUtilities.CreateInstance(provider, original.ImplementationType!)),
                    provider.GetRequiredService<CrossTenantDatabase>()),
                original.Lifetime));
        }

        return services;
    }
}
