using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace Flow4Tech.Carga;

/// <summary>The service to replay: <see cref="Horas"/> hours at <see cref="ItensPorHora"/>, played in <see cref="Minutos"/> minutes (fewer minutes = the same orders, faster and therefore harder).</summary>
internal sealed record RitmoDoServico(double Horas, int ItensPorHora, double ParteDoBar, double Minutos)
{
    public int Itens => (int)Math.Round(Horas * ItensPorHora);
}

/// <summary>
/// Exit criterion of phase 9 (F4-0334, R12): a dinner service in one unit with three stations, through the real API. Waiters launch rounds at a steady pace, a cook per station follows the stream of the
/// kitchen and moves its orders, a printing station drops its connection all the time and, meanwhile, events already delivered are put back in the outbox to be delivered again. It measures the time from the
/// waiter's request to the order on the screen of the station, and at the end asks the database whether any order was lost, doubled or printed twice.
/// </summary>
internal sealed class ServicoDaCozinha(BancoDeCarga banco, CasaSemeada casa, string senha, HttpClient http, RitmoDoServico ritmo) : IDisposable
{
    private const double MetaNaTelaMs = 2000;
    private const double MetaDoLancamentoMs = 300;
    private const int RodadasPorComanda = 6;
    private const int EstacoesPorImpressora = 2;

    private static readonly string[] NomesDasPracas = ["Cozinha", "Bar", "Copa"];

    private readonly ClienteDaApi _dono = new(http, new { email = casa.EmailDoDono, senha });
    private readonly ConcurrentDictionary<Guid, long> _enviado = new();
    private readonly ConcurrentDictionary<Guid, long> _naTela = new();
    private readonly ConcurrentBag<double> _lancamentos = [];
    private readonly ConcurrentDictionary<string, int> _erros = new();
    private readonly ConcurrentDictionary<Guid, Guid> _papeis = new();
    private readonly ConcurrentBag<Task> _preparos = [];
    private int _reentregues;
    private int _papeisRepetidos;
    private int _reconexoes;

    public void Dispose() => _dono.Dispose();

    public async Task<ResultadoDoServico> RodarAsync(CancellationToken cancelamento)
    {
        var inicio = DateTimeOffset.UtcNow;
        var (pracas, produtos, impressoras) = await PrepararAsync(cancelamento);
        using var fim = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
        var fundo = pracas.Select(p => RepetirAsync(ct => AcompanharPracaAsync(p, ct), fim.Token))
            .Concat(impressoras.SelectMany(i => Enumerable.Range(0, EstacoesPorImpressora).Select(_ => ManterEstacaoAsync(i, fim.Token))))
            .Append(RepetirAsync(ReentregarAsync, fim.Token))
            .ToList();

        await LancarTudoAsync(produtos, cancelamento);

        // The last orders still have to arrive; whatever is not on a screen after this is lost.
        var limite = Stopwatch.StartNew();
        while (limite.Elapsed < TimeSpan.FromSeconds(60) && _enviado.Keys.Any(i => !_naTela.ContainsKey(i)))
        {
            await Task.Delay(500, cancelamento);
        }

        await EsperarZerarAsync("SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL AND falhou_em IS NULL", cancelamento);
        await EsperarZerarAsync("SELECT count(*) FROM trabalhos_de_impressao WHERE estado IN ('pendente', 'entregue')", cancelamento);
        await fim.CancelAsync();
        await Task.WhenAll(fundo);
        await Task.WhenAll(_preparos);
        return await ConferirAsync(inicio);
    }

    /// <summary>Three stations of the unit, every category with its station, the queue and the automatic printing on. Repeatable: what exists is used again.</summary>
    private async Task<(List<Guid> Pracas, Dictionary<Guid, List<Guid>> Produtos, List<Guid> Impressoras)> PrepararAsync(CancellationToken cancelamento)
    {
        foreach (var nome in NomesDasPracas)
        {
            _ = await _dono.TentarAsync(HttpMethod.Post, "/cozinha/pracas", new { nome }, cancelamento);
        }

        var salvas = (await _dono.ObterAsync("/cozinha/pracas", cancelamento)).EnumerateArray().ToDictionary(p => p.GetProperty("nome").GetString()!, p => p.GetProperty("id").GetGuid(), StringComparer.Ordinal);
        var pracas = NomesDasPracas.Select(n => salvas[n]).ToList();
        _ = await _dono.EnviarAsync(HttpMethod.Put, "/cozinha/pracas-da-unidade", new { pracaIds = pracas, pracaPadraoId = pracas[0] }, cancelamento);

        // Beers and drinks at the bar, soft drinks and desserts at the pantry, the rest in the kitchen.
        var daCategoria = casa.Catalogo.Categorias.Select(c => c.Nome is "Cervejas" or "Drinks" ? pracas[1] : c.Nome is "Sobremesas" or "Refrigerantes e Aguas" ? pracas[2] : pracas[0]).ToList();
        for (var i = 0; i < daCategoria.Count; i++)
        {
            _ = await _dono.EnviarAsync(HttpMethod.Put, $"/cozinha/destinos/categorias/{casa.Catalogo.Categorias[i].Id}", new { modo = "praca", pracaId = daCategoria[i] }, cancelamento);
        }

        await ConfigurarAsync("cozinha.fila-de-preparo", "true", cancelamento);
        for (var i = 0; i < pracas.Count; i++)
        {
            _ = await _dono.TentarAsync(HttpMethod.Post, "/cozinha/impressoras", new { nome = NomesDasPracas[i], largura = 80, pracaIds = new[] { pracas[i] }, ativa = true }, cancelamento);
        }

        await ConfigurarAsync("cozinha.impressao", "automatica", cancelamento);
        var impressoras = (await _dono.ObterAsync("/cozinha/impressoras", cancelamento)).GetProperty("impressoras").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
        return (pracas, pracas.ToDictionary(p => p, p => casa.Catalogo.Produtos.Where(x => daCategoria[x.CategoriaIndice] == p).Select(x => x.Id).ToList()), impressoras);
    }

    private async Task ConfigurarAsync(string chave, string valor, CancellationToken cancelamento) =>
        _ = await _dono.EnviarAsync(HttpMethod.Put, $"/configuracoes/{chave}", new { camada = "organizacao", valor, motivo = "carga" }, cancelamento);

    /// <summary>The waiters: one round of one to three items at a steady pace, whatever the previous one took, so a slow server meets a growing pile and not a slower customer.</summary>
    private async Task LancarTudoAsync(Dictionary<Guid, List<Guid>> produtos, CancellationToken cancelamento)
    {
        var garcons = casa.UsuariosDosGarcons.Select(u => new Garcom(new ClienteDaApi(http, new { organizacaoDoLogin = casa.Catalogo.OrganizacaoId, usuario = u, senha }))).ToList();
        try
        {
            var pracas = produtos.Keys.ToList();
            var porItem = TimeSpan.FromMinutes(ritmo.Minutos) / ritmo.Itens;
            var relogio = Stopwatch.StartNew();
            var emVoo = new List<Task>();
            for (var (lancados, n) = (0, 0); lancados < ritmo.Itens; n++)
            {
                var itens = Enumerable.Range(0, Math.Min(1 + (n % 3), ritmo.Itens - lancados)).Select(_ => Sortear(produtos, pracas)).ToList();
                var espera = (porItem * lancados) - relogio.Elapsed;
                if (espera > TimeSpan.Zero)
                {
                    await Task.Delay(espera, cancelamento);
                }

                emVoo.Add(LancarAsync(garcons[n % garcons.Count], itens, cancelamento));
                lancados += itens.Count;
            }

            await Task.WhenAll(emVoo);
        }
        finally
        {
            garcons.ForEach(g => g.Dispose());
        }
    }

    private Guid Sortear(Dictionary<Guid, List<Guid>> produtos, List<Guid> pracas)
    {
        var sorte = RandomNumberGenerator.GetInt32(1000) / 1000.0;
        var praca = sorte < ritmo.ParteDoBar ? pracas[1] : sorte < ritmo.ParteDoBar + ((1 - ritmo.ParteDoBar) * 0.75) ? pracas[0] : pracas[2];
        return produtos[praca][RandomNumberGenerator.GetInt32(produtos[praca].Count)];
    }

    private async Task LancarAsync(Garcom garcom, List<Guid> produtos, CancellationToken cancelamento)
    {
        await garcom.Vez.WaitAsync(cancelamento);
        try
        {
            if (garcom.Comanda == Guid.Empty || garcom.Rodadas >= RodadasPorComanda)
            {
                var aberta = await garcom.Cliente.EnviarAsync(HttpMethod.Post, "/comandas", new { identificacao = $"Carga {Guid.NewGuid().ToString("N")[..8]}", pessoas = 2 }, cancelamento);
                (garcom.Comanda, garcom.Versao, garcom.Rodadas) = (aberta.GetProperty("id").GetGuid(), aberta.GetProperty("versao").GetInt32(), 0);
            }

            var corpo = new { rodadaId = Guid.CreateVersion7(), versao = garcom.Versao, itens = produtos.Select(p => new { produtoId = p, quantidade = 1 }) };
            var antes = Stopwatch.GetTimestamp();
            var rodada = await garcom.Cliente.EnviarAsync(HttpMethod.Post, $"/comandas/{garcom.Comanda}/rodadas", corpo, cancelamento);
            _lancamentos.Add(Stopwatch.GetElapsedTime(antes).TotalMilliseconds);
            garcom.Versao = rodada.GetProperty("comandaVersao").GetInt32();
            garcom.Rodadas++;
            foreach (var item in rodada.GetProperty("itens").EnumerateArray())
            {
                _enviado[item.GetProperty("id").GetGuid()] = antes;
            }
        }
        catch (HttpRequestException erro)
        {
            Anotar("lancar", erro);
            garcom.Comanda = Guid.Empty;
        }
        finally
        {
            _ = garcom.Vez.Release();
        }
    }

    /// <summary>The screen of one station: follows its stream, reads the queue whenever it says something changed (as the app does) and moves each order along, so the queue has the size of a real one.</summary>
    private async Task AcompanharPracaAsync(Guid praca, CancellationToken cancelamento)
    {
        await foreach (var (_, _) in _dono.OuvirAsync($"/cozinha/fluxo?pracaId={praca}", cancelamento))
        {
            // The stream only says that something changed; the time on the screen counts the reading of the queue too.
            var pedidos = (await _dono.ObterAsync($"/cozinha/fila?pracaId={praca}", cancelamento)).GetProperty("pedidos").EnumerateArray();
            foreach (var pedido in pedidos)
            {
                // An order left halfway by a previous run is on the screen too: it is not from this service.
                var itens = pedido.GetProperty("itens").EnumerateArray().ToList();
                var novos = itens.ConvertAll(i => _naTela.TryAdd(i.GetProperty("id").GetGuid(), Stopwatch.GetTimestamp()));
                if (novos.Contains(true) && itens.TrueForAll(i => i.GetProperty("etapa").GetString() == "novo"))
                {
                    _preparos.Add(PrepararPedidoAsync(pedido.GetProperty("id").GetGuid(), cancelamento));
                }
            }
        }
    }

    private async Task PrepararPedidoAsync(Guid pedido, CancellationToken cancelamento)
    {
        try
        {
            foreach (var (acao, de, segundos) in new[] { ("comecar", "novo", 5), ("pronto", "em-preparo", 25), ("entregue", "pronto", 10) })
            {
                await Task.Delay(TimeSpan.FromSeconds(segundos), cancelamento);
                var resposta = await _dono.TentarAsync(HttpMethod.Post, $"/cozinha/pedidos/{pedido}/{acao}", new { acaoId = Guid.CreateVersion7(), de }, cancelamento);
                if (resposta != 200)
                {
                    _ = _erros.AddOrUpdate($"{acao}:{resposta}", 1, (_, n) => n + 1);
                }
            }
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            // The service ended with this order still on the stove.
        }
        catch (HttpRequestException erro)
        {
            Anotar("preparar", erro);
        }
    }

    /// <summary>
    /// Forced redelivery: every few seconds, events the kitchen already took go back to the outbox WITHOUT the receipt of the kitchen's consumers, so the consumer itself runs again. Only the owner of the
    /// database can do it, which is why it happens here and not through the API.
    /// </summary>
    private async Task ReentregarAsync(CancellationToken cancelamento)
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancelamento);
            await using var tx = await banco.Dono.OpenConnectionAsync(cancelamento);
            await using var comando = new NpgsqlCommand(
                """
                WITH sorteados AS (
                  SELECT id FROM outbox_eventos WHERE organizacao_id = @o AND processado_em > now() - interval '2 minutes' AND tipo = 'comanda.rodada-enviada' ORDER BY random() LIMIT 10),
                recibos AS (DELETE FROM outbox_consumos c USING sorteados s WHERE c.organizacao_id = @o AND c.evento_id = s.id AND c.consumidor LIKE 'cozinha%'),
                pendente AS (INSERT INTO outbox_organizacoes_pendentes (organizacao_id, desde) VALUES (@o, now()) ON CONFLICT DO NOTHING)
                UPDATE outbox_eventos e SET processado_em = NULL FROM sorteados s WHERE e.id = s.id
                """,
                tx);
            _ = comando.Parameters.AddWithValue("o", casa.Catalogo.OrganizacaoId);
            _ = Interlocked.Add(ref _reentregues, await comando.ExecuteNonQueryAsync(cancelamento));
        }
    }

    /// <summary>
    /// A browser left open for one printer, whose connection falls every few seconds, at times with a paper in its hands. Two of them listen to the same printer. As the app does, it remembers what it
    /// already printed: a paper given to it again is only confirmed.
    /// </summary>
    private async Task ManterEstacaoAsync(Guid impressora, CancellationToken cancelamento)
    {
        var estacao = Guid.CreateVersion7();
        await RepetirAsync(
            async ct =>
            {
                using var conexao = CancellationTokenSource.CreateLinkedTokenSource(ct);
                conexao.CancelAfter(TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(2000, 7000)));
                try
                {
                    await foreach (var (evento, dados) in _dono.OuvirAsync($"/cozinha/estacao/fluxo?impressoraId={impressora}&estacaoId={estacao}", conexao.Token))
                    {
                        foreach (var trabalho in evento == "resync" ? [.. dados.GetProperty("trabalhos").EnumerateArray()] : evento == "trabalho" ? new[] { dados } : [])
                        {
                            await ImprimirAsync(trabalho.GetProperty("id").GetGuid(), trabalho.GetProperty("tentativa").GetInt32(), estacao, conexao, ct);
                        }
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    _ = Interlocked.Increment(ref _reconexoes);
                }
            },
            cancelamento);
    }

    private async Task ImprimirAsync(Guid trabalho, int tentativa, Guid estacao, CancellationTokenSource conexao, CancellationToken cancelamento)
    {
        var retirado = await _dono.TentarAsync(HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho}/retirar", new { estacaoId = estacao }, cancelamento);
        if (retirado != 200)
        {
            return;
        }

        if (_papeis.TryAdd(trabalho, estacao))
        {
            if (RandomNumberGenerator.GetInt32(10) == 0)
            {
                await conexao.CancelAsync();
                conexao.Token.ThrowIfCancellationRequested();
            }
        }
        else if (_papeis[trabalho] != estacao)
        {
            _ = Interlocked.Increment(ref _papeisRepetidos);
        }

        var confirmado = await _dono.TentarAsync(HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho}/confirmar", new { estacaoId = estacao, tentativa }, cancelamento);
        if (confirmado != 204)
        {
            _ = _erros.AddOrUpdate($"confirmar:{confirmado}", 1, (_, n) => n + 1);
        }
    }

    private async Task EsperarZerarAsync(string contagem, CancellationToken cancelamento)
    {
        for (var i = 0; i < 60; i++)
        {
            await using var tx = await banco.ComecarAsync(casa.Catalogo.OrganizacaoId, casa.Catalogo.UnidadeId);
            if (await Sql.EscalarAsync(tx, contagem) == 0)
            {
                return;
            }

            await Task.Delay(1000, cancelamento);
        }
    }

    /// <summary>Runs until the service ends, starting again whenever the connection falls: the stream itself ends every few minutes.</summary>
    private async Task RepetirAsync(Func<CancellationToken, Task> trabalho, CancellationToken cancelamento)
    {
        while (!cancelamento.IsCancellationRequested)
        {
            try
            {
                await trabalho(cancelamento);
            }
            catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
            {
                return;
            }
            catch (Exception erro) when (erro is HttpRequestException or IOException or NpgsqlException)
            {
                Anotar("conexao", erro);
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    private void Anotar(string onde, Exception erro) => _ = _erros.AddOrUpdate($"{onde}: {erro.Message[..Math.Min(erro.Message.Length, 160)]}", 1, (_, n) => n + 1);

    private async Task<ResultadoDoServico> ConferirAsync(DateTimeOffset inicio)
    {
        var naTela = _enviado.Where(e => _naTela.ContainsKey(e.Key)).Select(e => Stopwatch.GetElapsedTime(e.Value, _naTela[e.Key]).TotalMilliseconds).ToList();
        await using var tx = await banco.ComecarAsync(casa.Catalogo.OrganizacaoId, casa.Catalogo.UnidadeId);
        var enviados = _enviado.Keys.ToArray();
        var semPreparo = await Sql.EscalarAsync(tx, "SELECT count(*) FROM unnest(@i) AS x(id) WHERE NOT EXISTS (SELECT 1 FROM itens_de_preparo p WHERE p.item_id = x.id AND p.pedido_id IS NOT NULL)", ("i", enviados));
        var semRodada = await Sql.EscalarAsync(tx, "SELECT count(*) FROM itens_de_preparo WHERE enviado_em >= @d AND NOT item_id = ANY(@i)", ("d", inicio), ("i", enviados));
        var pedidos = await Sql.EscalarAsync(tx, "SELECT count(*) FROM pedidos_de_preparo WHERE enviado_em >= @d", ("d", inicio));
        var esperados = await Sql.EscalarAsync(tx, "SELECT count(DISTINCT (i.rodada_id, p.praca_id)) FROM itens_comanda i JOIN itens_de_preparo t ON t.item_id = i.id JOIN pedidos_de_preparo p ON p.id = t.pedido_id WHERE i.id = ANY(@i)", ("i", enviados));
        var mortos = await Sql.EscalarAsync(tx, "SELECT count(*) FROM outbox_eventos WHERE falhou_em IS NOT NULL");
        var papeis = await Sql.EscalarAsync(tx, "SELECT count(*) FROM trabalhos_de_impressao t JOIN pedidos_de_preparo p ON p.id = t.pedido_id WHERE p.enviado_em >= @d AND t.tipo = 'pedido'", ("d", inicio));
        var confirmados = await Sql.EscalarAsync(tx, "SELECT count(DISTINCT t.pedido_id) FROM trabalhos_de_impressao t JOIN pedidos_de_preparo p ON p.id = t.pedido_id WHERE p.enviado_em >= @d AND t.estado = 'confirmado' AND t.tentativa = 1", ("d", inicio));
        return new ResultadoDoServico(
            ritmo,
            [
                Medida.De("rodada ate o pedido na tela da praca", naTela, MetaNaTelaMs),
                Medida.De("lancamento do garcom", [.. _lancamentos], MetaDoLancamentoMs),
            ],
            [
                new("itens lancados", ritmo.Itens, enviados.Length),
                new("itens que nao chegaram a tela", 0, enviados.Length - naTela.Count),
                new("itens sem pedido de preparo", 0, semPreparo),
                new("itens de preparo sem rodada (duplicados)", 0, semRodada),
                new("pedidos por rodada e praca", esperados, pedidos),
                new("trabalhos de impressao (um por pedido)", esperados, papeis),
                new("pedidos com papel confirmado", esperados, confirmados),
                new("papeis que sairam em duas estacoes", 0, _papeisRepetidos),
                new("eventos que falharam de vez", 0, mortos),
            ],
            _reentregues,
            _reconexoes,
            new SortedDictionary<string, int>(_erros, StringComparer.Ordinal));
    }

    private sealed class Garcom(ClienteDaApi cliente) : IDisposable
    {
        public ClienteDaApi Cliente => cliente;

        /// <summary>One round at a time per waiter: the version of the comanda comes from the previous one.</summary>
        public SemaphoreSlim Vez { get; } = new(1, 1);

        public Guid Comanda { get; set; }

        public int Versao { get; set; }

        public int Rodadas { get; set; }

        public void Dispose()
        {
            cliente.Dispose();
            Vez.Dispose();
        }
    }
}

internal sealed record Medida(string Nome, int Amostras, double P50, double P95, double P99, double Maximo, double Meta)
{
    public bool Ok => Amostras > 0 && P95 < Meta;

    public static Medida De(string nome, List<double> amostras, double meta)
    {
        amostras.Sort();
        double Percentil(double p) => amostras.Count == 0 ? 0 : amostras[(int)Math.Ceiling(p * amostras.Count) - 1];
        return new Medida(nome, amostras.Count, Percentil(0.5), Percentil(0.95), Percentil(0.99), Percentil(1), meta);
    }
}

internal sealed record Contagem(string Nome, long Esperado, long Obtido)
{
    public bool Ok => Esperado == Obtido;
}

internal sealed record ResultadoDoServico(RitmoDoServico Ritmo, IReadOnlyList<Medida> Medidas, IReadOnlyList<Contagem> Contagens, int EventosReentregues, int ReconexoesDaEstacao, SortedDictionary<string, int> Erros)
{
    public bool Ok => Medidas.All(m => m.Ok) && Contagens.All(c => c.Ok);

    public string EmMarkdown()
    {
        var texto = new StringBuilder();
        var pt = CultureInfo.InvariantCulture;
        _ = texto.AppendLine(pt, $"# Servico da cozinha: {Ritmo.Itens} itens ({Ritmo.Horas} h a {Ritmo.ItensPorHora} por hora, {Ritmo.ParteDoBar:P0} bar) em {Ritmo.Minutos} min").AppendLine();
        _ = texto.AppendLine("| medida | amostras | p50 ms | p95 ms | p99 ms | maximo ms | meta p95 ms | resultado |").AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var m in Medidas)
        {
            _ = texto.AppendLine(pt, $"| {m.Nome} | {m.Amostras} | {m.P50:F0} | {m.P95:F0} | {m.P99:F0} | {m.Maximo:F0} | {m.Meta:F0} | {(m.Ok ? "passou" : "NAO ATINGIU")} |");
        }

        _ = texto.AppendLine().AppendLine("| conferencia | esperado | obtido | resultado |").AppendLine("|---|---|---|---|");
        foreach (var c in Contagens)
        {
            _ = texto.AppendLine(pt, $"| {c.Nome} | {c.Esperado} | {c.Obtido} | {(c.Ok ? "passou" : "FALHOU")} |");
        }

        _ = texto.AppendLine().AppendLine(pt, $"Eventos reentregues a forca: {EventosReentregues}. Reconexoes das estacoes de impressao: {ReconexoesDaEstacao}.");
        foreach (var (erro, vezes) in Erros)
        {
            _ = texto.AppendLine(pt, $"- {vezes}x {erro}");
        }

        return texto.ToString();
    }
}
