using Flow4Tech.Carga;

namespace Flow4Tech.Carga.Tests;

/// <summary>Pure rules of the volume generator: no database. The same facts the generator promises (same seed, same data; local databases only; the bill is the product's bill).</summary>
public sealed class VolumeUnitTests
{
    private static readonly DateOnly Fim = new(2026, 12, 18);

    private static ContextoDeGeracao Contexto(PerfilDeVolume perfil, int casa = 0)
    {
        var catalogo = CatalogoDeVolume.Gerar(perfil, perfil.Organizacoes[casa]);
        var pessoas = new PessoasDaCasa(Guid.NewGuid(), [.. Enumerable.Range(0, catalogo.Casa.Garcons).Select(_ => Guid.NewGuid())], [.. Enumerable.Range(0, catalogo.Casa.Caixas).Select(_ => Guid.NewGuid())]);
        var metodos = ContextoDeGeracao.ChavesDeMetodo.Select(k => new MetodoDaCasa(k, Guid.NewGuid(), k)).ToList();
        return new ContextoDeGeracao(perfil, catalogo, pessoas, metodos);
    }

    [Fact]
    public void Same_seed_gives_the_same_catalog_ids_and_the_same_days()
    {
        var a = Contexto(PerfilDeVolume.Pequeno(Fim));
        var b = Contexto(PerfilDeVolume.Pequeno(Fim));

        Assert.Equal(a.Catalogo.OrganizacaoId, b.Catalogo.OrganizacaoId);
        Assert.Equal(a.Catalogo.Produtos.Select(p => p.Id), b.Catalogo.Produtos.Select(p => p.Id));
        for (var d = 0; d < 21; d++)
        {
            Assert.Equal(GeradorDeDia.Gerar(a, d).Digest(), GeradorDeDia.Gerar(b, d).Digest());
        }
    }

    [Fact]
    public void A_day_does_not_depend_on_which_days_were_generated_before_it()
    {
        var contexto = Contexto(PerfilDeVolume.Pequeno(Fim));
        var direto = GeradorDeDia.Gerar(contexto, 9).Digest();
        for (var d = 0; d < 9; d++)
        {
            _ = GeradorDeDia.Gerar(contexto, d);
        }

        Assert.Equal(direto, GeradorDeDia.Gerar(contexto, 9).Digest());
    }

    [Fact]
    public void Another_seed_gives_other_data()
    {
        var a = GeradorDeDia.Gerar(Contexto(PerfilDeVolume.Pequeno(Fim, 1)), 3).Digest();
        var b = GeradorDeDia.Gerar(Contexto(PerfilDeVolume.Pequeno(Fim, 2)), 3).Digest();

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void The_busiest_day_of_the_largest_house_reaches_exactly_1500_comandas_and_none_goes_over()
    {
        var perfil = PerfilDeVolume.Completo(Fim);
        var maximo = perfil.Organizacoes[0].ComandasPorDia;
        var contagens = Enumerable.Range(0, perfil.Dias).Select(d => CurvaDeVolume.ComandasDoDia(maximo, perfil.PrimeiroDia.AddDays(d), Prng.Para(perfil.Semente, 0, d))).ToList();

        Assert.Equal(1500, maximo);
        Assert.Equal(1500, contagens.Max());
        Assert.True(contagens.Min() >= 1);
        Assert.True(contagens.Average() is > 600 and < 1100, $"average {contagens.Average()}");
    }

    [Fact]
    public void Hour_curve_puts_the_dinner_peak_at_21_and_closes_late_at_night()
    {
        var prng = new Prng(7);
        var horas = Enumerable.Range(0, 20_000).Select(_ => (int)CurvaDeVolume.HoraDeAbertura(prng) % 24).GroupBy(h => h).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(21, horas.OrderByDescending(p => p.Value).First().Key);
        Assert.True(horas.ContainsKey(1));
        Assert.False(horas.ContainsKey(7));
    }

    [Fact]
    public void Operating_day_follows_the_05h_rollover_in_Sao_Paulo()
    {
        var madrugada = new DateTimeOffset(2026, 3, 8, 3, 0, 0, TimeSpan.FromHours(-3));
        var manha = new DateTimeOffset(2026, 3, 8, 6, 0, 0, TimeSpan.FromHours(-3));

        Assert.Equal(new DateOnly(2026, 3, 7), CurvaDeVolume.DiaOperacional(madrugada));
        Assert.Equal(new DateOnly(2026, 3, 8), CurvaDeVolume.DiaOperacional(manha));
        Assert.Equal(3, CurvaDeVolume.HoraLocal(madrugada));
    }

    [Fact]
    public void Every_generated_comanda_satisfies_the_constraints_the_tables_enforce()
    {
        var contexto = Contexto(PerfilDeVolume.Pequeno(Fim));
        var catalogo = contexto.Catalogo;
        var dia = GeradorDeDia.Gerar(contexto, 6);

        Assert.NotEmpty(dia.Comandas);
        Assert.Equal(Enumerable.Range(1, dia.Comandas.Count), dia.Comandas.Select(c => c.Numero));
        foreach (var c in dia.Comandas)
        {
            Assert.True(c.EncerradaEm > c.AbertaEm);
            Assert.Equal(c.Consumo, c.Rodadas.SelectMany(r => r.Itens).Where(i => !i.Cancelado).Sum(i => i.Quantidade * catalogo.Produtos[i.ProdutoIndice].PrecoCentavos));
            Assert.All(c.Rodadas, r => Assert.True(r.ComandaVersao >= 2 && r.EnviadaEm > c.AbertaEm && r.EnviadaEm < c.EncerradaEm));
            Assert.All(c.Rodadas, r => Assert.Equal(Enumerable.Range(1, r.Itens.Count), r.Itens.Select(i => i.Posicao)));
            if (c.Fechada)
            {
                Assert.Equal(c.Consumo + c.Taxa, c.Total);
                Assert.Equal(c.Total, c.Pagamentos.Sum(p => p.Aplicado));
                Assert.Equal(0, c.Pagamentos[^1].SaldoApos);
                Assert.All(c.Pagamentos, p => Assert.True(p.Aplicado >= 1 && p.Recebido == p.Aplicado + p.Troco && (p.Troco == 0 || p.Metodo == "dinheiro")));
                Assert.Equal(c.Rodadas.Count + c.Pagamentos.Count + 2, c.Versao);
            }
            else
            {
                Assert.Equal("cancelada", c.Estado);
                Assert.Empty(c.Pagamentos);
                Assert.All(c.Rodadas.SelectMany(r => r.Itens), i => Assert.True(i.Cancelado));
            }
        }
    }

    [Fact]
    public void Ticket_size_and_cancellation_rate_look_like_a_bar_and_not_like_a_fine_dining_room()
    {
        var contexto = Contexto(PerfilDeVolume.Pequeno(Fim));
        var comandas = Enumerable.Range(0, 21).SelectMany(d => GeradorDeDia.Gerar(contexto, d).Comandas).ToList();
        var fechadas = comandas.Where(c => c.Fechada).ToList();
        var ticket = fechadas.Average(c => c.Total);
        var cancelamento = (double)comandas.Count(c => !c.Fechada) / comandas.Count;
        var itensPorComanda = fechadas.Average(c => c.Rodadas.Sum(r => r.Itens.Count));

        Assert.InRange(ticket, 8_000, 18_000);
        Assert.InRange(cancelamento, 0.01, 0.05);
        Assert.InRange(itensPorComanda, 3, 8);
    }

    [Fact]
    public void Service_fee_is_the_products_rule_rounded_half_up()
    {
        var contexto = Contexto(PerfilDeVolume.Pequeno(Fim));
        var dia = GeradorDeDia.Gerar(contexto, 4);
        var comKaxa = dia.Comandas.Where(c => c.Fechada && !c.TaxaRemovida).ToList();

        Assert.NotEmpty(comKaxa);
        Assert.All(comKaxa, c => Assert.Equal((long)Math.Round(c.Consumo * 10m / 100m, 0, MidpointRounding.AwayFromZero), c.Taxa));
    }

    [Fact]
    public void Shift_expected_cash_is_the_fund_plus_the_cash_payments_applied()
    {
        var dia = GeradorDeDia.Gerar(Contexto(PerfilDeVolume.Pequeno(Fim)), 5);

        foreach (var t in dia.Turnos)
        {
            var dinheiro = dia.Comandas.SelectMany(c => c.Pagamentos).Where(p => p.TurnoId == t.Id && p.Metodo == "dinheiro").Sum(p => p.Aplicado);
            Assert.Equal(t.Fundo + dinheiro, t.Esperado);
            Assert.Equal(dinheiro, t.RecebidoDinheiro);
        }
    }

    [Fact]
    public void Events_are_the_real_event_records_one_per_fact()
    {
        var dia = GeradorDeDia.Gerar(Contexto(PerfilDeVolume.Pequeno(Fim)), 2);
        var fechadas = dia.Comandas.Count(c => c.Fechada);
        var canceladas = dia.Comandas.Count - fechadas;

        Assert.Equal(dia.Comandas.Count, dia.Eventos.Count(e => e.Tipo == "comanda.aberta"));
        Assert.Equal(fechadas, dia.Eventos.Count(e => e.Tipo == "comanda.fechada"));
        Assert.Equal(fechadas, dia.Eventos.Count(e => e.Tipo == "comanda.itens-vendidos"));
        Assert.Equal(canceladas, dia.Eventos.Count(e => e.Tipo == "comanda.cancelada"));
        Assert.Equal(dia.Comandas.Sum(c => c.Pagamentos.Count), dia.Eventos.Count(e => e.Tipo == "pagamento.registrado"));
        Assert.Equal(dia.Turnos.Count * 2, dia.Eventos.Count(e => e.Tipo.StartsWith("caixa.", StringComparison.Ordinal)));
        Assert.Equal(dia.Eventos.Count, dia.Eventos.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("db", true)]
    [InlineData("DB", true)]
    [InlineData("10.0.0.5", false)]
    [InlineData("postgres.railway.internal", false)]
    [InlineData("staging-db.example.com", false)]
    [InlineData("", false)]
    public void Only_local_hosts_are_accepted(string host, bool esperado) => Assert.Equal(esperado, GuardaDeBancoLocal.EhLocal(host));

    [Fact]
    public void A_connection_string_with_a_remote_host_is_refused_before_any_connection()
    {
        _ = Assert.Throws<BancoNaoLocalException>(() => GuardaDeBancoLocal.Exigir("Host=db.prod.example.com;Database=x;Username=u;Password=p"));
        _ = Assert.Throws<BancoNaoLocalException>(() => GuardaDeBancoLocal.Exigir("Host=localhost,db.prod.example.com;Database=x"));
        GuardaDeBancoLocal.Exigir("Host=127.0.0.1;Port=57432;Database=x;Username=u;Password=p");
    }
}
