using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Migrator;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

public sealed record CasaDeCarga(int Garcons, int Caixas, int Comandas);

/// <summary>Two organizations working at once. <c>Pausa</c> is the mean pause between two actions of a person (zero saturates the server). <c>PoolDaApi</c> caps the connection pool of the API; null keeps the API's own cap, as deployed.</summary>
public sealed record PerfilDeCarga(CasaDeCarga Principal, CasaDeCarga Vizinha, int Rodadas, TimeSpan Pausa, int? PoolDaApi = null);

public sealed record ResultadoDaCarga(
    int ComandasFechadas,
    IReadOnlyList<string> Falhas,
    int Escritas,
    int EscritasNaoOuvidas,
    int ComandasDeOutraOrganizacao,
    int TurnosFechadosSemDiferenca,
    int ErrosNoLogDaApi,
    string Relatorio);

/// <summary>
/// The load generator. Each house has waiters (open, launch rounds, read the items), cashiers (read the bill, receive cash, close the comanda, look at the shift) and one manager on the central de comandas.
/// Every person also keeps the list screen live as the front does: one SSE stream per screen, and a reload of the screen's list when the stream says a comanda is ahead of it (reloads coalesce while one is in flight).
/// At the end every cashier closes the shift at the same instant. Latencies are measured at the client, from sending the request to reading the whole body; the warm-up cycle is not recorded.
/// </summary>
public sealed class CargaSimulada(string ownerConnection)
{
    private const string Chave = "chave-de-teste-nao-usar-em-producao-0123456789";
    private const string SenhaDoApp = "app-secret-for-test";
    private const long Fundo = 10_000;
    private const string NomeDaApi = "api-sob-carga";

    private const string Abrir = "abrir comanda";
    private const string Lancar = "lançar rodada (item)";
    private const string Itens = "ler itens da comanda";
    private const string Conta = "ler a conta";
    private const string Pagar = "registrar pagamento";
    private const string Fechar = "fechar comanda";
    private const string Turno = "ler turno atual (caixa)";
    private const string Lista = "lista de comandas (recarga ao vivo)";
    private const string Central = "central de comandas (recarga ao vivo)";
    private const string FecharTurno = "fechar turno (todos ao mesmo tempo)";
    private const string Ouvida = "mudança ouvida na central (envio até o evento)";
    private const string NaTela = "mudança na central (envio até a central recarregada)";

    /// <summary>Operation and its p95 target in ms (RNF2, proposed; the two central rows are acceptance criterion 6). Null: no target is written anywhere.</summary>
    private static readonly (string Operacao, int? MetaP95)[] Operacoes =
    [
        (Abrir, 500), (Lancar, 300), (Itens, null), (Conta, null), (Pagar, 500), (Fechar, null), (Turno, 1500), (Lista, 1500), (Central, 1500), (FecharTurno, null), (Ouvida, 3000), (NaTela, 3000),
    ];

    private readonly ConcurrentDictionary<string, ConcurrentQueue<double>> _amostras = new();
    private readonly ConcurrentQueue<string> _falhas = new();
    private HttpClient _http = null!;
    private volatile bool _gravando;
    private int _requisicoes;

    public async Task<ResultadoDaCarga> ExecutarAsync(PerfilDeCarga perfil)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        var app = new NpgsqlConnectionStringBuilder(ownerConnection) { Username = "flow4tech_app", Password = SenhaDoApp }.ConnectionString;
        await MigrarAsync(app);
        var principal = new Casa("Casa A", perfil.Principal);
        var vizinha = new Casa("Casa B", perfil.Vizinha);
        Casa[] casas = [principal, vizinha];
        await SemearAsync(app, casas);

        // Seeding ran in this process: its idle connections would take slots of max_connections away from the API.
        NpgsqlConnection.ClearAllPools();
        var daApi = new NpgsqlConnectionStringBuilder(app) { ApplicationName = NomeDaApi };
        if (perfil.PoolDaApi is { } pool)
        {
            daApi.MaxPoolSize = pool;
        }

        using var api = await ApiEmProcesso.IniciarAsync(daApi.ConnectionString);
        using var http = new HttpClient { BaseAddress = api.Endereco, Timeout = TimeSpan.FromSeconds(30) };
        _http = http;

        foreach (var caixa in casas.SelectMany(c => c.Caixas))
        {
            await PedirAsync("abrir turno", HttpMethod.Post, "/caixa/turnos", caixa.Token, new { fundoCentavos = Fundo }, HttpStatusCode.Created);
        }

        // Warm-up (JIT, connection pool): one full comanda per waiter, not recorded.
        await Task.WhenAll(casas.Select(c => TrabalharAsync(c, c.Garcons.Count, perfil with { Pausa = TimeSpan.Zero })));

        using var fim = new CancellationTokenSource();
        var telas = casas.SelectMany(c => c.Telas()).ToList();
        var ligadas = telas.Select(t => ManterTelaAsync(t, fim.Token)).ToList();
        await Task.WhenAll(telas.Select(t => t.Pronta.Task)).WaitAsync(TimeSpan.FromSeconds(60));

        var alheias = await ConexoesAlheiasAsync();
        using var fimDaCarga = new CancellationTokenSource();
        var memoria = PicoDeMemoriaAsync(api.Processo, fimDaCarga.Token);
        var cpuAntes = api.Processo.TotalProcessorTime;
        _gravando = true;
        var iniciadaEm = DateTimeOffset.UtcNow;
        var inicio = Stopwatch.GetTimestamp();
        await Task.WhenAll(casas.Select(c => TrabalharAsync(c, c.Perfil.Comandas, perfil)));
        var duracao = Stopwatch.GetElapsedTime(inicio);
        var requisicoes = _requisicoes;

        // Drain: wait (at most 30 s) until the manager heard every change and reloaded the central after it.
        var limite = Stopwatch.GetTimestamp();
        while (casas.Any(c => c.Escritas.Any(e => c.Gerente.NaCentral(e) is null)) && Stopwatch.GetElapsedTime(limite) < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(100);
        }

        foreach (var casa in casas)
        {
            foreach (var escrita in casa.Escritas)
            {
                if (casa.Gerente.Ouvida(escrita) is { } ouvida)
                {
                    Amostrar(Ouvida, Stopwatch.GetElapsedTime(escrita.Enviada, ouvida));
                }

                if (casa.Gerente.NaCentral(escrita) is { } naTela)
                {
                    Amostrar(NaTela, Stopwatch.GetElapsedTime(escrita.Enviada, naTela));
                }
            }
        }

        // Simultaneous shift close, with every screen still connected.
        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fechamentos = casas.SelectMany(c => c.Caixas).Select(c => FecharTurnoAsync(c, largada.Task)).ToList();
        largada.SetResult();
        var semDiferenca = (await Task.WhenAll(fechamentos)).Count(ok => ok);

        var cpu = api.Processo.TotalProcessorTime - cpuAntes;
        await fimDaCarga.CancelAsync();
        var pico = await memoria;
        await fim.CancelAsync();
        await Task.WhenAll(ligadas);

        var abertasPorCasa = casas.ToDictionary(c => c, c => c.Abertas.Keys.ToHashSet());
        var deOutra = casas.Sum(c => c.Telas().Sum(t => t.Vistas.Keys.Count(id => casas.Any(outra => outra != c && abertasPorCasa[outra].Contains(id)))));
        var escritas = casas.Sum(c => c.Escritas.Count);
        var naoOuvidas = casas.Sum(c => c.Escritas.Count(e => c.Gerente.Ouvida(e) is null));
        var fechadas = casas.Sum(c => c.Fechadas);
        var banco = await LerBancoAsync();

        var texto = new StringBuilder();
        void Linha(FormattableString linha) => texto.AppendLine(FormattableString.Invariant(linha));
        Linha($"Início (UTC): {iniciadaEm:yyyy-MM-dd HH:mm:ss}");
        Linha($"Perfil: casa A {perfil.Principal.Garcons} garçons, {perfil.Principal.Caixas} caixas, {perfil.Principal.Comandas} comandas; casa B {perfil.Vizinha.Garcons} garçons, {perfil.Vizinha.Caixas} caixas, {perfil.Vizinha.Comandas} comandas; {perfil.Rodadas} rodadas por comanda; pausa média {perfil.Pausa.TotalMilliseconds:F0} ms; {telas.Count} telas ao vivo.");
        Linha($"Ambiente: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), {Environment.ProcessorCount} CPUs; .NET {Environment.Version}, build {Compilacao}; {banco.Versao}, max_connections {banco.MaxConexoes}; pool da API: {perfil.PoolDaApi?.ToString(CultureInfo.InvariantCulture) ?? "teto padrão da aplicação"}; conexões que não são da API no início da carga: {alheias}.");
        Linha($"Carga: {duracao.TotalSeconds:F1} s, {requisicoes} requisições respondidas com sucesso, {requisicoes / duracao.TotalSeconds:F1} req/s; comandas fechadas (com aquecimento) {fechadas}.");
        Linha($"");
        Linha($"| Operação | n | p50 ms | p95 ms | p99 ms | máx ms | meta p95 ms |");
        Linha($"|---|---|---|---|---|---|---|");
        foreach (var (operacao, meta) in Operacoes)
        {
            var resumo = _amostras.TryGetValue(operacao, out var ms) ? ResumoDeLatencias.De(ms) : null;
            if (resumo is null)
            {
                Linha($"| {operacao} | 0 | não medido | | | | |");
                continue;
            }

            var veredito = meta is { } m ? FormattableString.Invariant($"{m} ({(resumo.P95 < m ? "dentro" : "FORA")})") : "sem meta";
            Linha($"| {operacao} | {resumo.Amostras} | {resumo.P50:F1} | {resumo.P95:F1} | {resumo.P99:F1} | {resumo.Max:F1} | {veredito} |");
        }

        var acimaDeTres = _amostras.TryGetValue(NaTela, out var telaMs) ? telaMs.Count(v => v > 3000) : 0;
        Linha($"");
        Linha($"Mudanças gravadas {escritas}; não ouvidas pela central da própria casa {naoOuvidas}; na central em mais de 3 s: {acimaDeTres}; comandas de outra organização vistas por alguma tela: {deOutra}.");
        Linha($"Turnos: {fechamentos.Count} fechados juntos, {semDiferenca} sem diferença (contado = fundo + recebido em dinheiro).");
        Linha($"Outbox: {banco.Eventos} eventos gravados, {banco.Pendentes} pendentes ao fim.");
        Linha($"API: {cpu.TotalSeconds:F1} s de CPU no período de carga e fechamento, pico de memória residente amostrado {pico / 1048576.0:F0} MB, {api.Erros} linhas de erro no log.");
        Linha($"Falhas: {_falhas.Count}.");
        foreach (var grupo in _falhas.GroupBy(f => f).OrderByDescending(g => g.Count()).Take(15))
        {
            Linha($"- {grupo.Count()}x {grupo.Key}");
        }

        foreach (var erro in api.PrimeirosErros)
        {
            Linha($"- log: {erro}");
        }

        return new ResultadoDaCarga(
            fechadas - casas.Sum(c => c.Garcons.Count),
            [.. _falhas],
            escritas,
            naoOuvidas,
            deOutra,
            semDiferenca,
            api.Erros,
            texto.ToString());
    }

#if DEBUG
    private const string Compilacao = "Debug";
#else
    private const string Compilacao = "Release";
#endif

    // ---- the people ----

    private async Task TrabalharAsync(Casa casa, int comandas, PerfilDeCarga perfil)
    {
        var entregues = Channel.CreateUnbounded<ParaReceber>();
        var restantes = comandas;
        var caixas = casa.Caixas.Select((c, i) => AtenderNoCaixaAsync(casa, c, entregues.Reader, new Pausas(perfil.Pausa, 1000 + i))).ToList();
        await Task.WhenAll(casa.Garcons.Select(async (garcom, i) =>
        {
            var pausas = new Pausas(perfil.Pausa, i);
            while (Interlocked.Decrement(ref restantes) >= 0)
            {
                await AtenderMesaAsync(casa, garcom, perfil.Rodadas, pausas, entregues.Writer);
            }
        }));
        entregues.Writer.Complete();
        await Task.WhenAll(caixas);
    }

    private async Task AtenderMesaAsync(Casa casa, Pessoa garcom, int rodadas, Pausas pausas, ChannelWriter<ParaReceber> caixa)
    {
        await pausas.EsperarAsync();
        var enviada = Stopwatch.GetTimestamp();
        if (await PedirAsync(Abrir, HttpMethod.Post, "/comandas", garcom.Token, new { }, HttpStatusCode.Created) is not { } aberta)
        {
            return;
        }

        var id = aberta.GetProperty("id").GetGuid();
        var versao = aberta.GetProperty("versao").GetInt32();
        casa.Abertas[id] = true;
        Gravar(casa, id, versao, enviada);

        var consumo = 0L;
        for (var rodada = 0; rodada < rodadas; rodada++)
        {
            await pausas.EsperarAsync();
            var itens = Enumerable.Range(0, 1 + pausas.Sortear(3)).Select(_ => (Produto: casa.Produtos[pausas.Sortear(casa.Produtos.Count)], Quantidade: 1 + pausas.Sortear(3))).ToList();
            enviada = Stopwatch.GetTimestamp();
            var corpo = new { rodadaId = EntityId.New().Value, versao, itens = itens.Select(i => new { produtoId = i.Produto.Id, quantidade = i.Quantidade }) };
            if (await PedirAsync(Lancar, HttpMethod.Post, $"/comandas/{id}/rodadas", garcom.Token, corpo, HttpStatusCode.Created) is not { } lancada)
            {
                return;
            }

            versao = lancada.GetProperty("comandaVersao").GetInt32();
            consumo += itens.Sum(i => i.Produto.PrecoCentavos * i.Quantidade);
            Gravar(casa, id, versao, enviada);
            await pausas.EsperarAsync();
            await PedirAsync(Itens, HttpMethod.Get, $"/comandas/{id}/itens", garcom.Token);
        }

        await caixa.WriteAsync(new ParaReceber(id, consumo));
    }

    private async Task AtenderNoCaixaAsync(Casa casa, Pessoa caixa, ChannelReader<ParaReceber> fila, Pausas pausas)
    {
        await foreach (var pedido in fila.ReadAllAsync())
        {
            await pausas.EsperarAsync();
            if (await PedirAsync(Conta, HttpMethod.Get, $"/comandas/{pedido.Comanda}/conta", caixa.Token) is not { } conta)
            {
                continue;
            }

            // The expected consumption comes from the prices the menu was created with, not from the server's own sum.
            if (conta.GetProperty("consumoCentavos").GetInt64() is var lido && lido != pedido.ConsumoCentavos)
            {
                _falhas.Enqueue(FormattableString.Invariant($"conta com consumo {lido}, esperado {pedido.ConsumoCentavos}"));
            }

            await pausas.EsperarAsync();
            var saldo = conta.GetProperty("saldoCentavos").GetInt64();
            var enviada = Stopwatch.GetTimestamp();
            var corpo = new { pagamentoId = EntityId.New().Value, recebidoCentavos = saldo, versao = conta.GetProperty("versao").GetInt32() };
            if (await PedirAsync(Pagar, HttpMethod.Post, $"/comandas/{pedido.Comanda}/pagamentos", caixa.Token, corpo, HttpStatusCode.Created) is not { } pago)
            {
                continue;
            }

            var versao = pago.GetProperty("comandaVersao").GetInt32();
            caixa.Recebido += saldo;
            Gravar(casa, pedido.Comanda, versao, enviada);

            await pausas.EsperarAsync();
            enviada = Stopwatch.GetTimestamp();
            if (await PedirAsync(Fechar, HttpMethod.Post, $"/comandas/{pedido.Comanda}/fechar", caixa.Token, new { versao }) is not { } fechada)
            {
                continue;
            }

            Gravar(casa, pedido.Comanda, fechada.GetProperty("versao").GetInt32(), enviada);
            casa.ContarFechada();
            await PedirAsync(Turno, HttpMethod.Get, "/caixa/turnos/atual", caixa.Token);
        }
    }

    private async Task<bool> FecharTurnoAsync(Pessoa caixa, Task largada)
    {
        await largada;
        var esperado = Fundo + caixa.Recebido;
        return await PedirAsync(FecharTurno, HttpMethod.Post, "/caixa/turnos/atual/fechar", caixa.Token, new { contadoCentavos = esperado }) is { } turno
            && turno.GetProperty("esperadoCentavos").GetInt64() == esperado
            && turno.GetProperty("diferencaCentavos").GetInt64() == 0;
    }

    private void Gravar(Casa casa, Guid comanda, int versao, long enviada)
    {
        if (_gravando)
        {
            casa.Escritas.Enqueue(new Escrita(comanda, versao, enviada));
        }
    }

    private void Amostrar(string operacao, TimeSpan tempo) => _amostras.GetOrAdd(operacao, _ => new ConcurrentQueue<double>()).Enqueue(tempo.TotalMilliseconds);

    /// <summary>One request. The body of the answer when the status is the expected one; otherwise null and the failure is kept (latencies are of successful requests only).</summary>
    private async Task<JsonElement?> PedirAsync(string operacao, HttpMethod metodo, string caminho, string token, object? corpo = null, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        try
        {
            using var pedido = new HttpRequestMessage(metodo, new Uri(caminho, UriKind.Relative));
            pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (corpo is not null)
            {
                pedido.Content = JsonContent.Create(corpo);
            }

            var inicio = Stopwatch.GetTimestamp();
            using var resposta = await _http.SendAsync(pedido);
            var texto = await resposta.Content.ReadAsStringAsync();
            var tempo = Stopwatch.GetElapsedTime(inicio);
            if (resposta.StatusCode != esperado)
            {
                _falhas.Enqueue(FormattableString.Invariant($"{operacao}: {(int)resposta.StatusCode} {texto}"));
                return null;
            }

            if (_gravando)
            {
                Interlocked.Increment(ref _requisicoes);
                Amostrar(operacao, tempo);
            }

            using var documento = JsonDocument.Parse(texto);
            return documento.RootElement.Clone();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            _falhas.Enqueue($"{operacao}: {ex.GetType().Name} {ex.Message}");
            return null;
        }
    }

    // ---- the live screens ----

    /// <summary>
    /// The stream of one screen plus its reloads, as <c>useFluxoDeComandas</c> does in the front: a stream that ends or fails is opened again after a second (a failure is also recorded),
    /// and the resync of the new connection reloads the screen. Ends when <paramref name="fim"/> is cancelled.
    /// </summary>
    private async Task ManterTelaAsync(Tela tela, CancellationToken fim)
    {
        var sinal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        var recargas = RecarregarAsync(tela, sinal.Reader);
        string? ultimo = null;
        try
        {
            while (!fim.IsCancellationRequested)
            {
                try
                {
                    ultimo = await LerFluxoAsync(tela, ultimo, sinal.Writer, fim);
                }
                catch (Exception ex) when (!fim.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or IOException)
                {
                    _falhas.Enqueue($"fluxo ao vivo: {ex.GetType().Name} {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromSeconds(1), fim);
            }
        }
        catch (OperationCanceledException) when (fim.IsCancellationRequested)
        {
            // The run is over.
        }
        finally
        {
            sinal.Writer.Complete();
            await recargas;
        }
    }

    /// <summary>One connection of the stream, read until the server ends it; answers the last event id seen.</summary>
    private async Task<string?> LerFluxoAsync(Tela tela, string? ultimo, ChannelWriter<bool> sinal, CancellationToken fim)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/comandas/fluxo", UriKind.Relative));
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tela.Pessoa.Token);
        if (ultimo is not null)
        {
            pedido.Headers.Add("Last-Event-ID", ultimo);
        }

        using var resposta = await _http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, fim);
        if (resposta.StatusCode != HttpStatusCode.OK)
        {
            _falhas.Enqueue(FormattableString.Invariant($"fluxo ao vivo: {(int)resposta.StatusCode}"));
            return ultimo;
        }

        using var leitor = new StreamReader(await resposta.Content.ReadAsStreamAsync(fim));
        string? evento = null;
        while (await leitor.ReadLineAsync(fim) is { } linha)
        {
            if (linha.StartsWith("id: ", StringComparison.Ordinal))
            {
                ultimo = linha[4..];
            }
            else if (linha.StartsWith("event: ", StringComparison.Ordinal))
            {
                evento = linha[7..];
            }
            else if (linha.StartsWith("data: ", StringComparison.Ordinal))
            {
                var agora = Stopwatch.GetTimestamp();
                using var dados = JsonDocument.Parse(linha[6..]);
                var adiante = false;
                foreach (var c in dados.RootElement.GetProperty("comandas").EnumerateArray())
                {
                    adiante |= tela.Anotar(c.GetProperty("comandaId").GetGuid(), c.GetProperty("versao").GetInt32(), agora);
                }

                if (evento == "resync")
                {
                    tela.Pronta.TrySetResult();
                }

                if (adiante || evento == "resync")
                {
                    sinal.TryWrite(true);
                }
            }
        }

        return ultimo;
    }

    private async Task RecarregarAsync(Tela tela, ChannelReader<bool> sinais)
    {
        await foreach (var _ in sinais.ReadAllAsync())
        {
            var ouvidas = tela.ADesenhar();
            if (await PedirAsync(tela.Operacao, HttpMethod.Get, tela.Caminho, tela.Pessoa.Token) is not { } corpo)
            {
                continue;
            }

            var agora = Stopwatch.GetTimestamp();
            tela.Desenhadas(ouvidas, agora);
            var linhas = corpo.ValueKind == JsonValueKind.Array ? corpo : corpo.GetProperty("comandas");
            foreach (var linha in linhas.EnumerateArray())
            {
                tela.Vistas[linha.GetProperty("id").GetGuid()] = true;
            }
        }
    }

    /// <summary>The largest resident memory of the process, sampled twice a second until <paramref name="fim"/> is cancelled.</summary>
    private static async Task<long> PicoDeMemoriaAsync(Process processo, CancellationToken fim)
    {
        var pico = 0L;
        using var relogio = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            do
            {
                processo.Refresh();
                pico = Math.Max(pico, processo.HasExited ? 0 : processo.WorkingSet64);
            }
            while (await relogio.WaitForNextTickAsync(fim));
        }
        catch (OperationCanceledException)
        {
            // The run is over.
        }

        return pico;
    }

    // ---- setup ----

    private async Task MigrarAsync(string app)
    {
        var owner = new NpgsqlConnectionStringBuilder(ownerConnection);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "modules.dependencies.json")))
        {
            dir = dir.Parent;
        }

        var env = new Dictionary<string, string?>
        {
            ["MIGRATION_DATABASE_URL"] = $"postgres://{owner.Username}:{Uri.EscapeDataString(owner.Password!)}@{owner.Host}:{owner.Port}/{owner.Database}",
            ["APP_DB_PASSWORD"] = SenhaDoApp,
            ["OPERATOR_DB_PASSWORD"] = BancoMigrado.OperatorPassword,
            ["PLATFORM_DB_PASSWORD"] = BancoMigrado.PlatformPassword,
            ["ConnectionStrings__Default"] = app,
            ["MIGRATIONS_DIR"] = Path.Combine(dir?.FullName ?? throw new InvalidOperationException("backend root not found"), "migrations"),
        };
        using var saida = new StringWriter();
        if (await BancoMigrado.MigrarAsync(env, saida) != 0)
        {
            throw new InvalidOperationException(saida.ToString());
        }
    }

    /// <summary>Organizations, units and accounts with the owner credential (no route creates them); profiles, menu and sessions through the same services the server uses.</summary>
    private async Task SemearAsync(string app, IReadOnlyList<Casa> casas)
    {
        await using var dono = NpgsqlDataSource.Create(ownerConnection);
        foreach (var casa in casas)
        {
            await using var tx = await new TenantDatabase(dono).BeginAsync(casa.Contexto);
            await Executar(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, @n)", ("o", casa.Org), ("n", casa.Nome));
            await Executar(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Centro')", ("u", casa.Unidade), ("o", casa.Org));
            await Executar(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, email, dono, criada_em) VALUES (@i, @o, 'email', 'Dono', @e, true, now())", ("i", casa.Gerente.Pessoa.Id), ("o", casa.Org), ("e", $"dono@{casa.Org:N}.test"));
            foreach (var (pessoa, i) in casa.Garcons.Concat(casa.Caixas).Select((p, i) => (p, i)))
            {
                await Executar(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', @n, @n, now())", ("i", pessoa.Id), ("o", casa.Org), ("n", FormattableString.Invariant($"pessoa{i}")));
            }

            foreach (var pessoa in casa.Todos())
            {
                await Executar(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n)", ("o", casa.Org), ("u", pessoa.Id), ("n", casa.Unidade));
            }

            await tx.CommitAsync();
        }

        await using var fabrica = new FabricaDeSemeadura(app);
        var perfis = fabrica.Services.GetRequiredService<GestaoDePerfis>();
        var cardapio = fabrica.Services.GetRequiredService<GestaoDoCardapio>();
        var sessoes = fabrica.Services.GetRequiredService<Sessoes>();
        foreach (var casa in casas)
        {
            var pedido = new PedidoDoDono(casa.Gerente.Pessoa.Id, casa.Contexto);
            var garcom = await CriarPerfilAsync(perfis, pedido, "Garcom", "comanda:abrir", "comanda:ver", "comanda:lancar-item", "mesa:ver", "produto:ver");
            var caixa = await CriarPerfilAsync(perfis, pedido, "Caixa", "comanda:ver", "comanda:ver-comandas-de-outros", "comanda:receber-pagamento", "comanda:fechar", "pagamento:registrar", "caixa:ver", "caixa:abrir", "caixa:fechar");
            foreach (var (pessoas, perfil) in new[] { (casa.Garcons, garcom), (casa.Caixas, caixa) })
            {
                foreach (var pessoa in pessoas)
                {
                    Exigir(await perfis.AtribuirAsync(pedido, pessoa.Id, perfil) == ResultadoGestao.Ok, "atribuir perfil");
                }
            }

            var categoria = (await cardapio.CriarCategoriaAsync(pedido, "Bebidas")).Categoria ?? throw new InvalidOperationException("categoria");
            for (var i = 0; i < 20; i++)
            {
                var preco = 500L + (i * 175);
                var criado = await cardapio.CriarProdutoAsync(pedido, new NovoProduto(FormattableString.Invariant($"P{i}"), FormattableString.Invariant($"Produto {i}"), preco, categoria.Id, true));
                casa.Produtos.Add((criado.Produto?.Id ?? throw new InvalidOperationException("produto"), preco));
            }

            foreach (var pessoa in casa.Todos())
            {
                await using var tx = await new TenantDatabase(dono).BeginAsync(casa.Contexto);
                await using var comando = new NpgsqlCommand("SELECT versao_credencial FROM contas WHERE id = @i", tx.Connection, tx.Transaction);
                comando.Parameters.AddWithValue("i", pessoa.Id);
                var versao = (int)(await comando.ExecuteScalarAsync())!;
                pessoa.Token = (await sessoes.IniciarAsync(pessoa.Id, casa.Org, versao, false, new ClienteDaSessao("127.0.0.1", "carga"))).AccessToken;
            }
        }
    }

    private static async Task<Guid> CriarPerfilAsync(GestaoDePerfis perfis, IRequestContext pedido, string nome, params string[] permissoes)
    {
        var criado = await perfis.CriarAsync(pedido, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
        return criado.Id ?? throw new InvalidOperationException($"perfil {nome}: {criado.Resultado}");
    }

    private static async Task Executar(TenantTransaction tx, string sql, params (string Nome, object Valor)[] valores)
    {
        await using var comando = new NpgsqlCommand(sql, tx.Connection, tx.Transaction);
        foreach (var (nome, valor) in valores)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    private static void Exigir(bool condicao, string o)
    {
        if (!condicao)
        {
            throw new InvalidOperationException($"semeadura falhou: {o}");
        }
    }

    private async Task<(string Versao, string MaxConexoes, long Eventos, long Pendentes)> LerBancoAsync()
    {
        await using var dono = NpgsqlDataSource.Create(ownerConnection);
        await using var comando = dono.CreateCommand(
            "SELECT 'PostgreSQL ' || current_setting('server_version'), current_setting('max_connections'), count(*), count(*) FILTER (WHERE processado_em IS NULL AND falhou_em IS NULL) FROM outbox_eventos");
        await using var leitor = await comando.ExecuteReaderAsync();
        await leitor.ReadAsync();
        return (leitor.GetString(0), leitor.GetString(1), leitor.GetInt64(2), leitor.GetInt64(3));
    }

    /// <summary>Client connections other than the API's and the one asking, which is closed right after.</summary>
    private async Task<long> ConexoesAlheiasAsync()
    {
        await using var dono = NpgsqlDataSource.Create(ownerConnection);
        await using var comando = dono.CreateCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE backend_type = 'client backend' AND pid <> pg_backend_pid() AND application_name <> @api");
        comando.Parameters.AddWithValue("api", NomeDaApi);
        return (long)(await comando.ExecuteScalarAsync())!;
    }

    // ---- types ----

    private sealed record ParaReceber(Guid Comanda, long ConsumoCentavos);

    /// <summary>A change the server accepted: the comanda, the version it produced and when the request was sent.</summary>
    private sealed record Escrita(Guid Comanda, int Versao, long Enviada);

    private sealed class Pessoa
    {
        public Guid Id { get; } = EntityId.New().Value;

        public string Token { get; set; } = "";

        /// <summary>Cash applied by this cashier; only this cashier's own loop writes it.</summary>
        public long Recebido { get; set; }
    }

    private sealed class Casa(string nome, CasaDeCarga perfil)
    {
        private int _fechadas;
        private List<Tela>? _telas;

        public string Nome => nome;

        public CasaDeCarga Perfil => perfil;

        public Guid Org { get; } = EntityId.New().Value;

        public Guid Unidade { get; } = EntityId.New().Value;

        public OrganizationContext Contexto => new(Org, Unidade);

        public List<Pessoa> Garcons { get; } = [.. Enumerable.Range(0, perfil.Garcons).Select(_ => new Pessoa())];

        public List<Pessoa> Caixas { get; } = [.. Enumerable.Range(0, perfil.Caixas).Select(_ => new Pessoa())];

        /// <summary>The owner, on the central de comandas.</summary>
        public Tela Gerente { get; } = new(new Pessoa(), Central, "/comandas/central");

        public List<(Guid Id, long PrecoCentavos)> Produtos { get; } = [];

        public ConcurrentDictionary<Guid, bool> Abertas { get; } = new();

        public ConcurrentQueue<Escrita> Escritas { get; } = new();

        public int Fechadas => _fechadas;

        public void ContarFechada() => Interlocked.Increment(ref _fechadas);

        public IEnumerable<Pessoa> Todos() => [Gerente.Pessoa, .. Garcons, .. Caixas];

        public List<Tela> Telas() => _telas ??= [Gerente, .. Garcons.Concat(Caixas).Select(p => new Tela(p, Lista, "/comandas"))];
    }

    private sealed class Anuncio(int versao, long ouvida)
    {
        public int Versao => versao;

        public long Ouvida => ouvida;

        public long? Desenhada { get; set; }
    }

    /// <summary>One connected screen: what its stream announced, when it redrew, and every comanda id it was ever shown.</summary>
    private sealed class Tela(Pessoa pessoa, string operacao, string caminho)
    {
        private readonly Lock _trava = new();
        private readonly Dictionary<Guid, List<Anuncio>> _anuncios = [];

        /// <summary>Announced and not yet covered by a finished reload, oldest first.</summary>
        private readonly List<Anuncio> _pendentes = [];

        public Pessoa Pessoa => pessoa;

        public string Operacao => operacao;

        public string Caminho => caminho;

        public TaskCompletionSource Pronta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentDictionary<Guid, bool> Vistas { get; } = new();

        /// <summary>Records an announced version; true when it is ahead of everything announced before.</summary>
        public bool Anotar(Guid comanda, int versao, long quando)
        {
            Vistas[comanda] = true;
            lock (_trava)
            {
                if (!_anuncios.TryGetValue(comanda, out var lista))
                {
                    _anuncios[comanda] = lista = [];
                }

                var adiante = lista.Count == 0 || versao > lista.Max(a => a.Versao);
                var anuncio = new Anuncio(versao, quando);
                lista.Add(anuncio);
                _pendentes.Add(anuncio);
                return adiante;
            }
        }

        /// <summary>How many announcements a reload that starts now will cover.</summary>
        public int ADesenhar()
        {
            lock (_trava)
            {
                return _pendentes.Count;
            }
        }

        /// <summary>A reload finished: the oldest <paramref name="cobertos"/> pending announcements are on the screen. Only the screen's one reload loop calls this.</summary>
        public void Desenhadas(int cobertos, long quando)
        {
            lock (_trava)
            {
                foreach (var anuncio in _pendentes.Take(cobertos))
                {
                    anuncio.Desenhada = quando;
                }

                _pendentes.RemoveRange(0, cobertos);
            }
        }

        /// <summary>When the stream first announced that version (or a later one) of the comanda.</summary>
        public long? Ouvida(Escrita escrita) => Primeiro(escrita, a => a.Ouvida);

        /// <summary>When the screen first finished a reload that started after such an announcement.</summary>
        public long? NaCentral(Escrita escrita) => Primeiro(escrita, a => a.Desenhada);

        private long? Primeiro(Escrita escrita, Func<Anuncio, long?> instante)
        {
            lock (_trava)
            {
                return _anuncios.TryGetValue(escrita.Comanda, out var lista) ? lista.Where(a => a.Versao >= escrita.Versao).Min(instante) : null;
            }
        }
    }

    /// <summary>Pauses between half and one and a half times the mean, and the picks of a person, from a fixed seed so a run repeats the same orders.</summary>
    private sealed class Pausas(TimeSpan media, int semente)
    {
        private readonly Sorteio _sorteio = new(semente);

        public int Sortear(int limite) => _sorteio.Next(limite);

        public Task EsperarAsync() => media == TimeSpan.Zero ? Task.CompletedTask : Task.Delay(media * (0.5 + (_sorteio.Next(1001) / 1000.0)));
    }

    private sealed class PedidoDoDono(Guid usuario, OrganizationContext organizacao) : IRequestContext
    {
        public Guid UserId => usuario;

        public Guid SessionId => Guid.NewGuid();

        public OrganizationContext Organization => organizacao;
    }

    /// <summary>An in-process host used only to reach the services while seeding; the load itself goes to the separate process.</summary>
    private sealed class FabricaDeSemeadura(string conexao) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = conexao,
                    ["Flow4Tech:Tokens:AppKey"] = Chave,
                    // A measured run may outlast the 5 minutes of a real access token; the session is still checked on every request.
                    ["Flow4Tech:Tokens:AccessMinutos"] = "120",
                }));
        }
    }

    /// <summary>The real host as Railway starts it (environment variables only, Production environment), listening on a free loopback port. Its log is drained and its error lines counted.</summary>
    private sealed class ApiEmProcesso : IDisposable
    {
        private readonly ConcurrentQueue<string> _erros = new();

        private ApiEmProcesso(Process processo, Uri endereco)
        {
            Processo = processo;
            Endereco = endereco;
        }

        public Process Processo { get; }

        public Uri Endereco { get; }

        public int Erros => _erros.Count;

        public IEnumerable<string> PrimeirosErros => _erros.Take(5).Select(e => e.Length > 400 ? e[..400] : e);

        public static async Task<ApiEmProcesso> IniciarAsync(string conexao)
        {
            int porta;
            using (var escuta = new TcpListener(IPAddress.Loopback, 0))
            {
                escuta.Start();
                porta = ((IPEndPoint)escuta.LocalEndpoint).Port;
            }

            var inicio = new ProcessStartInfo("dotnet", $"\"{Path.Combine(AppContext.BaseDirectory, "Flow4Tech.Api.dll")}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = AppContext.BaseDirectory,
            };
            foreach (var chave in inicio.Environment.Keys.Where(k => k.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("DOTNET_URLS", StringComparison.OrdinalIgnoreCase) || k is "PORT" or "DATABASE_URL" || k.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase) || k.StartsWith("Flow4Tech__", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                inicio.Environment.Remove(chave);
            }

            inicio.Environment["PORT"] = porta.ToString(CultureInfo.InvariantCulture);
            inicio.Environment["ConnectionStrings__Default"] = conexao;
            inicio.Environment["Flow4Tech__Tokens__AppKey"] = Chave;

            ApiEmProcesso? descartar = new(Process.Start(inicio)!, new Uri(FormattableString.Invariant($"http://127.0.0.1:{porta}")));
            try
            {
                await descartar.EsperarProntaAsync();
                var pronta = descartar;
                descartar = null;
                return pronta;
            }
            finally
            {
                descartar?.Dispose();
            }
        }

        private async Task EsperarProntaAsync()
        {
            void Ler(object _, DataReceivedEventArgs linha)
            {
                if (linha.Data is { } texto && (texto.Contains("\"LogLevel\":\"Error\"", StringComparison.Ordinal) || texto.Contains("\"LogLevel\":\"Critical\"", StringComparison.Ordinal)))
                {
                    _erros.Enqueue(texto);
                }
            }

            Processo.OutputDataReceived += Ler;
            Processo.ErrorDataReceived += Ler;
            Processo.BeginOutputReadLine();
            Processo.BeginErrorReadLine();

            using var http = new HttpClient { BaseAddress = Endereco };
            for (var tentativa = 0; tentativa < 120; tentativa++)
            {
                try
                {
                    using var pronta = await http.GetAsync(new Uri("/health/ready", UriKind.Relative));
                    if (pronta.IsSuccessStatusCode)
                    {
                        return;
                    }
                }
                catch (HttpRequestException)
                {
                    // Not listening yet.
                }

                await Task.Delay(250);
            }

            throw new TimeoutException("the API process did not get ready");
        }

        public void Dispose()
        {
            if (!Processo.HasExited)
            {
                Processo.Kill(entireProcessTree: true);
                Processo.WaitForExit();
            }

            Processo.Dispose();
        }
    }
}
