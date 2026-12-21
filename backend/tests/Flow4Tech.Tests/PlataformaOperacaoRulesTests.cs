using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Tests;

/// <summary>F4-0281 and F4-0282: the pure rules of the panel and of the cockpit (words, series, what asks for attention).</summary>
public sealed class PlataformaOperacaoRulesTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0, "em-dia")]
    [InlineData(0, 4, "em-dia")]
    [InlineData(0, 6, "atrasada")]
    [InlineData(2, 0, "com-falhas")]
    [InlineData(2, 60, "com-falhas")]
    public void A_queue_is_named_by_failures_first_then_by_the_age_of_the_oldest_pending_event(int falhas, int minutosDoMaisAntigo, string esperado) =>
        Assert.Equal(esperado, RegrasDaOperacao.SituacaoDaFila(falhas, minutosDoMaisAntigo == 0 ? null : Agora.AddMinutes(-minutosDoMaisAntigo), Agora));

    [Theory]
    [InlineData(1, 3, 3, "violada")]
    [InlineData(0, 0, 3, "sem-verificacao")]
    [InlineData(0, 2, 3, "parcial")]
    [InlineData(0, 3, 3, "integra")]
    public void The_audit_check_is_named_in_words(int violacoes, int verificadas, int total, string esperado) =>
        Assert.Equal(esperado, RegrasDaOperacao.SituacaoDaAuditoria(violacoes, verificadas, total));

    [Fact]
    public void The_series_has_fourteen_days_oldest_first_with_zeros_where_nothing_happened()
    {
        var hoje = RegrasDoCockpit.Hoje(Agora);
        var org = Guid.NewGuid();

        var serie = RegrasDoCockpit.Serie(hoje, 14, [new ComandasDoDia(org, hoje, 3), new ComandasDoDia(Guid.NewGuid(), hoje, 2), new ComandasDoDia(org, hoje.AddDays(-13), 1)]);

        Assert.Equal(14, serie.Count);
        Assert.Equal(hoje.AddDays(-13), serie[0].Dia);
        Assert.Equal(1, serie[0].Comandas);
        Assert.Equal(0, serie[5].Comandas);
        Assert.Equal((hoje, 5), (serie[^1].Dia, serie[^1].Comandas));
    }

    [Fact]
    public void Today_is_the_local_day_not_the_utc_one()
    {
        Assert.Equal(new DateOnly(2026, 12, 19), RegrasDoCockpit.Hoje(new DateTimeOffset(2026, 12, 20, 2, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Attention_orders_critical_then_attention_then_info_and_skips_ended_organizations()
    {
        UsoDaOrganizacao Uso(Guid id, string nome, DateTimeOffset? suspensa = null, DateTimeOffset? encerrada = null, DateTimeOffset? acesso = null) =>
            new(id, nome, suspensa, encerrada, Agora.AddDays(-60), 1, 1, acesso ?? Agora.AddHours(-1), 0, 0);
        var violada = Guid.NewGuid();
        var comFalha = Guid.NewGuid();
        var suspensa = Guid.NewGuid();
        var parada = Guid.NewGuid();
        var encerrada = Guid.NewGuid();
        var usos = new[]
        {
            Uso(suspensa, "Suspensa", suspensa: Agora.AddDays(-1)),
            Uso(comFalha, "Falha"),
            Uso(violada, "Violada"),
            Uso(parada, "Parada", acesso: Agora.AddDays(-20)),
            Uso(encerrada, "Encerrada", encerrada: Agora.AddDays(-5)),
        };
        var filas = new Dictionary<Guid, FilaDaOrganizacao> { [comFalha] = new(comFalha, 0, 2, null), [encerrada] = new(encerrada, 0, 9, null) };

        var itens = RegrasDoCockpit.Atencao(usos, filas, new HashSet<Guid> { violada }, Agora);

        Assert.Equal(["critico", "atencao", "info", "info"], itens.Select(i => i.Nivel));
        Assert.Equal(["Violada", "Falha"], itens.Take(2).Select(i => i.Nome));
        Assert.DoesNotContain(itens, i => i.OrganizacaoId == encerrada);
        Assert.Equal("Cadeia de auditoria violada", itens[0].Motivo);
    }
}
