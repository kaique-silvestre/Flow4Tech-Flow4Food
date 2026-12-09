using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The reports of the organization (F4-0227). The route has already asked the engine for the permission; the unit is always the session's ACTIVE one (never a client value). Reads answer from the
/// read model only (pre-aggregated by day and unit, fed by events), so a heavy query never touches the tables the salão writes to; the rebuild is one unit of work with its audit record.
/// </summary>
public sealed class GestaoDeRelatorios(IUnitOfWork unitOfWork, IRelatoriosStore store, IReconstrutorDeRelatorios reconstrutor, IDiaDoRelatorio dias, IAuditLog audit, IClock clock)
{
    /// <summary>The sales of one operating day (the current one when <paramref name="dia"/> is null) of the active unit.</summary>
    public Task<RespostaDeVendas> VendasDoDiaAsync(IRequestContext request, DateOnly? dia, Guid? operadorId, string? metodo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (metodo is not null && !RegrasDeRelatorio.MetodoValido(metodo))
                {
                    return new RespostaDeVendas(ResultadoDoRelatorio.Invalido);
                }

                var unidade = request.Organization.UnitId;
                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var filtro = new FiltroDeVendas(dia ?? hoje, unidade, operadorId, metodo);
                var org = request.Organization.OrganizationId;
                var porMetodo = await store.VendasPorMetodoAsync(org, filtro, ct);
                var porOperador = await store.VendasPorOperadorAsync(org, filtro, ct);
                var (fechadas, canceladas) = await store.ContarComandasAsync(org, filtro, ct);
                var totais = new TotaisDeVendas(porMetodo.Sum(m => m.AplicadoCentavos), porMetodo.Sum(m => m.EstornadoCentavos), porMetodo.Sum(m => m.GorjetaCentavos), porMetodo.Sum(m => m.Pagamentos), porMetodo.Sum(m => m.Estornos), fechadas, canceladas);
                return new RespostaDeVendas(ResultadoDoRelatorio.Ok, new VendasDoDia(filtro.Dia, unidade, RegrasDeRelatorio.Fechado(filtro.Dia, hoje), totais, porMetodo, porOperador));
            },
            cancellationToken);
    }

    /// <summary>The comandas (open, closed, cancelled) of a period, newest first.</summary>
    public Task<RespostaDoHistorico> HistoricoDeComandasAsync(IRequestContext request, DateOnly? de, DateOnly? ate, Guid? operadorId, string? metodo, string? estado, int? limite, int? deslocamento, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if ((metodo is not null && !RegrasDeRelatorio.MetodoValido(metodo)) || (estado is not null && !RegrasDeRelatorio.EstadoDeComandaValido(estado)) || deslocamento < 0)
                {
                    return new RespostaDoHistorico(ResultadoDoRelatorio.Invalido);
                }

                var unidade = request.Organization.UnitId;
                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                var inicio = de ?? ate ?? hoje;
                var fim = ate ?? inicio;
                if (!RegrasDeRelatorio.PeriodoValido(inicio, fim))
                {
                    return new RespostaDoHistorico(ResultadoDoRelatorio.Invalido);
                }

                var filtro = new FiltroDeHistorico(inicio, fim, unidade, operadorId, metodo, estado, RegrasDeRelatorio.Limite(limite), deslocamento ?? 0);
                return new RespostaDoHistorico(ResultadoDoRelatorio.Ok, await store.HistoricoAsync(request.Organization.OrganizationId, filtro, ct));
            },
            cancellationToken);
    }

    /// <summary>Rebuilds the read model of the organization from the events. The figures that come out are the same the live consumers would have written.</summary>
    public Task<ResultadoDaReconstrucao> ReconstruirAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var resultado = await reconstrutor.ReconstruirAsync(request.Organization, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = RelatoriosAuditActions.Reconstruir, ObjectType = "relatorio", ObjectId = request.Organization.OrganizationId.ToString("D"), After = new JsonObject { ["eventos"] = resultado.Eventos, ["ignorados"] = resultado.Ignorados } }, ct);
                return resultado;
            },
            cancellationToken);
    }

}
