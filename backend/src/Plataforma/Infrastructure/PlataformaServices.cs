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
    public static IServiceCollection AddPlataforma(this IServiceCollection services, Func<IServiceProvider, string?> connectionString, Func<IServiceProvider, OpcoesDoControl> opcoes)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(opcoes);
        services.AddPlatformData(connectionString);
        services.AddSingleton(opcoes);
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
        services.AddSingleton<AcessoDoControl>();
        services.AddSingleton<CriacaoDoSuperAdmin>();
        services.AddSingleton<GestaoDeAdministradores>();
        // The platform engine is registered as itself, NOT as IAuthorizationEngine: the organizations' engine keeps that registration.
        services.AddSingleton<AutorizacaoDaPlataforma>();
        return services;
    }
}
