using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Cozinha.Application;

public enum ResultadoDeImpressao
{
    Ok,

    /// <summary>Unknown order or paper, or one of another unit or organization.</summary>
    NaoEncontrado,

    /// <summary>The unit chose not to print.</summary>
    Desligada,

    /// <summary>No printer in use serves the station of the order.</summary>
    SemImpressora,

    /// <summary>Every paper of the order is out or on its way.</summary>
    JaImpresso,

    /// <summary>Another station took the paper, or it was asked for again after this station took it.</summary>
    DeOutraEstacao,
}

/// <summary>What the screens of the kitchen show about printing. <c>PracasSemImpressora</c>: stations of the unit whose orders no printer in use takes.</summary>
public sealed record SituacaoDaImpressao(string Modo, IReadOnlyList<ImpressoraDaUnidade> Impressoras, IReadOnlyList<FalhaDeImpressao> Falhas, IReadOnlyList<string> PracasSemImpressora);

public sealed record FalhaDeImpressao(PapelQueFalhou Papel, ComandaIdentificada Comanda, string ImpressoraNome, string? PracaNome);

/// <summary>
/// The papers of the kitchen (ADR 039). A paper is born in the transaction of its order and is handed out ONCE: taking it is a conditional change under the row's lock, and the station that took it may ask for
/// it again (its connection dropped before the answer) but no other can. What nobody confirms in time fails and warns the manager; it only prints again when a person asks, marked as a second copy.
/// </summary>
public sealed class ImpressaoDePreparo(
    IUnitOfWork unitOfWork,
    IImpressaoStore store,
    IImpressoraDePreparo impressora,
    IFilaDePreparoStore fila,
    IPracasStore pracas,
    ILeituraParaPreparo comandas,
    AgendaDaUnidade agenda,
    ISettings settings,
    IUnidadesComImpressora unidades,
    IAvisos avisos,
    IAuditLog audit,
    IClock clock)
{
    /// <summary>Where the manager goes from the notice: the printers of the unit.</summary>
    public const string Link = "/gestao/cozinha-e-bar";

    public const int LimiteDeFalhas = 50;

    /// <summary>A station that listened this recently is connected (it says so every <see cref="Presenca"/>).</summary>
    public static readonly TimeSpan Conectada = TimeSpan.FromSeconds(60);

    public static readonly TimeSpan Presenca = TimeSpan.FromSeconds(20);

    /// <summary>The fact of the notice is the paper that opened the alert: one notice per time the printer stops, not per paper.</summary>
    internal static string Fato(Guid trabalhoId) => $"impressao:{trabalhoId:D}";

    /// <summary>Prints the orders these items were just born in, when the unit prints by itself. Inside the caller's transaction and queue lock; an item is born once, so its paper is too.</summary>
    internal async Task AoNascerAsync(Guid organizationId, Guid unitId, ComandaParaPreparo comanda, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0 || await ModoAsync(organizationId, unitId, cancellationToken) != CozinhaSettings.ImpressaoAutomatica)
        {
            return;
        }

        foreach (var pedido in await store.DosItensAsync(organizationId, itemIds, cancellationToken))
        {
            await EnviarAsync(organizationId, unitId, TipoDePapel.Pedido, pedido, Identificada(comanda), await QueAtendemAsync(organizationId, unitId, pedido.PracaId, cancellationToken), cancellationToken);
        }
    }

    /// <summary>
    /// Tells whoever works by the paper that these items were cancelled after they were sent. Called before they leave the queue, inside the caller's transaction and queue lock; an item is cancelled once, so
    /// its slip is too.
    /// </summary>
    internal Task AoCancelarAsync(Guid organizationId, Guid unitId, ComandaParaPreparo comanda, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        AvisarNoPapelAsync(organizationId, unitId, TipoDePapel.Cancelamento, Identificada(comanda), itemIds, cancellationToken);

    /// <summary>Prints what is left to prepare of an order sent again, marked so that nobody makes it twice. Inside the caller's transaction and queue lock.</summary>
    internal Task AoReenviarAsync(Guid organizationId, Guid unitId, ComandaIdentificada comanda, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        AvisarNoPapelAsync(organizationId, unitId, TipoDePapel.Reenvio, comanda, itemIds, cancellationToken);

    /// <summary>Prints an order because someone asked: on every printer of its station that has not had it, and again where it failed.</summary>
    public Task<ResultadoDeImpressao> ImprimirAsync(IRequestContext request, Guid pedidoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.DoPedidoAsync(org, unit, pedidoId, ct) is not { } visto || (await comandas.IdentificarAsync(org, unit, [visto.ComandaId], ct)).Count == 0)
                {
                    return ResultadoDeImpressao.NaoEncontrado;
                }

                if (await ModoAsync(org, unit, ct) == CozinhaSettings.ImpressaoNao)
                {
                    return ResultadoDeImpressao.Desligada;
                }

                // Two people asking at once get one paper; and the order is read again under the lock, as it is now.
                await fila.TravarAsync(org, unit, ct);
                var pedido = (await store.DoPedidoAsync(org, unit, pedidoId, ct))!;
                var comanda = (await comandas.IdentificarAsync(org, unit, [pedido.ComandaId], ct)).Single();
                var trabalhos = await store.DoPedidoTravandoAsync(org, pedidoId, ct);
                var atendem = await QueAtendemAsync(org, unit, pedido.PracaId, ct);
                if (atendem.Count == 0)
                {
                    return ResultadoDeImpressao.SemImpressora;
                }

                var falhos = trabalhos.Where(t => t.Estado == EstadoDoTrabalho.Falhou && atendem.Any(i => i.Id == t.ImpressoraId)).ToList();
                List<Impressora> novas = pedido.Itens.Count == 0 ? [] : atendem.Where(i => !TemOPedido(trabalhos, i)).ToList();
                if (falhos.Count == 0 && novas.Count == 0)
                {
                    return ResultadoDeImpressao.JaImpresso;
                }

                foreach (var falho in falhos)
                {
                    await store.ReenfileirarAsync(org, falho.Id, clock.UtcNow, ct);
                }

                await EnviarAsync(org, unit, TipoDePapel.Pedido, pedido, comanda, novas, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = CozinhaAuditActions.ImpressaoPedir,
                        ObjectType = "pedido_de_preparo",
                        ObjectId = pedidoId.ToString("D"),
                        After = new JsonObject { ["comanda"] = comanda.Numero, ["novos"] = novas.Count, ["repetidos"] = falhos.Count },
                    },
                    ct);
                return ResultadoDeImpressao.Ok;
            },
            cancellationToken);
    }

    public Task<SituacaoDaImpressao> SituacaoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var impressoras = await store.ListarAsync(org, unit, ct);
                var ativas = impressoras.Where(i => i.Impressora.Ativa).ToList();
                var nomes = (await pracas.ListarAsync(org, ct)).ToDictionary(p => p.Id, p => p.Nome);
                var falhas = await store.FalhasAsync(org, unit, LimiteDeFalhas, ct);
                var daUnidade = (await pracas.DaUnidadeAsync(org, unit, ct)).Ativas;
                var identificadas = (await comandas.IdentificarAsync(org, unit, [.. falhas.Select(f => f.ComandaId).Distinct()], ct)).ToDictionary(c => c.Id);
                return new SituacaoDaImpressao(
                    await ModoAsync(org, unit, ct),
                    ativas,
                    [.. falhas.Where(f => identificadas.ContainsKey(f.ComandaId)).Select(f => new FalhaDeImpressao(
                        f,
                        identificadas[f.ComandaId],
                        impressoras.Single(i => i.Impressora.Id == f.ImpressoraId).Impressora.Nome,
                        f.PracaId is { } p ? nomes.GetValueOrDefault(p) : null))],
                    [.. daUnidade.Where(p => !ativas.Exists(i => i.Impressora.Atende(p))).Select(p => nomes[p]).Order(StringComparer.Ordinal)]);
            },
            cancellationToken);
    }

    /// <summary>What the station has to print now; null when the unit has no such printer in use. <paramref name="presente"/>: also records that a station is listening.</summary>
    public Task<IReadOnlyList<TrabalhoNaEstacao>?> EscutarAsync(IRequestContext request, Guid impressoraId, Guid estacaoId, bool presente, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!(await store.ListarAsync(org, unit, ct)).Any(i => i.Impressora.Id == impressoraId && i.Impressora.Ativa))
                {
                    return null;
                }

                if (presente)
                {
                    await store.MarcarPresencaAsync(org, impressoraId, clock.UtcNow, ct);
                }

                return await store.ParaEstacaoAsync(org, unit, impressoraId, estacaoId, ct);
            },
            cancellationToken);
    }

    /// <summary>Hands the paper to the station. Asking again from the same station gives the same paper; from another, nothing.</summary>
    public Task<(ResultadoDeImpressao Resultado, TrabalhoDeImpressao? Trabalho)> RetirarAsync(IRequestContext request, Guid trabalhoId, Guid estacaoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync<(ResultadoDeImpressao, TrabalhoDeImpressao?)>(
            request,
            async ct =>
            {
                if (await store.AcharTravandoAsync(org, unit, trabalhoId, ct) is not { } trabalho)
                {
                    return (ResultadoDeImpressao.NaoEncontrado, null);
                }

                if (trabalho.Estado == EstadoDoTrabalho.Entregue && trabalho.EstacaoId == estacaoId)
                {
                    return (ResultadoDeImpressao.Ok, trabalho);
                }

                if (trabalho.Estado != EstadoDoTrabalho.Pendente)
                {
                    return (ResultadoDeImpressao.DeOutraEstacao, null);
                }

                await store.EntregarAsync(org, trabalhoId, estacaoId, clock.UtcNow, ct);
                await audit.RecordAsync(request, Entrada(CozinhaAuditActions.ImpressaoRetirar, trabalho), ct);
                return (ResultadoDeImpressao.Ok, trabalho);
            },
            cancellationToken);
    }

    /// <summary>
    /// The station says the paper came out. Saying it twice changes nothing; saying it late (the paper had already failed) still counts, since it did come out. A printer that confirms is working: its alert closes.
    /// </summary>
    public Task<ResultadoDeImpressao> ConfirmarAsync(IRequestContext request, Guid trabalhoId, Guid estacaoId, int tentativa, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (org, unit) = (request.Organization.OrganizationId, request.Organization.UnitId);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await store.AcharTravandoAsync(org, unit, trabalhoId, ct) is not { } trabalho)
                {
                    return ResultadoDeImpressao.NaoEncontrado;
                }

                if (trabalho.EstacaoId != estacaoId || trabalho.Tentativa != tentativa)
                {
                    return ResultadoDeImpressao.DeOutraEstacao;
                }

                if (trabalho.Estado == EstadoDoTrabalho.Confirmado)
                {
                    return ResultadoDeImpressao.Ok;
                }

                await store.ConfirmarAsync(org, trabalhoId, clock.UtcNow, ct);
                if (await store.FecharAlertaAsync(org, trabalho.ImpressoraId, ct) is { } alerta)
                {
                    await avisos.ResolverAsync(request.Organization, Fato(alerta), ct);
                }

                await audit.RecordAsync(request, Entrada(CozinhaAuditActions.ImpressaoConfirmar, trabalho), ct);
                return ResultadoDeImpressao.Ok;
            },
            cancellationToken);
    }

    /// <summary>One round over every unit with a printer: the papers nobody confirmed in time fail, and the manager is told.</summary>
    public async Task VencerAsync(CancellationToken cancellationToken)
    {
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            await unitOfWork.ExecuteAsync(unidade, ct => VencerAsync(unidade, ct), cancellationToken);
        }
    }

    private static AuditEntry Entrada(string acao, TrabalhoDeImpressao t) => new()
    {
        Action = acao,
        ObjectType = "trabalho_de_impressao",
        ObjectId = t.Id.ToString("D"),
        After = new JsonObject { ["impressora"] = t.ImpressoraId.ToString("D"), ["pedido"] = t.PedidoId.ToString("D"), ["tentativa"] = t.Tentativa },
    };

    private async Task VencerAsync(OrganizationContext unidade, CancellationToken ct)
    {
        var (org, unit, agora) = (unidade.OrganizationId, unidade.UnitId, clock.UtcNow);
        var prazo = (await settings.ResolveAsync(CozinhaSettings.ConfirmacaoDaImpressaoSegundos, org, unit, agora, ct)).AsInteger();
        var vencidos = await store.VencerAsync(org, unit, agora.AddSeconds(-prazo), ct);
        if (vencidos.Count == 0)
        {
            return;
        }

        var nomes = (await store.ListarAsync(org, unit, ct)).ToDictionary(i => i.Impressora.Id, i => i.Impressora.Nome);
        foreach (var primeiro in vencidos.GroupBy(t => t.ImpressoraId).Select(g => g.First()))
        {
            if (await store.AbrirAlertaAsync(org, primeiro.ImpressoraId, primeiro.Id, ct))
            {
                var nome = nomes[primeiro.ImpressoraId];
                await avisos.PublicarAsync(
                    unidade,
                    new PedidoDeAviso(TiposDoAviso.ImpressaoFalhou, Fato(primeiro.Id), unit, $"A impressora {nome} parou de confirmar", $"Um pedido não saiu na impressora {nome}. Confira o papel, a impressora e se a estação de impressão está aberta.", Link),
                    ct);
            }
        }

        foreach (var trabalho in vencidos)
        {
            await audit.RecordAsync(unidade, Entrada(CozinhaAuditActions.ImpressaoFalhar, trabalho), ct);
        }
    }

    private static ComandaIdentificada Identificada(ComandaParaPreparo c) => new(c.Id, c.Numero, c.Identificacao, c.MesaId, c.MesaIdentificacao, c.GarcomId, c.GarcomNome);

    /// <summary>Was the order itself sent to this printer? The slip of a cancellation does not say what there is to prepare.</summary>
    private static bool TemOPedido(IReadOnlyList<TrabalhoDeImpressao> trabalhos, Impressora impressora) => trabalhos.Any(t => t.ImpressoraId == impressora.Id && t.Tipo != TipoDePapel.Cancelamento);

    /// <summary>A unit that prints by itself gets the slip on every printer of the station; one that prints on request, only where the order was printed: to the others there is nothing to correct.</summary>
    private async Task AvisarNoPapelAsync(Guid org, Guid unit, TipoDePapel tipo, ComandaIdentificada comanda, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        if (itemIds.Count == 0)
        {
            return;
        }

        var modo = await ModoAsync(org, unit, ct);
        if (modo == CozinhaSettings.ImpressaoNao)
        {
            return;
        }

        foreach (var pedido in await store.DosItensAsync(org, itemIds, ct))
        {
            var destinos = await QueAtendemAsync(org, unit, pedido.PracaId, ct);
            if (modo != CozinhaSettings.ImpressaoAutomatica)
            {
                var trabalhos = await store.DoPedidoTravandoAsync(org, pedido.PedidoId, ct);
                destinos = [.. destinos.Where(i => TemOPedido(trabalhos, i))];
            }

            await EnviarAsync(org, unit, tipo, pedido, comanda, destinos, ct);
        }
    }

    private async Task EnviarAsync(Guid org, Guid unit, TipoDePapel tipo, PedidoParaPapel pedido, ComandaIdentificada comanda, List<Impressora> impressoras, CancellationToken ct)
    {
        if (impressoras.Count == 0)
        {
            return;
        }

        var praca = pedido.PracaId is { } id ? (await pracas.ListarAsync(org, ct)).Single(p => p.Id == id).Nome : null;
        var local = await agenda.HoraLocalAsync(org, unit, pedido.EnviadoEm, ct);
        var papel = new Papel(tipo, comanda.Numero, comanda.Identificacao, comanda.MesaIdentificacao, comanda.GarcomNome, local, praca, pedido.Itens);
        foreach (var destino in impressoras)
        {
            var trabalho = new NovoTrabalho(EntityId.New().Value, destino.Id, pedido.PedidoId, papel.Tipo, RegrasDeImpressao.Guardar(RegrasDeImpressao.Linhas(papel, destino.Largura)), destino.Largura);
            await impressora.EnviarAsync(org, unit, trabalho, clock.UtcNow, ct);
        }
    }

    private async Task<List<Impressora>> QueAtendemAsync(Guid org, Guid unit, Guid? pracaId, CancellationToken ct) =>
        [.. (await store.ListarAsync(org, unit, ct)).Select(i => i.Impressora).Where(i => i.Atende(pracaId))];

    private async Task<string> ModoAsync(Guid org, Guid unit, CancellationToken ct) => (await settings.ResolveAsync(CozinhaSettings.Impressao, org, unit, clock.UtcNow, ct)).Value;
}
