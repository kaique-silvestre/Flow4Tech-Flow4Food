using System.Globalization;

namespace Flow4Tech.Cozinha.Domain;

/// <summary>A printer of a unit. <paramref name="Pracas"/> empty: it serves every station, also an order that has none.</summary>
public sealed record Impressora(Guid Id, string Nome, int Largura, bool Ativa, IReadOnlySet<Guid> Pracas)
{
    public bool Atende(Guid? pracaId) => Ativa && (Pracas.Count == 0 || (pracaId is { } p && Pracas.Contains(p)));
}

public enum TipoDePapel
{
    Pedido,

    /// <summary>Tells the station to stop: the items were cancelled after they were sent.</summary>
    Cancelamento,

    /// <summary>The same order sent again on purpose.</summary>
    Reenvio,
}

public enum EstadoDoTrabalho
{
    Pendente,

    /// <summary>A station took it and has not said it printed.</summary>
    Entregue,

    Confirmado,

    /// <summary>Nobody confirmed in time. It never prints by itself again: a person asks for it.</summary>
    Falhou,
}

public static class ImpressaoEmTexto
{
    public static string Para(TipoDePapel tipo) => tipo switch
    {
        TipoDePapel.Pedido => "pedido",
        TipoDePapel.Cancelamento => "cancelamento",
        _ => "reenvio",
    };

    public static string Para(EstadoDoTrabalho estado) => estado switch
    {
        EstadoDoTrabalho.Pendente => "pendente",
        EstadoDoTrabalho.Entregue => "entregue",
        EstadoDoTrabalho.Confirmado => "confirmado",
        _ => "falhou",
    };

    public static TipoDePapel Tipo(string texto) => Enum.GetValues<TipoDePapel>().Single(t => Para(t) == texto);

    public static EstadoDoTrabalho Estado(string texto) => Enum.GetValues<EstadoDoTrabalho>().Single(e => Para(e) == texto);
}

public sealed record ItemDoPapel(string Nome, int Quantidade, IReadOnlyList<string> Opcoes, string? Observacao, int? Assento);

/// <summary>What the paper of an order says. No money. <paramref name="EnviadoAs"/> is the unit's wall clock.</summary>
public sealed record Papel(TipoDePapel Tipo, int ComandaNumero, string ComandaIdentificacao, string? Mesa, string GarcomNome, DateTime EnviadoAs, string? PracaNome, IReadOnlyList<ItemDoPapel> Itens);

/// <summary>A line of paper. A large one is drawn twice as wide, so only half the columns fit in it.</summary>
public sealed record LinhaDoPapel(string Texto, bool Grande);

/// <summary>Pure rules of the kitchen printers (no I/O).</summary>
public static class RegrasDeImpressao
{
    public const string SegundaVia = "2ª VIA";

    private const char MarcaGrande = '!';

    private const char MarcaNormal = ' ';

    public static bool LarguraValida(int milimetros) => milimetros is 58 or 80;

    public static int Colunas(int milimetros) => milimetros == 58 ? 32 : 48;

    /// <summary>
    /// The paper in fixed-width lines: who and where on top, then every item with its options and note in large letters, to be read from a distance. Nothing is cut: a long text goes on in the next line.
    /// </summary>
    public static IReadOnlyList<LinhaDoPapel> Linhas(Papel papel, int milimetros)
    {
        ArgumentNullException.ThrowIfNull(papel);
        var colunas = Colunas(milimetros);
        var saida = new List<LinhaDoPapel>();
        void Grande(string texto, string recuo = "") => saida.AddRange(Quebrar(texto, colunas / 2, recuo).Select(l => new LinhaDoPapel(l, true)));
        void Normal(string texto) => saida.AddRange(Quebrar(texto, colunas, string.Empty).Select(l => new LinhaDoPapel(l, false)));
        void Risco() => saida.Add(new LinhaDoPapel(new string('-', colunas), false));

        if (papel.Tipo != TipoDePapel.Pedido)
        {
            Grande(papel.Tipo == TipoDePapel.Reenvio ? "REENVIO" : "CANCELADO");
        }

        if (papel.PracaNome is { } praca)
        {
            Grande(praca.ToUpperInvariant());
        }

        Grande($"Comanda #{papel.ComandaNumero.ToString(CultureInfo.InvariantCulture)}");
        if (papel.Mesa is { } mesa)
        {
            Grande($"Mesa {mesa}");
        }

        if (!string.Equals(papel.ComandaIdentificacao, papel.Mesa, StringComparison.Ordinal) && papel.ComandaIdentificacao != $"Comanda {papel.ComandaNumero.ToString(CultureInfo.InvariantCulture)}")
        {
            Grande(papel.ComandaIdentificacao);
        }

        Normal($"Garçom: {papel.GarcomNome}");
        Normal("Enviado às " + papel.EnviadoAs.ToString("HH:mm", CultureInfo.InvariantCulture) + " de " + papel.EnviadoAs.ToString("dd/MM", CultureInfo.InvariantCulture));
        Risco();
        foreach (var item in papel.Itens)
        {
            Grande($"{item.Quantidade.ToString(CultureInfo.InvariantCulture)}x {item.Nome}", "  ");
            foreach (var opcao in item.Opcoes)
            {
                Grande($"+ {opcao}", "  ");
            }

            if (!string.IsNullOrWhiteSpace(item.Observacao))
            {
                Grande($"* {item.Observacao}", "  ");
            }

            if (item.Assento is { } assento)
            {
                Normal($"Assento {assento.ToString(CultureInfo.InvariantCulture)}");
            }

            Risco();
        }

        return saida;
    }

    /// <summary>The lines as they are stored: one per line, the first character saying the size.</summary>
    public static string Guardar(IEnumerable<LinhaDoPapel> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        return string.Join('\n', linhas.Select(l => (l.Grande ? MarcaGrande : MarcaNormal) + l.Texto));
    }

    /// <summary>The lines to print now. A paper asked for again says so on top, because the first one may have come out after all.</summary>
    public static IReadOnlyList<LinhaDoPapel> Ler(string conteudo, int tentativa)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        var linhas = conteudo.Split('\n').Where(l => l.Length > 0).Select(l => new LinhaDoPapel(l[1..], l[0] == MarcaGrande));
        return tentativa > 1 ? [new LinhaDoPapel(SegundaVia, true), .. linhas] : [.. linhas];
    }

    /// <summary>Breaks a text into lines of at most <paramref name="colunas"/>, at the spaces when it can; the lines after the first start with <paramref name="recuo"/>. Only the spaces around a break are lost.</summary>
    private static IEnumerable<string> Quebrar(string texto, int colunas, string recuo)
    {
        var resto = string.Join(' ', new string([.. texto.Select(c => char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var inicio = string.Empty;
        while (resto.Length > 0)
        {
            var cabe = colunas - inicio.Length;
            if (resto.Length <= cabe)
            {
                yield return inicio + resto;
                yield break;
            }

            var corte = resto.LastIndexOf(' ', cabe);
            if (corte <= 0)
            {
                // One word longer than the line; never between the two halves of a character.
                corte = char.IsHighSurrogate(resto[cabe - 1]) && char.IsLowSurrogate(resto[cabe]) ? cabe - 1 : cabe;
            }

            yield return inicio + resto[..corte];
            resto = resto[corte..].TrimStart();
            inicio = recuo;
        }
    }
}
