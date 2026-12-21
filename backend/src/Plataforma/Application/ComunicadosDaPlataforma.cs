using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the platform trail (publish) and of the organization's trail (a person read it). Stable names.</summary>
[AuditCatalog]
public static class ComunicadoAuditActions
{
    public const string Publicar = "comunicado:publicar";
    public const string Ler = "comunicado:ler";
}

public static class TiposDeComunicado
{
    public static IReadOnlyList<string> Todos { get; } = ["novidade", "aviso", "manutencao"];
}

public sealed record ComunicadoPublicado(Guid Id, string Titulo, string Corpo, string Tipo, bool ParaTodas, DateTimeOffset PublicadoEm, DateTimeOffset ExpiraEm, Guid AdministradorId, string AdministradorNome, IReadOnlyList<Guid> Alvos);

public sealed record LeituraDeComunicado(Guid OrganizacaoId, Guid UsuarioId, string Nome, DateTimeOffset LidoEm);

/// <summary>Announcements storage on the platform side. Every member runs INSIDE a platform unit of work.</summary>
public interface IComunicados
{
    Task InserirAsync(ComunicadoPublicado comunicado, CancellationToken cancellationToken);

    Task<IReadOnlyList<ComunicadoPublicado>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>The announcements aimed at the organization (all, or named) that have not expired at <paramref name="agora"/>.</summary>
    Task<IReadOnlyList<ComunicadoPublicado>> VigentesParaAsync(Guid organizacaoId, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Who read it, across the target organizations (platform credential, one SECURITY DEFINER function that visits each organization under its own context).</summary>
public interface ILeiturasDosComunicados
{
    Task<IReadOnlyList<LeituraDeComunicado>> DoComunicadoAsync(Guid comunicadoId, IReadOnlyCollection<Guid> organizacoes, CancellationToken cancellationToken);
}

/// <summary>The organization's own read receipts. Run INSIDE a tenant unit of work.</summary>
public interface IRecibosDeLeitura
{
    Task<IReadOnlySet<Guid>> LidosPorAsync(Guid organizacaoId, Guid usuarioId, CancellationToken cancellationToken);

    Task<bool> RegistrarAsync(Guid organizacaoId, Guid usuarioId, Guid comunicadoId, DateTimeOffset agora, CancellationToken cancellationToken);
}

public sealed record ComandoDeComunicado(string? Titulo, string? Corpo, string? Tipo, bool ParaTodas, IReadOnlyList<Guid>? Organizacoes, DateTimeOffset? ExpiraEm);

public sealed record AlvoComLeitura(Guid OrganizacaoId, string Nome, int Usuarios, int Lidos);

public sealed record ResumoDeComunicado(ComunicadoPublicado Comunicado, string Estado, int Destinatarias, int Usuarios, int Lidos);

public sealed record DetalheDeComunicado(ResumoDeComunicado Resumo, IReadOnlyList<AlvoComLeitura> Organizacoes, IReadOnlyList<LeituraDeComunicado> Leituras);

/// <summary>
/// Announcements (F4-0284). Platform side: publish (all organizations or the chosen ones, with an expiry), list, and who read it (scope applied). App side (<see cref="IComunicadosDoApp"/>): the ones aimed at
/// the organization, not expired, not yet read by this person; reading is the organization's own record (RLS) with its audit record in the same unit of work.
/// </summary>
public sealed class ComunicadosDaPlataforma(
    IComunicados comunicados,
    ILeiturasDosComunicados leituras,
    IRecibosDeLeitura recibos,
    IConsultaDeOrganizacoes consulta,
    IOperadorDaPlataforma operador,
    IEscopoDosAdministradores escopo,
    IUnidadeDaPlataforma unidadeDaPlataforma,
    IAuditoriaDaPlataforma auditoria,
    IUnitOfWork unitOfWork,
    IAuditLog auditLog,
    IClock clock)
{
    public const int MaximoDeAlvos = 500;

    // ---- platform side ----

    public async Task<ResultadoDaAcao<Guid>> PublicarAsync(AtorDaPlataforma ator, ComandoDeComunicado c, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(c);
        var agora = clock.UtcNow;
        var titulo = c.Titulo?.Trim() ?? "";
        var corpo = c.Corpo?.Trim() ?? "";
        var alvos = c.Organizacoes?.Distinct().ToList() ?? [];
        if (titulo.Length is < 3 or > 120 || corpo.Length is < 1 or > 2000 || c.Tipo is null || !TiposDeComunicado.Todos.Contains(c.Tipo)
            || c.ExpiraEm is not { } expira || expira <= agora || expira > agora.AddDays(366)
            || (c.ParaTodas ? alvos.Count > 0 : alvos.Count is 0 or > MaximoDeAlvos))
        {
            return new ResultadoDaAcao<Guid>(StatusDaAcao.Invalida);
        }

        var meu = await unidadeDaPlataforma.ExecutarAsync(ct => escopo.LerAsync(ator.AdministradorId, ct), cancellationToken);
        if (c.ParaTodas && meu.Restrito)
        {
            return new ResultadoDaAcao<Guid>(StatusDaAcao.Recusada, Codigo: "escopo-insuficiente");
        }

        if (!c.ParaTodas)
        {
            var existentes = (await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken))).Select(o => o.Id).ToHashSet();
            if (alvos.Any(a => !meu.Permite(a) || !existentes.Contains(a)))
            {
                return new ResultadoDaAcao<Guid>(StatusDaAcao.NaoEncontrada);
            }
        }

        var id = EntityId.New().Value;
        await unidadeDaPlataforma.ExecutarAsync(
            async ct =>
            {
                await comunicados.InserirAsync(new ComunicadoPublicado(id, titulo, corpo, c.Tipo, c.ParaTodas, agora, expira, ator.AdministradorId, "", c.ParaTodas ? [] : alvos), ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = ComunicadoAuditActions.Publicar,
                        UserId = ator.AdministradorId,
                        ObjectType = "comunicado",
                        ObjectId = id.ToString("D"),
                        After = new JsonObject { ["titulo"] = titulo, ["tipo"] = c.Tipo, ["paraTodas"] = c.ParaTodas, ["organizacoes"] = alvos.Count, ["expiraEm"] = expira.ToString("O") },
                    },
                    ator.Ip,
                    ct);
                return true;
            },
            cancellationToken);
        return new ResultadoDaAcao<Guid>(StatusDaAcao.Feito, id);
    }

    public async Task<ResultadoDaAcao<IReadOnlyList<ResumoDeComunicado>>> ListarAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var meu = await unidadeDaPlataforma.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
        var todos = await unidadeDaPlataforma.ExecutarAsync(comunicados.ListarAsync, cancellationToken);
        var orgs = await ResumosVisiveisAsync(meu, cancellationToken);
        var resumos = new List<ResumoDeComunicado>();
        foreach (var c in todos.OrderByDescending(x => x.PublicadoEm))
        {
            var alvo = AlvosVisiveis(c, orgs);
            var lidos = alvo.Count == 0 ? [] : await leituras.DoComunicadoAsync(c.Id, [.. alvo.Select(o => o.Id)], cancellationToken);
            resumos.Add(new ResumoDeComunicado(c, Estado(c), alvo.Count, alvo.Sum(o => o.Usuarios), lidos.Count));
        }

        return new ResultadoDaAcao<IReadOnlyList<ResumoDeComunicado>>(StatusDaAcao.Feito, resumos);
    }

    public async Task<ResultadoDaAcao<DetalheDeComunicado>> DetalheAsync(Guid administradorId, Guid id, CancellationToken cancellationToken)
    {
        var meu = await unidadeDaPlataforma.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
        var c = (await unidadeDaPlataforma.ExecutarAsync(comunicados.ListarAsync, cancellationToken)).FirstOrDefault(x => x.Id == id);
        if (c is null)
        {
            return new ResultadoDaAcao<DetalheDeComunicado>(StatusDaAcao.NaoEncontrada);
        }

        var alvo = AlvosVisiveis(c, await ResumosVisiveisAsync(meu, cancellationToken));
        var lidos = alvo.Count == 0 ? [] : await leituras.DoComunicadoAsync(id, [.. alvo.Select(o => o.Id)], cancellationToken);
        var porOrganizacao = alvo.Select(o => new AlvoComLeitura(o.Id, o.Nome, o.Usuarios, lidos.Count(l => l.OrganizacaoId == o.Id))).OrderBy(o => o.Nome, StringComparer.OrdinalIgnoreCase).ToList();
        return new ResultadoDaAcao<DetalheDeComunicado>(StatusDaAcao.Feito, new DetalheDeComunicado(new ResumoDeComunicado(c, Estado(c), alvo.Count, alvo.Sum(o => o.Usuarios), lidos.Count), porOrganizacao, lidos));
    }

    private async Task<IReadOnlyList<ResumoDaOrganizacao>> ResumosVisiveisAsync(EscopoDoAdministrador meu, CancellationToken cancellationToken) =>
        [.. (await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken))).Where(o => meu.Permite(o.Id))];

    private static List<ResumoDaOrganizacao> AlvosVisiveis(ComunicadoPublicado c, IReadOnlyList<ResumoDaOrganizacao> visiveis) =>
        [.. visiveis.Where(o => c.ParaTodas || c.Alvos.Contains(o.Id))];

    private string Estado(ComunicadoPublicado c) => c.ExpiraEm <= clock.UtcNow ? "expirado" : "vigente";

    // ---- app side ----

    public async Task<IReadOnlyList<ComunicadoDoApp>> PendentesAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var vigentes = await unidadeDaPlataforma.ExecutarAsync(ct => comunicados.VigentesParaAsync(org, clock.UtcNow, ct), cancellationToken);
        if (vigentes.Count == 0)
        {
            return [];
        }

        var lidos = await unitOfWork.ExecuteAsync(request, ct => recibos.LidosPorAsync(org, request.UserId, ct), cancellationToken);
        return [.. vigentes.Where(v => !lidos.Contains(v.Id)).OrderByDescending(v => v.PublicadoEm).Select(v => new ComunicadoDoApp(v.Id, v.Titulo, v.Corpo, v.Tipo, v.PublicadoEm, v.ExpiraEm))];
    }

    public async Task<bool> MarcarLidoAsync(IRequestContext request, Guid comunicadoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var agora = clock.UtcNow;
        var vigentes = await unidadeDaPlataforma.ExecutarAsync(ct => comunicados.VigentesParaAsync(org, agora, ct), cancellationToken);
        if (vigentes.All(v => v.Id != comunicadoId))
        {
            return false;
        }

        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await recibos.RegistrarAsync(org, request.UserId, comunicadoId, agora, ct))
                {
                    await auditLog.RecordAsync(request, new AuditEntry { Action = ComunicadoAuditActions.Ler, ObjectType = "comunicado", ObjectId = comunicadoId.ToString("D") }, ct);
                }

                return true;
            },
            cancellationToken);
        return true;
    }
}
