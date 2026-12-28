using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Assistente.Application;

/// <summary>What one person used in one unit in the month.</summary>
public sealed record ConsumoDaPessoa(Guid UnidadeId, Guid ContaId, int Mensagens, long Tokens);

/// <summary>Port: the limits, what was used and what is reserved. Every call joins the caller's unit of work.</summary>
public interface IConsumoStore
{
    /// <summary>Whoever reads to decide takes turns with the others of the organization. Always the first thing of the unit of work, before any row is touched.</summary>
    Task TravarAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Null: never changed.</summary>
    Task<LimitesDeUso?> LimitesAsync(Guid organizationId, CancellationToken cancellationToken);

    Task GravarLimitesAsync(Guid organizationId, LimitesDeUso limites, Guid por, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>In every unit.</summary>
    Task<int> MensagensDoDiaAsync(Guid organizationId, Guid contaId, DateOnly dia, CancellationToken cancellationToken);

    /// <summary>Of the month <paramref name="dia"/> is in.</summary>
    Task<IReadOnlyList<ConsumoDaPessoa>> DoMesAsync(Guid organizationId, DateOnly dia, CancellationToken cancellationToken);

    Task<long> TokensDoMesAsync(Guid organizationId, DateOnly dia, CancellationToken cancellationToken);

    /// <summary>Forgets the reservations made before <paramref name="vivasDesde"/> and adds up the others.</summary>
    Task<long> ReservadoAsync(Guid organizationId, DateTimeOffset vivasDesde, CancellationToken cancellationToken);

    Task ReservarAsync(Guid organizationId, Guid reservaId, long tokens, DateTimeOffset agora, CancellationToken cancellationToken);

    Task SoltarAsync(Guid organizationId, Guid reservaId, CancellationToken cancellationToken);

    /// <summary>Adds to the day of the person; <paramref name="mensagens"/> may be -1, to give one back.</summary>
    Task SomarAsync(DonoDaConversa dono, DateOnly dia, int mensagens, long tokens, CancellationToken cancellationToken);
}

/// <summary>Port: the units whose use this person may see, with their names.</summary>
public interface IUnidadesDoConsumo
{
    Task<IReadOnlyDictionary<Guid, string>> ListarAsync(IRequestContext request, CancellationToken cancellationToken);
}

public sealed record ConsumoDaUnidade(string Unidade, ConsumoDaPessoa Consumo);

/// <summary><c>Mensagens</c> and <c>Tokens</c> are of the whole organization, as the ceiling is; <c>Pessoas</c> only of the units the caller may see, the largest first.</summary>
public sealed record ConsumoDoMes(DateOnly Mes, LimitesDeUso Limites, int Mensagens, long Tokens, FaixaDoTeto Faixa, IReadOnlyList<ConsumoDaUnidade> Pessoas);

/// <summary>One call to the provider, from its reservation to its settlement.</summary>
internal sealed class PassoReservado(PassoPedido pedido)
{
    public Guid Id { get; } = EntityId.New().Value;

    public long MaximoDaEntrada { get; } = ConsumoDoAssistente.MaximoDaEntrada(pedido);

    public long Reserva => MaximoDaEntrada + RegrasDoConsumo.SaidaPorPasso;

    /// <summary>The latest the provider said.</summary>
    public ConsumoDoPasso? Informado { get; set; }

    public long BytesEscritos { get; set; }

    /// <summary>Null: nobody got to the end of it.</summary>
    public FimDoPasso? Fim { get; set; }

    public long Gasto
    {
        get
        {
            var informado = Fim?.Consumo ?? Informado;
            return RegrasDoConsumo.Gasto(
                informado is null ? null : (informado.Entrada, informado.Saida), Fim is { Consumo: not null, Motivo: not MotivoDoFim.Falhou }, Fim is { Motivo: MotivoDoFim.Falhou }, MaximoDaEntrada, BytesEscritos);
        }
    }
}

/// <summary>
/// How much the assistant may be used (F4-0375, ADR-043): questions per person per day and tokens per month for the organization. Each step reserves the most it could use before the provider is called and settles what it did use
/// after, so two questions at once never pass the ceiling together. Days and months are of the organization's time zone, and a question belongs to the day it was asked.
/// </summary>
public sealed class ConsumoDoAssistente(IUnitOfWork unitOfWork, IConsumoStore store, IUnidadesDoConsumo unidades, IAvisos avisos, AgendaDaUnidade agenda, ConhecimentoDoSistema conhecimento, IAuditLog audit, IClock clock)
{
    public const string LimiteDoDia = "limite-do-dia";

    public const string TetoDoMes = "teto-do-mes";

    /// <summary>The same word the provider's own refusal gets: for the person it is the same thing.</summary>
    public const string MuitosPedidos = "muitos-pedidos";

    private const string Link = "/gestao/agenda/assistente";

    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    private readonly long _menorPergunta = RegrasDoConsumo.MaximoDaEntrada(Encoding.UTF8.GetByteCount(InstrucoesDoAssistente.Montar(conhecimento)), 0) + RegrasDoConsumo.SaidaPorPasso;

    public Task<LimitesDeUso> LimitesAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => LerLimitesAsync(request.Organization.OrganizationId, ct), cancellationToken);
    }

    /// <summary>False: not a valid limit. Takes effect on the next question, also when it is lower than what was already used.</summary>
    public async Task<bool> DefinirAsync(IRequestContext request, LimitesDeUso novos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(novos);
        if (!novos.Valido)
        {
            return false;
        }

        var org = request.Organization.OrganizationId;
        var hoje = await HojeAsync(org, cancellationToken);
        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(org, ct);
                var antes = await LerLimitesAsync(org, ct);
                if (antes == novos)
                {
                    return true;
                }

                await store.GravarLimitesAsync(org, novos, request.UserId, clock.UtcNow, ct);
                await audit.RecordAsync(
                    request, new AuditEntry { Action = AssistenteAuditActions.AlterarLimites, ObjectType = "limites-do-assistente", ObjectId = org.ToString("D"), Before = Retrato(antes), After = Retrato(novos) }, ct);
                var usado = await store.TokensDoMesAsync(org, hoje, ct);
                await AvisarAsync(request.Organization, hoje, novos.TetoMensal, usado, RegrasDoConsumo.Faixa(novos.TetoMensal, usado, _menorPergunta), ct);
                return true;
            },
            cancellationToken);
        return true;
    }

    public async Task<ConsumoDoMes> DoMesAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var hoje = await HojeAsync(org, cancellationToken);
        var visiveis = await unidades.ListarAsync(request, cancellationToken);
        var (limites, linhas) = await unitOfWork.ExecuteAsync(request, async ct => (await LerLimitesAsync(org, ct), await store.DoMesAsync(org, hoje, ct)), cancellationToken);
        var tokens = linhas.Sum(l => l.Tokens);
        return new ConsumoDoMes(
            PrimeiroDia(hoje),
            limites,
            linhas.Sum(l => l.Mensagens),
            tokens,
            RegrasDoConsumo.Faixa(limites.TetoMensal, tokens, _menorPergunta),
            [.. linhas.Where(l => visiveis.ContainsKey(l.UnidadeId) && (l.Mensagens > 0 || l.Tokens > 0)).OrderByDescending(l => l.Tokens).ThenByDescending(l => l.Mensagens).Select(l => new ConsumoDaUnidade(visiveis[l.UnidadeId], l))]);
    }

    internal static long MaximoDaEntrada(PassoPedido pedido)
    {
        var nossos = Encoding.UTF8.GetByteCount(pedido.Instrucoes) + pedido.Ferramentas.Sum(f => (long)Encoding.UTF8.GetByteCount(f.Nome + f.Descricao + f.Entrada.GetRawText()));
        var livres = pedido.Mensagens.Sum(m => (long)(m switch
        {
            FalaDaPessoa f => Encoding.UTF8.GetByteCount(f.Texto),
            FalaDoAssistente f => Encoding.UTF8.GetByteCount(f.Texto),
            PassoAnterior p => Encoding.UTF8.GetByteCount(p.Conteudo.GetRawText()),
            ResultadosDeFerramentas r => r.Resultados.Sum(x => Encoding.UTF8.GetByteCount(x.ChamadaId + x.Conteudo)),
            _ => 0,
        }));
        return RegrasDoConsumo.MaximoDaEntrada(nossos, livres);
    }

    /// <summary>Today, on the organization's own time zone.</summary>
    internal async Task<DateOnly> HojeAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, await agenda.FusoAsync(organizationId, null, agora, cancellationToken)).DateTime);
    }

    /// <summary>First thing of the caller's unit of work: counts the question of the day and reserves its first step, or says why not (null: go on). When refused nothing is counted, but the unit of work must still be committed: it may
    /// carry the notice.</summary>
    internal async Task<string?> ComecarAsync(IRequestContext request, DonoDaConversa dono, DateOnly dia, PassoReservado passo, CancellationToken ct)
    {
        await store.TravarAsync(dono.OrganizationId, ct);
        var limites = await LerLimitesAsync(dono.OrganizationId, ct);
        if (await store.MensagensDoDiaAsync(dono.OrganizationId, dono.ContaId, dia, ct) >= limites.MensagensPorDia)
        {
            return LimiteDoDia;
        }

        if (await ReservarAsync(request, dia, limites, passo, ct) is { } recusa)
        {
            return recusa;
        }

        await store.SomarAsync(dono, dia, 1, 0, ct);
        return null;
    }

    /// <summary>Settles the step that ended and reserves the next one of the same question. Null: go on.</summary>
    internal Task<string?> SeguirAsync(IRequestContext request, DonoDaConversa dono, DateOnly dia, PassoReservado feito, PassoReservado proximo, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await store.TravarAsync(dono.OrganizationId, ct);
                await AcertarAsync(request, dono, dia, feito, 0, ct);
                return await ReservarAsync(request, dia, await LerLimitesAsync(dono.OrganizationId, ct), proximo, ct);
            },
            cancellationToken);

    /// <summary>First thing of the caller's unit of work that closes the question. <paramref name="devolver"/>: it failed without costing anything, so it does not count for the day either.</summary>
    internal async Task EncerrarAsync(IRequestContext request, DonoDaConversa dono, DateOnly dia, PassoReservado? aberto, bool devolver, CancellationToken ct)
    {
        await store.TravarAsync(dono.OrganizationId, ct);
        if (aberto is not null)
        {
            await AcertarAsync(request, dono, dia, aberto, devolver ? -1 : 0, ct);
        }
    }

    private static DateOnly PrimeiroDia(DateOnly dia) => new(dia.Year, dia.Month, 1);

    private static JsonObject Retrato(LimitesDeUso limites) => new() { ["mensagensPorDia"] = limites.MensagensPorDia, ["tetoMensal"] = limites.TetoMensal };

    private async Task<LimitesDeUso> LerLimitesAsync(Guid organizationId, CancellationToken ct) => await store.LimitesAsync(organizationId, ct) ?? LimitesDeUso.Padrao;

    private async Task<string?> ReservarAsync(IRequestContext request, DateOnly dia, LimitesDeUso limites, PassoReservado passo, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var agora = clock.UtcNow;
        var reservado = await store.ReservadoAsync(org, agora - RegrasDaConversa.Abandonada, ct);
        var usado = limites.TetoMensal is null ? 0 : await store.TokensDoMesAsync(org, dia, ct);
        switch (RegrasDoConsumo.Decidir(limites.TetoMensal, usado, reservado, passo.Reserva))
        {
            case DecisaoDaReserva.NoTeto:
                // A long conversation may not fit where a short question still does: the notice says what the month is, not what this question got.
                await AvisarAsync(request.Organization, dia, limites.TetoMensal, usado, RegrasDoConsumo.Faixa(limites.TetoMensal, usado, _menorPergunta), ct);
                return TetoDoMes;
            case DecisaoDaReserva.Ocupado:
                return MuitosPedidos;
            default:
                await store.ReservarAsync(org, passo.Id, passo.Reserva, agora, ct);
                return null;
        }
    }

    private async Task AcertarAsync(IRequestContext request, DonoDaConversa dono, DateOnly dia, PassoReservado passo, int mensagens, CancellationToken ct)
    {
        var gasto = passo.Gasto;
        await store.SoltarAsync(dono.OrganizationId, passo.Id, ct);
        if (gasto == 0 && mensagens == 0)
        {
            return;
        }

        await store.SomarAsync(dono, dia, mensagens, gasto, ct);
        if ((await LerLimitesAsync(dono.OrganizationId, ct)).TetoMensal is not { } teto)
        {
            return;
        }

        // Only the question that crosses a line tells: the others find it already told.
        var usado = await store.TokensDoMesAsync(dono.OrganizationId, dia, ct);
        var faixa = RegrasDoConsumo.Faixa(teto, usado, _menorPergunta);
        if (faixa != RegrasDoConsumo.Faixa(teto, usado - gasto, _menorPergunta))
        {
            await AvisarAsync(request.Organization, dia, teto, usado, faixa, ct);
        }
    }

    /// <summary>Leaves in the center only the notice of the band the month is in. Raising the ceiling ends both, and reaching a line again tells again.</summary>
    private async Task AvisarAsync(OrganizationContext organizacao, DateOnly dia, long? teto, long usado, FaixaDoTeto faixa, CancellationToken ct)
    {
        var fato = string.Create(CultureInfo.InvariantCulture, $"assistente:teto:{dia:yyyy-MM}");
        foreach (var (tipo, dela) in new[] { (TiposDoAviso.AssistentePertoDoTeto, FaixaDoTeto.Perto), (TiposDoAviso.AssistenteNoTeto, FaixaDoTeto.NoTeto) })
        {
            if (faixa != dela)
            {
                await avisos.EncerrarAsync(organizacao, tipo, fato, ct);
                continue;
            }

            var medida = string.Create(Brasil, $"Uso de {dia:MMMM}: {usado:N0} de {teto:N0} tokens ({(int)Math.Min(100, usado * 100m / (teto ?? 1))}%).");
            var (titulo, texto) = dela == FaixaDoTeto.Perto
                ? ("Assistente de IA perto do teto do mês", medida + " Ao chegar no teto, ele para até o mês virar.")
                : ("Assistente de IA parou no teto do mês", medida + " O que sobra não paga mais uma pergunta. Ele volta quando o mês virar ou o teto subir.");
            await avisos.PublicarAsync(organizacao, new PedidoDeAviso(tipo, fato, null, titulo, texto, Link, PodeRepetir: true), ct);
        }
    }
}
