using System.Globalization;
using Flow4Tech.Compras.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0366: the pure rules of the routine of a supplier (next deadline and delivery on the unit's wall clock) and of the preferred supplier of an item.</summary>
public sealed class RotinaDoFornecedorRulesTests
{
    private const int TercaESexta = (1 << 2) | (1 << 5);

    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // Zones with and without summer time, behind and ahead of UTC.
    private static readonly TimeZoneInfo[] Fusos = [SaoPaulo, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), TimeZoneInfo.FindSystemTimeZoneById("Pacific/Kiritimati"), TimeZoneInfo.Utc];

    private static DateTimeOffset Em(string texto) => DateTimeOffset.Parse(texto, CultureInfo.InvariantCulture);

    [Theory]
    // Monday 2026-12-28. Delivers Tuesday and Friday, order until 16:00 of the day before.
    [InlineData("2026-12-28T15:59:59-03:00", "2026-12-28", 0, "2026-12-29", "2026-12-28T16:00:00-03:00")]
    [InlineData("2026-12-28T16:00:00-03:00", "2026-12-31", 3, "2027-01-01", "2026-12-31T16:00:00-03:00")]
    [InlineData("2026-12-30T23:30:00-03:00", "2026-12-31", 1, "2027-01-01", "2026-12-31T16:00:00-03:00")]
    // 01:30 UTC of Tuesday is still Monday at the house, past the hour.
    [InlineData("2026-12-29T01:30:00Z", "2026-12-31", 3, "2027-01-01", "2026-12-31T16:00:00-03:00")]
    public void The_next_deadline_and_delivery_follow_the_days_the_hour_and_the_time_zone_of_the_unit(string agora, string pedirAte, int emDias, string entrega, string prazo)
    {
        var rotina = RotinaDoFornecedor.Ler([5, 2], "16:00", 1, null, false)!;

        var proximo = rotina.Proximo(Em(agora), SaoPaulo);

        Assert.Equal(new ProximoPedido(Em(prazo).ToUniversalTime(), DateOnly.Parse(pedirAte, CultureInfo.InvariantCulture), new TimeOnly(16, 0), emDias, DateOnly.Parse(entrega, CultureInfo.InvariantCulture)), proximo);
    }

    [Fact]
    public void Without_an_hour_the_whole_day_counts_and_without_days_there_is_no_deadline()
    {
        var semHora = RotinaDoFornecedor.Ler([2], null, null, null, false)!;
        Assert.Equal(1, semHora.AntecedenciaDias);
        Assert.Equal((0, Em("2026-12-29T03:00:00Z")), (semHora.Proximo(Em("2026-12-28T23:59:00-03:00"), SaoPaulo)!.EmDias, semHora.Proximo(Em("2026-12-28T23:59:00-03:00"), SaoPaulo)!.PrazoEm));
        Assert.Equal(7, semHora.Proximo(Em("2026-12-29T00:00:00-03:00"), SaoPaulo)!.EmDias + 1);
        Assert.Null(RotinaDoFornecedor.Vazia.Proximo(Em("2026-12-28T12:00:00Z"), SaoPaulo));
        Assert.Null(RotinaDoFornecedor.Ler([], "16:00", 2, "28 dias", true)!.Proximo(Em("2026-12-28T12:00:00Z"), SaoPaulo));
    }

    [Fact]
    public void An_hour_that_summer_time_skips_becomes_the_first_one_that_exists()
    {
        // New York, Sunday 2026-03-08: 02:00 jumps to 03:00.
        var rotina = RotinaDoFornecedor.Ler([0], "02:30", 0, null, false)!;

        Assert.Equal(Em("2026-03-08T07:00:00Z"), rotina.Proximo(Em("2026-03-08T01:00:00-05:00"), Fusos[1])!.PrazoEm);
    }

    [Fact]
    public void A_routine_with_a_part_out_of_range_is_refused()
    {
        Assert.Equal(TercaESexta, RotinaDoFornecedor.Ler([5, 2, 5], " 07:05 ", 0, "  Boleto 28 dias ", true)!.DiasDeEntrega);
        Assert.Equal(("Boleto 28 dias", new TimeOnly(7, 5)), (RotinaDoFornecedor.Ler([5], " 07:05 ", 0, "  Boleto 28 dias ", true)!.CondicaoDePagamento, RotinaDoFornecedor.Ler([5], " 07:05 ", 0, null, true)!.HorarioLimite));
        Assert.Equal(RotinaDoFornecedor.Vazia, RotinaDoFornecedor.Ler(null, " ", null, " ", false));
        Assert.Null(RotinaDoFornecedor.Ler([7], null, 1, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([-1], null, 1, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([1], "24:00", 1, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([1], "4 da tarde", 1, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([1], null, -1, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([1], null, 31, null, false));
        Assert.Null(RotinaDoFornecedor.Ler([1], null, 1, new string('x', 81), false));
    }

    [Property(MaxTest = 500)]
    public bool The_deadline_is_ahead_its_delivery_is_on_a_chosen_day_and_no_earlier_one_was_skipped(byte mascara, ushort minutoDoDia, bool comHora, byte antecedencia, uint instante, byte qualFuso)
    {
        var fuso = Fusos[qualFuso % Fusos.Length];
        // Any second from 2010 on, about 40 years of it: Brazil had summer time until 2019.
        var agora = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(instante % 1_262_304_000);
        TimeOnly? hora = comHora ? TimeOnly.MinValue.AddMinutes(minutoDoDia % 1440) : null;
        var rotina = new RotinaDoFornecedor(mascara & 127, hora, antecedencia % 31, null, false);

        if (rotina.Proximo(agora, fuso) is not { } p)
        {
            return rotina.DiasDeEntrega == 0;
        }

        var local = TimeZoneInfo.ConvertTime(agora, fuso).DateTime;
        var hoje = DateOnly.FromDateTime(local);
        DateTime Relogio(DateOnly entrega) => entrega.AddDays(-rotina.AntecedenciaDias) is var dia && hora is { } h ? dia.ToDateTime(h) : dia.AddDays(1).ToDateTime(default);
        bool Entrega(DateOnly dia) => rotina.Dias.Contains((int)dia.DayOfWeek);
        // The change of summer time moves the wall clock by one hour.
        var folga = TimeSpan.FromHours(1);
        return p.PrazoEm > agora
            && Entrega(p.EntregaEm)
            && p.PedirAte.AddDays(rotina.AntecedenciaDias) == p.EntregaEm
            && p.PedirAte == hoje.AddDays(p.EmDias)
            && p.EmDias is >= 0 and <= 7
            && (TimeZoneInfo.ConvertTime(p.PrazoEm, fuso).DateTime - Relogio(p.EntregaEm)).Duration() <= folga
            && Enumerable.Range(1, 40).Select(d => p.EntregaEm.AddDays(-d)).Where(Entrega).All(antes => Relogio(antes) <= local + folga);
    }

    [Fact]
    public void The_choice_wins_else_the_only_active_supplier_and_with_several_there_is_none()
    {
        var insumo = Guid.NewGuid();
        Fornecedor F(string nome, bool ativo = true, bool ligado = true, bool preferido = false) =>
            new(Guid.NewGuid(), nome, null, null, null, null, ativo, 1, ligado ? [insumo] : [Guid.NewGuid()]) { PreferidoDe = preferido ? [insumo] : [] };
        (OrigemDoPreferido, string?) Resolver(params Fornecedor[] todos) => FornecedorPreferido.Resolver(insumo, todos) is var r ? (r.Origem, r.Fornecedor?.Nome) : default;

        Assert.Equal((OrigemDoPreferido.Nenhum, null), Resolver());
        Assert.Equal((OrigemDoPreferido.Nenhum, null), Resolver(F("Outro", ligado: false), F("Parado", ativo: false)));
        Assert.Equal((OrigemDoPreferido.Unico, "A"), Resolver(F("A"), F("Outro", ligado: false), F("Parado", ativo: false)));
        Assert.Equal((OrigemDoPreferido.Varios, null), Resolver(F("A"), F("B")));
        Assert.Equal((OrigemDoPreferido.Escolhido, "B"), Resolver(F("A"), F("B", preferido: true)));
        // A choice that became inactive does not count, whatever is stored.
        Assert.Equal((OrigemDoPreferido.Unico, "A"), Resolver(F("A"), F("B", ativo: false, preferido: true)));
    }
}
