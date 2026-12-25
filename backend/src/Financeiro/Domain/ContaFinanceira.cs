namespace Flow4Tech.Financeiro.Domain;

/// <summary>A place where money is (F4-0299). <c>UnidadeId</c> null is an account of the whole organization. <c>SaldoCentavos</c> is the materialized balance: initial balance plus the ledger, never typed.</summary>
public sealed record ContaFinanceira(Guid Id, Guid? UnidadeId, string Tipo, string Nome, bool Ativa, long SaldoInicialCentavos, DateOnly SaldoInicialEm, long SaldoCentavos);

/// <summary>One immutable leg of the ledger. <c>ValorCentavos</c> is signed (in positive, out negative).</summary>
public sealed record LancamentoFinanceiro(
    Guid Id,
    Guid ContaId,
    long ValorCentavos,
    DateOnly Competencia,
    DateOnly CaixaEm,
    Guid? CategoriaId,
    Guid UnidadeId,
    string Origem,
    Guid? OrigemId,
    Guid? GrupoId,
    string Chave,
    string? Motivo,
    Guid UsuarioId,
    DateTimeOffset CriadoEm);

/// <summary>A ledger line with the balance of the account right after it.</summary>
public sealed record LinhaDoExtrato(LancamentoFinanceiro Lancamento, long SaldoAposCentavos);

public static class RegrasDeContaFinanceira
{
    public const string Caixa = "caixa";

    public const string Banco = "banco";

    public const string Operadora = "operadora";

    public const string OrigemContaPagar = "conta-pagar";

    public const string OrigemEstornoDeContaPagar = "conta-pagar-estorno";

    public const string OrigemTransferencia = "transferencia";

    public const string OrigemAvulso = "avulso";

    public const string OrigemTurno = "turno-caixa";

    public const string OrigemFiado = "fiado";

    public const string Entrada = "entrada";

    public const string Saida = "saida";

    public static readonly IReadOnlyList<string> Tipos = [Caixa, Banco, Operadora];

    /// <summary>Largest amount of one posting: keeps sums of cents far from overflow.</summary>
    public const long ValorMaximo = 100_000_000_000;

    public static bool TipoValido(string? tipo) => tipo is not null && Tipos.Contains(tipo, StringComparer.Ordinal);

    public static string? Nome(string? nome) => nome?.Trim() is { Length: >= 2 and <= 60 } limpo ? limpo : null;

    public static string? Motivo(string? motivo) => motivo?.Trim() is { Length: >= 3 and <= 200 } limpo ? limpo : null;

    public static bool ValorValido(long valorCentavos) => valorCentavos is >= 1 and <= ValorMaximo;

    public static bool SaldoInicialValido(long saldoCentavos) => Math.Abs(saldoCentavos) <= ValorMaximo;

    /// <summary>The balance of an account: the initial balance plus every signed posting.</summary>
    public static long Saldo(long saldoInicialCentavos, IEnumerable<long> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        return valores.Aggregate(saldoInicialCentavos, (acumulado, valor) => acumulado + valor);
    }

    /// <summary>The statement: each line with the balance after it, starting from <paramref name="saldoAntesCentavos"/> (the balance before the first line).</summary>
    public static IReadOnlyList<LinhaDoExtrato> Extrato(long saldoAntesCentavos, IEnumerable<LancamentoFinanceiro> lancamentos)
    {
        ArgumentNullException.ThrowIfNull(lancamentos);
        var saldo = saldoAntesCentavos;
        var linhas = new List<LinhaDoExtrato>();
        foreach (var lancamento in lancamentos)
        {
            saldo += lancamento.ValorCentavos;
            linhas.Add(new LinhaDoExtrato(lancamento, saldo));
        }

        return linhas;
    }
}
