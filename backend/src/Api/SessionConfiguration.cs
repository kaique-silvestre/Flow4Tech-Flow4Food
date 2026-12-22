using System.Security.Cryptography;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary>
/// Reads the token and session settings from configuration (environment variables) at the moment the service is first needed, after ALL configuration sources are loaded.
/// <list type="bullet">
/// <item><c>Flow4Tech:Tokens:AppKey</c> (required; at least 32 bytes), <c>AppKeyPrevious</c> (still accepted while a rotation drains), <c>ControlKey</c> (reserved for the Control Tower realm),
/// <c>AccessMinutos</c> (default 5), <c>ClockSkewSegundos</c> (default 30).</item>
/// <item><c>Flow4Tech:Sessoes:InatividadeHoras</c> (default 12), <c>AbsolutaDias</c> (default 14), <c>IntervaloDeAtividadeSegundos</c> (default 60), <c>AllowedOrigins</c> (list; default none).</item>
/// </list>
/// Outside Development and Testing a missing <c>AppKey</c> stops the host from starting. In those two environments a missing key makes an EPHEMERAL random key for the process:
/// tokens die with the process and there is no key to leak or to commit.
/// </summary>
internal static class SessionConfiguration
{
    public static TokensOptions Tokens(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var appKey = configuration["Flow4Tech:Tokens:AppKey"];
        if (string.IsNullOrEmpty(appKey) && (environment.IsDevelopment() || environment.IsEnvironment("Testing")))
        {
            appKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        }

        return new TokensOptions
        {
            AppKey = appKey,
            AppKeyPrevious = configuration["Flow4Tech:Tokens:AppKeyPrevious"],
            ControlKey = configuration["Flow4Tech:Tokens:ControlKey"],
            AccessLifetime = TimeSpan.FromMinutes(configuration.GetValue("Flow4Tech:Tokens:AccessMinutos", 5)),
            ClockSkew = TimeSpan.FromSeconds(configuration.GetValue("Flow4Tech:Tokens:ClockSkewSegundos", 30)),
        };
    }

    public static AllowedOrigins Origins(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var values = configuration.GetSection("Flow4Tech:Sessoes:AllowedOrigins").Get<string[]>() ?? [];
        return new AllowedOrigins(values.Select(v => v.Trim().TrimEnd('/')).Where(v => v.Length > 0).ToHashSet(StringComparer.Ordinal));
    }
}

/// <summary>Adapts the Organizacao port to the one Identidade needs, so the two modules stay independent: sessions only need to know HOW MANY units an account has and which one.</summary>
internal sealed class UnidadesDaContaAdapter(IUnidadeVinculos vinculos) : IUnidadesDaConta
{
    public async Task<IReadOnlyList<Guid>> ListarAsync(Guid organizacaoId, Guid contaId, CancellationToken cancellationToken) =>
        [.. (await vinculos.ListarDoUsuarioAsync(organizacaoId, contaId, cancellationToken)).Select(u => u.Id)];
}

/// <summary>
/// Applies an accepted invitation's profile and unit inside the accept's unit of work (F4-0292). Identidade depends on neither module, so the host joins them: the profile goes through
/// <see cref="GestaoDePerfis"/> with the INVITER's rights, the unit through <see cref="UnidadesDoUsuario"/>. Anything that is gone or no longer grantable is skipped, never an error.
/// </summary>
internal sealed class AplicadorDeConviteAdapter(GestaoDePerfis perfis, UnidadesDoUsuario unidades) : IAplicadorDeConvite
{
    public async Task AplicarAsync(OrganizationContext organization, Guid contaId, Guid convidadoPor, Guid? perfilId, Guid? unidadeId, CancellationToken cancellationToken)
    {
        if (perfilId is { } perfil)
        {
            _ = await perfis.AtribuirDoConviteAsync(organization, convidadoPor, contaId, perfil, cancellationToken);
        }

        if (unidadeId is { } unidade)
        {
            var pode = await perfis.ConvidantePodeNaUnidadeAsync(organization, convidadoPor, UsuarioPermissions.Convidar, unidade, cancellationToken);
            _ = await unidades.VincularDoConviteAsync(organization, convidadoPor, contaId, unidade, pode, cancellationToken);
        }
    }
}
