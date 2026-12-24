using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

/// <summary>The chart of accounts (F4-0297): categories of receita and despesa under fixed DRE groups. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeCategoriasDeDespesa(IUnitOfWork unitOfWork, ICategoriaDeDespesaStore store, IAuditLog audit, IClock clock)
{
    /// <summary>The expense categories by name (what a bill can use); the initial plan is created on the first read.</summary>
    public Task<IReadOnlyList<CategoriaDeDespesa>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                return await store.ListarAsync(org, ct);
            },
            cancellationToken);
    }

    /// <summary>The whole chart, or one type of it; the initial plan is created on the first read.</summary>
    public Task<IReadOnlyList<CategoriaDeDespesa>> ListarPlanoAsync(IRequestContext request, string? tipo = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                var todas = await store.ListarPlanoAsync(org, ct);
                return tipo is null ? todas : (IReadOnlyList<CategoriaDeDespesa>)[.. todas.Where(c => c.Tipo == tipo)];
            },
            cancellationToken);
    }

    public async Task<RespostaDaCategoria> CriarAsync(IRequestContext request, string? nome, string? tipo = null, string? grupo = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tipoFinal = tipo ?? PlanoDeContas.Despesa;
        var grupoFinal = grupo ?? (PlanoDeContas.TipoValido(tipoFinal) ? PlanoDeContas.GrupoPadrao(tipoFinal) : null);
        if (RegrasDeContaAPagar.NomeDeCategoria(nome) is not { } limpo || !PlanoDeContas.GrupoValido(tipoFinal, grupoFinal))
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.Invalido);
        }

        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                    if (await store.NomeEmUsoAsync(org, limpo, ct))
                    {
                        return new RespostaDaCategoria(ResultadoDaCategoria.NomeEmUso);
                    }

                    var nova = new CategoriaDeDespesa(EntityId.New().Value, limpo, true, tipoFinal, grupoFinal!);
                    await store.InserirAsync(org, nova, clock.UtcNow, ct);
                    await audit.RecordAsync(
                        request,
                        new AuditEntry { Action = FinanceiroAuditActions.CriarCategoria, ObjectType = "categoria-despesa", ObjectId = nova.Id.ToString("D"), After = Retrato(nova) },
                        ct);
                    return new RespostaDaCategoria(ResultadoDaCategoria.Ok, nova);
                },
                cancellationToken);
        }
        catch (NomeRepetidoException)
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.NomeEmUso);
        }
    }

    /// <summary>Renames, moves to another group of the same type and deactivates or reactivates; each change is its own audit record. A deactivated category leaves the choices, never the history.</summary>
    public async Task<RespostaDaCategoria> AtualizarAsync(IRequestContext request, Guid id, MudancaDeCategoria mudanca, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(mudanca);
        var nome = mudanca.Nome is null ? null : RegrasDeContaAPagar.NomeDeCategoria(mudanca.Nome);
        if ((mudanca.Nome is not null && nome is null) || (mudanca is { Nome: null, Grupo: null, Ativo: null }))
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.Invalido);
        }

        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.GarantirPadroesAsync(org, clock.UtcNow, ct);
                    if (!await store.TravarAsync(org, id, ct) || await store.AcharAsync(org, id, ct) is not { } antes)
                    {
                        return new RespostaDaCategoria(ResultadoDaCategoria.NaoEncontrada);
                    }

                    if (mudanca.Grupo is not null && !PlanoDeContas.GrupoValido(antes.Tipo, mudanca.Grupo))
                    {
                        return new RespostaDaCategoria(ResultadoDaCategoria.Invalido);
                    }

                    var depois = antes with { Nome = nome ?? antes.Nome, Grupo = mudanca.Grupo ?? antes.Grupo, Ativo = mudanca.Ativo ?? antes.Ativo };
                    if (depois == antes)
                    {
                        return new RespostaDaCategoria(ResultadoDaCategoria.Ok, antes);
                    }

                    await store.AtualizarAsync(org, depois, ct);
                    foreach (var acao in Acoes(antes, depois))
                    {
                        await audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "categoria-despesa", ObjectId = id.ToString("D"), Before = Retrato(antes), After = Retrato(depois) }, ct);
                    }

                    return new RespostaDaCategoria(ResultadoDaCategoria.Ok, depois);
                },
                cancellationToken);
        }
        catch (NomeRepetidoException)
        {
            return new RespostaDaCategoria(ResultadoDaCategoria.NomeEmUso);
        }
    }

    /// <summary>Deletes a category no bill uses; otherwise refuses (it can only be deactivated).</summary>
    public Task<RespostaDaCategoria> ApagarAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarAsync(org, id, ct) || await store.AcharAsync(org, id, ct) is not { } categoria)
                {
                    return new RespostaDaCategoria(ResultadoDaCategoria.NaoEncontrada);
                }

                if (await store.EmUsoAsync(org, id, ct))
                {
                    return new RespostaDaCategoria(ResultadoDaCategoria.EmUso);
                }

                await store.ApagarAsync(org, id, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = FinanceiroAuditActions.ApagarCategoria, ObjectType = "categoria-despesa", ObjectId = id.ToString("D"), Before = Retrato(categoria) }, ct);
                return new RespostaDaCategoria(ResultadoDaCategoria.Ok, categoria);
            },
            cancellationToken);
    }

    private static IEnumerable<string> Acoes(CategoriaDeDespesa antes, CategoriaDeDespesa depois)
    {
        if (antes.Nome != depois.Nome)
        {
            yield return FinanceiroAuditActions.RenomearCategoria;
        }

        if (antes.Grupo != depois.Grupo)
        {
            yield return FinanceiroAuditActions.MoverCategoria;
        }

        if (antes.Ativo != depois.Ativo)
        {
            yield return depois.Ativo ? FinanceiroAuditActions.ReativarCategoria : FinanceiroAuditActions.DesativarCategoria;
        }
    }

    private static JsonObject Retrato(CategoriaDeDespesa c) => new() { ["nome"] = c.Nome, ["tipo"] = c.Tipo, ["grupo"] = c.Grupo, ["ativo"] = c.Ativo };
}
