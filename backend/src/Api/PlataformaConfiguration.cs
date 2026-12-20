using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// Reads the Control Tower settings from configuration (environment variables) when the first service needs them, after ALL configuration sources are loaded.
/// <list type="bullet">
/// <item><c>Flow4Tech:Plataforma:IpsPermitidos</c> (list, <c>__0</c>, <c>__1</c>..., or one text separated by commas): the SEED of the list of addresses that may reach <c>/control</c> (the list itself is a global parameter, saved in the database: this one is used only until the first save). An invalid entry stops the host.</item>
/// <item><c>SessaoInatividadeMinutos</c> (30), <c>SessaoAbsolutaHoras</c> (8), <c>LoginTentativas</c> (5), <c>LoginBloqueioMinutos</c> (15), <c>Ambiente</c> (producao).</item>
/// <item>The tokens use <c>Flow4Tech:Tokens:ControlKey</c> (at least 32 bytes); without it every <c>/control</c> route answers 404. The database credential is <c>PLATFORM_DATABASE_URL</c> / <c>ConnectionStrings__Platform</c>.</item>
/// </list>
/// </summary>
internal static class PlataformaConfiguration
{
    public static OpcoesDoControl Opcoes(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var ips = configuration.GetSection("Flow4Tech:Plataforma:IpsPermitidos").Get<string[]>() ?? [];
        if (ips.Length == 0 && configuration["Flow4Tech:Plataforma:IpsPermitidos"] is { Length: > 0 } texto)
        {
            ips = texto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        // The seed of the allow list only (F4-0280: once saved, the list lives in the database). An invalid entry still stops the host.
        _ = new ListaDeIps(ips);
        return new OpcoesDoControl
        {
            IpsIniciais = ips,
            Inatividade = TimeSpan.FromMinutes(configuration.GetValue("Flow4Tech:Plataforma:SessaoInatividadeMinutos", 30)),
            Absoluta = TimeSpan.FromHours(configuration.GetValue("Flow4Tech:Plataforma:SessaoAbsolutaHoras", 8)),
            TentativasPorEmail = configuration.GetValue("Flow4Tech:Plataforma:LoginTentativas", 5),
            BloqueioDeLogin = TimeSpan.FromMinutes(configuration.GetValue("Flow4Tech:Plataforma:LoginBloqueioMinutos", 15)),
            Ambiente = configuration["Flow4Tech:Plataforma:Ambiente"] is { Length: > 0 } ambiente ? ambiente : "producao",
        };
    }
}
