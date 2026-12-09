using System.Text.Json.Serialization;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

/// <summary><c>Funcao</c>: garcom, caixa, cozinha, gerente or outro. <c>UsuarioId</c> is the account when the person has access. <c>ComissaoExcecaoPercentual</c> is the waiter's own percentage (null follows the rule).</summary>
internal sealed record ColaboradorDto(Guid Id, string Nome, string Funcao, string? Telefone, Guid? UsuarioId, decimal? ComissaoExcecaoPercentual, bool Ativo, int Versao, List<Guid> UnidadeIds);

/// <summary><c>Ativo</c> and <c>Versao</c> only matter when changing an existing collaborator. At least one unit is required.</summary>
internal sealed record SalvarColaboradorRequest(string? Nome, string? Funcao, string? Telefone = null, Guid? UsuarioId = null, List<Guid>? UnidadeIds = null, bool Ativo = true, int Versao = 0);

internal sealed record RegraDeComissaoDto(decimal Percentual, bool IncluirTaxaDeServico, bool AbaterDescontos, bool TravadaPelaOrganizacao);

internal sealed record ExcecaoDeComissaoDto(Guid ColaboradorId, string Nome, decimal Percentual, bool Ativo);

/// <summary><c>Vigente</c> is what applies to the active unit; <c>DaOrganizacao</c> what the organization layer alone gives.</summary>
internal sealed record ComissaoDto(RegraDeComissaoDto Vigente, RegraDeComissaoDto DaOrganizacao, List<ExcecaoDeComissaoDto> Excecoes);

/// <summary><c>Camada</c>: organizacao or unidade (the session's active unit). A null value goes back to inheriting. <c>Travado</c> (organizacao only) stops the units from changing the rule; null keeps it.</summary>
internal sealed record AlterarComissaoRequest([property: JsonRequired] string Camada, decimal? Percentual = null, bool? IncluirTaxaDeServico = null, bool? AbaterDescontos = null, bool? Travado = null);

/// <summary>A null <c>Percentual</c> removes the exception.</summary>
internal sealed record ExcecaoDeComissaoRequest(decimal? Percentual = null);

internal sealed record EquipeErro(string Codigo);

internal static class EquipeEndpoints
{
    private const long Body = 4096;

    public static void MapEquipe(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/equipe/colaboradores", async (RequestContextAccessor request, GestaoDeColaboradores colaboradores, CancellationToken cancellationToken) =>
                Results.Ok((await colaboradores.ListarAsync(request, cancellationToken)).Select(Dto).ToList()))
            .WithName("listColaboradores")
            .RequireSession()
            .RequirePermission(EquipePermissions.Ver)
            .Produces<List<ColaboradorDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/equipe/colaboradores", async (SalvarColaboradorRequest body, RequestContextAccessor request, GestaoDeColaboradores colaboradores, CancellationToken cancellationToken) =>
            {
                var r = await colaboradores.CriarAsync(request, Dados(body), cancellationToken);
                return r.Resultado == ResultadoDoColaborador.Ok ? Results.Json(Dto(r.Colaborador!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarColaborador")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.Gerenciar)
            .Produces<ColaboradorDto>(StatusCodes.Status201Created)
            .Produces<EquipeErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EquipeErro>(StatusCodes.Status409Conflict);

        app.MapPut("/equipe/colaboradores/{id:guid}", async (Guid id, SalvarColaboradorRequest body, RequestContextAccessor request, GestaoDeColaboradores colaboradores, CancellationToken cancellationToken) =>
            {
                var r = await colaboradores.AlterarAsync(request, id, Dados(body), body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoColaborador.Ok ? Results.Ok(Dto(r.Colaborador!)) : Erro(r.Resultado);
            })
            .WithName("alterarColaborador")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.Gerenciar)
            .Produces<ColaboradorDto>()
            .Produces<EquipeErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EquipeErro>(StatusCodes.Status404NotFound)
            .Produces<EquipeErro>(StatusCodes.Status409Conflict);

        app.MapGet("/equipe/comissao", async (RequestContextAccessor request, GestaoDaComissao comissao, CancellationToken cancellationToken) =>
            {
                var c = await comissao.ConsultarAsync(request, cancellationToken);
                return Results.Ok(new ComissaoDto(Dto(c.Vigente), Dto(c.DaOrganizacao), [.. c.Excecoes.Select(e => new ExcecaoDeComissaoDto(e.ColaboradorId, e.Nome, e.Percentual, e.Ativo))]));
            })
            .WithName("getComissao")
            .RequireSession()
            .RequirePermission(EquipePermissions.ConfigurarComissao)
            .Produces<ComissaoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/equipe/comissao", async (AlterarComissaoRequest body, RequestContextAccessor request, GestaoDaComissao comissao, CancellationToken cancellationToken) =>
            {
                var camada = body.Camada switch
                {
                    "organizacao" => (CamadaDeEscrita?)CamadaDeEscrita.Organizacao,
                    "unidade" => CamadaDeEscrita.Unidade,
                    _ => null,
                };
                if (camada is null)
                {
                    return Erro(ResultadoConfiguracao.CamadaInvalida);
                }

                return Erro(await comissao.AlterarRegraAsync(request, camada.Value, body.Percentual, body.IncluirTaxaDeServico, body.AbaterDescontos, body.Travado, cancellationToken));
            })
            .WithName("alterarComissao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.ConfigurarComissao, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<EquipeErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EquipeErro>(StatusCodes.Status409Conflict);

        app.MapPut("/equipe/colaboradores/{id:guid}/comissao", async (Guid id, ExcecaoDeComissaoRequest body, RequestContextAccessor request, GestaoDaComissao comissao, CancellationToken cancellationToken) =>
            {
                var r = await comissao.DefinirExcecaoAsync(request, id, body.Percentual, cancellationToken);
                return r.Resultado == ResultadoDoColaborador.Ok ? Results.Ok(Dto(r.Colaborador!)) : Erro(r.Resultado);
            })
            .WithName("definirComissaoDoColaborador")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(EquipePermissions.ConfigurarComissao)
            .Produces<ColaboradorDto>()
            .Produces<EquipeErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<EquipeErro>(StatusCodes.Status404NotFound);
    }

    private static DadosDoColaborador Dados(SalvarColaboradorRequest b) => new(b.Nome, b.Funcao, b.Telefone, b.UsuarioId, b.Ativo, b.UnidadeIds);

    private static ColaboradorDto Dto(Colaborador c) => new(c.Id, c.Nome, c.Funcao, c.Telefone, c.UsuarioId, c.ComissaoExcecaoPercentual, c.Ativo, c.Versao, [.. c.UnidadeIds]);

    private static RegraDeComissaoDto Dto(RegraDeComissaoEmVigor r) => new(r.Percentual, r.IncluirTaxaDeServico, r.AbaterDescontos, r.TravadaPelaOrganizacao);

    private static IResult Erro(ResultadoDoColaborador resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoColaborador.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoColaborador.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDoColaborador.UsuarioEmUso => (StatusCodes.Status409Conflict, "usuario-em-uso"),
            ResultadoDoColaborador.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new EquipeErro(codigo), statusCode: status);
    }

    private static IResult Erro(ResultadoConfiguracao resultado) => resultado switch
    {
        ResultadoConfiguracao.Ok => Results.NoContent(),
        ResultadoConfiguracao.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
        ResultadoConfiguracao.Travada => Results.Json(new EquipeErro("travada"), statusCode: StatusCodes.Status409Conflict),
        ResultadoConfiguracao.SemUnidadeAtiva => Results.Json(new EquipeErro("sem-unidade-ativa"), statusCode: StatusCodes.Status400BadRequest),
        ResultadoConfiguracao.CamadaInvalida => Results.Json(new EquipeErro("camada-invalida"), statusCode: StatusCodes.Status400BadRequest),
        _ => Results.Json(new EquipeErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
    };
}
