namespace Flow4Tech.Assistente.Domain;

/// <summary>What is stored for one layer: the organization's key (<see cref="UnidadeId"/> null), a unit's own key, or a unit marked to work without AI. The key itself only exists here encrypted.</summary>
public sealed record ConfiguracaoDeIa(Guid? UnidadeId, ChaveDeIa? Chave)
{
    /// <summary>Only a unit can say it: the organization with no AI is simply one with no row.</summary>
    public bool SemIa => Chave is null;
}

/// <summary>A registered key. <see cref="Final"/>: the last four characters, all anyone sees of it again. <see cref="AvisoVersao"/>: which text of the notice was accepted for this provider.</summary>
public sealed record ChaveDeIa(string Provedor, ReadOnlyMemory<byte> Cifrada, string Final, string Modelo, string ModeloNome, int AvisoVersao, Guid AceitoPor, DateTimeOffset AceitoEm);

/// <summary>The pure rules of the key: no database, no network.</summary>
public static class RegrasDaChave
{
    public const int Minimo = 20;

    public const int Maximo = 300;

    public const int TamanhoDoModelo = 200;

    /// <summary>The key as it goes to the provider, or null when it cannot be one. It travels in a header, so only visible ASCII passes: no space, no line break.</summary>
    public static string? Ler(string? digitada)
    {
        var chave = digitada?.Trim();
        return chave is { Length: >= Minimo and <= Maximo } && chave.All(c => c is > ' ' and <= '~') ? chave : null;
    }

    public static string Final(string chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        return chave[^4..];
    }

    /// <summary>What the unit works with: its own key or its own "without AI" when it has one, else the organization's. Null: no AI.</summary>
    public static ChaveDeIa? Efetiva(ConfiguracaoDeIa? daOrganizacao, ConfiguracaoDeIa? daUnidade) => daUnidade is null ? daOrganizacao?.Chave : daUnidade.Chave;

    /// <summary>The notice is accepted once per layer, provider and text: another provider or a newer text asks again.</summary>
    public static bool PrecisaAceitar(ChaveDeIa? atual, string provedor, int versaoVigente) => atual is null || atual.Provedor != provedor || atual.AvisoVersao < versaoVigente;
}

/// <summary>The notice the owner accepts before anything is sent. The text lives in the server, so what was accepted is what the version says. Changing the text means a new version, which asks everyone again.</summary>
public static class AvisoDeEnvio
{
    public const int Versao = 2;

    public static IReadOnlyList<string> Texto(string provedor) =>
    [
        $"Para responder, o assistente envia à {provedor} a pergunta e os dados da casa usados na resposta, como vendas, custos, estoque, contas e resultado de eventos.",
        "Ele só usa o que a pessoa que pergunta já pode ver. O sistema não envia nome, telefone nem documento de clientes.",
        $"A {provedor} trata esses dados pelas regras dela e cobra o uso direto na conta dona da chave.",
    ];
}
