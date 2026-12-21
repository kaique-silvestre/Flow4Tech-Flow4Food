using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Permissoes.Application;

public enum ResultadoPelaPlataforma
{
    Ok,

    /// <summary>The profile model already was an ordinary profile of the organization (nothing written).</summary>
    JaEstava,

    /// <summary>The organization, the profile, the model or the (active) account does not exist.</summary>
    NaoEncontrado,

    /// <summary>The profile is inactive: it cannot be handed to a person.</summary>
    PerfilInativo,

    /// <summary>The profile carries a deny and the person is an owner: an owner is never reached by a deny (there must always be a working owner).</summary>
    DonoIntocavel,
}

public sealed record PerfilDaOrganizacao(Guid Id, string Nome, string? ModeloChave, bool Ativo, bool Bloqueado, int Regras, int Titulares);

public sealed record ModeloOferecido(string Chave, string Nome, int Permissoes, Guid? PerfilId);

public sealed record PerfisDaOrganizacao(IReadOnlyList<PerfilDaOrganizacao> Perfis, IReadOnlyList<ModeloOferecido> Modelos);

public sealed record ResultadoDoModelo(ResultadoPelaPlataforma Resultado, Guid? PerfilId);

/// <summary>
/// Control Tower (F4-0278): the profiles of an organization as the PLATFORM touches them: list them, create a ready-made model (<see cref="ModelosDePerfil"/>) as an ordinary custom profile and hand a profile to a
/// person or take it back. The actor is an administrator of the platform, not an account of the organization, so there is no "rights of the caller" to compare: the guards that remain are the ones about the DATA (an
/// inactive profile is not handed out, a deny never reaches an owner). The administrator's name and the reason go into every audit record of the organization. Who may call it is decided by the route (platform catalog). Every member runs INSIDE a unit of work of the organization that the caller opened (the one layer allowed to build the context): <paramref name="organizacao"/> is its context.
/// </summary>
public sealed class PerfisPelaPlataforma(IPolicySource policies, IPerfilStore store, IAuditLog audit, IClock clock)
{
    public async Task<PerfisDaOrganizacao> ListarAsync(OrganizationContext organizacao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        var organizacaoId = organizacao.OrganizationId;
        var perfis = await store.ListarAsync(organizacaoId, cancellationToken);
        var atribuicoes = await store.AtribuicoesAsync(organizacaoId, cancellationToken);
        IReadOnlyList<PerfilDaOrganizacao> lista = [.. perfis.Select(p => new PerfilDaOrganizacao(p.Id, p.Nome, p.ModeloChave, p.Ativo, p.Bloqueado, p.Regras.Count, atribuicoes.Count(a => p.Id == a.PerfilId)))];
        IReadOnlyList<ModeloOferecido> modelos = [.. ModelosDePerfil.Todos.Select(m => new ModeloOferecido(m.Chave, m.Nome, m.Permissoes.Count, perfis.FirstOrDefault(p => p.ModeloChave == m.Chave)?.Id))];
        return new PerfisDaOrganizacao(lista, modelos);
    }

    /// <summary>Creates the profile of the model when the organization has none (by key or by name). Repeating is harmless: <see cref="ResultadoPelaPlataforma.JaEstava"/>.</summary>
    public async Task<ResultadoDoModelo> AplicarModeloAsync(OrganizationContext organizacao, string chave, string operador, string motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var modelo = ModelosDePerfil.Todos.FirstOrDefault(m => m.Chave == chave);
        if (modelo is null)
        {
            return new ResultadoDoModelo(ResultadoPelaPlataforma.NaoEncontrado, null);
        }

        var organizacaoId = organizacao.OrganizationId;
        var existente = (await store.ListarAsync(organizacaoId, cancellationToken)).FirstOrDefault(p => p.ModeloChave == modelo.Chave);
        if (existente is not null)
        {
            return new ResultadoDoModelo(ResultadoPelaPlataforma.JaEstava, existente.Id);
        }

        var set = await policies.ObterAsync(organizacaoId, cancellationToken);
        var regras = ModelosDePerfil.Regras(modelo).Where(r => set.KnownPermissions.Contains(r.Permission)).ToList();
        var id = EntityId.New().Value;
        if (!await store.CriarAsync(organizacaoId, new PerfilPersonalizado(id, modelo.Nome, null, false, regras, ModeloChave: modelo.Chave), clock.UtcNow, cancellationToken))
        {
            return new ResultadoDoModelo(ResultadoPelaPlataforma.JaEstava, null);
        }

        await audit.RecordAsync(
            organizacao,
            new AuditEntry
            {
                Action = PerfisAuditActions.PerfilCriar,
                ObjectType = "perfil",
                ObjectId = ChavesDePerfil.Personalizado(id),
                After = new JsonObject { ["nome"] = modelo.Nome, ["modeloChave"] = modelo.Chave, ["regras"] = regras.Count, ["operador"] = operador, ["motivo"] = motivo },
            },
            cancellationToken);
        return new ResultadoDoModelo(ResultadoPelaPlataforma.Ok, id);
    }

    /// <summary>Hands the custom profile to the person (<paramref name="atribuir"/>) or takes it back. Taking back what the person does not hold is <see cref="ResultadoPelaPlataforma.JaEstava"/>.</summary>
    public async Task<ResultadoPelaPlataforma> AtribuirAsync(OrganizationContext organizacao, Guid contaId, Guid perfilId, bool atribuir, string operador, string motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        ArgumentException.ThrowIfNullOrWhiteSpace(operador);
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var organizacaoId = organizacao.OrganizationId;
        var perfil = await store.ObterAsync(organizacaoId, perfilId, cancellationToken);
        if (perfil is null || !await store.ContaAtivaExisteAsync(organizacaoId, contaId, cancellationToken))
        {
            return ResultadoPelaPlataforma.NaoEncontrado;
        }

        if (atribuir)
        {
            if (!perfil.Ativo)
            {
                return ResultadoPelaPlataforma.PerfilInativo;
            }

            if (await TemNegacaoAsync(organizacaoId, perfil, cancellationToken) && (await store.DonosAsync(organizacaoId, cancellationToken)).Contains(contaId))
            {
                return ResultadoPelaPlataforma.DonoIntocavel;
            }
        }

        var mudou = atribuir
            ? await store.AtribuirAsync(organizacaoId, contaId, perfilId, cancellationToken)
            : await store.RemoverAtribuicaoAsync(organizacaoId, contaId, perfilId, cancellationToken);
        if (!mudou)
        {
            return ResultadoPelaPlataforma.JaEstava;
        }

        await audit.RecordAsync(
            organizacao,
            new AuditEntry
            {
                Action = atribuir ? PerfisAuditActions.PerfilAtribuir : PerfisAuditActions.PerfilRemoverAtribuicao,
                ObjectType = "usuario",
                ObjectId = contaId.ToString("D"),
                After = new JsonObject { ["perfilId"] = ChavesDePerfil.Personalizado(perfilId), ["perfil"] = perfil.Nome, ["operador"] = operador, ["motivo"] = motivo },
            },
            cancellationToken);
        return ResultadoPelaPlataforma.Ok;
    }

    // The deny may be the profile's own or the template it follows.
    private async Task<bool> TemNegacaoAsync(Guid organizacaoId, PerfilPersonalizado perfil, CancellationToken cancellationToken)
    {
        if (perfil.Regras.Any(r => r.Effect == RuleEffect.Deny))
        {
            return true;
        }

        if (!perfil.AcompanhaModelo || perfil.Modelo is null)
        {
            return false;
        }

        if (Guid.TryParse(perfil.Modelo, out var id))
        {
            return (await store.ObterAsync(organizacaoId, id, cancellationToken))?.Regras.Any(r => r.Effect == RuleEffect.Deny) == true;
        }

        return PolicyEvaluator.RulesOfProfile(await policies.ObterAsync(organizacaoId, cancellationToken), perfil.Modelo).Any(r => r.Effect == RuleEffect.Deny);
    }
}
