using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Flow4Tech.Carga;

internal sealed record ConfiguracaoDeCarga(string DonoUrl, string AppUrl, string Senha, string Saida, PerfilDeVolume Perfil, bool Escrever, string? ApiParaReconstruir);

/// <summary>
/// Volume data for the load tests (F4-0252, docs/runbooks/carga.md). Commands: <c>gerar</c> (houses, people, catalog and the history of the profile; repeatable, skips what is there) and
/// <c>verificar</c> (the checks, optionally the real rebuild of the read base). Configuration: environment variables only (CARGA_OWNER_URL, CARGA_APP_URL, CARGA_PASSWORD, CARGA_OUT).
/// It refuses any database that is not local, before opening a connection. Exit code: 0 ok, 1 a check failed, 2 refused or wrong usage.
/// </summary>
internal static class CargaMain
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        try
        {
            var comando = args.Length > 0 ? args[0] : string.Empty;
            var opcoes = Opcoes(args.Skip(1));
            return comando switch
            {
                "gerar" => await ExecutarAsync(Configuracao(opcoes, escrever: true)),
                "verificar" => await ExecutarAsync(Configuracao(opcoes, escrever: false)),
                "cozinha" => await ServicoDaCozinhaAsync(Configuracao(opcoes, escrever: true), opcoes),
                "fila" => await FilaDoOutbox.AmostrarAsync(Configuracao(opcoes, escrever: false), int.Parse(opcoes.GetValueOrDefault("intervalo", "5"), CultureInfo.InvariantCulture)),
                _ => Uso(),
            };
        }
        catch (BancoNaoLocalException erro)
        {
            await Console.Error.WriteLineAsync(erro.Message);
            return 2;
        }
    }

    private static int Uso()
    {
        Console.Error.WriteLine("usage: gerar|verificar|fila|cozinha --perfil pequeno|completo [--ate yyyy-MM-dd] [--semente n] [--reconstruir http://api:8080] [--api http://api:8080 --horas 3 --minutos 15]");
        return 2;
    }

    private static Dictionary<string, string> Opcoes(IEnumerable<string> args)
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

    private static ConfiguracaoDeCarga Configuracao(Dictionary<string, string> opcoes, bool escrever)
    {
        var ate = opcoes.TryGetValue("ate", out var texto) ? DateOnly.ParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture) : CurvaDeVolume.DiaOperacional(DateTimeOffset.UtcNow).AddDays(-1);
        var perfil = PerfilDeVolume.Por(opcoes.GetValueOrDefault("perfil", "pequeno"), ate, opcoes.TryGetValue("semente", out var semente) ? int.Parse(semente, CultureInfo.InvariantCulture) : null);
        return new ConfiguracaoDeCarga(
            Exigida("CARGA_OWNER_URL"),
            Exigida("CARGA_APP_URL"),
            Exigida("CARGA_PASSWORD"),
            Environment.GetEnvironmentVariable("CARGA_OUT") is { Length: > 0 } saida ? saida : "out",
            perfil,
            escrever,
            opcoes.TryGetValue("reconstruir", out var api) && api != "true" ? api : null);
    }

    /// <summary>The kitchen exit criterion (F4-0334) in the first house of the profile, against a running API. Exit code 1 when a target or a check fails.</summary>
    private static async Task<int> ServicoDaCozinhaAsync(ConfiguracaoDeCarga configuracao, Dictionary<string, string> opcoes)
    {
        var ritmo = new RitmoDoServico(double.Parse(opcoes.GetValueOrDefault("horas", "3"), CultureInfo.InvariantCulture), 300, 0.4, double.Parse(opcoes.GetValueOrDefault("minutos", "15"), CultureInfo.InvariantCulture));
        await using var banco = BancoDeCarga.Abrir(configuracao.DonoUrl, configuracao.AppUrl);
        await using var semeador = new SemeadorDaCasa(banco, configuracao.Senha);
        var casa = await semeador.SemearAsync(configuracao.Perfil, configuracao.Perfil.Organizacoes[0], configuracao.AppUrl);
        using var http = new HttpClient { BaseAddress = new Uri(opcoes.GetValueOrDefault("api", "http://api:8080")), Timeout = TimeSpan.FromMinutes(10) };
        using var servico = new ServicoDaCozinha(banco, casa, configuracao.Senha, http, ritmo);
        var resultado = await servico.RodarAsync(CancellationToken.None);
        Directory.CreateDirectory(configuracao.Saida);
        await File.WriteAllTextAsync(Path.Combine(configuracao.Saida, "cozinha.md"), resultado.EmMarkdown());
        Console.WriteLine(resultado.EmMarkdown());
        return resultado.Ok ? 0 : 1;
    }

    /// <summary>Seeds (when asked), writes the history (when asked) and runs the checks. Refuses a database that is not local before connecting.</summary>
    internal static async Task<int> ExecutarAsync(ConfiguracaoDeCarga configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var (donoUrl, appUrl, senha, saida, perfil, escrever, api) = configuracao;
        await using var banco = BancoDeCarga.Abrir(donoUrl, appUrl);
        await using var semeador = new SemeadorDaCasa(banco, senha);
        var relogio = Stopwatch.StartNew();
        Console.WriteLine($"carga: perfil {perfil.Nome}, semente {perfil.Semente}, {perfil.Dias} dias ate {perfil.UltimoDia:yyyy-MM-dd}, gerador v{PerfilDeVolume.VersaoDoGerador}");
        var casas = new List<(CasaSemeada Casa, ContextoDeGeracao Contexto)>();
        foreach (var organizacao in perfil.Organizacoes)
        {
            var casa = await semeador.SemearAsync(perfil, organizacao, appUrl);
            casas.Add((casa, new ContextoDeGeracao(perfil, casa.Catalogo, casa.Pessoas, casa.Metodos)));
            Console.WriteLine($"  {organizacao.Nome}: catalogo e pessoas prontos ({relogio.Elapsed.TotalSeconds:F0}s)");
        }

        var escritor = new EscritorDeHistorico(banco);
        var totais = new List<TotaisDaCasa>();
        foreach (var (_, contexto) in casas)
        {
            totais.Add(await EsperadoOuEscreverAsync(escritor, contexto, escrever));
        }

        var financeiro = new HistoricoFinanceiro(banco);
        if (escrever)
        {
            foreach (var (casa, _) in casas)
            {
                await financeiro.EscreverAsync(perfil, casa, semeador.Servicos(appUrl));
                Console.WriteLine($"  {casa.Catalogo.Casa.Nome}: financeiro e meses fechados ({relogio.Elapsed.TotalSeconds:F0}s)");
            }
        }

        var verificador = new Verificador(banco);
        var verificacoes = new List<Verificacao>();
        for (var i = 0; i < casas.Count; i++)
        {
            verificacoes.AddRange(await verificador.VerificarAsync(casas[i].Contexto, totais[i]));
            verificacoes.AddRange(await financeiro.VerificarAsync(perfil, casas[i].Casa));
            if (api is not null)
            {
                verificacoes.AddRange(await verificador.ReconstruirEComparar(casas[i].Casa, api, senha));
            }
        }

        Directory.CreateDirectory(saida);
        await File.WriteAllTextAsync(Path.Combine(saida, "carga-volume.json"), JsonSerializer.Serialize(Descricao(perfil, casas.Select(c => c.Casa).ToList(), totais, senha), Json));
        await File.WriteAllTextAsync(Path.Combine(saida, "carga-verificacoes.json"), JsonSerializer.Serialize(verificacoes, Json));
        var falhas = verificacoes.Where(v => !v.Ok).ToList();
        Console.WriteLine($"verificacoes: {verificacoes.Count - falhas.Count}/{verificacoes.Count} ok em {relogio.Elapsed.TotalSeconds:F0}s");
        foreach (var v in falhas)
        {
            await Console.Error.WriteLineAsync($"  FALHOU [{v.Casa}] {v.Nome}: esperado {v.Esperado}, obtido {v.Obtido}");
        }

        return falhas.Count == 0 ? 0 : 1;
    }

    private static async Task<TotaisDaCasa> EsperadoOuEscreverAsync(EscritorDeHistorico escritor, ContextoDeGeracao contexto, bool escrever)
    {
        if (escrever)
        {
            return await escritor.EscreverAsync(contexto, Console.WriteLine);
        }

        // verify only: the expected figures come from regenerating the days (pure, no database).
        var perfil = contexto.Perfil;
        var dias = Enumerable.Range(0, perfil.Dias).Select(d => GeradorDeDia.Gerar(contexto, d)).ToList();
        return new TotaisDaCasa(
            dias.Sum(d => d.Comandas.Count),
            dias.Sum(d => d.Comandas.Count(c => c.Fechada)),
            dias.Sum(d => d.Comandas.Count(c => !c.Fechada)),
            dias.Sum(d => d.Comandas.Sum(c => c.Rodadas.Sum(r => r.Itens.Count))),
            dias.Sum(d => d.Comandas.Sum(c => c.Rodadas.Sum(r => r.Itens.Count(i => i.Cancelado)))),
            dias.Sum(d => d.Comandas.Sum(c => c.Pagamentos.Count)),
            dias.Sum(d => d.Eventos.Count),
            dias.Sum(d => d.Turnos.Count),
            dias.Sum(d => d.Comandas.Where(c => c.Fechada).Sum(c => c.Total)),
            dias.Sum(d => d.Comandas.Sum(c => c.Pagamentos.Sum(p => p.Aplicado))),
            dias.Max(d => d.Comandas.Count),
            perfil.Dias);
    }

    private static object Descricao(PerfilDeVolume perfil, List<CasaSemeada> casas, List<TotaisDaCasa> totais, string senha)
    {
        var resumo = casas.Select((c, i) => new
        {
            indice = c.Catalogo.Casa.Indice,
            nome = c.Catalogo.Casa.Nome,
            organizacaoId = c.Catalogo.OrganizacaoId,
            unidadeId = c.Catalogo.UnidadeId,
            dono = c.EmailDoDono,
            garcons = c.UsuariosDosGarcons,
            caixas = c.UsuariosDosCaixas,
            produtos = c.Catalogo.Produtos.Select(p => new { id = p.Id, preco = p.PrecoCentavos }),
            mesas = c.Catalogo.Mesas.Select(m => m.Id),
            comandas = totais[i].Comandas,
            fechadas = totais[i].Fechadas,
            canceladas = totais[i].Canceladas,
            itens = totais[i].Itens,
            pagamentos = totais[i].Pagamentos,
            eventos = totais[i].Eventos,
            maximoNoDia = totais[i].MaximoNoDia,
            ticketMedioCentavos = totais[i].Fechadas == 0 ? 0 : totais[i].TotalFechado / totais[i].Fechadas,
            taxaDeCancelamento = totais[i].Comandas == 0 ? 0 : (double)totais[i].Canceladas / totais[i].Comandas,
            digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, perfil.Dias).Select(d => GeradorDeDia.Gerar(new ContextoDeGeracao(perfil, c.Catalogo, c.Pessoas, c.Metodos), d).Digest()))))),
        });
        return new
        {
            versaoDoGerador = PerfilDeVolume.VersaoDoGerador,
            perfil = perfil.Nome,
            semente = perfil.Semente,
            ultimoDia = perfil.UltimoDia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dias = perfil.Dias,
            senha,
            casas = resumo,
        };
    }

    private static string Exigida(string nome) =>
        Environment.GetEnvironmentVariable(nome) is { Length: > 0 } valor ? valor : throw new InvalidOperationException($"Set the environment variable {nome} (docs/runbooks/carga.md).");
}
