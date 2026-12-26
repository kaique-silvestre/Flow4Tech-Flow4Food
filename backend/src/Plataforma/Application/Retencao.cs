using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit action of the PLATFORM trail for the hot retention of a plan (F4-0317). The global periods are audited by <c>configuracao-plataforma:salvar</c>.</summary>
[AuditCatalog]
public static class PlataformaRetencaoAuditActions
{
    public const string DefinirDoPlano = "plano:retencao-definir";
}

/// <summary>The hot period a plan overrides (null = the plan uses the global one) and the period in force for it.</summary>
public sealed record RetencaoDoPlano(Guid PlanoId, int? QuenteMeses, int QuenteEfetivoMeses);

/// <summary>What is in force for an organization: the global periods, its plan, the plan's own hot period and the effective one (plan over global). <see cref="ExclusaoDefinitivaLigada"/> is always false.</summary>
public sealed record RetencaoDaOrganizacao(ParametrosDeRetencao Global, Guid? PlanoId, string? PlanoNome, int? QuenteDoPlanoMeses, int QuenteEfetivoMeses, bool ExclusaoDefinitivaLigada);

/// <summary>The hot period each plan overrides. Every member runs INSIDE a platform unit of work.</summary>
public interface IRetencaoDosPlanos
{
    Task<int?> QuenteAsync(Guid planoId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, int>> TodosAsync(CancellationToken cancellationToken);

    Task DefinirAsync(Guid planoId, int? quenteMeses, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>The retention of the Control Tower (F4-0317, stories 79 and 82): the plan's hot period over the global one, written with a reason and a platform-trail record in ONE platform unit of work.</summary>
public sealed class RetencaoDaPlataforma(
    ILeitorDeParametros leitor,
    IRetencaoDosPlanos retencao,
    ICatalogoDePlanos catalogo,
    IConsultaDeOrganizacoes consulta,
    IOperadorDaPlataforma operador,
    IEscopoDosAdministradores escopo,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IClock clock)
{
    public async Task<ResultadoDaAcao<RetencaoDoPlano>> DoPlanoAsync(Guid planoId, CancellationToken cancellationToken)
    {
        var global = (await leitor.LerAsync(cancellationToken)).Parametros.Retencao;
        return await unidade.ExecutarAsync(
            async ct => await catalogo.ObterAsync(planoId, ct) is null
                ? new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.NaoEncontrada)
                : new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.Feito, Montar(planoId, await retencao.QuenteAsync(planoId, ct), global)),
            cancellationToken);
    }

    public async Task<ResultadoDaAcao<RetencaoDoPlano>> DefinirDoPlanoAsync(AtorDaPlataforma ator, Guid planoId, int? quenteMeses, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null || !RegrasDeRetencao.QuenteValido(quenteMeses))
        {
            return new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.Invalida);
        }

        var global = (await leitor.LerAsync(cancellationToken)).Parametros.Retencao;
        return await unidade.ExecutarAsync(
            async ct =>
            {
                if (await catalogo.ObterAsync(planoId, ct) is null)
                {
                    return new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.NaoEncontrada);
                }

                var antes = await retencao.QuenteAsync(planoId, ct);
                if (antes == quenteMeses)
                {
                    return new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.JaEstava, Montar(planoId, antes, global));
                }

                await retencao.DefinirAsync(planoId, quenteMeses, clock.UtcNow, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = PlataformaRetencaoAuditActions.DefinirDoPlano,
                        UserId = ator.AdministradorId,
                        ObjectType = "plano",
                        ObjectId = planoId.ToString("D"),
                        Before = new JsonObject { ["quenteMeses"] = antes },
                        After = new JsonObject { ["quenteMeses"] = quenteMeses, ["motivo"] = porque },
                    },
                    ator.Ip,
                    ct);
                return new ResultadoDaAcao<RetencaoDoPlano>(StatusDaAcao.Feito, Montar(planoId, quenteMeses, global));
            },
            cancellationToken);
    }

    public async Task<ResultadoDaAcao<RetencaoDaOrganizacao>> DaOrganizacaoAsync(Guid administradorId, Guid organizacaoId, CancellationToken cancellationToken)
    {
        var meu = await unidade.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
        if (!meu.Permite(organizacaoId))
        {
            return new ResultadoDaAcao<RetencaoDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var resumos = await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken));
        if (resumos.Count == 0)
        {
            return new ResultadoDaAcao<RetencaoDaOrganizacao>(StatusDaAcao.NaoEncontrada);
        }

        var global = (await leitor.LerAsync(cancellationToken)).Parametros.Retencao;
        var doPlano = resumos[0].Plano is { } plano ? await unidade.ExecutarAsync(ct => retencao.QuenteAsync(plano.Id, ct), cancellationToken) : null;
        return new ResultadoDaAcao<RetencaoDaOrganizacao>(
            StatusDaAcao.Feito,
            new RetencaoDaOrganizacao(global, resumos[0].Plano?.Id, resumos[0].Plano?.Nome, doPlano, RegrasDeRetencao.QuenteEfetivo(global, doPlano), RegrasDeRetencao.ExclusaoDefinitivaLigada));
    }

    private static RetencaoDoPlano Montar(Guid planoId, int? quente, ParametrosDeRetencao global) => new(planoId, quente, RegrasDeRetencao.QuenteEfetivo(global, quente));
}

/// <summary>The hot period in force for every organization (plan over global). One calculation for the notice to the owner and for the archiving itself, so the date told is the date applied (F4-0351).</summary>
public sealed class PrazosQuentesDasOrganizacoes(ILeitorDeParametros leitor, IRetencaoDosPlanos retencao, IConsultaDeOrganizacoes consulta, IOperadorDaPlataforma operador, IUnidadeDaPlataforma unidade)
{
    /// <summary>The global periods and the hot period of each organization whose plan overrides it.</summary>
    public async Task<(ParametrosDeRetencao Global, IReadOnlyDictionary<Guid, int> DoPlano)> LerAsync(CancellationToken cancellationToken)
    {
        var global = (await leitor.LerAsync(cancellationToken)).Parametros.Retencao;
        var quenteDosPlanos = await unidade.ExecutarAsync(ct => retencao.TodosAsync(ct), cancellationToken);
        var resumos = await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken));
        return (global, resumos.Where(o => o.Plano is not null && quenteDosPlanos.ContainsKey(o.Plano.Id)).ToDictionary(o => o.Id, o => quenteDosPlanos[o.Plano!.Id]));
    }
}

/// <summary>The units the notice round visits, one per organization (found without an organization context).</summary>
public interface IUnidadesDoAvisoDeArquivamento
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The notice of the archiving (F4-0317, story 79): <see cref="PrazoDeAviso"/> days before a month leaves the hot layer, the owner is told once (the fact <c>arquivamento:AAAA-MM</c> and the kind make the
/// center deduplicate a repeated round, a restart or two servers) with a shortcut to export it. Idempotent. The hot period is the plan's when it has one, else the global one.
/// </summary>
public sealed class AvisoDeArquivamento(
    IUnitOfWork unitOfWork,
    IAvisos avisos,
    PrazosQuentesDasOrganizacoes prazos,
    IUnidadesDoAvisoDeArquivamento unidades,
    IClock clock)
{
    public static string FatoDoMes(DateOnly mes) => $"arquivamento:{mes:yyyy-MM}";

    public static string LinkDoMes(DateOnly mes) => $"/relatorios?exportar=1&mes={mes:yyyy-MM}";

    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        var visitadas = await unidades.ListarAsync(cancellationToken);
        if (visitadas.Count == 0)
        {
            return;
        }

        var (global, quenteDoPlano) = await prazos.LerAsync(cancellationToken);
        foreach (var unidade in visitadas.GroupBy(u => u.OrganizationId).Select(g => g.First()))
        {
            int? doPlano = quenteDoPlano.TryGetValue(unidade.OrganizationId, out var meses) ? meses : null;
            await RodarAsync(unidade, RegrasDeRetencao.QuenteEfetivo(global, doPlano), global.AvisoDias, cancellationToken);
        }
    }

    public Task RodarAsync(OrganizationContext unidade, int quenteMeses, int avisoDias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var hoje = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (RegrasDeRetencao.MesComAvisoAberto(hoje, quenteMeses, avisoDias) is not { } mes)
        {
            return Task.CompletedTask;
        }

        var quando = RegrasDeRetencao.DiaDoArquivamento(mes, quenteMeses);
        var pedido = new PedidoDeAviso(
            TiposDoAviso.ArquivamentoProximo,
            FatoDoMes(mes),
            unidade.UnitId,
            "Um mês de dados será arquivado em breve",
            $"Os dados de {mes:MM/yyyy} saem da base quente em {quando:dd/MM/yyyy}. Exporte antes dessa data se precisar deles à mão.",
            LinkDoMes(mes),
            Data: quando);
        return unitOfWork.ExecuteAsync(unidade, ct => avisos.PublicarAsync(unidade, pedido, ct), cancellationToken);
    }
}
