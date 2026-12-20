using System.Diagnostics;
using System.Net;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>Runs only with F4_MEDIR_FICHAS=1 (a measurement of the recipes lock, not a gate: a clock limit would be flaky on a busy machine). Result lines go to F4_MEDIR_FICHAS_OUT when set.</summary>
public sealed class MedicaoDeFichasFactAttribute : FactAttribute
{
    public MedicaoDeFichasFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("F4_MEDIR_FICHAS") != "1")
        {
            Skip = "set F4_MEDIR_FICHAS=1 to measure";
        }
    }
}

/// <summary>
/// F4-0253: how long the import of recipes holds the recipes lock, the one a sale waits for. Seen from OUTSIDE, as a launch would: a second connection asks for the shared mode of the same lock every
/// couple of milliseconds; the lock-held time is from the first refusal to the last one of that request (resolution a few milliseconds). Total time is the HTTP call.
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private const int MedicaoProdutos = 2000;

    [MedicaoDeFichasFact]
    public async Task Measures_the_recipes_lock_held_by_the_import_and_by_its_undo()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var categoria = Guid.NewGuid();
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await Exec(tx, "INSERT INTO categorias (id, organizacao_id, nome, criada_em, atualizada_em) VALUES (@c, @o, 'Pratos', now(), now())", ("c", categoria), ("o", OrgA));
            await Exec(tx, $"INSERT INTO produtos (id, organizacao_id, categoria_id, codigo, nome, preco_centavos, criado_em, atualizado_em) SELECT gen_random_uuid(), @o, @c, 'P' || i, 'Produto ' || lpad(i::text, 4, '0'), 1000, now(), now() FROM generate_series(0, {MedicaoProdutos - 1}) i", ("o", OrgA), ("c", categoria));
        });
        var insumos = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            var nome = $"Insumo {i}";
            _ = await InsumoComSaldoAsync(client, tokens.Dono, nome, 1000m, 5000);
            insumos.Add(nome);
        }

        static string Planilha(int produtos, IReadOnlyList<string> itens, int deslocamento = 0) => FichasCabecalho + string.Concat(Enumerable.Range(0, produtos).SelectMany(p => itens.Select((n, k) => $"Produto {p:0000};{n};{((p + k + deslocamento) % 9) + 1};g\r\n")));

        var token = tokens.Dono;
        await MedirAsync(client, token, "A: cria 400 produtos x 5 itens (2.000 linhas)", Planilha(400, insumos));
        await MedirAsync(client, token, "B: cria 2.000 produtos x 1 item (2.000 linhas)", Planilha(MedicaoProdutos, insumos.Take(1).ToList()));

        // C: replaces recipes that already exist (the first apply, unmeasured, creates them; the second replaces every quantity).
        var um = insumos.Take(1).ToList();
        _ = await FiApplyAsync(client, token, Planilha(MedicaoProdutos, um));
        await MedirAsync(client, token, "C: SUBSTITUI 2.000 fichas existentes (1 item cada)", Planilha(MedicaoProdutos, um, 3));

        // D: the undo with 100,000 sold lines in itens_comanda (frozen with a quantity, no consumption rows: they are read by the undo's sale check but never block it).
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            var (comanda, rodada) = (Guid.NewGuid(), Guid.NewGuid());
            await Exec(tx, "INSERT INTO comandas (id, organizacao_id, unidade_id, dia_operacional, numero, identificacao, garcom_id, aberta_em, taxa_servico_percentual) VALUES (@c, @o, @u, current_date, 1, 'Carga', @g, now(), 10)", ("c", comanda), ("o", OrgA), ("u", UnitA), ("g", DonoA));
            await Exec(tx, "INSERT INTO rodadas (id, organizacao_id, unidade_id, comanda_id, enviada_por, enviada_em, comanda_versao) VALUES (@r, @o, @u, @c, @g, now(), 2)", ("r", rodada), ("o", OrgA), ("u", UnitA), ("c", comanda), ("g", DonoA));
            await Exec(tx, "INSERT INTO itens_comanda (id, organizacao_id, comanda_id, rodada_id, posicao, produto_id, produto_nome, preco_centavos, quantidade, ficha_quantidade, custo_centavos, custo_completo) SELECT gen_random_uuid(), @o, @c, @r, g, p.id, 'Produto', 1000, 1, 1, 100, true FROM generate_series(1, 100000) g JOIN (SELECT id, row_number() OVER (ORDER BY id) - 1 AS n FROM produtos) p ON p.n = g % 2000", ("o", OrgA), ("c", comanda), ("r", rodada));
        });
        await MedirAsync(client, token, "D: SUBSTITUI 2.000 fichas e desfaz com 100.000 linhas vendidas em itens_comanda", Planilha(MedicaoProdutos, um, 5));
    }

    private async Task MedirAsync(HttpClient client, string token, string cenario, string planilha)
    {
        var id = Guid.NewGuid();
        var aplicar = await ComSondaAsync(() => FiApplyAsync(client, token, planilha, id: id));
        var desfazer = await ComSondaAsync(async () => _ = await FiBodyAsync<FiDesfeita>(await SendAsync(client, HttpMethod.Post, $"{FichasImp}/{id}/desfazer", token), HttpStatusCode.OK));
        Registrar($"{cenario}: aplicar total {aplicar.Total.TotalMilliseconds:F0} ms, trava presa {aplicar.Trava.TotalMilliseconds:F0} ms; desfazer total {desfazer.Total.TotalMilliseconds:F0} ms, trava presa {desfazer.Trava.TotalMilliseconds:F0} ms");
    }

    private async Task<(TimeSpan Total, TimeSpan Trava)> ComSondaAsync(Func<Task> acao)
    {
        await using var conexao = new NpgsqlConnection(_appConnection);
        await conexao.OpenAsync();
        using var parar = new CancellationTokenSource();
        var primeira = (long?)null;
        var ultima = 0L;
        var sonda = Task.Run(async () =>
        {
            while (!parar.IsCancellationRequested)
            {
                await using var comando = new NpgsqlCommand("SELECT pg_try_advisory_lock_shared(hashtextextended(@k, 0))", conexao);
                _ = comando.Parameters.AddWithValue("k", $"fichas:{OrgA:D}");
                if ((bool)(await comando.ExecuteScalarAsync())!)
                {
                    await using var solta = new NpgsqlCommand("SELECT pg_advisory_unlock_shared(hashtextextended(@k, 0))", conexao);
                    _ = solta.Parameters.AddWithValue("k", $"fichas:{OrgA:D}");
                    _ = await solta.ExecuteScalarAsync();
                }
                else
                {
                    primeira ??= Stopwatch.GetTimestamp();
                    ultima = Stopwatch.GetTimestamp();
                }

                await Task.Delay(2);
            }
        });
        var relogio = Stopwatch.StartNew();
        await acao();
        var total = relogio.Elapsed;
        await parar.CancelAsync();
        await sonda;
        return (total, primeira is { } p ? Stopwatch.GetElapsedTime(p, ultima) : TimeSpan.Zero);
    }

    private static void Registrar(string linha)
    {
        Console.WriteLine(linha);
        if (Environment.GetEnvironmentVariable("F4_MEDIR_FICHAS_OUT") is { Length: > 0 } caminho)
        {
            File.AppendAllText(caminho, linha + Environment.NewLine);
        }
    }
}
