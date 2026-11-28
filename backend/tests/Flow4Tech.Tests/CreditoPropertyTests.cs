using Flow4Tech.Pagamentos.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0149: property tests of the store credit (fiado) and voucher rules. For EVERY sequence of limit changes, sales, settlements, refunds and voucher uses: the debt is never negative, a sale never passes
/// what is left of the limit at that moment, a voucher stays between zero and what was issued, and the numbers equal the sum of what was accepted. No I/O.
/// </summary>
public sealed class CreditoPropertyTests
{
    private const long Maximo = 100_000_000;

    private static readonly DateOnly Hoje = new(2026, 11, 28);

    /// <summary>Small amounts around the limits, negatives and zero included, so the refusals are exercised as much as the acceptances.</summary>
    private static long Valor(int bruto) => (bruto % 1_200) - 100;

    private static Voucher Novo(long emitido, DateOnly? validade = null) =>
        new(Guid.Empty, Guid.Empty, Guid.Empty, emitido, emitido, validade, "fidelidade", Guid.Empty, DateTimeOffset.UnixEpoch);

    [Property]
    public bool The_debt_is_never_negative_never_grows_past_the_limit_and_equals_what_was_accepted((byte Tipo, int Bruto)[] operacoes)
    {
        ArgumentNullException.ThrowIfNull(operacoes);
        var conta = ContaDeFiado.SemLimite(Guid.Empty);
        var esperado = 0L;
        foreach (var (tipo, bruto) in operacoes)
        {
            var valor = Valor(bruto);
            var antes = conta;
            ContaDeFiado? depois = (tipo % 3) switch
            {
                0 => conta.ComLimite(valor * 3),
                1 => conta.Vender(valor),
                _ => conta.Abater(valor),
            };
            if (depois is null)
            {
                continue;
            }

            conta = depois;
            esperado += (tipo % 3) switch { 1 => valor, 2 => -valor, _ => 0 };
            // A sale is accepted only inside what was left of the limit; a limit lowered below the debt keeps the debt but sells nothing more.
            if (tipo % 3 == 1 && (valor < 1 || valor > antes.LimiteCentavos - antes.DividaCentavos || conta.DividaCentavos > conta.LimiteCentavos))
            {
                return false;
            }

            if (tipo % 3 == 2 && (valor < 1 || valor > antes.DividaCentavos))
            {
                return false;
            }

            if (conta.DividaCentavos < 0 || conta.DividaCentavos != esperado || conta.LimiteCentavos < 0 || conta.DisponivelCentavos < 0)
            {
                return false;
            }
        }

        return true;
    }

    [Property]
    public bool Without_a_limit_nothing_is_sold_on_credit(long valor) => ContaDeFiado.SemLimite(Guid.Empty).Vender(valor) is null;

    [Property]
    public bool A_sale_is_accepted_exactly_when_it_fits_in_what_is_left_of_the_limit(uint limite, uint divida, long valor)
    {
        var conta = new ContaDeFiado(Guid.Empty, limite % 10_000, divida % 10_000);
        var cabe = valor >= 1 && valor <= conta.LimiteCentavos - conta.DividaCentavos;
        return conta.Vender(valor) is { } nova ? cabe && nova.DividaCentavos == conta.DividaCentavos + valor : !cabe;
    }

    [Property]
    public bool The_limit_goes_from_zero_to_the_typo_guard(long limite) =>
        ContaDeFiado.SemLimite(Guid.Empty).ComLimite(limite) is { } conta ? limite is >= 0 and <= Maximo && conta.LimiteCentavos == limite : limite is < 0 or > Maximo;

    [Property]
    public bool A_voucher_stays_between_zero_and_what_was_issued_and_is_never_overspent(uint bruto, (bool Devolve, int Bruto)[] operacoes)
    {
        ArgumentNullException.ThrowIfNull(operacoes);
        var emitido = (bruto % 3_000L) + 1;
        var voucher = Novo(emitido);
        var gasto = 0L;
        foreach (var (devolve, b) in operacoes)
        {
            var valor = Valor(b);
            var depois = devolve ? voucher.Devolver(valor) : voucher.Usar(valor, Hoje);
            if (depois is null)
            {
                continue;
            }

            voucher = depois;
            gasto += devolve ? -valor : valor;
            if (valor < 1 || gasto < 0 || gasto > emitido || voucher.SaldoCentavos != emitido - gasto)
            {
                return false;
            }
        }

        return true;
    }

    [Property]
    public bool A_voucher_is_usable_up_to_and_including_its_expiry_day_and_one_without_expiry_never_expires(int dias)
    {
        var deslocamento = dias % 3_000;
        var comValidade = Novo(500, Hoje);
        var dia = Hoje.AddDays(deslocamento);
        return comValidade.Usar(100, dia) is not null == (deslocamento <= 0) && comValidade.Vencido(dia) == (deslocamento > 0) && Novo(500).Usar(100, dia) is not null;
    }

    [Property]
    public bool Only_a_credit_line_names_a_customer_only_a_voucher_line_names_a_voucher_and_neither_carries_a_tip(byte metodo, bool comCliente, bool comVoucher, bool comGorjeta)
    {
        string?[] chaves = ["dinheiro", "pix", null, "conta-credito", "vale", "vale-refeicao"];
        var chave = chaves[metodo % chaves.Length];
        var valida = RegrasDeCredito.LinhaValida(chave, comCliente ? Guid.CreateVersion7() : null, comVoucher ? Guid.CreateVersion7() : null, comGorjeta ? 1 : 0);
        var esperado = chave switch
        {
            "conta-credito" => comCliente && !comVoucher && !comGorjeta,
            "vale" => comVoucher && !comCliente && !comGorjeta,
            _ => !comCliente && !comVoucher,
        };
        return valida == esperado;
    }
}
