using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Calendario.Application;

/// <summary>The units the round visits (found without an organization context).</summary>
public interface IUnidadesDosLembretes
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The reminders pushed to the people (F4-0311): for every item with a reminder that is due now, each responsible person gets ONE notice in the center (and its e-mail) per occurrence, even with no screen
/// open. The same <c>calendario_lembretes</c> row the screen's own pull uses is what makes it once: whoever records it first delivers, a repeated or concurrent round delivers nothing more.
/// </summary>
public sealed class LembretesEntregues(IUnitOfWork unitOfWork, ICalendarioStore store, IAvisos avisos, IAuditLog audit, AgendaDaUnidade agenda, IUnidadesDosLembretes unidades, IClock clock)
{
    public const string Link = "/gestao/calendario";

    /// <summary>The notice of one occurrence for one person. Its unit is the ITEM's: an item of the whole organization reaches the person wherever they work, whichever unit the round is visiting.</summary>
    internal static PedidoDeAviso Pedido(OcorrenciaDoCalendario o, Guid pessoa)
    {
        var quando = o.HoraInicio is { } h && !o.DiaInteiro ? $" às {h.ToString("HH:mm", CultureInfo.InvariantCulture)}" : string.Empty;
        var fato = $"calendario:{o.ItemId:D}:{o.DataOriginal:yyyy-MM-dd}";
        return new PedidoDeAviso(TiposDoAviso.LembreteDoCalendario, fato, o.UnidadeId, "Lembrete: " + o.Titulo, $"{o.Titulo}, {o.Data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}{quando}", Link, pessoa, o.Data);
    }

    public async Task RodarAsync(CancellationToken cancellationToken)
    {
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            await RodarAsync(unidade, cancellationToken);
        }
    }

    public async Task RodarAsync(OrganizationContext unidade, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var agora = clock.UtcNow;
        var local = await agenda.HoraLocalAsync(unidade.OrganizationId, unidade.UnitId, agora, cancellationToken);
        var hoje = DateOnly.FromDateTime(local);
        var hora = TimeOnly.FromDateTime(local);
        var ate = hoje.AddDays(RegrasDoCalendario.LembreteMaximoEmMinutos / 1440);
        await unitOfWork.ExecuteAsync(
            unidade,
            async ct =>
            {
                // An event that started yesterday may still be going on after midnight.
                var devidos = (await store.ListarAsync(unidade.OrganizationId, hoje.AddDays(-1), ate, unidade.UnitId, null, ct))
                    .Where(i => i.Item.LembreteMinutos is not null)
                    .SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, hoje.AddDays(-1), ate, hoje, hora))
                    .Where(o => RegrasDoCalendario.LembreteDevido(o, local))
                    .ToList();
                foreach (var o in devidos)
                {
                    foreach (var pessoa in o.Responsaveis)
                    {
                        if (!await store.EntregarLembreteAsync(unidade.OrganizationId, o.ItemId, o.DataOriginal, pessoa, agora, ct))
                        {
                            continue;
                        }

                        await avisos.PublicarAsync(unidade, Pedido(o, pessoa), ct);
                        await audit.RecordAsync(
                            unidade,
                            new AuditEntry
                            {
                                Action = CalendarioAuditActions.ReceberLembrete,
                                ObjectType = "calendario_lembrete",
                                ObjectId = pessoa.ToString("D"),
                                After = new JsonObject { ["itens"] = new JsonArray(new JsonObject { ["itemId"] = o.ItemId.ToString("D"), ["dataOriginal"] = o.DataOriginal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }), ["canal"] = "central" },
                            },
                            ct);
                    }
                }
            },
            cancellationToken);
    }
}
