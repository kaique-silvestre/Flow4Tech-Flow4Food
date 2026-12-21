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
    public static IServiceCollection AddPlataforma(this IServiceCollection services, Func<IServiceProvider, string?> connectionString, Func<IServiceProvider, OpcoesDoControl> opcoes, Func<IServiceProvider, string?>? operador = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(opcoes);
        services.AddPlatformData(connectionString);
        services.AddSingleton(opcoes);
        // The operator credential, for the acts on organizations (F4-0277): absent when not configured, and then those acts answer 503.
        services.AddSingleton(provider => new OperatorDatabase(() => operador?.Invoke(provider)));
        services.AddSingleton<IOperadorDaPlataforma, OperadorDaPlataforma>();
        services.AddSingleton<IConsultaDeOrganizacoes, PostgresConsultaDeOrganizacoes>();
        services.AddSingleton<IDadosDaOrganizacao, PostgresDadosDaOrganizacao>();
        services.AddSingleton<IHistoricoDaOrganizacao, PostgresHistoricoDaOrganizacao>();
        services.AddSingleton<IEscopoDosAdministradores, PostgresEscopoDosAdministradores>();
        services.AddSingleton<OrganizacoesDaPlataforma>();
        services.AddSingleton<IUnidadeDaPlataforma, UnidadeDaPlataforma>();
        services.AddSingleton<IAdministradores, PostgresAdministradores>();
        services.AddSingleton<ISessoesDoControl, PostgresSessoesDoControl>();
        services.AddSingleton<IAuditoriaDaPlataforma, PostgresAuditoriaDaPlataforma>();
        services.AddSingleton(provider =>
        {
            var o = provider.GetRequiredService<OpcoesDoControl>();
            return new TentativasDeLogin(o.TentativasPorEmail, o.BloqueioDeLogin, TimeSpan.FromMinutes(30));
        });
        services.AddSingleton<AcessoDoControl>();
        services.AddSingleton<CriacaoDoSuperAdmin>();
        // The platform engine is registered as itself, NOT as IAuthorizationEngine: the organizations' engine keeps that registration.
        services.AddSingleton<AutorizacaoDaPlataforma>();
        return services;
    }
}
