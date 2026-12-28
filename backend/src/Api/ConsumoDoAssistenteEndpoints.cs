using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary><c>TetoMensal</c>, in tokens, null: no ceiling.</summary>
internal sealed record LimitesDoAssistenteDto(int MensagensPorDia, long? TetoMensal);

internal sealed record ConsumoDaPessoaDto(string Pessoa, string Unidade, int Mensagens, long Tokens);

/// <summary><c>Mensagens</c> and <c>Tokens</c> are of every unit, as the ceiling is; <c>Pessoas</c> only of the units the caller sees. <c>Situacao</c>: <c>livre</c>, <c>perto</c> (80%) or <c>no-teto</c> (stopped).</summary>
internal sealed record ConsumoDoAssistenteDto(DateOnly Mes, int Mensagens, long Tokens, long? TetoMensal, string Situacao, List<ConsumoDaPessoaDto> Pessoas);

/// <summary>How much the assistant may be used and how much it was used this month (F4-0375).</summary>
internal static class ConsumoDoAssistenteEndpoints
{
    private const long Body = 1024;

    public static void MapConsumoDoAssistente(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/assistente/limites", async (RequestContextAccessor request, ConsumoDoAssistente consumo, CancellationToken cancellationToken) =>
            {
                var l = await consumo.LimitesAsync(request, cancellationToken);
                return Results.Ok(new LimitesDoAssistenteDto(l.MensagensPorDia, l.TetoMensal));
            })
            .WithName("getLimitesDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.ConfigurarLimites)
            .Produces<LimitesDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/assistente/limites", async (LimitesDoAssistenteDto body, RequestContextAccessor request, ConsumoDoAssistente consumo, CancellationToken cancellationToken) =>
                await consumo.DefinirAsync(request, new LimitesDeUso(body.MensagensPorDia, body.TetoMensal), cancellationToken)
                    ? Results.NoContent()
                    : Results.Json(new AssistenteErro("invalido"), statusCode: StatusCodes.Status400BadRequest))
            .WithName("definirLimitesDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .WithBodyLimit(Body)
            .RequirePermission(AssistentePermissions.ConfigurarLimites, sensitive: true)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<AssistenteErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/assistente/consumo", async (RequestContextAccessor request, ConsumoDoAssistente consumo, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var c = await consumo.DoMesAsync(request, cancellationToken);
                var nomes = await ComprasEndpoints.NomesAsync(request, contas, unitOfWork, cancellationToken);
                return Results.Ok(new ConsumoDoAssistenteDto(
                    c.Mes,
                    c.Mensagens,
                    c.Tokens,
                    c.Limites.TetoMensal,
                    c.Faixa switch
                    {
                        FaixaDoTeto.NoTeto => "no-teto",
                        FaixaDoTeto.Perto => "perto",
                        _ => "livre",
                    },
                    [.. c.Pessoas.Select(p => new ConsumoDaPessoaDto(nomes.GetValueOrDefault(p.Consumo.ContaId, "Conta removida"), p.Unidade, p.Consumo.Mensagens, p.Consumo.Tokens))]));
            })
            .WithName("getConsumoDoAssistente")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(AssistentePermissions.VerConsumo)
            .Produces<ConsumoDoAssistenteDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}

/// <summary>The units the person is linked to, only those where the one engine says they may see the use.</summary>
internal sealed class UnidadesDoConsumo(IUnidadeVinculos vinculos, IUnitOfWork unitOfWork, IPerfisDoUsuario perfis, IAuthorizationEngine engine) : IUnidadesDoConsumo
{
    public async Task<IReadOnlyDictionary<Guid, string>> ListarAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var visiveis = new Dictionary<Guid, string>();
        foreach (var unidade in await unitOfWork.ExecuteAsync(request, ct => vinculos.ListarDoUsuarioAsync(org, request.UserId, ct), cancellationToken))
        {
            var chaves = await perfis.ListarAsync(new OrganizationContext(org, unidade.Id), request.UserId, cancellationToken);
            if ((await engine.DecidirAsync(new Subject(request.UserId, chaves), AssistentePermissions.VerConsumo, new Scope(org, unidade.Id), new DecisionContext(), cancellationToken)).IsAllowed)
            {
                visiveis[unidade.Id] = unidade.Nome;
            }
        }

        return visiveis;
    }
}
