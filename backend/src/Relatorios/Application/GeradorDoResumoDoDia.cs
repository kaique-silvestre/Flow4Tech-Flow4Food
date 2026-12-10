using System.Diagnostics.CodeAnalysis;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>
/// The job of the daily summary (F4-0236). For each unit that sells it generates the summary of the operating day that just ended, ONCE: the primary key of the stored summary is the guarantee, so a repeated or
/// concurrent job writes nothing and schedules no second e-mail. The figures come from the read model and the public ports of the other modules; the summary carries no personal data of customers. The e-mail
/// goes to the recipients who chose it AND still hold the permission, each with only the sections they may see; an e-mail that fails stays pending and the next round tries it again.
/// </summary>
public sealed class GeradorDoResumoDoDia(
    IUnitOfWork unitOfWork,
    IRelatoriosStore relatorios,
    IDashboardStore dashboard,
    IAlertaStore alertas,
    IResumoDoDiaStore store,
    IUnidadesDoResumo unidades,
    IDiaDoRelatorio dias,
    IPermissaoDeRelatorios permissoes,
    IEntregaDoResumo entrega,
    ITechnicalLog log,
    IClock clock)
{
    private const int EnviosPorRodada = 100;

    /// <summary>One round of the job: every unit that sells, the summary of the day before the current operating day (when missing) and the e-mails still pending.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One unit failing (database away, a port down) is logged and must not stop the other units; the next round tries again.")]
    public async Task RodarAsync(CancellationToken cancellationToken = default)
    {
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            try
            {
                var hoje = await dias.DoInstanteAsync(unidade, clock.UtcNow, cancellationToken);
                _ = await GerarAsync(unidade, hoje.AddDays(-1), cancellationToken);
                await EntregarPendentesAsync(unidade, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Write(LogSeverity.Error, "relatorios.resumo-do-dia.falhou", new Dictionary<string, object?> { ["organizacaoId"] = unidade.OrganizationId, ["unidadeId"] = unidade.UnitId, ["erro"] = ex.GetType().Name });
            }
        }
    }

    /// <summary>Generates the summary of <paramref name="dia"/> of the unit; true when it was created now, false when it already existed (nothing is written then). A day that has not ended yet is not generated.</summary>
    public async Task<bool> GerarAsync(OrganizationContext organization, DateOnly dia, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var (organizationId, unitId) = (organization.OrganizationId, organization.UnitId);
        if (!RegrasDoResumoDoDia.DiaFechado(dia, await dias.DoInstanteAsync(organization, clock.UtcNow, cancellationToken)))
        {
            return false;
        }

        // Reading puts the transaction in read-only mode, so the figures are computed in one unit of work and written in the next.
        var resumo = await unitOfWork.ExecuteAsync(organization, async ct => await store.ExisteAsync(organizationId, unitId, dia, ct) ? null : await MontarAsync(organization, dia, ct), cancellationToken);
        if (resumo is null)
        {
            return false;
        }

        return await unitOfWork.ExecuteAsync(
            organization,
            async ct =>
            {
                var porEmail = new List<Guid>();
                foreach (var destinatario in (await store.DestinatariosAsync(organizationId, unitId, ct)).Where(d => d.PorEmail))
                {
                    if (await permissoes.PodeAsync(new ContextoDoDestinatario(organization, destinatario.ContaId), ResumoDoDiaPermissions.Ver, ct))
                    {
                        porEmail.Add(destinatario.ContaId);
                    }
                }

                if (!await store.InserirAsync(organizationId, resumo, ct))
                {
                    return false;
                }

                // A quiet day (nothing sold) stays in the central but does not fill anyone's mailbox.
                if (resumo.Vendas is { Comandas: > 0 } or { LiquidoCentavos: not 0 })
                {
                    await store.AgendarEnviosAsync(organizationId, unitId, dia, porEmail, ct);
                }

                return true;
            },
            cancellationToken);
    }

    /// <summary>Sends the e-mails of the unit that are still pending, each as its own unit of work: one failure leaves that e-mail pending and does not hold the others.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing e-mail stays pending for the next round and must not stop the others.")]
    public async Task EntregarPendentesAsync(OrganizationContext organization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var (organizationId, unitId) = (organization.OrganizationId, organization.UnitId);
        var pendentes = await unitOfWork.ExecuteAsync(organization, ct => store.EnviosPendentesAsync(organizationId, unitId, EnviosPorRodada, ct), cancellationToken);
        foreach (var envio in pendentes)
        {
            try
            {
                await unitOfWork.ExecuteAsync(organization, ct => EntregarAsync(organization, envio, ct), cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Write(LogSeverity.Error, "relatorios.resumo-do-dia.email-falhou", new Dictionary<string, object?> { ["organizacaoId"] = organizationId, ["unidadeId"] = unitId, ["erro"] = ex.GetType().Name });
            }
        }
    }

    private async Task<bool> EntregarAsync(OrganizationContext organization, EnvioDoResumo envio, CancellationToken ct)
    {
        var org = organization.OrganizationId;
        if (!await store.ReivindicarEnvioAsync(org, envio, ct))
        {
            return false;
        }

        var cheio = await store.ObterAsync(org, envio.UnidadeId, envio.Dia, ct);
        var destinatario = await store.DestinatarioAsync(org, envio.UnidadeId, envio.ContaId, ct);
        if (cheio is not null && destinatario is { PorEmail: true }
            && await VisaoDoResumo.AplicarAsync(permissoes, new ContextoDoDestinatario(organization, envio.ContaId), cheio, destinatario.Secoes, ct) is { } visto)
        {
            var (assunto, texto) = VisaoDoResumo.Texto(visto);
            _ = await entrega.EnviarAsync(organization, envio.ContaId, assunto, texto, ct);
        }

        // Nobody to send to any more (the choice was removed, the permission lost, no e-mail on the account): the line is closed, not retried forever.
        await store.MarcarEnviadoAsync(org, envio, clock.UtcNow, ct);
        return true;
    }

    private async Task<ResumoDoDia> MontarAsync(OrganizationContext organization, DateOnly dia, CancellationToken ct)
    {
        var (org, unidade) = (organization.OrganizationId, organization.UnitId);
        var semanas = RegrasDoResumoDoDia.SemanasAnteriores(dia);
        var liquidos = (await dashboard.LiquidoPorDiaAsync(org, unidade, semanas[^1], dia, ct)).ToDictionary(l => l.Dia, l => l.LiquidoCentavos);
        long Liquido(DateOnly d) => liquidos.GetValueOrDefault(d);

        async Task<int> FechadasAsync(DateOnly d) => (await relatorios.ContarComandasAsync(org, new FiltroDeVendas(d, unidade, null, null), ct)).Fechadas;

        var (liquidoDoDia, comandasDoDia) = (Liquido(dia), await FechadasAsync(dia));
        var anteriores = new List<(long Liquido, int Comandas)>();
        foreach (var semana in semanas)
        {
            anteriores.Add((Liquido(semana), await FechadasAsync(semana)));
        }

        ComparativoDoResumo Comparar(long liquido, int comandas) => new(liquido, comandas, RegrasDeRelatorio.TicketMedio(liquido, comandas), RegrasDeRelatorio.VariacaoEmPontosBase(liquidoDoDia, liquido));
        var vendas = new VendasDoResumo(
            liquidoDoDia,
            comandasDoDia,
            RegrasDeRelatorio.TicketMedio(liquidoDoDia, comandasDoDia),
            Comparar(anteriores[0].Liquido, anteriores[0].Comandas),
            Comparar(RegrasDoResumoDoDia.Media(anteriores.Select(a => a.Liquido)), (int)RegrasDoResumoDoDia.Media(anteriores.Select(a => (long)a.Comandas))));

        var formas = (await relatorios.VendasPorMetodoAsync(org, new FiltroDeVendas(dia, unidade, null, null), ct))
            .Where(f => f.LiquidoCentavos != 0 || f.Pagamentos > 0)
            .OrderByDescending(f => f.LiquidoCentavos)
            .Select(f => new FormaDoResumo(f.Metodo, f.LiquidoCentavos, f.Pagamentos))
            .ToList();

        var vendidos = await relatorios.CmvAsync(org, new FiltroDePeriodo(dia, dia, unidade, null), ct);
        var (receita, custo, completo) = (vendidos.Sum(l => l.ReceitaCentavos), vendidos.Sum(l => l.CustoCentavos), vendidos.All(l => l.CustoCompleto));
        var vendidosAntes = await relatorios.CmvAsync(org, new FiltroDePeriodo(semanas[0], semanas[0], unidade, null), ct);
        var cmvAntes = vendidosAntes.All(l => l.CustoCompleto) ? RegrasDeRelatorio.CmvEmPontosBase(vendidosAntes.Sum(l => l.CustoCentavos), vendidosAntes.Sum(l => l.ReceitaCentavos)) : null;
        var cmv = new CmvDoResumo(custo, completo, completo ? RegrasDeRelatorio.CmvEmPontosBase(custo, receita) : null, cmvAntes);

        var turnos = await relatorios.TurnosFechadosAsync(org, new FiltroDePeriodo(dia, dia, unidade, null), ct);
        var caixa = new CaixaDoResumo(turnos.Count, turnos.Sum(t => t.EsperadoCentavos), turnos.Sum(t => t.ContadoCentavos), turnos.Sum(t => t.DiferencaCentavos), turnos.Count(t => t.Situacao == "pendente"));

        var avisos = await alertas.AvisosAsync(org, unidade, ct);
        var estoque = new EstoqueDoResumo(avisos.Count, [.. avisos.Take(RegrasDoResumoDoDia.ItensDeEstoque).Select(a => new ItemCriticoDoResumo(a.Nome, a.UnidadeBase, a.Disponivel, a.Limite))]);

        return new ResumoDoDia(dia, unidade, clock.UtcNow, vendas, formas, cmv, caixa, estoque);
    }
}
