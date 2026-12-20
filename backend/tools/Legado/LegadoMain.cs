using System.Globalization;

namespace Flow4Tech.Legado;

/// <summary>
/// Disposable console that gets the data of ONE tenant out of a restored copy of the old database and checks the load (docs/runbooks/migracao.md). Commands: <c>extrair</c> (sheets for the product's importers,
/// lists to type, the pending list and the id mapping) and <c>conferir</c> (counts and sums, old against new). Configuration of secrets: environment variables only (LEGADO_DATABASE_URL, NOVO_DATABASE_URL), never
/// printed. The old database is opened read-only by the database itself and the new one is never written. Exit code: 0 ok, 1 the reconciliation found a divergence, 2 wrong usage or an error.
/// </summary>
internal static class LegadoMain
{
    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return await ExecutarAsync(args, Environment.GetEnvironmentVariable, Console.Out, Console.Error, DateTimeOffset.UtcNow);
    }

    internal static async Task<int> ExecutarAsync(string[] args, Func<string, string?> ambiente, TextWriter saida, TextWriter erro, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(ambiente);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erro);
        var etapa = new Etapa();
        try
        {
            var comando = args.Length > 0 ? args[0] : string.Empty;
            var opcoes = Ler(args.Skip(1));
            return comando switch
            {
                "extrair" => await ExtrairAsync(opcoes, ambiente, saida, agora, etapa),
                "conferir" => await ConferirAsync(opcoes, ambiente, saida, agora, etapa),
                _ => await Uso(erro),
            };
        }
        catch (ErroDeUsoException falha)
        {
            await erro.WriteLineAsync("Erro: " + Conexao.Esconder(falha.Message, [ambiente("LEGADO_DATABASE_URL"), ambiente("NOVO_DATABASE_URL")]));
            return 2;
        }
        catch (Npgsql.PostgresException falha)
        {
            // Never the database's own text: it can carry a value from a row.
            await erro.WriteLineAsync($"Erro do banco: SQLSTATE {falha.SqlState} na etapa \"{etapa.Nome}\".");
            return 2;
        }
        catch (Exception falha) when (falha is not OperationCanceledException)
        {
            await erro.WriteLineAsync($"Erro inesperado ({falha.GetType().Name}) na etapa \"{etapa.Nome}\"; o texto do erro não é impresso porque pode conter dados.");
            return 2;
        }
    }

    private sealed class Etapa
    {
        public string Nome { get; set; } = "início";
    }

    private static string PluralDoStatus(string status) => status switch
    {
        "FECHADA" => "fechadas",
        "CANCELADA" => "canceladas",
        "ABERTA" => "abertas",
        "REABERTA" => "reabertas",
        _ => "desconhecidas",
    };

    private static async Task<int> Uso(TextWriter erro)
    {
        await erro.WriteLineAsync("uso: extrair --saida <pasta> --copia-restaurada <nome do banco> [--tenant 4] [--anonimizar] [--fuso America/Sao_Paulo] [--virada 05:00] [--fuso-do-banco UTC] [--hoje aaaa-mm-dd] [--max-linhas 2000] [--max-bytes 1000000]");
        await erro.WriteLineAsync("     conferir --extracao <pasta> --saida <pasta> --organizacao <guid> --unidade <guid> --copia-restaurada <nome do banco> [--confirmadas <arquivo entidade;item>] [--fuso America/Sao_Paulo] [--virada 05:00] [--fuso-do-banco UTC] (fuso, virada e fuso do banco iguais aos da extração)");
        await erro.WriteLineAsync("segredos por variável de ambiente: LEGADO_DATABASE_URL (cópia restaurada do antigo), NOVO_DATABASE_URL (conferir). saída: 0 ok, 1 divergência, 2 erro, 3 itens digitados sem confirmação");
        return 2;
    }

    private static Dictionary<string, string> Ler(IEnumerable<string> args)
    {
        var lista = args.ToList();
        var opcoes = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < lista.Count; i++)
        {
            if (lista[i].StartsWith("--", StringComparison.Ordinal))
            {
                opcoes[lista[i][2..]] = i + 1 < lista.Count && !lista[i + 1].StartsWith("--", StringComparison.Ordinal) ? lista[++i] : "true";
            }
        }

        return opcoes;
    }

    private static string Exigida(Dictionary<string, string> opcoes, string nome) =>
        opcoes.TryGetValue(nome, out var valor) && valor != "true" ? valor : throw new ErroDeUsoException($"Falta --{nome}.");

    private static string Segredo(Func<string, string?> ambiente, string nome) =>
        ambiente(nome) is { Length: > 0 } valor ? valor : throw new ErroDeUsoException($"Falta a variável de ambiente {nome}.");

    private static async Task<int> ExtrairAsync(Dictionary<string, string> opcoes, Func<string, string?> ambiente, TextWriter saida, DateTimeOffset agora, Etapa etapa)
    {
        var pasta = Exigida(opcoes, "saida");
        var tenant = opcoes.TryGetValue("tenant", out var texto) ? long.Parse(texto, CultureInfo.InvariantCulture) : 4;
        var anonimizar = opcoes.ContainsKey("anonimizar");
        var regras = Regras.Ler(opcoes, agora);
        var copia = Exigida(opcoes, "copia-restaurada");
        etapa.Nome = "abrir o banco antigo";
        await using var banco = await BancoAntigo.AbrirAsync(Segredo(ambiente, "LEGADO_DATABASE_URL"), tenant, ambiente, copia);
        etapa.Nome = "ler o banco antigo";
        var dados = await banco.LerTudoAsync();
        etapa.Nome = "contar as tabelas do antigo";
        var naoMigrado = await TabelasConhecidas.ContarAsync(banco);
        etapa.Nome = "planejar";
        var plano = Planejador.Planejar(dados, regras, new Rotulos(anonimizar));
        etapa.Nome = "escrever os arquivos";
        var arquivos = Escritor.Escrever(pasta, plano, regras, naoMigrado);
        Escritor.EscreverResumo(pasta, tenant, anonimizar, regras, plano, arquivos);
        await saida.WriteLineAsync($"Extração do tenant {tenant}{(anonimizar ? " (anonimizada)" : string.Empty)} em {pasta}");
        foreach (var entidade in Entidades.Todas)
        {
            var enviados = plano.Mapa.Count(m => m.Entidade == entidade && m.Enviado);
            var total = plano.Mapa.Count(m => m.Entidade == entidade);
            await saida.WriteLineAsync($"  {entidade}: {enviados} de {total} enviados");
        }

        await saida.WriteLineAsync($"  fuso {regras.Fuso}, virada {regras.Virada:HH\\:mm}, fuso do banco {regras.FusoDoBanco} (confira com algumas comandas conhecidas)");
        await saida.WriteLineAsync($"  arredondamentos: {plano.Arredondamentos.Count} caso(s), diferença total {Texto.Numero(plano.Arredondamentos.Sum(a => a.Diferenca))} reais (arredondamentos.csv)");
        var cancelada = plano.ComandasPorStatus.FirstOrDefault(x => x.Status == "CANCELADA");
        await saida.WriteLineAsync($"  comandas: {string.Join(", ", plano.ComandasPorStatus.Select(x => $"{PluralDoStatus(x.Status)}: {x.Quantidade}"))}; canceladas: {cancelada?.Quantidade ?? 0} (soma {Texto.Reais(cancelada?.TotalCentavos ?? 0)}, declaradas em nao-migrado.csv)");
        foreach (var tabela in naoMigrado.Where(t => t.Destino == "nao-classificada"))
        {
            await saida.WriteLineAsync($"  ATENÇÃO tabela desconhecida: {tabela.Tabela} ({TabelasConhecidas.Linhas(tabela.Linhas)} linha(s) do tenant): veja nao-migrado.csv");
        }

        var diasComTaxa = plano.PagamentosPorDia.Count(x => x.SomaDosTotais != x.SomaDosPagamentos);
        await saida.WriteLineAsync($"  dias com pagamentos diferentes do total: {diasComTaxa} de {plano.PagamentosPorDia.Count} (taxa de serviço, gorjeta, troco; historico-pagamentos-por-dia.csv)");
        await saida.WriteLineAsync($"  pendências: {plano.Pendencias.Count(p => p.Situacao == Situacoes.NaoEnviado)} fora das planilhas, {plano.Pendencias.Count(p => p.Situacao == Situacoes.EnviadoComAviso)} com aviso (pendencias.csv)");
        await saida.WriteLineAsync($"  arquivos: {arquivos.Count} (ordem de carga em resumo.json)");
        return 0;
    }

    private static async Task<int> ConferirAsync(Dictionary<string, string> opcoes, Func<string, string?> ambiente, TextWriter saida, DateTimeOffset agora, Etapa etapa)
    {
        var extracao = Exigida(opcoes, "extracao");
        var pasta = Exigida(opcoes, "saida");
        var organizacao = Guid.Parse(Exigida(opcoes, "organizacao"));
        var unidade = Guid.Parse(Exigida(opcoes, "unidade"));
        var copia = Exigida(opcoes, "copia-restaurada");
        var regras = Regras.Ler(opcoes, agora);
        etapa.Nome = "ler o resumo da extração";
        long tenant;
        using (var resumo = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(extracao, "resumo.json"))))
        {
            tenant = resumo.RootElement.GetProperty("tenant").GetInt64();
        }

        var confirmadas = new HashSet<string>(StringComparer.Ordinal);
        if (opcoes.TryGetValue("confirmadas", out var arquivoDeConfirmadas) && arquivoDeConfirmadas != "true")
        {
            etapa.Nome = "ler as confirmações";
            foreach (var linha in Csv.Ler(await File.ReadAllTextAsync(arquivoDeConfirmadas)).Skip(1).Where(l => l.Length >= 2))
            {
                _ = confirmadas.Add(linha[0].Trim() + "|" + Texto.Chave(Texto.Desfazer(linha[1])));
            }
        }

        var urlAntigo = Segredo(ambiente, "LEGADO_DATABASE_URL");
        var urlNovo = Segredo(ambiente, "NOVO_DATABASE_URL");
        if (Conexao.MesmoBanco(Conexao.Construir(urlAntigo), Conexao.Construir(urlNovo)))
        {
            throw new ErroDeUsoException("As conexões do antigo e do novo apontam para o mesmo banco: recusado.");
        }

        etapa.Nome = "ler o banco novo";
        var novo = await BancoNovo.LerAsync(urlNovo, organizacao, unidade);
        etapa.Nome = "abrir o banco antigo";
        await using var banco = await BancoAntigo.AbrirAsync(urlAntigo, tenant, ambiente, copia);
        etapa.Nome = "conferir";
        var resultado = await Conferencia.ExecutarAsync(extracao, banco, novo, regras, confirmadas);
        etapa.Nome = "escrever os arquivos";
        Conferencia.Escrever(pasta, resultado);
        await saida.WriteLineAsync($"Conferência (antigo - pendências - novo); fuso {regras.Fuso}, virada {regras.Virada:HH\\:mm}, fuso do banco {regras.FusoDoBanco}:");
        foreach (var l in resultado.Linhas)
        {
            await saida.WriteLineAsync($"  {l.Entidade} {l.Medida}: antigo {l.Antigo}, pendentes {l.Pendentes}, esperado {l.Esperado}, novo {l.Novo}, diferença {l.Diferenca}");
        }

        foreach (var informacao in resultado.Informacoes)
        {
            await saida.WriteLineAsync("  " + informacao);
        }

        foreach (var d in resultado.Divergencias)
        {
            await saida.WriteLineAsync($"  DIVERGÊNCIA {d.Entidade} {d.Chave} [{d.Tipo}]: {d.Causa} (antigo {d.Antigo}, novo {d.Novo})");
        }

        foreach (var a in resultado.AConfirmar)
        {
            await saida.WriteLineAsync($"  A CONFIRMAR {a.Entidade} \"{a.Item}\": digitado à mão, novo {a.ValorNovo}, antigo {a.ValorAntigo}. Liste em um arquivo (entidade;item) e passe --confirmadas.");
        }

        if (resultado.Divergencias.Count > 0)
        {
            await saida.WriteLineAsync($"NÃO fechou: {resultado.Divergencias.Count} divergência(s) em divergencias.csv.");
            return 1;
        }

        if (resultado.AConfirmar.Count > 0)
        {
            await saida.WriteLineAsync($"NÃO fechou: {resultado.AConfirmar.Count} item(ns) digitado(s) à mão sem confirmação (a-confirmar.csv). Sem divergência de valor, mas o operador precisa confirmar.");
            return 3;
        }

        await saida.WriteLineAsync("Fechou com diferença zero.");
        return 0;
    }
}
