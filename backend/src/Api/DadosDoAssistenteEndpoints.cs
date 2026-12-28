using System.Text.Json.Serialization;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

/// <summary><c>Id</c>: <c>vendas</c>, <c>cozinha</c>, <c>estoque</c>, <c>caixa</c>, <c>financeiro</c> or <c>cardapio</c>. <c>Ligada</c>: the AI may see it, always within what each person may see.</summary>
internal sealed record CategoriaDeDadosDto(string Id, bool Ligada);

internal sealed record LigarCategoriaDeDadosRequest([property: JsonRequired] bool Ligada);

/// <summary>Which kinds of data of the house the AI may see (F4-0374): one choice for the whole organization, kept as a layered setting (version, history and audit), with its own permission.</summary>
internal static class DadosDoAssistenteEndpoints
{
    public static void MapDadosDoAssistente(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/assistente/dados", async (RequestContextAccessor request, ISettings settings, IClock clock, CancellationToken cancellationToken) =>
            {
                var categorias = new List<CategoriaDeDadosDto>();
                foreach (var categoria in CategoriasDeDados.Todas)
                {
                    var opcao = await settings.ResolveAsync(categoria.Opcao, request.Organization.OrganizationId, null, clock.UtcNow, cancellationToken);
                    categorias.Add(new CategoriaDeDadosDto(categoria.Id, opcao.AsBoolean()));
                }

                return Results.Ok(categorias);
            })
            .WithName("getDadosDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarDados)
            .Produces<List<CategoriaDeDadosDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/assistente/dados/{assunto}", async (string assunto, LigarCategoriaDeDadosRequest body, RequestContextAccessor request, Configuracoes configuracoes, CancellationToken cancellationToken) =>
            {
                if (CategoriasDeDados.Todas.FirstOrDefault(c => c.Id == assunto) is not { } achada)
                {
                    return Results.NotFound();
                }

                var comando = new AlterarConfiguracao(achada.Opcao.Key, CamadaDeEscrita.Organizacao, body.Ligada ? "true" : "false", null, null, null);
                return await configuracoes.AlterarComPermissaoAsync(request, comando, AssistentePermissions.ConfigurarDados, cancellationToken) switch
                {
                    ResultadoConfiguracao.Ok => Results.NoContent(),
                    ResultadoConfiguracao.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
                    _ => Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .WithName("alterarDadosDoAssistente")
            .RequireSession()
            .WithBodyLimit(1024)
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarDados, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
