using Flow4Tech.Api;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Kernel.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Flow4Tech.Architecture.Tests;

/// <summary>F4-0374: a tool of the assistant is a door to the house's data like a route is. It declares who may pass, and a query declares exactly what the routes that show the same declare.</summary>
public sealed class ConsultasDoAssistenteTests
{
    // The services are only built and read: nothing opens this connection.
    private sealed class Host : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=1;Database=nenhum");
    }

    [Fact]
    public void Every_tool_declares_permissions_of_the_catalog_and_a_name_of_its_own()
    {
        using var api = new Host();
        var ferramentas = api.Services.GetServices<IFerramentaDoAssistente>().ToList();
        var catalogo = ModuleCatalog.Load(AppContext.BaseDirectory);

        Assert.True(ferramentas.Count > 1);
        Assert.All(ferramentas, f => Assert.NotEmpty(f.Permissoes));
        Assert.All(ferramentas.SelectMany(f => f.Permissoes), p => Assert.Contains(p, catalogo));
        Assert.Equal(ferramentas.Count, ferramentas.Select(f => f.Nome).Distinct().Count());

        // A tool that takes data of the house to the AI is a query, with a kind of data the owner can turn off.
        Assert.All(ferramentas.Where(f => f is not FerramentaAbrirTela), f => Assert.IsAssignableFrom<ConsultaDaCasa>(f));
        Assert.All(ferramentas.OfType<ConsultaDaCasa>(), c => Assert.Contains(c.Categoria, CategoriasDeDados.Todas));
    }

    [Fact]
    public void Every_query_asks_for_the_same_permissions_and_areas_as_the_routes_it_names_and_points_to_a_registered_screen()
    {
        using var api = new Host();
        var rotas = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .ToLookup(e => e.RoutePattern.RawText);
        var telas = api.Services.GetRequiredService<ConhecimentoDoSistema>().Telas.Select(t => t.Caminho).ToList();
        foreach (var consulta in api.Services.GetServices<IFerramentaDoAssistente>().OfType<ConsultaDaCasa>())
        {
            Assert.NotEmpty(consulta.Rotas);
            var declaradas = consulta.Rotas.SelectMany(r => Assert.Single(rotas[r]).Metadata.GetOrderedMetadata<PermissionDeclaration>()).Select(m => m.Name).Distinct().Order().ToList();
            Assert.Equal(declaradas, consulta.Permissoes.Except(consulta.PermissoesDoServico).Order());
            Assert.Subset(consulta.Permissoes.ToHashSet(), consulta.PermissoesDoServico.ToHashSet());
            Assert.Equal(consulta.Rotas.Select(r => FuncionalidadesDasRotas.De("GET", r)).Distinct(), consulta.Areas);
            Assert.Contains(consulta.Caminho, telas);
        }
    }
}
