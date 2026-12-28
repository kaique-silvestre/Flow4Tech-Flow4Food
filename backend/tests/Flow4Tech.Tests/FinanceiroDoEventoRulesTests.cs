using Flow4Tech.Calendario.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0361: the pure rules of the money side of an event (who can carry it, what a date inherits, which costs are accepted). No I/O.</summary>
public sealed class FinanceiroDoEventoRulesTests
{
    private static readonly Guid Unidade = Guid.NewGuid();
    private static readonly DateOnly Sexta = new(2030, 1, 4);

    private static ItemDoCalendario Evento(string tipo = "evento", TimeOnly? inicio = null, TimeOnly? fim = null, Guid? unidade = null) =>
        new(Guid.NewGuid(), tipo, "Pagode", null, Sexta, inicio is null, inicio, fim, null, unidade, null, false, [], 1);

    private static ExcecaoDoCalendario Editada(TimeOnly? inicio, TimeOnly? fim) => new(Sexta, false, true, "Pagode", null, Sexta, inicio is null, inicio, fim, false);

    private static FinanceiroDoEvento Valores(DateOnly? data, params CustoDoEvento[] custos) => new(Guid.NewGuid(), Guid.NewGuid(), data, null, null, null, null, null, custos, 1);

    [Fact]
    public void Only_an_event_of_the_active_unit_with_start_and_end_carries_money()
    {
        var (h20, h23) = (new TimeOnly(20, 0), new TimeOnly(23, 0));
        Assert.Null(RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, fim: h23, unidade: Unidade), null, Unidade));
        Assert.Equal("nao-e-evento", RegrasDoFinanceiroDoEvento.Motivo(Evento("tarefa", h20, h23, Unidade), null, Unidade));
        Assert.Equal("sem-unidade", RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, fim: h23), null, Unidade));
        Assert.Equal("outra-unidade", RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, fim: h23, unidade: Guid.NewGuid()), null, Unidade));
        Assert.Equal("sem-horario", RegrasDoFinanceiroDoEvento.Motivo(Evento(unidade: Unidade), null, Unidade));
        Assert.Equal("sem-horario", RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, unidade: Unidade), null, Unidade));

        // The hours that count are the ones of the date, when it was edited alone.
        Assert.Equal("sem-horario", RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, fim: h23, unidade: Unidade), Editada(null, null), Unidade));
        Assert.Null(RegrasDoFinanceiroDoEvento.Motivo(Evento(inicio: h20, unidade: Unidade), Editada(h20, h23), Unidade));
    }

    [Fact]
    public void A_date_uses_its_own_values_even_empty_and_the_default_otherwise()
    {
        var padrao = Valores(null, new CustoDoEvento(Guid.NewGuid(), "Cachê", 80_000, null));
        var vazia = Valores(Sexta);
        Assert.Same(vazia, RegrasDoFinanceiroDoEvento.Efetivo([padrao, vazia], Sexta));
        Assert.Same(padrao, RegrasDoFinanceiroDoEvento.Efetivo([padrao, vazia], Sexta.AddDays(7)));
        Assert.Same(padrao, RegrasDoFinanceiroDoEvento.Efetivo([padrao, vazia], null));
        Assert.Null(RegrasDoFinanceiroDoEvento.Efetivo([vazia], null));
    }

    [Fact]
    public void A_cost_needs_a_name_a_value_a_known_identity_and_a_date_for_what_was_really_spent()
    {
        var conhecido = Guid.NewGuid();
        IReadOnlyList<CustoDoEvento>? Ler(bool aceitaReal, params (Guid?, string?, long?, long?)[] entrada) => RegrasDoFinanceiroDoEvento.Custos(entrada, [conhecido], aceitaReal, Guid.NewGuid);

        var custos = Ler(true, (conhecido, "  Cachê ", 80_000, 85_000), (null, "Som", null, 0))!;
        Assert.Equal((conhecido, "Cachê", 80_000L, 85_000L), (custos[0].Id, custos[0].Descricao, custos[0].PrevistoCentavos, custos[0].RealCentavos));
        Assert.NotEqual(Guid.Empty, custos[1].Id);
        Assert.Empty(Ler(false)!);

        Assert.Null(Ler(true, (null, " ", 1, null)));
        Assert.Null(Ler(true, (null, new string('x', 81), 1, null)));
        Assert.Null(Ler(true, (null, "Som", null, null)));
        Assert.Null(Ler(true, (null, "Som", -1, null)));
        Assert.Null(Ler(true, (null, "Som", RegrasDoFinanceiroDoEvento.ValorMaximoCentavos + 1, null)));
        Assert.Null(Ler(true, (Guid.NewGuid(), "Som", 1, null)));
        Assert.Null(Ler(true, (conhecido, "Som", 1, null), (conhecido, "Luz", 1, null)));
        Assert.Null(Ler(false, (null, "Som", 1, 1)));
        Assert.Null(Ler(true, [.. Enumerable.Range(0, 21).Select(i => ((Guid?)null, (string?)$"Custo {i}", (long?)1, (long?)null))]));
    }

    [Property]
    public bool Turning_an_event_into_a_series_keeps_every_planned_cent_and_no_real_one((uint? Previsto, uint? Real)[] valores)
    {
        var custos = (valores ?? []).Select(v => new CustoDoEvento(Guid.NewGuid(), "Custo", v.Previsto, v.Real)).ToList();
        var padrao = RegrasDoFinanceiroDoEvento.SemReais(custos);
        return Valores(null, [.. padrao]).PrevistoCentavos == Valores(null, [.. custos]).PrevistoCentavos
            && padrao.All(c => c.RealCentavos is null && c.PrevistoCentavos is not null && custos.Any(o => o.Id == c.Id));
    }

    [Fact]
    public void What_is_owed_is_the_real_value_once_known_and_nothing_is_no_bill()
    {
        static long? Deve(long? previsto, long? real) => new CustoDoEvento(Guid.NewGuid(), "Cachê", previsto, real).APagarCentavos;
        Assert.Equal((80_000, 90_000, 90_000), (Deve(80_000, null), Deve(80_000, 90_000), Deve(null, 90_000)));
        Assert.Null(Deve(80_000, 0));
        Assert.Null(Deve(0, null));
    }

    [Property]
    public bool The_name_of_a_bill_always_fits_and_never_loses_the_day(FsCheck.NonNull<string> custo, FsCheck.NonNull<string> titulo)
    {
        ArgumentNullException.ThrowIfNull(custo);
        ArgumentNullException.ThrowIfNull(titulo);
        var nome = RegrasDoFinanceiroDoEvento.DescricaoDaConta(custo.Get, titulo.Get, Sexta);
        return nome.Length <= RegrasDoFinanceiroDoEvento.DescricaoDaContaMaxima && nome.EndsWith(" (04/01/2030)", StringComparison.Ordinal);
    }

    [Fact]
    public void The_name_of_a_bill_says_what_of_which_event_and_when()
    {
        Assert.Equal("Cachê: Pagode de sexta (04/01/2030)", RegrasDoFinanceiroDoEvento.DescricaoDaConta("Cachê", "Pagode de sexta", Sexta));
        Assert.Equal(120, RegrasDoFinanceiroDoEvento.DescricaoDaConta(new string('c', 80), new string('t', 80), Sexta).Length);
    }
}
