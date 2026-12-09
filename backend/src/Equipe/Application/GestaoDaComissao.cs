using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Equipe.Application;

/// <summary>The rule as it applies to a place: what the layers resolved to, and whether the organization locked it.</summary>
public sealed record RegraDeComissaoEmVigor(decimal Percentual, bool IncluirTaxaDeServico, bool AbaterDescontos, bool TravadaPelaOrganizacao);

public sealed record ExcecaoDeComissao(Guid ColaboradorId, string Nome, decimal Percentual, bool Ativo);

/// <summary>
/// <c>Vigente</c>: for the ACTIVE unit of the session (or the organization when it has none). <c>DaOrganizacao</c>: what the organization layer alone resolves to, the starting point of every unit.
/// </summary>
public sealed record ComissaoConsultada(RegraDeComissaoEmVigor Vigente, RegraDeComissaoEmVigor DaOrganizacao, IReadOnlyList<ExcecaoDeComissao> Excecoes);

/// <summary>The layered commission rule and the exceptions per waiter. Who may call is the route's job (<c>comissao:configurar</c>); the rule is written through the layered settings (version, history, audit).</summary>
public sealed class GestaoDaComissao(IUnitOfWork unitOfWork, IColaboradorStore store, ISettings settings, Configuracoes configuracoes, IAuditLog audit, IClock clock)
{
    public async Task<ComissaoConsultada> ConsultarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var agora = clock.UtcNow;
        var vigente = await ResolverAsync(org, unidade, agora, cancellationToken);
        var daOrganizacao = unidade is null ? vigente : await ResolverAsync(org, null, agora, cancellationToken);
        var colaboradores = await unitOfWork.ExecuteAsync(request, ct => store.ListarAsync(org, ct), cancellationToken);
        return new ComissaoConsultada(
            vigente,
            daOrganizacao,
            [.. colaboradores.Where(c => c.ComissaoExcecaoPercentual is not null).Select(c => new ExcecaoDeComissao(c.Id, c.Nome, c.ComissaoExcecaoPercentual!.Value, c.Ativo))]);
    }

    /// <summary>
    /// Replaces the rule on one layer: a null value goes back to inheriting (the unit's parent, then the default). <paramref name="travado"/> (organization layer only) forbids the units
    /// to change it; null keeps it as it is. The three options are written one by one, each with its own version and audit record.
    /// </summary>
    public async Task<ResultadoConfiguracao> AlterarRegraAsync(IRequestContext request, CamadaDeEscrita camada, decimal? percentual, bool? incluirTaxaDeServico, bool? abaterDescontos, bool? travado, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (percentual is { } p && !RegrasDeComissao.PercentualValido(p))
        {
            return ResultadoConfiguracao.ValorInvalido;
        }

        var opcoes = new (SettingDefinition Definicao, string? Valor)[]
        {
            (EquipeSettings.ComissaoPercentual, percentual?.ToString(CultureInfo.InvariantCulture)),
            (EquipeSettings.IncluirTaxaDeServico, incluirTaxaDeServico is { } i ? (i ? "true" : "false") : null),
            (EquipeSettings.AbaterDescontos, abaterDescontos is { } a ? (a ? "true" : "false") : null),
        };
        foreach (var (definicao, valor) in opcoes)
        {
            var resultado = await configuracoes.AlterarComPermissaoAsync(request, new AlterarConfiguracao(definicao.Key, camada, valor, travado, null, null), EquipePermissions.ConfigurarComissao, cancellationToken);
            if (resultado != ResultadoConfiguracao.Ok)
            {
                return resultado;
            }
        }

        return ResultadoConfiguracao.Ok;
    }

    /// <summary>Sets (or, with null, removes) the percentage of one waiter, which wins over every layer. Only a waiter has one.</summary>
    public Task<RespostaDoColaborador> DefinirExcecaoAsync(IRequestContext request, Guid colaboradorId, decimal? percentual, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (percentual is { } p && !RegrasDeComissao.PercentualValido(p))
        {
            return Task.FromResult(new RespostaDoColaborador(ResultadoDoColaborador.Invalido));
        }

        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.AcharAsync(org, colaboradorId, ct) is not { } antes)
                {
                    return new RespostaDoColaborador(ResultadoDoColaborador.NaoEncontrado);
                }

                if (antes.Funcao != RegrasDeColaborador.Garcom)
                {
                    return new RespostaDoColaborador(ResultadoDoColaborador.Invalido);
                }

                await store.DefinirExcecaoAsync(org, colaboradorId, percentual, clock.UtcNow, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = EquipeAuditActions.ComissaoExcecao,
                        ObjectType = "colaborador",
                        ObjectId = colaboradorId.ToString("D"),
                        Before = new JsonObject { ["percentual"] = antes.ComissaoExcecaoPercentual },
                        After = new JsonObject { ["percentual"] = percentual },
                    },
                    ct);
                return new RespostaDoColaborador(ResultadoDoColaborador.Ok, antes with { ComissaoExcecaoPercentual = percentual });
            },
            cancellationToken);
    }

    private async Task<RegraDeComissaoEmVigor> ResolverAsync(Guid org, Guid? unidade, DateTimeOffset agora, CancellationToken ct)
    {
        var percentual = await settings.ResolveAsync(EquipeSettings.ComissaoPercentual, org, unidade, agora, ct);
        var taxa = await settings.ResolveAsync(EquipeSettings.IncluirTaxaDeServico, org, unidade, agora, ct);
        var descontos = await settings.ResolveAsync(EquipeSettings.AbaterDescontos, org, unidade, agora, ct);
        return new RegraDeComissaoEmVigor(percentual.AsDecimal(), taxa.AsBoolean(), descontos.AsBoolean(), percentual.LockedByOrganization || taxa.LockedByOrganization || descontos.LockedByOrganization);
    }
}
