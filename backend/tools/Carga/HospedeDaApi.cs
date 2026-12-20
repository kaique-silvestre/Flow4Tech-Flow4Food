using System.Reflection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Flow4Tech.Carga;

/// <summary>
/// The server's own service container (the same registrations the API runs with), built in process so the tool can create accounts, profiles and payment methods through the real services.
/// The API's entry point is internal and exposed by name only to the other tools of the repository, so it is reached by reflection here instead of editing the API project for a load tool.
/// </summary>
internal sealed class HospedeDaApi : IAsyncDisposable
{
    private readonly object _fabrica;
    private readonly IAsyncDisposable _descarte;

    private HospedeDaApi(object fabrica, IServiceProvider servicos)
    {
        _fabrica = fabrica;
        _descarte = (IAsyncDisposable)fabrica;
        Servicos = servicos;
    }

    public IServiceProvider Servicos { get; }

    public static HospedeDaApi Criar(string appUrl)
    {
        // The host binds its port like in production (PORT, else 8080): an in-process copy must not take 8080 from another stack on this machine, so it listens on a free loopback port.
        if (Environment.GetEnvironmentVariable("PORT") is null && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null)
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://127.0.0.1:0");
        }

        var programa = Assembly.Load("Flow4Tech.Api").GetType("Program", throwOnError: true)!;
        var tipoDaFabrica = typeof(WebApplicationFactory<>).MakeGenericType(programa);
        var baseDaFabrica = Activator.CreateInstance(tipoDaFabrica)!;
        var configurar = (Action<IWebHostBuilder>)(builder =>
        {
            _ = builder.UseEnvironment("Testing");
            _ = builder.UseContentRoot(Path.GetDirectoryName(programa.Assembly.Location)!);
            _ = builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = BancoDeCarga.ToConnectionString(appUrl),
                    ["Flow4Tech:Tokens:AppKey"] = "carga-seed-only-token-key-not-used-for-anything-real",
                }));
        });
        var comConfiguracao = tipoDaFabrica.GetMethod("WithWebHostBuilder", [typeof(Action<IWebHostBuilder>)])!.Invoke(baseDaFabrica, [configurar])!;
        var servicos = (IServiceProvider)tipoDaFabrica.GetProperty("Services")!.GetValue(comConfiguracao)!;
        return new HospedeDaApi(comConfiguracao, servicos);
    }

    public async ValueTask DisposeAsync() => await _descarte.DisposeAsync();
}
