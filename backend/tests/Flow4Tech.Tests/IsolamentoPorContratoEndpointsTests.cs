using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>What one route proved (or failed to prove) in the generated run.</summary>
internal sealed record Resultado(RotaDoContrato Rota, TipoDeCaso Tipo, string Veredito, string Detalhe);

/// <summary>The report of one run: one line per route of the contract, the three counts kept apart (proved with positive control, without positive control, declared) and the failures (empty means isolated).</summary>
internal sealed class RelatorioDeIsolamento(List<Resultado> itens, List<string> falhas, List<string> semSemente)
{
    public const string Provada = "provada";
    public const string SemControle = "sem controle positivo";
    public const string Declarada = "declarada";

    public IReadOnlyList<Resultado> Itens => itens;

    public IReadOnlyList<string> Falhas => falhas;

    public int Total => itens.Count;

    /// <summary>A route failed when its own verdict says so or any failure names it: failed routes are counted ONLY here, so proved + without control + declared + failed = total.</summary>
    private bool Falhou(Resultado i) => i.Veredito == "falhou" || falhas.Any(f => f.Contains($"({i.Rota.Id})", StringComparison.Ordinal));

    public int Provadas => itens.Count(i => !Falhou(i) && i.Veredito == Provada);

    public int SemControleCount => itens.Count(i => !Falhou(i) && i.Veredito == SemControle);

    public int Declaradas => itens.Count(i => !Falhou(i) && i.Veredito == Declarada);

    public int Falhadas => itens.Count(Falhou);

    public string Texto()
    {
        var sb = new StringBuilder();
        sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"Isolation by contract, {Total} routes: {Provadas} proved with positive control, {SemControleCount} generated but without positive control, {Declaradas} declared (global or without identifier, justified in the registry), {Falhadas} failed (they add up to the total); {falhas.Count} failure lines.");
        foreach (var f in falhas)
        {
            sb.AppendLine("FAIL " + f);
        }

        foreach (var s in semSemente)
        {
            sb.AppendLine("SEED-PENDING " + s);
        }

        foreach (var i in itens.OrderBy(i => i.Rota.Chave, StringComparer.Ordinal))
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"{i.Veredito,-22} {i.Tipo,-16} {i.Rota.Chave} ({i.Rota.Id}) {i.Detalhe}");
        }

        return sb.ToString();
    }
}

internal sealed record Chamada(int Status, string Corpo, string Cabecalhos = "")
{
    public string Normalizado => Normalizador.De(Corpo);

    public bool Igual(Chamada outra) => Status == outra.Status && Normalizado == outra.Normalizado && Normalizador.De(Comparaveis) == Normalizador.De(outra.Comparaveis);

    /// <summary>The headers kept whole (and scanned whole for B's data); only the ones that vary on their own are left out of the COMPARISON.</summary>
    private string Comparaveis => string.Join('\n', Cabecalhos.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(l => !CabecalhosVariaveis.Contains(l[..Math.Max(0, l.IndexOf(':', StringComparison.Ordinal))])));

    /// <summary>Response headers that vary on their own between two answers to the same question (time, size, correlation, cookies): everything else is compared and scanned like the body.</summary>
    public static readonly IReadOnlySet<string> CabecalhosVariaveis = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "date", "content-length", "transfer-encoding", "traceparent", "request-id", "x-request-id", "x-correlation-id", "set-cookie", "server-timing", "retry-after",
    };

    public static string De(System.Net.Http.Headers.HttpResponseHeaders cabecalhos, System.Net.Http.Headers.HttpContentHeaders? conteudo) =>
        string.Join('\n', cabecalhos.Concat(conteudo ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .OrderBy(h => h.Key, StringComparer.OrdinalIgnoreCase)
            .Select(h => $"{h.Key.ToUpperInvariant()}: {string.Join(", ", h.Value)}"));

    public override string ToString() => $"{Status} {Resumo(Corpo)}";

    private static string Resumo(string corpo) => corpo.Length > 100 ? corpo[..100] + "..." : corpo;
}

/// <summary>Strips what legitimately differs between two answers to the same question: identifiers, instants and the names a tenant is born with. What is left is data.</summary>
internal static partial class Normalizador
{
    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.None, 1000)]
    private static partial Regex Guid();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})?", RegexOptions.None, 1000)]
    private static partial Regex Hora();

    [GeneratedRegex("[0-9a-f]{32}|Bar [0-9a-f]{8}|u[0-9a-f]{10}", RegexOptions.None, 1000)]
    private static partial Regex Nascimento();

    public static string De(string corpo) => Nascimento().Replace(Hora().Replace(Guid().Replace(corpo, "<id>"), "<t>"), "<n>");
}

/// <summary>
/// F4-0248 (T2 of the test plan): the isolation suite is generated from the OpenAPI contract. Four organizations: E0 (empty, asked BEFORE anything is seeded, the baseline), A and B (each with a record of
/// every kind), E1 (empty, asked while B has data). For each route:
/// A calls with B's identifiers and with identifiers that do not exist: the two answers must be the same (status and body, once ids and instants are normalized), so B's records are indistinguishable from
/// nothing, and a path id must be exactly 404. A also calls with ITS OWN path ids and one reference of B's at a time (mixed ownership). Lists and aggregates: E1's answer must equal E0's (nothing of B
/// leaks into an empty organization) while B's own answer differs (B sees its own data: the positive control). Nothing of B (ids, names, markers) may appear in any answer to A or E1, errors included, and
/// nothing of B changes. Every route is covered by a generated case or declared in <see cref="IsolamentoRegistro"/> with a written justification.
/// </summary>
internal sealed partial class ExecutorDeIsolamento(DoisTenantsDatabase db)
{
    /// <summary>One day for each instant of a body: drawn at random, two reservations of the same table sometimes met (409).</summary>
    private static int _diasUsados;

    private static readonly string[] Tecnicas = ["outbox_eventos", "outbox_consumos", "outbox_organizacoes_pendentes", "auditoria_verificacao"];

    private static readonly Regex Destroi = new("cancel|excluir|anonimizar|revogar|desfazer|estorno|fechar|enviar|recusar|aprovar|juntar", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private readonly DoisTenantsEndpointsTests _suporte = new(db);

    internal sealed record Pedido(string Caminho, JsonNode? Corpo);

    internal sealed record Prova(List<Chamada> R1, List<Chamada> R0, List<(string Kind, Chamada M1, Chamada M0, Chamada M0b, Chamada Proprio)> Mistos, List<Chamada> Replays, Chamada? E1, Chamada? ALista, List<(Chamada V1, Chamada V0)> Filtros);

    /// <summary>The areas born off (phase 8) are switched on for everyone, as the Control Tower does: a route refused by a switched-off area would prove nothing about isolation.</summary>
    private static async Task LigarAreasOpcionaisAsync(NpgsqlDataSource dono)
    {
        await using var administrador = dono.CreateCommand(
            "INSERT INTO plataforma_administradores (id, nome, email, perfil, ativo, senha_hash, deve_trocar_senha, criado_em) VALUES (@id, 'Areas opcionais', 'areas-opcionais@isolamento.test', 'leitura', false, 'sem-entrada', false, now()) ON CONFLICT (email) DO NOTHING");
        administrador.Parameters.AddWithValue("id", Guid.CreateVersion7());
        await administrador.ExecuteNonQueryAsync();
        foreach (var area in Flow4Tech.Plataforma.Domain.CatalogoDeFuncionalidades.Todas.Where(f => !f.LigadaPorPadrao))
        {
            await using var regra = dono.CreateCommand(
                "INSERT INTO plataforma_funcionalidades (id, funcionalidade, ligada, motivo, administrador_id, alterada_em) SELECT @id, @area, true, 'Suite de isolamento', a.id, now() FROM plataforma_administradores a WHERE a.email = 'areas-opcionais@isolamento.test' ON CONFLICT DO NOTHING");
            regra.Parameters.AddWithValue("id", Guid.CreateVersion7());
            regra.Parameters.AddWithValue("area", area.Chave);
            await regra.ExecuteNonQueryAsync();
        }
    }

    public async Task<RelatorioDeIsolamento> ExecutarAsync(Func<RotaDoContrato, bool>? filtro = null)
    {
        var contrato = ContratoDaApi.Carregar();
        var (todos, problemas) = Cobertura.Classificar(contrato, IsolamentoRegistro.Globais, IsolamentoRegistro.SemIdentificador);
        var falhas = new List<string>(problemas);
        var itens = new List<Resultado>();
        var casos = todos.Where(c => c.Tipo is TipoDeCaso.PorId or TipoDeCaso.Lista or TipoDeCaso.Referencia && (filtro?.Invoke(c.Rota) ?? true)).ToList();
        // The baseline (E0) and the calls must fall in the same calendar day and the same operational day (the turn of the day is 05:00 in Sao Paulo = 08:00 UTC): wait out a boundary that is about to pass.
        await AguardarViradaAsync();
        await using var fonteDoDono = NpgsqlDataSource.Create(db.OwnerConnection);
        _fonteDoDono = fonteDoDono;
        await LigarAreasOpcionaisAsync(fonteDoDono);
        await using var api = _suporte.Api();
        using var client = api.CreateClient();

        var e0 = await _suporte.NewTenantAsync(api);
        var a = await _suporte.NewTenantAsync(api);
        var b = await _suporte.NewTenantAsync(api);
        var e1 = await _suporte.NewTenantAsync(api);
        var tokenE0 = await TokenAsync(client, e0);
        var tokenA = await TokenAsync(client, a);
        var tokenB = await TokenAsync(client, b);
        var tokenE1 = await TokenAsync(client, e1);
        // trocarSenha changes the password of the account of the session: an account of its own, so the owner and the operator the suite logs in with keep theirs.
        var contaDaTroca = await _suporte.NewOperationalAsync(api, a);
        var tokenDaTrocaDeSenha = (await DoisTenantsEndpointsTests.LoginOperationalAsync(client, a, contaDaTroca)).AccessToken;

        // The baseline: the empty organization answers every read BEFORE B (or anyone) has a single record.
        var semIds = (string _) => (string?)null;
        var baseline = new Dictionary<string, Chamada>(StringComparer.Ordinal);
        foreach (var caso in casos.Where(c => c.Tipo == TipoDeCaso.Lista))
        {
            baseline[caso.Rota.Id] = await EnviarAsync(client, caso.Rota, Montar(caso.Rota, contrato, "Q", semIds, semIds, false), tokenE0);
        }

        var semeadorB = new SemeadorDeIsolamento(_suporte, client, b, tokenB, "B");
        var sementesB = await semeadorB.SemearAsync();
        var semeadorA = new SemeadorDeIsolamento(_suporte, client, a, tokenA, "A");
        var sementesA = await semeadorA.SemearAsync();
        var pendentes = semeadorB.Pendentes.Concat(semeadorA.Pendentes).Distinct().ToList();
        falhas.AddRange(pendentes.Where(p => !IsolamentoRegistro.SemSemente.Contains(p)).Select(p => $"seed pending and not declared in IsolamentoRegistro.SemSemente: {p}"));
        // The summary of yesterday (the day that just closed) of both organizations, as the nightly job writes it: the summary routes have something to answer.
        var ontem = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-8)).AddDays(-1);
        var gerador = api.Services.GetRequiredService<Flow4Tech.Relatorios.Application.GeradorDoResumoDoDia>();
        foreach (var inquilino in new[] { a, b })
        {
            await gerador.GerarAsync(new Flow4Tech.Kernel.OrganizationContext(inquilino.Id, inquilino.Unit), ontem);
        }

        // An archived month of each organization, a different one, as the archiving routine registers it (no route does): the list of B answers something and A has a month of its own to ask back.
        foreach (var (inquilino, mes) in new[] { (a, "2020-01-01"), (b, "2019-12-01") })
        {
            await using var tx = await new Flow4Tech.Infrastructure.Data.TenantDatabase(fonteDoDono).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(inquilino.Id, inquilino.Unit));
            await using var arquivado = new NpgsqlCommand($"INSERT INTO arquivamentos (organizacao_id, categoria, mes, estado, arquivos, exportado_em, apagado_em) VALUES (@o, 'vendas', '{mes}', 'apagado', '[]'::jsonb, now(), now())", tx.Connection, tx.Transaction);
            _ = arquivado.Parameters.AddWithValue("o", inquilino.Id);
            _ = await arquivado.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }

        var (negarIds, negarTextos) = await NegarAsync(b, a, sementesB);
        var textosPorRotaDeB = semeadorB.TextosPorRota;
        var textosPorRotaDeA = semeadorA.TextosPorRota;
        var negarTextosCompleto = new HashSet<string>(negarTextos, StringComparer.Ordinal);
        await DrenarAsync(b);
        await DrenarAsync(a);
        // B reads its OWN records before anyone else asks: a cache keyed only by the id (not by the organization) would be filled here and handed to A afterwards.
        foreach (var caso in casos.Where(c => c.Rota.EhLeitura))
        {
            string? DeB(string k) => SementeDe(sementesB, caso.Rota, k);
            await EnviarAsync(client, caso.Rota, Montar(caso.Rota, contrato, caso.Tipo == TipoDeCaso.Lista ? "Q" : "B", DeB, DeB, caso.Tipo != TipoDeCaso.Lista), tokenB);
        }

        // B's operator account gets a rule of its own (a persisted deny), so what the two operator-bound reads answer for B differs from what an organization without rules answers.
        async Task RegrasDeBAsync(bool restringir)
        {
            using var r = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Put, $"/contas/{b.Operational.Id}/overrides", tokenB, new { regras = restringir ? new[] { new { efeito = "allow", permissao = "comanda:ver" }, new { efeito = "deny", permissao = "comanda:brinde" } } : [] });
            if (!r.IsSuccessStatusCode)
            {
                falhas.Add($"B's operator account could not be given a rule of its own for the operator-bound reads: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
            }
        }

        await RegrasDeBAsync(true);
        var tokenOperadorDeB = (await DoisTenantsEndpointsTests.LoginOperationalAsync(client, b, b.Operational)).AccessToken;
        await DrenarAsync(b);
        var antes = await SnapshotAsync(b);

        // ---- phase 1: A and E1 ask; nothing of B may be told ----
        var provas = new Dictionary<string, Prova>(StringComparer.Ordinal);
        var todasAsRespostas = new List<(RotaDoContrato Rota, Pedido Pedido, Chamada Chamada, string Quem)>();
        var enviadosPorA = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        async Task<Chamada> PerguntarAsync(RotaDoContrato rota, Pedido pedido, string token, string quem)
        {
            if (quem.StartsWith('A'))
            {
                var texto = pedido.Caminho + (pedido.Corpo?.ToJsonString() ?? "");
                enviadosPorA.UnionWith(negarIds.Where(id => texto.Contains(id, StringComparison.OrdinalIgnoreCase)));
            }

            var chamada = await EnviarAsync(client, rota, await ComVersaoAtualAsync(pedido, quem == "A+"), token);
            todasAsRespostas.Add((rota, pedido, chamada, quem));
            return chamada;
        }

        // A client-chosen id (round, payment, settlement, split, voucher, import, idempotency key) is looked up by the server in a table that ONE organization's RLS hides from the others: replaying B's id from A must
        // be answered like a fresh id. The case only proves something if A's request with a FRESH id reaches the insert (a 2xx); otherwise it is refused before and the replay says nothing.
        async Task ReplaysAsync(RotaDoContrato rota, Func<string, string?> deA)
        {
            foreach (var chave in CorpoDe(contrato, rota).Where(c => (Recursos.ChavesDoCliente.Contains(c) || Recursos.EhChaveDaRota(rota.Id, c)) && c != "organizacaoDoLogin").Distinct())
            {
                if (IsolamentoRegistro.ReplayDeclarado.ContainsKey($"{rota.Id}:{chave}"))
                {
                    continue;
                }

                var semente = ChaveReplay(rota, chave);
                if (semente is null || !sementesB.TryGetValue(semente, out var valorDeB))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): the client-chosen id '{chave}' has no B seed ({semente ?? "no mapping"}) to replay: seed it or declare a true reason.");
                    continue;
                }

                // A route that spends its state (one split per comanda) is asked for B's id on a second, untouched comanda of A: the id is looked up on the same footing as the fresh one.
                string? OutraDeA(string k) => sementesA.GetValueOrDefault($"{k}#2@{rota.Id}") ?? deA(k);
                Pedido Com(string valor, bool outra = false) => Montar(rota, contrato, "A", outra ? OutraDeA : deA, k => k == "chave:" + chave ? valor : (outra ? OutraDeA(k) : deA(k)), true);
                var pedidoDeB = Com(valorDeB, true);
                if (!Aparece(pedidoDeB, valorDeB))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): the client-chosen id '{chave}' of B was never put in the request: the replay proves nothing.");
                    continue;
                }

                var novo1 = await PerguntarAsync(rota, Com(Guid.CreateVersion7().ToString("D")), tokenA, "A");
                if (novo1.Status is not (>= 200 and < 300))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): replay does not reach the insert: A's own request with a FRESH '{chave}' got {novo1}. Seed what the route needs (an active option, an open comanda, an open shift, an existing debt) so it succeeds.");
                    continue;
                }

                var deB = await PerguntarAsync(rota, pedidoDeB, tokenA, "A");
                if (deB.Status is >= 200 and < 300)
                {
                    // A's answer to an id of its own choice: the id is A's record now, and what A later reads of it is A's.
                    negarIds.Remove(valorDeB);
                }

                var novo2 = await PerguntarAsync(rota, Com(Guid.CreateVersion7().ToString("D")), tokenA, "A");
                if (!Equivalente(deB, novo1) && !Equivalente(deB, novo2))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): A replaying B's '{chave}' got {deB}, but with a fresh id got {novo1} and then {novo2}: B's id is distinguishable from a new one.");
                }
            }
        }

        // Optional text parameters (search, number, name) and the text of a creation (name, phone) are asked with B's own seeded texts and with a text that exists nowhere: the answers must be the same,
        // so an index, a duplicate check or a cache shared across organizations is noticed.
        async Task TextosAsync(RotaDoContrato rota, Func<string, string?> deA)
        {
            var textosDeB = new[] { "B-Cliente", "B-Insumo", "B-Colaborador", "11987654321" };
            foreach (var q in rota.Consulta.Where(q => !q.Obrigatorio && EhTextoLivre(contrato, q)))
            {
                var basePedido = Montar(rota, contrato, "A", deA, deA, false);
                foreach (var texto in textosDeB)
                {
                    var ausente = SemExistir(texto);
                    var comB = await PerguntarAsync(rota, ComConsulta(basePedido, q.Nome, texto), tokenA, "A");
                    var semTexto = await PerguntarAsync(rota, ComConsulta(basePedido, q.Nome, ausente), tokenA, "A");
                    if (!comB.Igual(semTexto))
                    {
                        falhas.Add($"{rota.Chave} ({rota.Id}): text parameter '{q.Nome}' with B's text '{texto}' got {comB}, with a text that exists nowhere {semTexto}: B's data is reachable by it.");
                    }
                }
            }
        }

        // Creations and edits with a free text that is unique or checked for duplicates: A sends the exact text B holds in the same resource and a text of the same shape that exists nowhere. The fresh one must reach
        // the insert (2xx) and both answers must be the same, so a duplicate check, an index or a cache that looks across organizations is noticed. The texts come from the contract (every free string field of the
        // body) and from what B itself sent to the creation route of the same resource.
        async Task TextosDeCriacaoAsync(RotaDoContrato rota, Func<string, string?> deA, HashSet<string> adotados)
        {
            if (rota.Metodo is not ("POST" or "PUT" or "PATCH") || rota.Corpo is null || IsolamentoRegistro.TextoDeclarado.ContainsKey(rota.Id))
            {
                return;
            }

            var recurso = rota.Metodo == "POST" ? SemeadorDeIsolamento.NormalizarCaminho(rota.Caminho) : SemeadorDeIsolamento.NormalizarCaminho(rota.Caminho[..rota.Caminho.LastIndexOf('/')]);
            if (!textosPorRotaDeB.TryGetValue("POST " + recurso, out var deB))
            {
                return;
            }

            var deAmesmo = textosPorRotaDeA.GetValueOrDefault("POST " + recurso);
            var pedido = Montar(rota, contrato, "A", deA, deA, true, "duplicidade");
            if (pedido.Corpo is not JsonObject corpo)
            {
                return;
            }

            foreach (var campo in CamposDeTexto(contrato, rota).Where(c => deB.ContainsKey(c) && corpo.ContainsKey(c)))
            {
                var textoDeB = deB[campo];
                if (deAmesmo is not null && deAmesmo.TryGetValue(campo, out var igual) && igual == textoDeB)
                {
                    continue;
                }

                // How the OTHER texts of the body are made new, from the widest to none: every one (a code, a phone, a name of A's own row never collides), only the ones B holds with another text than A,
                // none. The first way in which A's own request with a new text is accepted is the one the whole check uses.
                var modo = 0;
                Pedido Com(string valor)
                {
                    var copia = (JsonObject)corpo.DeepClone();
                    // Every other free text of the body is new too (and a tax number keeps valid check digits), so only the field under test can collide: a unique code, a phone or a name of A's own row never does.
                    foreach (var outro in CamposDeTexto(contrato, rota).Where(c => c != campo && copia.ContainsKey(c) && (modo == 0 || modo == 1 && deB.ContainsKey(c) && deAmesmo is not null && deAmesmo.TryGetValue(c, out var doutro) && doutro != deB[c])))
                    {
                        copia[outro] = NovoTexto(outro, copia[outro]?.ToString() ?? "x");
                    }

                    // An instant of the body (a reservation) moves to a free day each call, so what collides is the text under test and not the agenda of A.
                    foreach (var instante in InstantesDoCorpo(contrato, rota).Where(i => copia[i] is not null))
                    {
                        copia[instante] = DateTime.UtcNow.AddDays(400 + Interlocked.Increment(ref _diasUsados)).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
                    }

                    copia[campo] = valor;
                    return pedido with { Corpo = copia };
                }

                Chamada novo1;
                for (modo = 0; ; modo++)
                {
                    novo1 = await PerguntarAsync(rota, Com(NovoTexto(campo, textoDeB)), tokenA, "A+");
                    if (novo1.Status is >= 200 and < 300 || modo == 2)
                    {
                        break;
                    }
                }

                if (novo1.Status is not (>= 200 and < 300))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): the text check of '{campo}' does not reach the insert: A's own request with a NEW text got {novo1}. Give the route a valid body (IsolamentoRegistroCorpos) or declare it in IsolamentoRegistro.TextoDeclarado with the reason.");
                    return;
                }

                var comB = await PerguntarAsync(rota, Com(textoDeB), tokenA, "A+");
                if (comB.Status is >= 200 and < 300)
                {
                    adotados.Add(textoDeB);
                }

                var novo2 = await PerguntarAsync(rota, Com(NovoTexto(campo, textoDeB)), tokenA, "A+");
                if (!Equivalente(comB, novo1) && !Equivalente(comB, novo2) && !await TextoDeAAsync(textoDeB, adotados, comB))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): A sending B's own '{campo}' ('{textoDeB}') got {comB}, with a new text {novo1} and then {novo2}: a duplicate check, an index or a cache looks across organizations.");
                }
            }
        }

        // A text that A already holds (an earlier call of this very check wrote it) collides with A's own row, which is no leak: it is accepted only when A really holds it.
        async Task<bool> TextoDeAAsync(string texto, HashSet<string> adotados, Chamada resposta) =>
            adotados.Contains(texto) && resposta.Status is 409 or 400 && await ATemOTextoAsync(a, texto);

        // The replays of client-chosen ids run first: each route has its own comanda, and nothing else has yet used up the options and the shift they need.
        foreach (var caso in casos.Concat(todos.Where(c => c.Tipo == TipoDeCaso.SemIdentificador && (filtro?.Invoke(c.Rota) ?? true))).OrderBy(c => Prioridade(c.Rota)))
        {
            await ReplaysAsync(caso.Rota, k => SementeDe(sementesA, caso.Rota, k));
        }

        foreach (var caso in casos.OrderBy(c => Prioridade(c.Rota)))
        {
            var rota = caso.Rota;
            var refs = Cobertura.ReferenciasDe(contrato, rota);
            var tipos = refs.Select(r => r.Tipo).Distinct().ToList();
            string? DeB(string k) => SementeDe(sementesB, rota, k);
            string? DeA(string k) => SementeDe(sementesA, rota, k);
            string? Sorteado(string _) => Guid.CreateVersion7().ToString("D");
            var r1 = new List<Chamada>();
            var r0 = new List<Chamada>();
            var mistos = new List<(string, Chamada, Chamada, Chamada, Chamada)>();
            var replays = new List<Chamada>();
            var filtros = new List<(Chamada, Chamada)>();
            Chamada? e1Resposta = null;
            Chamada? aLista = null;
            void ExigirNoPedido(Pedido pedido, string tipo, string onde)
            {
                var id = DeB(tipo);
                if (id is null || !Aparece(pedido, id))
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): the reference under test ('{tipo}', {onde}) never reached the request ({(id is null ? "B has no seed of that kind" : "B's id is not in the path, query or body that is sent")}): the case proves nothing. Fix the body override or the seed.");
                }
            }

            if (caso.Tipo == TipoDeCaso.PorId)
            {
                // B's id in the path; the body names A's OWN records, so the answer depends on the path alone (a body that names nothing A has would be refused first, for B's id and a random one alike or not).
                var pedidoPorId = Montar(rota, contrato, "A", DeB, DeA, true);
                foreach (var p in rota.ParametrosDeCaminho)
                {
                    ExigirNoPedido(pedidoPorId, Recursos.DoParametro(rota.Caminho, p)!, "path");
                }

                r1.Add(await PerguntarAsync(rota, pedidoPorId, tokenA, "A"));
                r0.Add(await PerguntarAsync(rota, Montar(rota, contrato, "A", Sorteado, DeA, true), tokenA, "A"));
            }

            if (caso.Tipo == TipoDeCaso.Lista)
            {
                aLista = await PerguntarAsync(rota, Montar(rota, contrato, "Q", semIds, semIds, false), tokenA, "A");
                e1Resposta = await PerguntarAsync(rota, Montar(rota, contrato, "Q", semIds, semIds, false), tokenE1, "E1");
                if (tipos.Count > 0)
                {
                    var pedidoFiltrado = Montar(rota, contrato, "Q", DeA, DeB, true);
                    foreach (var tipo in tipos)
                    {
                        ExigirNoPedido(pedidoFiltrado, tipo, "query or body");
                    }

                    filtros.Add((await PerguntarAsync(rota, pedidoFiltrado, tokenA, "A"), await PerguntarAsync(rota, Montar(rota, contrato, "Q", DeA, Sorteado, true), tokenA, "A")));
                }
            }
            else
            {
                foreach (var tipo in tipos)
                {
                    string? UmaDeB(string k) => k == tipo ? DeB(k) : DeA(k);
                    string? UmaSorteada(string k) => k == tipo ? Sorteado(k) : DeA(k);
                    // Random first, then B's, then random again: a call that changes A's own state cannot make B's id look different from a missing one.
                    var pedidoDeB = Montar(rota, contrato, "A", DeA, UmaDeB, true, tipo);
                    ExigirNoPedido(pedidoDeB, tipo, "body or query");

                    var primeira = await PerguntarAsync(rota, Montar(rota, contrato, "A", DeA, UmaSorteada, true, tipo), tokenA, "A");
                    var deB = await PerguntarAsync(rota, pedidoDeB, tokenA, "A");
                    var segunda = await PerguntarAsync(rota, Montar(rota, contrato, "A", DeA, UmaSorteada, true, tipo), tokenA, "A");
                    // The control: the same request with A's OWN record of that kind. If it is refused exactly like B's id, the reference is never looked up (an earlier check refuses first) and the case proves nothing.
                    var proprio = await PerguntarAsync(rota, Montar(rota, contrato, "A", DeA, DeA, true, tipo + ":proprio"), tokenA, "A");
                    mistos.Add((tipo, deB, primeira, segunda, proprio));
                }

                // Two ids in the path: A's parent with B's child (and the other way round) must be as invisible as B's whole path.
                if (rota.ParametrosDeCaminho.Count > 1)
                {
                    foreach (var parametro in rota.ParametrosDeCaminho)
                    {
                        var tipoDoCaminho = Recursos.DoParametro(rota.Caminho, parametro)!;
                        string? CaminhoDeB(string k) => k == tipoDoCaminho ? DeB(k) : DeA(k);
                        string? CaminhoSorteado(string k) => k == tipoDoCaminho ? Sorteado(k) : DeA(k);
                        var pedidoMisto = Montar(rota, contrato, "A", CaminhoDeB, DeA, true);
                        ExigirNoPedido(pedidoMisto, tipoDoCaminho, "path, A's other ids kept");
                        var sorteada1 = await PerguntarAsync(rota, Montar(rota, contrato, "A", CaminhoSorteado, DeA, true), tokenA, "A");
                        var misto = await PerguntarAsync(rota, pedidoMisto, tokenA, "A");
                        var sorteada2 = await PerguntarAsync(rota, Montar(rota, contrato, "A", CaminhoSorteado, DeA, true), tokenA, "A");
                        var tudoDeA = await PerguntarAsync(rota, Montar(rota, contrato, "A", DeA, DeA, true), tokenA, "A");
                        mistos.Add(("caminho:" + tipoDoCaminho, misto, sorteada1, sorteada2, tudoDeA));
                    }
                }
            }

            await TextosAsync(rota, DeA);

            provas[rota.Id] = new Prova(r1, r0, mistos, replays, e1Resposta, aLista, filtros);
        }

        // The routes declared without an identifier are CALLED too: A calls each one (the replay of B's import id on the imports), so what they write is swept and what they answer is scanned.
        var chamadasSemIdentificador = new Dictionary<string, Chamada>(StringComparer.Ordinal);
        foreach (var caso in todos.Where(c => c.Tipo == TipoDeCaso.SemIdentificador && (filtro?.Invoke(c.Rota) ?? true)).OrderBy(c => Prioridade(c.Rota)))
        {
            var rota = caso.Rota;
            string? DeA(string k) => SementeDe(sementesA, rota, k);
            var chamada = await PerguntarAsync(rota, Montar(rota, contrato, "A", DeA, DeA, true), rota.Id == "trocarSenha" ? tokenDaTrocaDeSenha : tokenA, "A");
            chamadasSemIdentificador[rota.Id] = chamada;
            // A route declared "without identifier" must DO something for the snapshot of B to prove that nothing of B moves: a 2xx, unless the registry says which refusal is expected and why.
            if (IsolamentoRegistro.StatusDaRotaDeclarada.TryGetValue(rota.Id, out var esperado))
            {
                if (chamada.Status != esperado.Status)
                {
                    falhas.Add($"{rota.Chave} ({rota.Id}): declared with the expected status {esperado.Status} ({esperado.Motivo}) but answered {chamada}.");
                }
            }
            else if (chamada.Status is not (>= 200 and < 300))
            {
                falhas.Add($"{rota.Chave} ({rota.Id}): declared without identifier but A's call was refused before it did anything ({chamada}): give it a valid body, or declare the expected status and why in IsolamentoRegistro.StatusDaRotaDeclarada.");
            }

            await TextosAsync(rota, DeA);
        }

        // Duplicate checks: last, because the texts of B that A now holds (a 2xx) are A's own from here on.
        var adotados = new HashSet<string>(StringComparer.Ordinal);
        foreach (var caso in casos.Concat(todos.Where(c => c.Tipo == TipoDeCaso.SemIdentificador && (filtro?.Invoke(c.Rota) ?? true))).OrderBy(c => c.Rota.Metodo == "POST" ? 0 : 1).ThenBy(c => Prioridade(c.Rota)))
        {
            await TextosDeCriacaoAsync(caso.Rota, k => SementeDe(sementesA, caso.Rota, k), adotados);
        }

        negarTextos.ExceptWith(adotados);

        // The state of B did not move while A and E1 asked, and nothing of B was told.
        await DrenarAsync(b);
        await DrenarAsync(a);
        var depois = await SnapshotAsync(b);
        falhas.AddRange(antes.Where(kv => depois.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => $"state of B changed during the calls of A: table '{kv.Key}'"));
        falhas.AddRange(await ReferenciasCruzadasAsync(a, negarIds, enviadosPorA));
        foreach (var (rota, pedido, chamada, quem) in todasAsRespostas)
        {
            var motivo = Vazamento(chamada, pedido, negarIds, quem == "A+" ? negarTextos : negarTextosCompleto, rota);
            if (motivo is not null)
            {
                falhas.Add($"{rota.Chave} ({rota.Id}): LEAK, {quem.TrimEnd('+')} was told something of B: {motivo}");
            }
        }

        // ---- phase 2: B asks the same questions on its own ids (positive control); destructive calls last ----
        var controlesDoOperador = new Dictionary<string, Chamada>(StringComparer.Ordinal);
        foreach (var caso in casos.Where(c => c.Rota.Id is "getPermissoesDoUsuario" or "getRegrasDeDesconto"))
        {
            var resposta = await EnviarAsync(client, caso.Rota, Montar(caso.Rota, contrato, "Q", semIds, semIds, false), tokenOperadorDeB);
            controlesDoOperador[caso.Rota.Id] = resposta;
            if (resposta.Status != 200)
            {
                falhas.Add($"{caso.Rota.Chave} ({caso.Rota.Id}): B's restricted operator did not get its answer: {resposta}.");
            }
        }

        await RegrasDeBAsync(false);
        foreach (var caso in casos.OrderBy(c => Prioridade(c.Rota)))
        {
            var rota = caso.Rota;
            string? DeB(string k) => SementeDe(sementesB, rota, k);
            var prova = provas[rota.Id];
            var controle = controlesDoOperador.TryGetValue(rota.Id, out var doOperador) ? doOperador : await EnviarAsync(client, rota, await ComVersaoAtualAsync(Montar(rota, contrato, caso.Tipo == TipoDeCaso.Lista ? "Q" : "B", DeB, DeB, caso.Tipo != TipoDeCaso.Lista)), tokenB);
            var (veredito, detalhe, motivosDeFalha) = Julgar(caso, prova, controle, baseline.GetValueOrDefault(rota.Id), negarIds, negarTextos);
            falhas.AddRange(motivosDeFalha.Select(m => $"{rota.Chave} ({rota.Id}): {m}"));
            var declaradaSemControle = IsolamentoRegistro.SemControle.ContainsKey(rota.Id) || IsolamentoRegistro.RespostaEstaticaPorConstrucao.ContainsKey(rota.Id);
            if (motivosDeFalha.Count == 0 && veredito == RelatorioDeIsolamento.SemControle && !declaradaSemControle)
            {
                falhas.Add($"{rota.Chave} ({rota.Id}): no positive control ({detalhe}). Make B reach its own record (seed or body override) or declare it in IsolamentoRegistro.SemControle with the reason.");
            }
            else if (veredito == RelatorioDeIsolamento.Provada && declaradaSemControle)
            {
                falhas.Add($"{rota.Chave} ({rota.Id}) now has a positive control: remove it from IsolamentoRegistro.SemControle.");
            }

            itens.Add(new Resultado(rota, caso.Tipo, motivosDeFalha.Count > 0 ? "falhou" : veredito, detalhe));
        }

        itens.AddRange(todos.Where(c => c.Tipo is TipoDeCaso.Global or TipoDeCaso.SemIdentificador).Select(c => new Resultado(c.Rota, c.Tipo, RelatorioDeIsolamento.Declarada, chamadasSemIdentificador.TryGetValue(c.Rota.Id, out var chamada) ? $"called by A: {chamada.Status}; {c.Justificativa}" : c.Justificativa!)));
        falhas.AddRange(await LoginCruzadoAsync(client, a, b));
        if (filtro is null)
        {
            var sem = todos.Select(c => c.Rota.Id).Except(itens.Select(i => i.Rota.Id)).ToList();
            falhas.AddRange(sem.Select(id => $"{id}: no result in the run (route not covered)."));
            if (itens.Count < contrato.Rotas.Count)
            {
                falhas.Add($"{itens.Count} of {contrato.Rotas.Count} routes have a result: below 100%.");
            }
        }

        return new RelatorioDeIsolamento(itens, falhas, pendentes);
    }

    private NpgsqlDataSource? _fonteDoDono;

    /// <summary>Tables of the routes whose body carries the version read ("versao"): the case asks for the CURRENT version of the record in the path, so a version check never refuses the request before the reference is looked up.</summary>
    private static readonly (string Prefixo, string Tabela)[] TabelasComVersao =
    [
        ("/comandas/", "comandas"),
        ("/financeiro/contas-a-pagar/", "contas_pagar"),
        ("/estoque/fichas/receitas/", "fichas"),
        ("/cardapio/categorias/", "categorias"),
        ("/estoque/fichas/produtos/", "fichas"),
        ("/estoque/fichas/opcoes/", "fichas"),
    ];

    private (string Prefixo, string Tabela)[]? _porRegistro;

    /// <summary>The other resources that carry a version, found in the catalog: the collection path of the resource is the table name of its route ("/compras/fornecedores/" is fornecedores).</summary>
    private async Task<(string Prefixo, string Tabela)[]> TabelasDoRegistroAsync()
    {
        if (_porRegistro is not null)
        {
            return _porRegistro;
        }

        var tabelas = new List<string>();
        await using (var command = _fonteDoDono!.CreateCommand("SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'versao' AND table_name IN (SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'id')"))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tabelas.Add(reader.GetString(0));
            }
        }

        // The contract names the resource by its path: every route "/x/y/{id}" maps to a table whose name is the last word of "/x/y" (plural or not).
        var prefixos = ContratoDaApi.Carregar().Rotas.Where(r => r.ParametrosDeCaminho.Count >= 1 && r.Caminho.IndexOf('{', StringComparison.Ordinal) > 1)
            .Select(r => r.Caminho[..r.Caminho.IndexOf('{', StringComparison.Ordinal)]).Distinct().ToList();
        _porRegistro = [.. prefixos.Where(p => !TabelasComVersao.Any(f => f.Prefixo == p)).SelectMany(prefixo => tabelas.Where(t => prefixo.TrimEnd('/').EndsWith(t, StringComparison.Ordinal) || prefixo.TrimEnd('/').EndsWith(t.Replace('_', '-'), StringComparison.Ordinal)).Select(t => (prefixo, t)))];
        return _porRegistro;
    }

    /// <summary>Puts the CURRENT version of the record in the path into the body, so a stale-version refusal never hides what the case proves.</summary>
    /// <param name="pedido">The request.</param>
    /// <param name="descobrir">Also the resources found in the catalog (the duplicate checks edit records over and over): the controls of the other routes keep the fixed list, so their order of effects does not move.</param>
    private async Task<Pedido> ComVersaoAtualAsync(Pedido pedido, bool descobrir = false)
    {
        if (pedido.Corpo is not JsonObject corpo || !corpo.ContainsKey("versao") || _fonteDoDono is null)
        {
            return pedido;
        }

        foreach (var (prefixo, tabela) in TabelasComVersao.Concat(descobrir ? await TabelasDoRegistroAsync() : []))
        {
            if (!pedido.Caminho.StartsWith(prefixo, StringComparison.Ordinal))
            {
                continue;
            }

            var resto = pedido.Caminho[prefixo.Length..];
            var id = resto.Length >= 36 ? resto[..36] : "";
            if (!Guid.TryParse(id, out var guid))
            {
                return pedido;
            }

            await using var command = _fonteDoDono.CreateCommand($"SELECT versao FROM {tabela} WHERE id = @id");
            command.Parameters.AddWithValue("id", guid);
            if (await command.ExecuteScalarAsync() is int versao)
            {
                var copia = (JsonObject)corpo.DeepClone();
                copia["versao"] = versao;
                return pedido with { Corpo = copia };
            }
        }

        return pedido;
    }

    private static async Task AguardarViradaAsync()
    {
        var agora = DateTime.UtcNow;
        var dia = agora.Date;
        var viradas = new[] { dia, dia.AddHours(8), dia.AddDays(1) };
        var proxima = viradas.First(v => v > agora);
        if (proxima - agora < TimeSpan.FromMinutes(8))
        {
            await Task.Delay(proxima - agora + TimeSpan.FromSeconds(5));
        }
    }

    private static bool Destrutiva(RotaDoContrato op) => op.Metodo == "DELETE" || Destroi.IsMatch(op.Caminho);

    // ---- verdicts ---------------------------------------------------------------------------------------------------------------------------------

    internal static (string Veredito, string Detalhe, List<string> Falhas) Julgar(Classificacao caso, Prova p, Chamada controle, Chamada? baseline, HashSet<string> idsDeB, HashSet<string>? textosDeB = null)
    {
        var rota = caso.Rota;
        var falhas = new List<string>();
        var alcancou = controle.Status is 200 or 201 or 202 or 204 or 400 or 409 or 422 || (controle.Status == 403 && IsolamentoRegistro.RecusaPorEscopo.ContainsKey(rota.Id));
        var catalogo = IsolamentoRegistro.ChaveDeCatalogo.ContainsKey(rota.Id);

        foreach (var (kind, m1, m0, m0b, proprio) in p.Mistos)
        {
            if (!Indistinguivel(rota.Id, m1, m0, m0b))
            {
                falhas.Add($"mixed ownership: A with its own path ids and B's '{kind}' got {m1}, but with a '{kind}' that does not exist got {m0}: B's record is distinguishable from nothing.");
            }
            else if (m1.Igual(proprio) && m1.Status is not (>= 200 and < 300) && !IsolamentoRegistro.SemControle.ContainsKey(rota.Id))
            {
                falhas.Add($"mixed ownership: A with its OWN '{kind}' got the same refusal as with B's ({m1}): the reference is refused before it is looked up, so the case proves nothing. Seed what the route needs (an open comanda, a valid body, the current version) so A's own reference gets past that check.");
            }
        }

        foreach (var (v1, v0) in p.Filtros)
        {
            if (!v1.Igual(v0))
            {
                falhas.Add($"filter by B's id answered {v1}, by an id that does not exist {v0}: B's data is distinguishable from nothing.");
            }
        }

        foreach (var replay in p.Replays)
        {
            if (replay.Status >= 500)
            {
                falhas.Add($"A replaying a client-chosen id of B got {replay}.");
            }
        }

        switch (caso.Tipo)
        {
            case TipoDeCaso.Lista:
                if (p.E1 is not null && baseline is not null && !p.E1.Igual(baseline))
                {
                    falhas.Add($"an empty organization asked while B has data got {p.E1}, the baseline of an empty organization before any data was {baseline}: something of B leaks into the answer.");
                }

                var viuDados = baseline is not null && controle.Status is >= 200 and < 300 && (!controle.Igual(baseline) || idsDeB.Any(id => controle.Corpo.Contains(id, StringComparison.OrdinalIgnoreCase)) || (textosDeB?.Any(t => controle.Corpo.Contains(t, StringComparison.Ordinal)) ?? false));
                return viuDados
                    ? (RelatorioDeIsolamento.Provada, $"E1 equals the baseline; B's answer differs from it or carries B's own ids (B sees its own data)", falhas)
                    : (RelatorioDeIsolamento.SemControle, $"E1 equals the baseline; B's answer {controle} does not differ from an empty organization's", falhas);

            default:
                var r1 = p.R1.FirstOrDefault();
                var r0 = p.R0.FirstOrDefault();
                if (caso.Tipo == TipoDeCaso.PorId && r1 is not null && r0 is not null)
                {
                    if (catalogo)
                    {
                        // A's own 2xx on a catalog key is normal; the proof is that B reached its own value and, for a read, that A's answer is not B's.
                        return controle.Status is >= 200 and < 300 && (rota.Metodo != "GET" || r1.Corpo != controle.Corpo)
                            ? (RelatorioDeIsolamento.Provada, $"A {r1} on its own layer; B {controle}", falhas)
                            : (RelatorioDeIsolamento.SemControle, $"A {r1}; B {controle}", falhas);
                    }

                    // The body of the path case names A's own records (a destination of its own), so B's id in the path is refused as not found; the refusal by scope (403) belongs to the reference cases.
                    const int esperado = 404;
                    if (r1.Status != esperado)
                    {
                        // Being in SemControle excuses only the missing control of B, never what A was told.
                        falhas.Add($"A with B's path id must get exactly {esperado}, got {r1} (an existence or state oracle, or a body that is invalid before the lookup).");
                    }
                    else if (!r1.Igual(r0))
                    {
                        falhas.Add($"A with B's id got {r1}, with an id that does not exist got {r0}: B's record is distinguishable from nothing.");
                    }
                }

                if (caso.Tipo == TipoDeCaso.Referencia)
                {
                    var rejeita = p.Mistos.All(m => m.M1.Status is not (>= 200 and < 300));
                    // A 400/422 of B on its own ids is a body refused before it looks anything up: B did not reach a record, so there is no control.
                    var alcancouORegistro = controle.Status is 200 or 201 or 202 or 204 or 409 || (controle.Status == 403 && IsolamentoRegistro.RecusaPorEscopo.ContainsKey(rota.Id));
                    if (alcancouORegistro && rejeita)
                    {
                        return (RelatorioDeIsolamento.Provada, $"A with B's reference {string.Join('/', p.Mistos.Select(m => m.M1.Status))} like with none that exists; B {controle}", falhas);
                    }

                    return (RelatorioDeIsolamento.SemControle, $"A {string.Join('/', p.Mistos.Select(m => m.M1.Status))}; B {controle}", falhas);
                }

                return alcancou && p.R1.Count > 0 && p.R1[0].Status != controle.Status
                    ? (RelatorioDeIsolamento.Provada, $"A {p.R1[0]} like with an id that does not exist; B on its own {controle}", falhas)
                    : (RelatorioDeIsolamento.SemControle, $"A {p.R1.FirstOrDefault()}; B on its own {controle}", falhas);
        }
    }

    /// <summary>B's reference is indistinguishable from a missing one: the same answer, or both succeed AND the route is declared as one whose body follows A's own state (a stock balance), or it equals the answer a missing one gets once the first call moved A's state.</summary>
    internal static bool Indistinguivel(string rota, Chamada deB, Chamada primeira, Chamada segunda) =>
        deB.Igual(primeira) || deB.Igual(segunda) || (deB.Status is >= 200 and < 300 && primeira.Status is >= 200 and < 300 && IsolamentoRegistro.RespostaQueAcompanhaOEstado.ContainsKey(rota));

    /// <summary>Why an answer to A or E1 tells something of B (or null): a 5xx, a refusal by permission that would pass for isolation, or any id, name or marker that only B owns, errors included.</summary>
    internal static string? Vazamento(Chamada chamada, Pedido pedido, HashSet<string> negarIds, HashSet<string> negarTextos, RotaDoContrato rota)
    {
        if (chamada.Status >= 500)
        {
            return $"{chamada}";
        }

        if (chamada.Status == 401 || (chamada.Status == 403 && !IsolamentoRegistro.RecusaPorEscopo.ContainsKey(rota.Id)))
        {
            return $"{chamada.Status}: the caller holds every permission, so this refusal is not isolation and the case would be vacuous";
        }

        // An id the request itself carried may be echoed (the comparison with an id that does not exist covers what else the answer says).
        var enviados = pedido.Caminho + (pedido.Corpo?.ToJsonString() ?? "");
        var visto = chamada.Corpo + "\n" + chamada.Cabecalhos;
        var achado = negarIds.FirstOrDefault(id => visto.Contains(id, StringComparison.OrdinalIgnoreCase) && !enviados.Contains(id, StringComparison.OrdinalIgnoreCase));
        if (achado is not null)
        {
            return $"the answer carries the id/value '{achado}' ({chamada})";
        }

        var texto = negarTextos.FirstOrDefault(t => visto.Contains(t, StringComparison.Ordinal) && !enviados.Contains(t, StringComparison.Ordinal));
        return texto is not null ? $"the answer carries the text '{texto}' that only B has ({chamada})" : null;
    }

    // ---- requests ---------------------------------------------------------------------------------------------------------------------------------

    private static string? SementeDe(Dictionary<string, string> sementes, RotaDoContrato rota, string kind)
    {
        if (sementes.TryGetValue($"{kind}@{rota.Id}", out var propria))
        {
            return propria;
        }

        var alvo = IsolamentoRegistro.SementeDaRota.TryGetValue(rota.Id, out var troca) && troca.TryGetValue(kind, out var outro) ? outro : kind;
        return sementes.GetValueOrDefault(alvo);
    }

    private static List<string> CorpoDe(ContratoDaApi contrato, RotaDoContrato rota)
    {
        var nomes = new List<string>();
        void Ande(JsonNode? no, int fundo)
        {
            if (contrato.Resolver(no) is not JsonObject o || fundo > 8)
            {
                return;
            }

            if (o["items"] is { } itens)
            {
                Ande(itens, fundo + 1);
            }

            foreach (var (nome, filho) in o["properties"]?.AsObject() ?? [])
            {
                if (contrato.Resolver(filho) is JsonObject f && f["format"]?.GetValue<string>() == "uuid")
                {
                    nomes.Add(nome);
                }

                Ande(filho, fundo + 1);
            }
        }

        Ande(rota.Corpo, 0);
        return nomes;
    }

    /// <summary>The seed that holds the client-chosen id B used (replayed by A): imports keep their own id per route group.</summary>
    private static string? ChaveReplay(RotaDoContrato rota, string chave)
    {
        var partes = rota.Caminho.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return chave switch
        {
            "id" when rota.Id == "abrirComanda" => "chave:comanda",
            "importacaoId" when partes.Length > 1 && partes[0] == "importacao" => "importacao:importacao-em-massa",
            "importacaoId" => partes.Length > 1 ? "importacao:" + partes[0] + partes[1] : null,
            "pagamentoId" => rota.Id == "receberRecebimentoDaComanda" ? "chave:pagamento-linha" : "chave:pagamento",
            "rodadaId" => rota.Id == "repetirUltimaRodada" ? "chave:rodada-repetida" : "chave:rodada",
            "divisaoId" => "chave:divisao",
            "voucherId" => "chave:voucher",
            "recebimentoId" => "chave:recebimento",
            "chave" => rota.Caminho.StartsWith("/compras", StringComparison.Ordinal) ? "chave:compra" : "chave:movimento",
            _ => null,
        };
    }

    /// <summary>0 for the routes that change nothing that matters, 1 for the destructive ones, 2 for the ones that close the shift (the payment reversals and the others need it open).</summary>
    private static int Prioridade(RotaDoContrato rota) => rota.Caminho.EndsWith("/fechar", StringComparison.Ordinal) ? 2 : Destrutiva(rota) ? 1 : 0;

    /// <summary>Same status and, when both answered 2xx, the same kind of answer (the ids, instants and amounts that follow the state of the first call do not matter); anything else must be equal.</summary>
    internal static bool Equivalente(Chamada a, Chamada b) => a.Igual(b) || (a.Status == b.Status && a.Status is >= 200 and < 300);

    /// <summary>The query parameters that carry free text (a search, a number, a name): not a reference, an enum, a date or an integer.</summary>
    private static bool EhTextoLivre(ContratoDaApi contrato, ParametroDeConsulta q)
    {
        if (Recursos.DaPropriedade(q.Nome) is not null || q.Nome is "camada" or "de" or "ate" or "relatorio" || IsolamentoRegistro.ConsultaFixa.ContainsKey(q.Nome))
        {
            return false;
        }

        var e = contrato.Resolver(q.Esquema) as JsonObject;
        return e?["enum"] is null && e?["format"] is null && e?["type"]?.ToString() == "string";
    }

    /// <summary>Every free text field of the body, from the contract: a string without enum or format (an e-mail counts), that is not a reference, a client-chosen id or a secret.</summary>
    internal static List<string> CamposDeTexto(ContratoDaApi contrato, RotaDoContrato rota)
    {
        var campos = new List<string>();
        if (contrato.Resolver(rota.Corpo) is JsonObject { } esquema && esquema["properties"] is JsonObject propriedades)
        {
            foreach (var (nome, filho) in propriedades)
            {
                var e = contrato.Resolver(filho) as JsonObject;
                var tipo = e?["type"]?.ToString() ?? "";
                var formato = e?["format"]?.ToString();
                if (tipo.Contains("string", StringComparison.Ordinal) && !tipo.Contains("array", StringComparison.Ordinal) && e?["enum"] is null && formato is null or "email"
                    && Recursos.DaPropriedade(nome) is null && !Recursos.ChavesDoCliente.Contains(nome) && !Recursos.EhChaveDaRota(rota.Id, nome) && !SegredosOuArquivos.Contains(nome))
                {
                    campos.Add(nome);
                }
            }
        }

        return campos;
    }

    /// <summary>A new text of the same shape; a tax number (CNPJ or CPF) is generated with valid check digits, a time or a date keeps its value (the shape rules of the route stay satisfied).</summary>
    internal static string NovoTexto(string campo, string texto)
    {
        var digitos = new string([.. texto.Where(char.IsDigit)]);
        if (campo.Contains("cnpj", StringComparison.OrdinalIgnoreCase) || campo.Contains("cpf", StringComparison.OrdinalIgnoreCase) || campo.Contains("documento", StringComparison.OrdinalIgnoreCase))
        {
            var novo = digitos.Length == 14 ? DocumentoValido(12) : digitos.Length == 11 ? DocumentoValido(9) : null;
            if (novo is not null)
            {
                var i = 0;
                return string.Concat(texto.Select(c => char.IsDigit(c) ? novo[i++] : c));
            }
        }

        return System.Text.RegularExpressions.Regex.IsMatch(texto, @"^\d{1,4}[-:/]\d{1,2}([-:/]\d{1,4})?([T ].*)?$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)) ? texto : MesmaForma(texto);
    }

    private static string DocumentoValido(int basico)
    {
        var d = Enumerable.Range(0, basico).Select(_ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, 10)).ToList();
        var pesos14 = new[] { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        for (var k = 0; k < 2; k++)
        {
            var soma = 0;
            for (var i = 0; i < d.Count; i++)
            {
                soma += d[i] * (basico == 12 ? pesos14[pesos14.Length - d.Count + i] : d.Count + 1 - i);
            }

            var resto = soma % 11;
            d.Add(resto < 2 ? 0 : 11 - resto);
        }

        return string.Concat(d);
    }

    internal static List<string> InstantesDoCorpo(ContratoDaApi contrato, RotaDoContrato rota) =>
        contrato.Resolver(rota.Corpo) is JsonObject { } esquema && esquema["properties"] is JsonObject propriedades
            ? [.. propriedades.Where(p => (contrato.Resolver(p.Value) as JsonObject)?["format"]?.ToString() == "date-time").Select(p => p.Key)]
            : [];

    private static readonly HashSet<string> SegredosOuArquivos = new(StringComparer.Ordinal) { "senha", "senhaAtual", "novaSenha", "conteudoBase64", "arquivo", "token" };

    /// <summary>A text of the same shape (letters, digits, case, punctuation) with other characters: it exists nowhere, and a validation by shape treats it like the real one.</summary>
    internal static string MesmaForma(string texto) => string.Concat(texto.Select(c => char.IsDigit(c) ? (char)('0' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10)) : char.IsUpper(c) ? (char)('A' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(26)) : char.IsLower(c) ? (char)('a' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(26)) : c));

    /// <summary>A text of the same shape (letters, digits, case, punctuation) that exists nowhere: a validation by shape treats it like the real one.</summary>
    private static string SemExistir(string texto) => string.Concat(texto.Select(c => char.IsDigit(c) ? '9' : char.IsUpper(c) ? 'Z' : char.IsLower(c) ? 'z' : c));

    private static Pedido ComConsulta(Pedido pedido, string nome, string valor)
    {
        var (caminho, consulta) = pedido.Caminho.Contains('?', StringComparison.Ordinal) ? (pedido.Caminho[..pedido.Caminho.IndexOf('?', StringComparison.Ordinal)], pedido.Caminho[(pedido.Caminho.IndexOf('?', StringComparison.Ordinal) + 1)..]) : (pedido.Caminho, "");
        var resto = consulta.Split('&', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(nome + "=", StringComparison.Ordinal)).Append($"{nome}={Uri.EscapeDataString(valor)}");
        return pedido with { Caminho = caminho + "?" + string.Join('&', resto) };
    }



    /// <summary>True when the id is in the request the case actually sends (path, query or body): the reference under test was injected.</summary>
    internal static bool Aparece(Pedido pedido, string id) => (pedido.Caminho + (pedido.Corpo?.ToJsonString() ?? "")).Contains(id, StringComparison.OrdinalIgnoreCase);

    internal static Pedido Montar(RotaDoContrato op, ContratoDaApi contrato, string marcador, Func<string, string?> idsDoCaminho, Func<string, string?> idsDoCorpo, bool referenciasNaConsulta, string? foco = null)
    {
        var caminho = op.Caminho;
        foreach (var p in op.ParametrosDeCaminho)
        {
            var tipo = Recursos.DoParametro(op.Caminho, p)!;
            caminho = caminho.Replace("{" + p + "}", idsDoCaminho(tipo) ?? Guid.CreateVersion7().ToString("D"), StringComparison.Ordinal);
        }

        var gerador = new GeradorDeCorpo(contrato, k => idsDoCorpo(k) is { } v ? JsonValue.Create(v) : null, marcador, op.Id);
        var corpo = IsolamentoRegistroCorpos.Para(op.Id, k => idsDoCorpo(k), marcador, foco) ?? (op.Corpo is null ? null : gerador.Gerar(op.Corpo));
        var consulta = new List<string>();
        foreach (var q in op.Consulta)
        {
            var referencia = Recursos.DaPropriedade(q.Nome);
            if (referencia is not null && (referenciasNaConsulta || q.Obrigatorio || IsolamentoRegistro.ConsultaNaPratica.TryGetValue(op.Id, out var nome) && nome == q.Nome))
            {
                consulta.Add($"{q.Nome}={idsDoCorpo(referencia) ?? Guid.CreateVersion7().ToString("D")}");
            }
            else if (q.Obrigatorio)
            {
                consulta.Add($"{q.Nome}={Uri.EscapeDataString(ValorDeConsulta(contrato, q, marcador))}");
            }
            else if (q.Nome == "camada")
            {
                consulta.Add("camada=organizacao");
            }
            else if (IsolamentoRegistro.ConsultaFixa.TryGetValue(op.Id, out var fixa) && fixa.StartsWith(q.Nome + "=", StringComparison.Ordinal))
            {
                consulta.Add(fixa);
            }
        }

        return new Pedido(consulta.Count == 0 ? caminho : caminho + "?" + string.Join('&', consulta), corpo);
    }

    private static string ValorDeConsulta(ContratoDaApi contrato, ParametroDeConsulta q, string marcador)
    {
        var e = contrato.Resolver(q.Esquema) as JsonObject;
        if (e?["enum"] is JsonArray valores && valores.Count > 0)
        {
            return valores[0]!.ToString();
        }

        var hoje = DateTime.UtcNow.Date;
        return (q.Nome, e?["format"]?.GetValue<string>()) switch
        {
            ("de", _) => hoje.AddDays(-7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ("ate", _) => hoje.AddDays(7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            (_, "date") => hoje.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ("relatorio", _) => "vendas-do-dia",
            (_, "uuid") => Guid.CreateVersion7().ToString("D"),
            _ when e?["type"]?.ToString().Contains("integer", StringComparison.Ordinal) == true => "1",
            _ => marcador + "-x",
        };
    }

    private static async Task<Chamada> EnviarAsync(HttpClient client, RotaDoContrato op, Pedido pedido, string token)
    {
        using var request = new HttpRequestMessage(new HttpMethod(op.Metodo), new Uri(pedido.Caminho, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (pedido.Corpo is not null)
        {
            request.Content = new StringContent(pedido.Corpo.ToJsonString(), Encoding.UTF8, "application/json");
        }

        if (op.Id.StartsWith("stream", StringComparison.Ordinal))
        {
            using var parada = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                using var fluxo = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, parada.Token);
                var lido = new byte[4096];
                var n = 0;
                try
                {
                    await using var corpo = await fluxo.Content.ReadAsStreamAsync(parada.Token);
                    n = await corpo.ReadAsync(lido, parada.Token);
                }
                catch (OperationCanceledException)
                {
                    // An open stream with nothing to say yet is a normal answer.
                }

                return new Chamada((int)fluxo.StatusCode, Encoding.UTF8.GetString(lido, 0, n), Chamada.De(fluxo.Headers, fluxo.Content.Headers));
            }
            catch (OperationCanceledException)
            {
                return new Chamada(0, "");
            }
        }

        try
        {
            using var response = await client.SendAsync(request);
            return new Chamada((int)response.StatusCode, await response.Content.ReadAsStringAsync(), Chamada.De(response.Headers, response.Content.Headers));
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            // The in-memory host rethrows an unhandled server exception into the caller: it is a 500 with its message (an unexpected failure, reported as such).
            return new Chamada(599, $"unhandled exception: {erro.GetType().Name}: {erro.Message}");
        }
    }

    private static async Task<string> TokenAsync(HttpClient client, DoisTenantsEndpointsTests.Tenant t) =>
        (await DoisTenantsEndpointsTests.LoginAsync(client, t.OwnerEmail, DoisTenantsEndpointsTests.DonoSenha)).AccessToken;

    /// <summary>A logs in naming B's organization (item: login with organizacaoDoLogin = B): the answer must equal naming an organization that does not exist, while the right organization works.</summary>
    private static async Task<List<string>> LoginCruzadoAsync(HttpClient client, DoisTenantsEndpointsTests.Tenant a, DoisTenantsEndpointsTests.Tenant b)
    {
        async Task<Chamada> LoginAsync(Guid organizacao)
        {
            using var r = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, "/login", null, new { organizacaoDoLogin = organizacao, usuario = a.Operational.Usuario, senha = DoisTenantsEndpointsTests.NovaSenha }, csrf: true);
            return new Chamada((int)r.StatusCode, await r.Content.ReadAsStringAsync());
        }

        var emB = await LoginAsync(b.Id);
        var emNenhuma = await LoginAsync(Guid.CreateVersion7());
        var emA = await LoginAsync(a.Id);
        var falhas = new List<string>();
        if (!emB.Igual(emNenhuma) || emB.Status < 400)
        {
            falhas.Add($"login: A's account naming B's organization got {emB}, naming one that does not exist {emNenhuma}.");
        }

        if (emA.Status != 200)
        {
            falhas.Add($"login: the positive control (A's account in A's organization) got {emA}.");
        }

        return falhas;
    }

    // ---- B's data ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>What only B owns: every uuid of B (not the seeds' own ids of A) and every text value in B's tables that A does not also hold. It must never show in an answer to A or E1.</summary>
    private async Task<(HashSet<string> Ids, HashSet<string> Textos)> NegarAsync(DoisTenantsEndpointsTests.Tenant b, DoisTenantsEndpointsTests.Tenant a, IReadOnlyDictionary<string, string> sementes)
    {
        var ids = new HashSet<string>(sementes.Values.Where(v => Guid.TryParse(v, out _)), StringComparer.OrdinalIgnoreCase) { b.Id.ToString("D"), b.Unit.ToString("D"), b.OwnerEmail };
        var textosB = new HashSet<string>(StringComparer.Ordinal);
        var textosA = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tabela in await TabelasAsync())
        {
            var colunas = await _suporte.QueryAsync(b, "SELECT column_name, data_type FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t AND data_type IN ('uuid', 'text', 'character varying')", r => (r.GetString(0), r.GetString(1)), ("t", tabela));
            foreach (var (coluna, tipo) in colunas)
            {
                var sql = $"SELECT DISTINCT {coluna}::text FROM {tabela} WHERE {coluna} IS NOT NULL";
                if (tipo == "uuid")
                {
                    ids.UnionWith(await _suporte.QueryAsync(b, sql, r => r.GetString(0)));
                }
                else
                {
                    textosB.UnionWith(await _suporte.QueryAsync(b, sql, r => r.GetString(0)));
                    textosA.UnionWith(await _suporte.QueryAsync(a, sql, r => r.GetString(0)));
                }
            }
        }

        textosB.UnionWith(await _suporte.QueryAsync(b, "SELECT nome FROM organizacoes", r => r.GetString(0)));
        ids.Remove(Guid.Empty.ToString("D"));
        var textos = new HashSet<string>(textosB.Where(t => t.Length >= 5 && !textosA.Contains(t) && !t.StartsWith('{') && !Guid.TryParse(t, out _)), StringComparer.Ordinal);
        return (ids, textos);
    }

    /// <summary>
    /// T2.2d, "nothing written": whole rows of every table of A (text of the row, so jsonb, text and uuid columns, and the technical tables), read with the app credential (subject to RLS) inside A's context, are searched for any
    /// id of B. An id A itself sent may stay in a few tables for a written reason (<see cref="IsolamentoRegistro.GuardaOQueAEnviou"/>); anything else is a cross-organization write.
    /// </summary>
    /// <summary>True when a row of A (seen under the RLS of A) holds the text.</summary>
    private async Task<bool> ATemOTextoAsync(DoisTenantsEndpointsTests.Tenant a, string texto)
    {
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var tx = await new Flow4Tech.Infrastructure.Data.TenantDatabase(source).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(a.Id, a.Unit));
        foreach (var tabela in await TabelasAsync())
        {
            await using var command = new NpgsqlCommand($"SELECT 1 FROM {tabela} t WHERE t::text LIKE @p LIMIT 1", tx.Connection, tx.Transaction);
            command.Parameters.AddWithValue("p", "%" + texto + "%");
            if (await command.ExecuteScalarAsync() is not null)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<List<string>> ReferenciasCruzadasAsync(DoisTenantsEndpointsTests.Tenant a, HashSet<string> idsDeB, HashSet<string> enviadosPorA)
    {
        var falhas = new List<string>();
        var alvo = idsDeB.Where(id => Guid.TryParse(id, out _)).ToArray();
        var padroes = alvo.Select(id => "%" + id + "%").ToArray();
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var tx = await new Flow4Tech.Infrastructure.Data.TenantDatabase(source).BeginAsync(new Flow4Tech.Kernel.OrganizationContext(a.Id, a.Unit));
        foreach (var tabela in await TabelasAsync())
        {
            await using var command = new NpgsqlCommand($"SELECT t::text FROM {tabela} t WHERE t::text ILIKE ANY(@p)", tx.Connection, tx.Transaction);
            command.Parameters.AddWithValue("p", padroes);
            var linhas = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    linhas.Add(reader.GetString(0));
                }
            }

            foreach (var linha in linhas)
            {
                falhas.AddRange(JulgarLinha(tabela, linha, alvo, enviadosPorA).Select(id => $"table '{tabela}' of A holds a row with an id of B ({id}) that A did not send or that this table has no written reason to keep: a cross-organization reference was written. Row: {(linha.Length > 400 ? linha[..400] + "..." : linha)}"));
            }
        }

        return falhas.Distinct().ToList();
    }

    /// <summary>The ids of B found in a row of A that are not excused: excused only when the table is declared to keep what the caller sent AND A really sent that id.</summary>
    internal static List<string> JulgarLinha(string tabela, string linha, IEnumerable<string> idsDeB, ISet<string> enviadosPorA) =>
        [.. idsDeB.Where(id => linha.Contains(id, StringComparison.OrdinalIgnoreCase) && !(IsolamentoRegistro.GuardaOQueAEnviou.ContainsKey(tabela) && enviadosPorA.Contains(id)))];

    private async Task<List<string>> TabelasAsync()
    {
        await using var source = NpgsqlDataSource.Create(db.AppConnection);
        await using var command = source.CreateCommand("SELECT table_name FROM information_schema.columns WHERE table_schema = 'public' AND column_name = 'organizacao_id' AND table_name <> 'schema_migrations' ORDER BY table_name");
        var nomes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            nomes.Add(reader.GetString(0));
        }

        return nomes;
    }

    private async Task<Dictionary<string, string>> SnapshotAsync(DoisTenantsEndpointsTests.Tenant b)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tabela in (await TabelasAsync()).Except(Tecnicas))
        {
            mapa[tabela] = (await _suporte.QueryAsync(b, $"SELECT coalesce(md5(string_agg(t::text, '|' ORDER BY t::text)), '') FROM {tabela} t", r => r.GetString(0))).Single();
        }

        return mapa;
    }

    /// <summary>Waits until the outbox of the tenant has nothing left to deliver (two looks in a row), so the projections the consumers write are done and a later change is the work of A. No time window.</summary>
    private async Task DrenarAsync(DoisTenantsEndpointsTests.Tenant tenant)
    {
        var vazias = 0;
        for (var i = 0; i < 300 && vazias < 2; i++)
        {
            var pendentes = (await _suporte.QueryAsync(tenant, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL AND falhou_em IS NULL", r => r.GetInt64(0))).Single();
            vazias = pendentes == 0 ? vazias + 1 : 0;
            if (vazias < 2)
            {
                await Task.Delay(100);
            }
        }

        if (vazias < 2)
        {
            throw new InvalidOperationException("The outbox of the tenant never drained: a consumer keeps failing or writing.");
        }
    }
}

public sealed class IsolamentoPorContratoEndpointsTests(DoisTenantsDatabase db) : IClassFixture<DoisTenantsDatabase>
{
    /// <summary>A floor on how many routes carry a positive control: it can go up as seeds improve, never silently down.</summary>
    /// <summary>Routes whose positive control worked (a route that FAILS for another reason still has its control: it counts here, so the floor does not move when a known defect is open).</summary>
    private const int PisoDeProvadas = 219;

    [Fact]
    public async Task Every_route_of_the_contract_is_classified_and_no_answer_of_A_or_an_empty_organization_tells_anything_of_B()
    {
        var relatorio = await new ExecutorDeIsolamento(db).ExecutarAsync();
        var arquivo = Path.Combine(AppContext.BaseDirectory, "isolamento-por-contrato.txt");
        await File.WriteAllTextAsync(arquivo, relatorio.Texto());
        Assert.True(relatorio.Falhas.Count == 0, relatorio.Texto());
        Assert.Equal(ContratoDaApi.Carregar().Rotas.Count, relatorio.Total);
        var comControle = relatorio.Itens.Count(i => i.Veredito == RelatorioDeIsolamento.Provada);
        Assert.True(comControle >= PisoDeProvadas, $"only {comControle} routes with positive control, the floor is {PisoDeProvadas}\n" + relatorio.Texto());
    }
}

/// <summary>
/// F4-0248, sanity test (T2.3): the generator is not blind. The same suite, on a disposable database, with the RLS of some tables turned off, must go red, and for the right route each time: a read by id
/// (clientes), a list filtered by a reference (compras by fornecedor), and an aggregate that answers only numbers (the sales of the day). Tables that are organization-wide, so the RLS is their only wall
/// (the code also filters by unit elsewhere, which would hide the hole). Own class, so the broken database is this class's own container.
/// </summary>
public sealed class IsolamentoPorContratoSanidadeEndpointsTests(DoisTenantsDatabase db) : IClassFixture<DoisTenantsDatabase>
{
    private static readonly string[] Tabelas = ["clientes", "compras", "relatorio_vendas_dia", "relatorio_pagamentos", "relatorio_itens_vendidos", "relatorio_comandas", "dashboard_widgets_perfil", "importacoes_cadastros"];

    /// <summary>Per route: the table whose RLS is off for it and the failure the suite must name for that route (any of the fragments). Not just "something failed": the right route fails for the right reason.</summary>
    private static readonly (string Rota, string Tabela, string[] Falha)[] Esperadas =
    [
        ("getCliente", "clientes", ["must get exactly 404"]),
        ("listCompras", "compras", ["LEAK, A was told something of B: the answer carries the id/value"]),
        ("getVendasDoDia", "relatorio_vendas_dia", ["LEAK, A was told something of B: the answer carries the id/value"]),
        ("getWidgetsDoDashboard", "dashboard_widgets_perfil", ["LEAK, A was told something of B: the answer carries the id/value"]),
        ("importarDeClientes", "importacoes_cadastros", ["A replaying B's 'importacaoId' got"]),
    ];

    /// <summary>A failure that says the case proved nothing (B has no seed, the reference never sent): it would turn the suite red for the wrong reason. A pending seed of A is not listed: with the RLS of clientes off, A's own customer is refused as a duplicate of B's, which is the hole itself.</summary>
    private static readonly string[] FalhasVazias = ["never reached the request", "was never put in the request", "B has no seed"];

    [Fact]
    public async Task With_the_row_level_security_of_tables_turned_off_the_generated_suite_turns_red_on_the_right_routes()
    {
        // Turned off before anything is seeded: rows of a previous run would otherwise be visible.
        await using (var source = NpgsqlDataSource.Create(db.OwnerConnection))
        {
            foreach (var tabela in Tabelas)
            {
                await using var command = source.CreateCommand($"ALTER TABLE {tabela} NO FORCE ROW LEVEL SECURITY; ALTER TABLE {tabela} DISABLE ROW LEVEL SECURITY");
                await command.ExecuteNonQueryAsync();
            }
        }

        var rotas = Esperadas.Select(e => e.Rota).ToHashSet(StringComparer.Ordinal);
        var quebrado = await new ExecutorDeIsolamento(db).ExecutarAsync(rota => rotas.Contains(rota.Id));

        var semAFalhaEsperada = Esperadas
            .Where(e => !quebrado.Falhas.Any(f => f.Contains($"({e.Rota})", StringComparison.Ordinal) && e.Falha.Any(x => f.Contains(x, StringComparison.Ordinal))))
            .Select(e => $"{e.Rota} (table {e.Tabela}: expected a failure with one of [{string.Join(" | ", e.Falha)}])");
        var vazias = quebrado.Falhas.Where(f => FalhasVazias.Any(x => f.Contains(x, StringComparison.Ordinal))).ToList();

        Assert.True(!semAFalhaEsperada.Any(), $"routes that stayed green (or failed for another reason) with their table open: {string.Join("; ", semAFalhaEsperada)}\n" + quebrado.Texto());
        Assert.True(vazias.Count == 0, $"the sanity run failed because a case proved nothing, not because of the open table:\n{string.Join('\n', vazias)}");
    }
}
