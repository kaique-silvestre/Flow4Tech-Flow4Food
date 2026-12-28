namespace Flow4Tech.Assistente.Domain;

public enum EstadoDaTroca
{
    /// <summary>The answer is being written.</summary>
    Andamento,

    Completa,

    /// <summary>Stopped by the person, cut by the size limit, or left behind by a page that closed or a server that went down.</summary>
    Interrompida,

    /// <summary>The provider said no or went away: see the failure.</summary>
    Falhou,
}

/// <summary>A question and its answer. <see cref="Telas"/>: the addresses of the screens offered with it. <see cref="Falha"/>: a stable code, only when it failed.</summary>
public sealed record Troca(Guid Id, string Pergunta, string Resposta, IReadOnlyList<string> Telas, EstadoDaTroca Estado, string? Falha, DateTimeOffset CriadaEm);

public sealed record Conversa(Guid Id, string Titulo, DateTimeOffset UsadaEm);

/// <summary>The pure rules of a conversation: no database, no network.</summary>
public static class RegrasDaConversa
{
    public const int TamanhoDaPergunta = 2000;

    public const int TamanhoDoTitulo = 80;

    /// <summary>What is kept of one answer; the provider's own limit comes first.</summary>
    public const int TamanhoDaResposta = 40_000;

    /// <summary>How much of the past goes with a new question.</summary>
    public const int TrocasEnviadas = 10;

    public const int TextoEnviado = 24_000;

    public const int FerramentasPorPergunta = 8;

    /// <summary>The longest an answer may take, from the question to the last word.</summary>
    public static readonly TimeSpan PrazoDaResposta = TimeSpan.FromMinutes(4);

    /// <summary>An answer "being written" for longer than this has nobody writing it.</summary>
    public static readonly TimeSpan Abandonada = PrazoDaResposta + TimeSpan.FromMinutes(1);

    /// <summary>The question as it is kept and sent, or null when there is none or it is too long. Control characters go away (the database refuses some), line breaks stay.</summary>
    public static string? Ler(string? digitada)
    {
        var texto = digitada is null ? "" : new string([.. digitada.ReplaceLineEndings("\n").Where(c => c is '\n' or '\t' || !char.IsControl(c))]).Trim();
        return texto.Length is > 0 and <= TamanhoDaPergunta ? texto : null;
    }

    /// <summary>The first line of the first question, short enough for a list and never cut in the middle of a character.</summary>
    public static string Titulo(string pergunta)
    {
        ArgumentNullException.ThrowIfNull(pergunta);
        var linha = pergunta.Split('\n', 2)[0].Trim();
        if (linha.Length <= TamanhoDoTitulo)
        {
            return linha;
        }

        var fim = TamanhoDoTitulo - 1;
        return (char.IsHighSurrogate(linha[fim - 1]) ? linha[..(fim - 1)] : linha[..fim]).TrimEnd() + "…";
    }

    /// <summary>The state as a reader sees it: an answer nobody is writing any more was interrupted.</summary>
    public static EstadoDaTroca Estado(EstadoDaTroca gravado, DateTimeOffset criadaEm, DateTimeOffset agora) =>
        gravado == EstadoDaTroca.Andamento && agora - criadaEm > Abandonada ? EstadoDaTroca.Interrompida : gravado;

    /// <summary>The part of the past that goes with a new question, oldest first: the latest exchanges that got an answer, up to a number and a size.</summary>
    public static IReadOnlyList<Troca> Lembrar(IReadOnlyList<Troca> trocas)
    {
        ArgumentNullException.ThrowIfNull(trocas);
        var lembradas = new List<Troca>();
        var tamanho = 0;
        foreach (var troca in trocas.Reverse().Where(t => !string.IsNullOrWhiteSpace(t.Resposta)))
        {
            tamanho += troca.Pergunta.Length + troca.Resposta.Length;
            if (lembradas.Count == TrocasEnviadas || tamanho > TextoEnviado)
            {
                break;
            }

            lembradas.Add(troca);
        }

        lembradas.Reverse();
        return lembradas;
    }
}
