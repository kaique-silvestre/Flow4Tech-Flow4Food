using Flow4Tech.Legado;

namespace Flow4Tech.Legado.Tests;

/// <summary>The command line as a person runs it: arguments and environment variables in, exit code and the two output streams out.</summary>
internal sealed record Execucao(int Codigo, string Saida, string Erro)
{
    public static readonly DateTimeOffset Agora = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    public static async Task<Execucao> RodarAsync(string[] args, IReadOnlyDictionary<string, string?> ambiente)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(ambiente);
        await using var saida = new StringWriter();
        await using var erro = new StringWriter();
        var codigo = await LegadoMain.ExecutarAsync(args, nome => ambiente.GetValueOrDefault(nome), saida, erro, Agora);
        return new Execucao(codigo, saida.ToString(), erro.ToString());
    }

    public static Dictionary<string, string?> Ambiente(string antigo, string? novo = null) => new() { ["LEGADO_DATABASE_URL"] = antigo, ["NOVO_DATABASE_URL"] = novo };

    public static string[] Extrair(string pasta, bool anonimizar, string banco, params string[] extras) =>
        ["extrair", "--saida", pasta, "--tenant", "4", "--hoje", "2026-12-18", "--copia-restaurada", banco, .. (anonimizar ? new[] { "--anonimizar" } : []), .. extras];

    public static string[] Conferir(string extracao, string pasta, Guid organizacao, Guid unidade, string banco, params string[] extras) =>
        ["conferir", "--extracao", extracao, "--saida", pasta, "--organizacao", organizacao.ToString("D"), "--unidade", unidade.ToString("D"), "--copia-restaurada", banco, .. extras];
}

internal sealed class PastaTemporaria : IDisposable
{
    public PastaTemporaria() => Caminho = Path.Combine(Path.GetTempPath(), "legado-" + Guid.NewGuid().ToString("N"));

    public string Caminho { get; }

    public string Em(string nome) => Path.Combine(Caminho, nome);

    public string Ler(string pasta, string nome) => File.ReadAllText(Path.Combine(Caminho, pasta, nome)).Replace("\r\n", "\n", StringComparison.Ordinal);

    public IEnumerable<string> Arquivos(string pasta) => Directory.EnumerateFiles(Path.Combine(Caminho, pasta));

    public void Dispose()
    {
        if (Directory.Exists(Caminho))
        {
            Directory.Delete(Caminho, true);
        }
    }
}
