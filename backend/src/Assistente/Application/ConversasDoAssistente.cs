using System.Runtime.CompilerServices;
using System.Text;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Assistente.Application;

public enum ResultadoDaPergunta
{
    Ok,

    Invalido,

    /// <summary>No such conversation for this person in this unit.</summary>
    NaoEncontrada,

    /// <summary>The unit has no AI now: no key, one that does not open any more, or a notice waiting to be accepted again.</summary>
    SemChave,

    /// <summary>The limits of the house do not let it now: see the code.</summary>
    Limitada,
}

public abstract record EventoDaResposta;

public sealed record RespostaIniciada(Guid ConversaId, Guid TrocaId) : EventoDaResposta;

public sealed record TextoDaResposta(string Texto) : EventoDaResposta;

public sealed record TelaDaResposta(TelaDoSistema Tela) : EventoDaResposta;

public sealed record PropostaDaResposta(Proposta Proposta) : EventoDaResposta;

public sealed record EsperaDaResposta : EventoDaResposta;

public sealed record RespostaEncerrada(EstadoDaTroca Estado, string? Falha) : EventoDaResposta;

/// <summary><c>Limite</c>: only when <c>Limitada</c>. <c>Eventos</c>: only when <c>Ok</c>. Whoever reads them to the end, or stops in the middle, leaves the exchange closed.</summary>
public sealed record Pergunta(ResultadoDaPergunta Resultado, IAsyncEnumerable<EventoDaResposta>? Eventos = null, string? Limite = null);

/// <summary><c>Telas</c> of each exchange: those the person may still open today. <c>Propostas</c>: its cards, each in the state it is in now for this session.</summary>
public sealed record TrocaLida(Troca Troca, IReadOnlyList<TelaDoSistema> Telas, IReadOnlyList<Proposta> Propostas);

public sealed record ConversaLida(Conversa Conversa, IReadOnlyList<TrocaLida> Trocas);

/// <summary>
/// Talking to the assistant (F4-0373, ADR-043). Every conversation belongs to one person in one unit, and everything here runs as that person: somebody else's does not exist. The provider is called outside any unit of
/// work, so a slow answer never holds a database transaction; the question is stored before it, the answer after it, also when the person stops or the page goes away.
/// </summary>
public sealed class ConversasDoAssistente(
    IUnitOfWork unitOfWork,
    IConversasStore store,
    IPropostasStore propostas,
    ChaveDoAssistente chaves,
    ICofreDeChaves cofre,
    ExecutorDeFerramentas ferramentas,
    ConsumoDoAssistente consumo,
    ITelasDaPessoa telas,
    ConhecimentoDoSistema conhecimento,
    IUnidadesComConversas unidades,
    ISettings settings,
    IAuditLog audit,
    IClock clock)
{
    private const int MaximoNaLista = 50;
    private const int MaximoDeTrocas = 100;

    private static readonly TimeSpan PrazoParaGravar = TimeSpan.FromSeconds(10);

    private readonly string _instrucoes = InstrucoesDoAssistente.Montar(conhecimento);

    /// <summary>Whether a question would find an AI to answer it.</summary>
    public async Task<bool> ProntoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await AbrirChaveAsync(request, cancellationToken) is not null;
    }

    public async Task<IReadOnlyList<Conversa>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        return await unitOfWork.ExecuteAsync(request, async ct => await store.ListarAsync(dono, await DesdeAsync(request.Organization, ct), MaximoNaLista, ct), cancellationToken);
    }

    public async Task<ConversaLida?> LerAsync(IRequestContext request, Guid conversaId, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        var (conversa, trocas, cartoes) = await unitOfWork.ExecuteAsync(
            request,
            async ct => await store.LerAsync(dono, conversaId, await DesdeAsync(request.Organization, ct), ct) is { } c
                ? (c, await store.TrocasAsync(dono, conversaId, MaximoDeTrocas, ct), await propostas.DaConversaAsync(dono, conversaId, ct))
                : ((Conversa?)null, (IReadOnlyList<Troca>)[], (IReadOnlyList<Proposta>)[]),
            cancellationToken);
        if (conversa is null)
        {
            return null;
        }

        var agora = clock.UtcNow;
        var atuais = PropostasLidas.Atuais(cartoes, request.SessionId, agora);
        var abertas = trocas.Any(t => t.Telas.Count > 0) ? await telas.ListarAsync(request, cancellationToken) : [];
        return new ConversaLida(
            conversa,
            [.. trocas.Select(t => new TrocaLida(t with { Estado = RegrasDaConversa.Estado(t.Estado, t.CriadaEm, agora) }, [.. t.Telas.Select(c => abertas.FirstOrDefault(a => a.Caminho == c)).OfType<TelaDoSistema>()], [.. atuais.Where(p => p.TrocaId == t.Id)]))]);
    }

    public Task<bool> ApagarAsync(IRequestContext request, Guid conversaId, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.ApagarAsync(dono, conversaId, ct))
                {
                    return false;
                }

                await audit.RecordAsync(request, new AuditEntry { Action = AssistenteAuditActions.ApagarConversa, ObjectType = "conversa-do-assistente", ObjectId = conversaId.ToString("D") }, ct);
                return true;
            },
            cancellationToken);
    }

    /// <summary><paramref name="conversaId"/> null starts a conversation. The answer comes as it is written.</summary>
    public async Task<Pergunta> PerguntarAsync(IRequestContext request, Guid? conversaId, string? digitada, CancellationToken cancellationToken = default)
    {
        var dono = DonoDaConversa.De(request);
        if (RegrasDaConversa.Ler(digitada) is not { } texto)
        {
            return new Pergunta(ResultadoDaPergunta.Invalido);
        }

        IReadOnlyList<Troca> antes = [];
        if (conversaId is { } id)
        {
            var achada = await unitOfWork.ExecuteAsync(
                request, async ct => await store.LerAsync(dono, id, await DesdeAsync(request.Organization, ct), ct) is null ? null : await store.TrocasAsync(dono, id, MaximoDeTrocas, ct), cancellationToken);
            if (achada is null)
            {
                return new Pergunta(ResultadoDaPergunta.NaoEncontrada);
            }

            antes = achada;
        }

        if (await AbrirChaveAsync(request, cancellationToken) is not { } ia)
        {
            return new Pergunta(ResultadoDaPergunta.SemChave);
        }

        var agora = clock.UtcNow;
        var conversa = conversaId ?? EntityId.New().Value;
        var troca = EntityId.New().Value;
        var hoje = await consumo.HojeAsync(dono.OrganizationId, cancellationToken);
        var mensagens = new List<MensagemDoPasso>();
        foreach (var t in RegrasDaConversa.Lembrar(antes))
        {
            mensagens.Add(new FalaDaPessoa(t.Pergunta));
            mensagens.Add(new FalaDoAssistente(t.Resposta));
        }

        mensagens.Add(new FalaDaPessoa(texto));
        var pedido = new PassoPedido(ia.Modelo, _instrucoes, await ferramentas.OferecerAsync(request, cancellationToken), true, mensagens);
        var passo = new PassoReservado(pedido);
        string? limite = null;
        var gravada = await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (conversaId is not null && await store.LerAsync(dono, conversa, DateTimeOffset.MinValue, ct) is null)
                {
                    return false; // deleted meanwhile, on another screen
                }

                limite = await consumo.ComecarAsync(request, dono, hoje, passo, ct);
                if (limite is not null)
                {
                    return false;
                }

                if (conversaId is null)
                {
                    await store.CriarAsync(dono, new Conversa(conversa, RegrasDaConversa.Titulo(texto), agora), ct);
                }

                await store.PerguntarAsync(dono, conversa, troca, texto, agora, ct);
                return true;
            },
            cancellationToken);
        return gravada
            ? new Pergunta(ResultadoDaPergunta.Ok, ResponderAsync(request, dono, hoje, ia, new OrigemDaProposta(conversa, troca, texto, ia.Modelo), pedido, passo, mensagens, CancellationToken.None))
            : limite is not null ? new Pergunta(ResultadoDaPergunta.Limitada, Limite: limite)
            : new Pergunta(ResultadoDaPergunta.NaoEncontrada);
    }

    /// <summary>Deletes what is past the time each unit keeps. Returns how many conversations went.</summary>
    public async Task<int> ApagarVencidasAsync(CancellationToken cancellationToken = default)
    {
        var total = 0;
        foreach (var unidade in await unidades.ListarAsync(cancellationToken))
        {
            total += await unitOfWork.ExecuteAsync(unidade, async ct => await store.ApagarVencidasAsync(unidade, await DesdeAsync(unidade, ct), ct), cancellationToken);
        }

        return total;
    }

    private async IAsyncEnumerable<EventoDaResposta> ResponderAsync(
        IRequestContext request, DonoDaConversa dono, DateOnly dia, Ia ia, OrigemDaProposta origem, PassoPedido pedido, PassoReservado reservado, List<MensagemDoPasso> mensagens, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var resposta = new StringBuilder();
        var oferecidas = new List<TelaDoSistema>();
        var temCartao = false;
        var (conversaId, trocaId) = (origem.ConversaId, origem.TrocaId);
        var estado = EstadoDaTroca.Interrompida; // what it is if nobody gets to the end
        string? falha = null;
        var encerrada = false;
        PassoReservado? passo = reservado; // the one still to be settled
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        prazo.CancelAfter(RegrasDaConversa.PrazoDaResposta);
        try
        {
            yield return new RespostaIniciada(conversaId, trocaId);
            var usadas = 0;
            while (true)
            {
                var comecoDoPasso = resposta.Length;
                FimDoPasso? fim = null;
                await using (var partes = ia.Provedor.ConversarAsync(ia.Chave, pedido, prazo.Token).GetAsyncEnumerator(prazo.Token))
                {
                    while (fim is null)
                    {
                        ParteDoPasso parte;
                        try
                        {
                            parte = await partes.MoveNextAsync() ? partes.Current : FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel);
                        }
                        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                        {
                            parte = FimDoPasso.PorFalha(FalhaDoProvedor.Indisponivel); // our own deadline
                        }

                        switch (parte)
                        {
                            case FimDoPasso f:
                                fim = f;
                                break;
                            case ConsumoParcial c:
                                passo.Informado = c.Consumo;
                                yield return new EsperaDaResposta();
                                break;
                            case PedacoDeTexto { Texto.Length: > 0 } p:
                                passo.BytesEscritos += Encoding.UTF8.GetByteCount(p.Texto);
                                // What was said before a tool and after it are two paragraphs.
                                var novo = resposta.Length == comecoDoPasso && comecoDoPasso > 0 ? "\n\n" + p.Texto : p.Texto;
                                if (resposta.Length + novo.Length > RegrasDaConversa.TamanhoDaResposta)
                                {
                                    fim = new FimDoPasso(MotivoDoFim.Cortado, default, []);
                                    break;
                                }

                                resposta.Append(novo);
                                yield return new TextoDaResposta(novo);
                                break;
                            default:
                                yield return new EsperaDaResposta();
                                break;
                        }
                    }
                }

                passo.Fim = fim;
                if (fim.Motivo != MotivoDoFim.PedeFerramentas || fim.Chamadas.Count == 0 || !pedido.UsarFerramentas)
                {
                    (estado, falha) = Desfecho(fim, resposta.Length > 0 || oferecidas.Count > 0 || temCartao);
                    break;
                }

                var resultados = new List<ResultadoEnviado>();
                foreach (var chamada in fim.Chamadas)
                {
                    if (usadas++ >= RegrasDaConversa.FerramentasPorPergunta)
                    {
                        resultados.Add(new ResultadoEnviado(chamada.Id, """{"dados":"Limite de ferramentas desta pergunta. Responda com o que já tem."}""", Erro: true));
                        continue;
                    }

                    var feita = await ferramentas.ExecutarAsync(request, origem, chamada, cancellationToken);
                    resultados.Add(feita.Enviado);
                    if (feita.Proposta is { } cartao)
                    {
                        temCartao = true;
                        yield return new PropostaDaResposta(cartao);
                    }

                    if (feita.Tela is { } tela && oferecidas.All(o => o.Caminho != tela.Caminho))
                    {
                        oferecidas.Add(tela);
                        yield return new TelaDaResposta(tela);
                    }
                }

                mensagens.Add(new PassoAnterior(fim.Conteudo));
                mensagens.Add(new ResultadosDeFerramentas(resultados));
                pedido = pedido with { UsarFerramentas = usadas < RegrasDaConversa.FerramentasPorPergunta };
                var proximo = new PassoReservado(pedido);
                string? limite;
                using (var curto = new CancellationTokenSource(PrazoParaGravar))
                {
                    // Not tied to the request: it either settles and reserves, or does neither.
                    limite = await consumo.SeguirAsync(request, dono, dia, passo, proximo, curto.Token);
                }

                passo = limite is null ? proximo : null;
                if (passo is null)
                {
                    (estado, falha) = (EstadoDaTroca.Falhou, limite);
                    break;
                }
            }

            encerrada = true;
            await EncerrarAsync(request, dono, dia, passo, passo == reservado, trocaId, resposta, oferecidas, estado, falha);
            yield return new RespostaEncerrada(estado, falha);
        }
        finally
        {
            // The person stopped, the page went away or something broke: what was written so far is kept and marked.
            if (!encerrada)
            {
                await EncerrarAsync(request, dono, dia, passo, false, trocaId, resposta, oferecidas, EstadoDaTroca.Interrompida, null);
            }
        }
    }

    private static (EstadoDaTroca Estado, string? Falha) Desfecho(FimDoPasso fim, bool disseAlgo) => fim.Motivo switch
    {
        MotivoDoFim.Terminou or MotivoDoFim.PedeFerramentas when disseAlgo => (EstadoDaTroca.Completa, null),
        MotivoDoFim.Cortado when disseAlgo => (EstadoDaTroca.Interrompida, null),
        MotivoDoFim.Recusou => (EstadoDaTroca.Falhou, CodigoDaFalha.Recusou),
        _ => (EstadoDaTroca.Falhou, CodigoDaFalha.De(fim.Falha ?? FalhaDoProvedor.Indisponivel)),
    };

    /// <summary>Not tied to the request, which may be gone; short, because nobody waits for it.</summary>
    private async Task EncerrarAsync(IRequestContext request, DonoDaConversa dono, DateOnly dia, PassoReservado? passo, bool primeiro, Guid trocaId, StringBuilder resposta, List<TelaDoSistema> oferecidas, EstadoDaTroca estado, string? falha)
    {
        using var limite = new CancellationTokenSource(PrazoParaGravar);
        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                // The use first: its lock always comes before the rows of a conversation.
                await consumo.EncerrarAsync(request, dono, dia, passo, devolver: primeiro && estado == EstadoDaTroca.Falhou && passo is { Gasto: 0 }, ct);
                await store.EncerrarAsync(dono, trocaId, resposta.ToString(), [.. oferecidas.Select(t => t.Caminho)], estado, falha, ct);
                return true;
            },
            limite.Token);
    }

    private async Task<DateTimeOffset> DesdeAsync(OrganizationContext unidade, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        var dias = (await settings.ResolveAsync(AssistenteSettings.RetencaoDias, unidade.OrganizationId, unidade.UnitId, agora, cancellationToken)).AsInteger();
        return agora.AddDays(-dias);
    }

    private async Task<Ia?> AbrirChaveAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        var situacao = await chaves.SituacaoAsync(request, cancellationToken);
        if (!situacao.Disponivel || situacao.Efetiva is not { } chave || RegrasDaChave.PrecisaAceitar(chave, chave.Provedor, AvisoDeEnvio.Versao) || chaves.Provedores.FirstOrDefault(p => p.Id == chave.Provedor) is not { } provedor)
        {
            return null;
        }

        // The envelope only opens for the layer it was sealed in.
        Guid? camada = situacao.DaUnidade is null ? null : request.Organization.UnitId;
        return cofre.Abrir(request.Organization.OrganizationId, camada, chave.Cifrada) is { } aberta ? new Ia(provedor, aberta, chave.Modelo) : null;
    }

    /// <summary>Not a record: its text would print the key.</summary>
    private sealed class Ia(IProvedorDeIa provedor, string chave, string modelo)
    {
        public IProvedorDeIa Provedor { get; } = provedor;

        public string Chave { get; } = chave;

        public string Modelo { get; } = modelo;
    }
}
