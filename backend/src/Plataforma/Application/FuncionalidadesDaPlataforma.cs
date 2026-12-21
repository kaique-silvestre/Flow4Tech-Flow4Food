using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the platform trail for the feature switches (F4-0283). Stable names.</summary>
[AuditCatalog]
public static class FuncionalidadeAuditActions
{
    public const string Definir = "funcionalidade:definir";
    public const string Herdar = "funcionalidade:herdar";
}

/// <summary>Rules storage. Every member runs INSIDE a platform unit of work.</summary>
public interface IRegrasDeFuncionalidade
{
    Task<IReadOnlyList<RegraDeFuncionalidade>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>Serializes the writers until the unit of work ends.</summary>
    Task TravarAsync(CancellationToken cancellationToken);

    Task GravarAsync(RegraDeFuncionalidade regra, CancellationToken cancellationToken);

    Task RemoverAsync(string funcionalidade, Guid? organizacaoId, Guid? unidadeId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> NomesDosAutoresAsync(CancellationToken cancellationToken);
}

public sealed record ExcecaoDeFuncionalidade(string Funcionalidade, Guid? OrganizacaoId, string? OrganizacaoNome, Guid? UnidadeId, string? UnidadeNome, bool Ligada, string Motivo, string AdministradorNome, DateTimeOffset AlteradaEm);

public sealed record MatrizDeFuncionalidades(IReadOnlyList<FuncionalidadeDoCatalogo> Catalogo, IReadOnlyList<ExcecaoDeFuncionalidade> Regras, bool PodeAlterarGlobal);

/// <summary>What the administrator asks: the key, the level (<see cref="OrganizacaoId"/> null = all; with <see cref="UnidadeId"/> = one unit) and the new state (null = remove the rule, inherit).</summary>
public sealed record ComandoDeFuncionalidade(string? Funcionalidade, Guid? OrganizacaoId, Guid? UnidadeId, bool? Ligada, string? Motivo);

public sealed record ResultadoDeFuncionalidade(int Afetadas);

/// <summary>
/// The matrix of features (F4-0283): list, preview ("how many organizations change") and set/inherit a rule. Resolution is pure (<see cref="ResolucaoDeFuncionalidades"/>); a write is one platform unit of work with its audit
/// record. The scope of the administrator is applied here: outside it the organization does not exist (404); the rule for all organizations needs an unrestricted scope.
/// </summary>
public sealed class FuncionalidadesDaPlataforma(
    IRegrasDeFuncionalidade regras,
    IConsultaDeOrganizacoes consulta,
    OperacaoDePlataforma operacao,
    IOperadorDaPlataforma operador,
    IEscopoDosAdministradores escopo,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IClock clock)
{
    private const int MaximoMotivo = 500;

    /// <summary>The door the app asks (the server filter and the menu). Reads the rules on every call.</summary>
    public async Task<IReadOnlySet<string>> LigadasAsync(Guid organizacaoId, Guid? unidadeId, CancellationToken cancellationToken = default) =>
        ResolucaoDeFuncionalidades.Ligadas(await unidade.ExecutarAsync(regras.ListarAsync, cancellationToken), organizacaoId, unidadeId);

    public async Task<ResultadoDaAcao<MatrizDeFuncionalidades>> ListarAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var meu = await EscopoAsync(administradorId, cancellationToken);
        var todas = await unidade.ExecutarAsync(regras.ListarAsync, cancellationToken);
        var visiveis = todas.Where(r => r.OrganizacaoId is null || meu.Permite(r.OrganizacaoId.Value)).ToList();
        var nomes = (await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken))).ToDictionary(o => o.Id, o => o.Nome);
        var autores = await unidade.ExecutarAsync(regras.NomesDosAutoresAsync, cancellationToken);
        var unidades = new Dictionary<Guid, string>();
        foreach (var org in visiveis.Where(r => r.UnidadeId is not null).Select(r => r.OrganizacaoId!.Value).Distinct())
        {
            var (lista, _) = await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(org, (_, ct) => consulta.DetalheAsync(org, ct), cancellationToken));
            foreach (var u in lista)
            {
                unidades[u.Id] = u.Nome;
            }
        }

        var linhas = visiveis
            .OrderBy(r => r.Funcionalidade, StringComparer.Ordinal).ThenBy(r => r.OrganizacaoId).ThenBy(r => r.UnidadeId)
            .Select(r => new ExcecaoDeFuncionalidade(
                r.Funcionalidade,
                r.OrganizacaoId,
                r.OrganizacaoId is { } o && nomes.TryGetValue(o, out var n) ? n : null,
                r.UnidadeId,
                r.UnidadeId is { } u && unidades.TryGetValue(u, out var nu) ? nu : null,
                r.Ligada,
                r.Motivo,
                autores.GetValueOrDefault(r.AdministradorId, ""),
                r.AlteradaEm))
            .ToList();
        return new ResultadoDaAcao<MatrizDeFuncionalidades>(StatusDaAcao.Feito, new MatrizDeFuncionalidades(CatalogoDeFuncionalidades.Todas, linhas, !meu.Restrito));
    }

    public async Task<ResultadoDaAcao<ResultadoDeFuncionalidade>> PreviaAsync(Guid administradorId, ComandoDeFuncionalidade comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pre = await ValidarAsync(administradorId, comando, exigeMotivo: false, cancellationToken);
        if (pre is not null)
        {
            return pre;
        }

        var todas = await unidade.ExecutarAsync(regras.ListarAsync, cancellationToken);
        return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.Feito, new ResultadoDeFuncionalidade(await ContarAsync(todas, comando, cancellationToken)));
    }

    public async Task<ResultadoDaAcao<ResultadoDeFuncionalidade>> DefinirAsync(AtorDaPlataforma ator, ComandoDeFuncionalidade comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(comando);
        var pre = await ValidarAsync(ator.AdministradorId, comando, exigeMotivo: true, cancellationToken);
        if (pre is not null)
        {
            return pre;
        }

        var motivo = comando.Motivo!.Trim();
        var chave = comando.Funcionalidade!;
        return await unidade.ExecutarAsync(
            async ct =>
            {
                await regras.TravarAsync(ct);
                var todas = await regras.ListarAsync(ct);
                var atual = todas.FirstOrDefault(r => r.Funcionalidade == chave && r.OrganizacaoId == comando.OrganizacaoId && r.UnidadeId == comando.UnidadeId);
                if ((atual is null && comando.Ligada is null) || (atual is not null && atual.Ligada == comando.Ligada))
                {
                    return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.JaEstava, new ResultadoDeFuncionalidade(0));
                }

                var afetadas = await ContarAsync(todas, comando, ct);
                if (comando.Ligada is { } ligada)
                {
                    await regras.GravarAsync(new RegraDeFuncionalidade(chave, comando.OrganizacaoId, comando.UnidadeId, ligada, motivo, ator.AdministradorId, clock.UtcNow), ct);
                }
                else
                {
                    await regras.RemoverAsync(chave, comando.OrganizacaoId, comando.UnidadeId, ct);
                }

                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = comando.Ligada is null ? FuncionalidadeAuditActions.Herdar : FuncionalidadeAuditActions.Definir,
                        UserId = ator.AdministradorId,
                        ObjectType = "funcionalidade",
                        ObjectId = chave,
                        Before = new JsonObject { ["organizacaoId"] = comando.OrganizacaoId, ["unidadeId"] = comando.UnidadeId, ["ligada"] = atual?.Ligada },
                        After = new JsonObject { ["organizacaoId"] = comando.OrganizacaoId, ["unidadeId"] = comando.UnidadeId, ["ligada"] = comando.Ligada, ["motivo"] = motivo, ["afetadas"] = afetadas },
                    },
                    ator.Ip,
                    ct);
                return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.Feito, new ResultadoDeFuncionalidade(afetadas));
            },
            cancellationToken);
    }

    private async Task<int> ContarAsync(IReadOnlyList<RegraDeFuncionalidade> todas, ComandoDeFuncionalidade c, CancellationToken cancellationToken)
    {
        var organizacoes = c.OrganizacaoId is { } so
            ? [so]
            : (await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken))).Select(o => o.Id).ToList();
        return ResolucaoDeFuncionalidades.Afetadas(todas.ToList(), c.Funcionalidade!, c.OrganizacaoId, c.UnidadeId, c.Ligada, organizacoes);
    }

    /// <summary>Input, scope and existence checks shared by the preview and the write; null = fine.</summary>
    private async Task<ResultadoDaAcao<ResultadoDeFuncionalidade>?> ValidarAsync(Guid administradorId, ComandoDeFuncionalidade c, bool exigeMotivo, CancellationToken cancellationToken)
    {
        var motivo = c.Motivo?.Trim();
        if (!CatalogoDeFuncionalidades.Existe(c.Funcionalidade) || (c.UnidadeId is not null && c.OrganizacaoId is null) || (exigeMotivo && (motivo is null || motivo.Length is < 5 or > MaximoMotivo)))
        {
            return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.Invalida);
        }

        var meu = await EscopoAsync(administradorId, cancellationToken);
        if (c.OrganizacaoId is null)
        {
            return meu.Restrito ? new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.Recusada, Codigo: "escopo-insuficiente") : null;
        }

        var org = c.OrganizacaoId.Value;
        if (!meu.Permite(org) || (await operador.ExecutarAsync(() => consulta.ResumosAsync(org, cancellationToken))).Count == 0)
        {
            return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.NaoEncontrada);
        }

        if (c.UnidadeId is { } u)
        {
            var (unidades, _) = await operador.ExecutarAsync(() => operacao.NaOrganizacaoAsync(org, (_, ct) => consulta.DetalheAsync(org, ct), cancellationToken));
            if (unidades.All(x => x.Id != u))
            {
                return new ResultadoDaAcao<ResultadoDeFuncionalidade>(StatusDaAcao.NaoEncontrada);
            }
        }

        return null;
    }

    private Task<EscopoDoAdministrador> EscopoAsync(Guid administradorId, CancellationToken cancellationToken) =>
        unidade.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
}
