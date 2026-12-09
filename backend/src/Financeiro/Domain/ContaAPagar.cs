namespace Flow4Tech.Financeiro.Domain;

/// <summary>
/// One bill to pay of a unit. A split or a monthly repetition is several of these sharing <paramref name="GrupoId"/>. <paramref name="PagoCentavos"/> is what is paid and NOT reversed. Overdue is not stored:
/// it is an open bill past its due date (see <see cref="RegrasDeContaAPagar.SituacaoExibida"/>).
/// </summary>
public sealed record ContaAPagar(
    Guid Id,
    Guid UnidadeId,
    Guid GrupoId,
    int Parcela,
    int Parcelas,
    string Tipo,
    string Descricao,
    Guid CategoriaId,
    long ValorCentavos,
    DateOnly VenceEm,
    long PagoCentavos,
    string Situacao,
    int Versao,
    Guid CriadaPor,
    DateTimeOffset CriadaEm)
{
    public const string Aberta = "aberta";

    public const string Paga = "paga";

    public const string Cancelada = "cancelada";

    public const string Avulsa = "avulsa";

    public const string Parcelada = "parcelada";

    public const string Mensal = "mensal";

    public CancelamentoDaConta? Cancelamento { get; init; }

    /// <summary>The purchase that generated this bill; null for a bill typed by a person.</summary>
    public Guid? CompraId { get; init; }

    /// <summary>The purchase event that generated it (the idempotency key).</summary>
    public Guid? EventoId { get; init; }

    /// <summary>Set when the purchase was reversed while the bill had a payment: a person must settle it. Cleared when the bill is cancelled.</summary>
    public string? PendenciaMotivo { get; init; }

    public long SaldoCentavos => ValorCentavos - PagoCentavos;
}

public sealed record CancelamentoDaConta(string Motivo, Guid UsuarioId, DateTimeOffset Em);

/// <summary>A payment is never changed or deleted: a mistake is reversed by an <see cref="EstornoDoPagamento"/>, which stays beside it.</summary>
public sealed record PagamentoDaConta(Guid Id, Guid ContaId, long ValorCentavos, string Metodo, DateOnly PagoEm, Guid UsuarioId, DateTimeOffset CriadoEm)
{
    public EstornoDoPagamento? Estorno { get; init; }
}

public sealed record EstornoDoPagamento(string Motivo, Guid UsuarioId, DateTimeOffset Em);

public sealed record CategoriaDeDespesa(Guid Id, string Nome, bool Ativo);

public sealed record AnexoDaConta(Guid Id, Guid ContaId, string Nome, string Tipo, int Tamanho, DateTimeOffset CriadoEm);

public enum DestinoDaContaNoEstorno
{
    Nada,
    Cancelar,
    Pendenciar,
}

public static class RegrasDeContaAPagar
{
    public const int MaximoDeParcelas = 60;

    public const int MaximoDeRepeticoes = 24;

    public const long MaximoDoValor = 9_999_999_999;

    public const int MaximoDeAnexos = 5;

    public const int MaximoDoAnexo = 512 * 1024;

    private static readonly string[] Metodos = ["dinheiro", "pix", "transferencia", "cartao", "boleto", "debito-automatico", "outro"];

    public static IReadOnlyList<string> MetodosDePagamento => Metodos;

    public static bool ValorValido(long centavos) => centavos is >= 1 and <= MaximoDoValor;

    public static string? Descricao(string? texto) => texto?.Trim() is { Length: >= 2 and <= 120 } limpo ? limpo : null;

    public static string? NomeDeCategoria(string? texto) => texto?.Trim() is { Length: >= 2 and <= 40 } limpo ? limpo : null;

    public static string? Motivo(string? texto) => texto?.Trim() is { Length: >= 3 and <= 200 } limpo ? limpo : null;

    public static bool MetodoValido(string? metodo) => metodo is not null && Metodos.Contains(metodo, StringComparer.Ordinal);

    /// <summary>The total split in <paramref name="parcelas"/> parts that add up to it; the remainder goes one cent at a time to the first parts. Null when impossible.</summary>
    public static IReadOnlyList<long>? Parcelar(long totalCentavos, int parcelas)
    {
        if (!ValorValido(totalCentavos) || parcelas is < 1 or > MaximoDeParcelas || totalCentavos < parcelas)
        {
            return null;
        }

        var parte = totalCentavos / parcelas;
        var resto = (int)(totalCentavos % parcelas);
        return [.. Enumerable.Range(0, parcelas).Select(i => parte + (i < resto ? 1 : 0))];
    }

    /// <summary>Monthly due dates counted from the first one (31 Jan, 28 Feb, 31 Mar): the day is never dragged down by a short month.</summary>
    public static IReadOnlyList<DateOnly> Vencimentos(DateOnly primeiro, int quantidade) =>
        [.. Enumerable.Range(0, quantidade).Select(primeiro.AddMonths)];

    /// <summary>The due date of the bill of a received purchase: the agreed date on credit, the day of the receipt otherwise.</summary>
    public static DateOnly VencimentoDaCompra(bool aPrazo, DateOnly? venceEm, DateOnly hoje) => aPrazo && venceEm is { } data ? data : hoje;

    /// <summary>What a reversed purchase does to its bill: nothing when already settled, a cancellation when nothing was paid, a flag otherwise (a payment is never erased).</summary>
    public static DestinoDaContaNoEstorno DestinoNoEstorno(string situacao, long pagoCentavos, bool jaPendente) =>
        situacao == ContaAPagar.Cancelada || jaPendente ? DestinoDaContaNoEstorno.Nada : pagoCentavos > 0 ? DestinoDaContaNoEstorno.Pendenciar : DestinoDaContaNoEstorno.Cancelar;

    public static string SituacaoExibida(string situacao, DateOnly venceEm, DateOnly hoje) =>
        situacao == ContaAPagar.Aberta && venceEm < hoje ? "atrasada" : situacao;

    /// <summary>The civil date in the unit. Unit time zones are not persisted yet: the platform default (ADR-013) applies to everyone.</summary>
    public static DateOnly Hoje(DateTimeOffset agora) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    /// <summary>The type of a file by its first bytes (PDF, PNG or JPEG); null for anything else. The name and the type the client claims count for nothing.</summary>
    public static string? TipoDoAnexo(ReadOnlySpan<byte> conteudo)
    {
        if (conteudo.StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }

        if (conteudo.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        return conteudo.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? "image/jpeg" : null;
    }

    /// <summary>A file name without folders or control characters, 1 to 120 characters.</summary>
    public static string? NomeDoAnexo(string? nome)
    {
        var limpo = nome?.Trim();
        return limpo is { Length: >= 1 and <= 120 } && limpo.All(c => !char.IsControl(c) && c is not ('/' or '\\')) ? limpo : null;
    }
}
