using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The daily summary as the person reads it (the central) and who receives it (F4-0236). Reading shows the summaries of the ACTIVE unit of the session, cut to the sections the reader chose and may see.
/// Choosing recipients changes state, so each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDoResumoDoDia(IUnitOfWork unitOfWork, IResumoDoDiaStore store, IPermissaoDeRelatorios permissoes, INomesDeContas nomes, IHistoricoLegadoStore legado, IAuditLog audit, IClock clock)
{
    private const int DiasNaCentral = 60;

    /// <summary>The day asked (the newest summary by default) and the days that have one. A day without a summary is not found; with no summary at all the answer is empty.</summary>
    public Task<RespostaDoResumo> VerAsync(IRequestContext request, DateOnly? dia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var dias = await store.DiasAsync(org, unidade, DiasNaCentral, ct);
                var alvo = dia ?? dias.Cast<DateOnly?>().FirstOrDefault();
                if (alvo is null)
                {
                    return new RespostaDoResumo(ResultadoDoResumo.Ok, new ResumoDoDiaLido(dias, null, OrigemDoPeriodo.Sem));
                }

                var cheio = await store.ObterAsync(org, unidade, alvo.Value, ct);
                if (cheio is null)
                {
                    return new RespostaDoResumo(ResultadoDoResumo.NaoEncontrado);
                }

                var escolha = await store.DestinatarioAsync(org, unidade, request.UserId, ct);
                var visto = await VisaoDoResumo.AplicarAsync(permissoes, request, cheio, escolha?.Secoes, ct);
                // The comparisons of the summary look at the same weekday of the four weeks before: an imported day there reads as no sales at all.
                var origem = OrigemDoPeriodo.NaoCobre(await legado.DiasDoPeriodoAsync(org, unidade, alvo.Value.AddDays(-28), alvo.Value, ct), MotivosDeLegado.SemDados);
                return new RespostaDoResumo(ResultadoDoResumo.Ok, new ResumoDoDiaLido(dias, visto, origem));
            },
            cancellationToken);
    }

    public Task<DestinatariosDoResumo> DestinatariosAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var contas = await nomes.ListarAsync(request.Organization, ct);
                var lista = await store.DestinatariosAsync(request.Organization.OrganizationId, request.Organization.UnitId, ct);
                return new DestinatariosDoResumo(RegrasDoResumoDoDia.Secoes, [.. lista.Select(d => new DestinatarioComNome(d.ContaId, contas.GetValueOrDefault(d.ContaId), d.Secoes, d.PorEmail, d.AtualizadoEm))]);
            },
            cancellationToken);
    }

    /// <summary>Sets what an account of the organization receives of the unit's summary. Unknown section: invalid; unknown account: not found.</summary>
    public Task<RespostaDoDestinatario> DefinirAsync(IRequestContext request, Guid contaId, IEnumerable<string>? secoes, bool porEmail, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (RegrasDoResumoDoDia.Normalizar(secoes) is not { } normalizadas)
                {
                    return new RespostaDoDestinatario(ResultadoDoResumo.Invalido);
                }

                if (!(await nomes.ListarAsync(request.Organization, ct)).ContainsKey(contaId))
                {
                    return new RespostaDoDestinatario(ResultadoDoResumo.NaoEncontrado);
                }

                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var antes = await store.DestinatarioAsync(org, unidade, contaId, ct);
                var depois = new DestinatarioDoResumo(contaId, normalizadas, porEmail, clock.UtcNow);
                await store.DefinirDestinatarioAsync(org, unidade, depois, request.UserId, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = ResumoDoDiaAuditActions.DefinirDestinatario, ObjectType = "conta", ObjectId = contaId.ToString("D"), Before = antes is null ? null : Estado(antes), After = Estado(depois) }, ct);
                return new RespostaDoDestinatario(ResultadoDoResumo.Ok, depois);
            },
            cancellationToken);
    }

    /// <summary>The account stops receiving. Not found when it was not a recipient.</summary>
    public Task<ResultadoDoResumo> RemoverAsync(IRequestContext request, Guid contaId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (org, unidade) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var antes = await store.DestinatarioAsync(org, unidade, contaId, ct);
                if (antes is null || !await store.RemoverDestinatarioAsync(org, unidade, contaId, ct))
                {
                    return ResultadoDoResumo.NaoEncontrado;
                }

                await audit.RecordAsync(request, new AuditEntry { Action = ResumoDoDiaAuditActions.RemoverDestinatario, ObjectType = "conta", ObjectId = contaId.ToString("D"), Before = Estado(antes) }, ct);
                return ResultadoDoResumo.Ok;
            },
            cancellationToken);
    }

    private static JsonObject Estado(DestinatarioDoResumo d) => new() { ["secoes"] = new JsonArray([.. d.Secoes.Select(s => (JsonNode?)JsonValue.Create(s))]), ["porEmail"] = d.PorEmail };
}
