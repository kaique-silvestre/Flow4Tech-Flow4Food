using System.Net;
using System.Net.Http.Json;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0234: the system layers of the calendar (bills due, scheduled deliveries) and the reminders, through the real authenticated routes against PostgreSQL. Same fixture as the accounts payable and the
/// purchases (the layers read their modules through public contracts, each behind the permission of its origin).
/// </summary>
public sealed partial class InsumosEndpointsTests
{
    private sealed record CamItemDoSistema(string Camada, string Origem, Guid OrigemId, string Titulo, DateOnly Data, string? HoraInicio, string Situacao, long? ValorCentavos, long? PagoCentavos, bool Reagendavel);

    private sealed record CamLembrete(Guid ItemId, string Tipo, string Titulo, DateOnly Data, DateOnly DataOriginal, bool DiaInteiro, string? HoraInicio, int Minutos);

    private sealed record CamItem(Guid Id, string Titulo, int? LembreteMinutos);

    private sealed record CamOcorrencia(Guid ItemId, string Titulo);

    // Always ahead of the clock (F4-0340): a due date in the past turns the bill from "aberta" into "atrasada".
    private static readonly DateOnly CamEntrega = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);

    private static readonly DateOnly CamVencimento = CamEntrega.AddDays(2);

    private static readonly DateOnly CamDe = CamEntrega.AddDays(-5);

    private static readonly DateOnly CamAte = CamEntrega.AddDays(11);

    private static string CamJanela(DateOnly de, DateOnly ate) => $"de={de:yyyy-MM-dd}&ate={ate:yyyy-MM-dd}";

    private static object CamAgendada(Guid fornecedorId, Guid insumoId, DateOnly dia, TimeOnly horaUtc) =>
        new { fornecedorId, chave = Guid.NewGuid(), tipo = "agendada", previstoPara = new DateTimeOffset(dia, horaUtc, TimeSpan.Zero), itens = new[] { new { insumoId, quantidade = 1m, medida = (string?)null, valorTotalCentavos = 100 } } };

    private static async Task<List<CamItemDoSistema>> CamSistemaAsync(HttpClient client, string token, string extra = "")
    {
        using var response = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?{CamJanela(CamDe, CamAte)}{extra}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CamItemDoSistema>>())!;
    }

    private static async Task<List<CamLembrete>> CamReceberAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/calendario/lembretes/receber", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<CamLembrete>>())!;
    }

    private static async Task<CamItem> CamItemAsync(HttpClient client, string token, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/calendario/itens", token, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CamItem>())!;
    }

    [Fact]
    public async Task The_system_layers_follow_the_permission_of_their_origin_and_are_never_movable()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var financeiro = await TokenDeAsync(api, SemCusto, "Agenda financeiro", Permite("calendario:ver"), Permite("conta-pagar:ver"));
        var compras = await TokenDeAsync(api, Garcom, "Agenda compras", Permite("calendario:ver"), Permite("fornecedor:ver"));
        var conta = await UmaContaAsync(client, t.Dono, 12_345, CamVencimento, "Aluguel do mês");
        var farinha = await CreateAsync(client, t.Estoquista, new { nome = "Farinha", categoria = "Mercearia", unidadeBase = "g" });
        var fornecedor = await FornecedorAsync(client, t.Estoquista, new { nome = "Alvorada" });
        var compra = await ComprarAsync(client, t.Estoquista, CamAgendada(fornecedor.Id, farinha.Id, CamEntrega, new TimeOnly(12, 0)));
        var engano = await UmaContaAsync(client, t.Dono, 999, CamVencimento, "Lançada por engano");
        (await SendAsync(client, HttpMethod.Post, $"{ContasAPagar}/{engano.Id:D}/cancelamento", t.Dono, new { motivo = "Engano" })).Dispose();

        var tudo = await CamSistemaAsync(client, t.Dono);
        Assert.Equal(["entregas", "pagamentos"], tudo.Select(i => i.Camada).Order());
        var pagamento = tudo.Single(i => i.Camada == "pagamentos");
        Assert.Equal(("conta-pagar", conta.Id, "Aluguel do mês", CamVencimento, "aberta", 12_345L, 0L, false), (pagamento.Origem, pagamento.OrigemId, pagamento.Titulo, pagamento.Data, pagamento.Situacao, pagamento.ValorCentavos, pagamento.PagoCentavos, pagamento.Reagendavel));
        var entrega = tudo.Single(i => i.Camada == "entregas");
        Assert.Equal(("compra", compra.Id, CamEntrega, "aguardando", null, false), (entrega.Origem, entrega.OrigemId, entrega.Data, entrega.Situacao, entrega.ValorCentavos, entrega.Reagendavel));
        Assert.Contains("Alvorada", entrega.Titulo, StringComparison.Ordinal);
        Assert.Equal(["entregas"], (await CamSistemaAsync(client, t.Dono, "&camadas=entregas")).Select(i => i.Camada));
        Assert.DoesNotContain(tudo, i => i.OrigemId == engano.Id);

        // Each layer is simply absent without the permission of its origin.
        Assert.Equal(["pagamentos"], (await CamSistemaAsync(client, financeiro)).Select(i => i.Camada));
        Assert.Equal(["entregas"], (await CamSistemaAsync(client, compras)).Select(i => i.Camada));
        Assert.Empty(await CamSistemaAsync(client, financeiro, "&camadas=entregas"));

        // Outside the window, a bad layer, a bad window, no permission and another organization.
        using var fora = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?{CamJanela(CamAte.AddDays(1), CamAte.AddDays(31))}", t.Dono);
        Assert.Empty((await fora.Content.ReadFromJsonAsync<List<CamItemDoSistema>>())!);
        foreach (var url in new[] { $"/calendario/sistema?{CamJanela(CamDe, CamAte)}&camadas=outra", $"/calendario/sistema?{CamJanela(CamAte, CamDe)}", $"/calendario/sistema?{CamJanela(CamDe, CamDe.AddDays(729))}" })
        {
            using var invalida = await SendAsync(client, HttpMethod.Get, url, t.Dono);
            Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
        }

        using var negado = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?{CamJanela(CamDe, CamAte)}", t.Estoquista);
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        using var anonimo = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?{CamJanela(CamDe, CamAte)}", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
        Assert.Empty(await CamSistemaAsync(client, t.DonoB));

        // A system item is not an item of the calendar: no calendar route finds, changes or deletes it, and the house's own list does not carry it.
        var corpo = new { item = new { tipo = "evento", titulo = "Mudei", data = CamVencimento.AddDays(1), horaInicio = "10:00" }, versao = 1 };
        using var mover = await SendAsync(client, HttpMethod.Put, $"/calendario/itens/{conta.Id:D}", t.Dono, corpo);
        Assert.Equal(HttpStatusCode.NotFound, mover.StatusCode);
        using var apagar = await SendAsync(client, HttpMethod.Delete, $"/calendario/itens/{compra.Id:D}", t.Dono);
        Assert.Equal(HttpStatusCode.NotFound, apagar.StatusCode);
        using var casa = await SendAsync(client, HttpMethod.Get, $"/calendario?{CamJanela(CamDe, CamAte)}", t.Dono);
        Assert.Empty((await casa.Content.ReadFromJsonAsync<List<CamOcorrencia>>())!);
        Assert.Equal(1, (await ListarContasAsync(client, t.Dono)).Contas.Single(c => c.Id == conta.Id).Versao);

        // The unit is in America/Sao_Paulo (UTC-3): 01:30Z of the day after the delivery is still the delivery day at night, and 02:00Z of the delivery day is the night before.
        var tarde = await ComprarAsync(client, t.Estoquista, CamAgendada(fornecedor.Id, farinha.Id, CamEntrega.AddDays(1), new TimeOnly(1, 30)));
        var cedo = await ComprarAsync(client, t.Estoquista, CamAgendada(fornecedor.Id, farinha.Id, CamEntrega, new TimeOnly(2, 0)));
        using var doDia = await SendAsync(client, HttpMethod.Get, $"/calendario/sistema?{CamJanela(CamEntrega, CamEntrega)}&camadas=entregas", t.Dono);
        var naEntrega = (await doDia.Content.ReadFromJsonAsync<List<CamItemDoSistema>>())!;
        Assert.Equal([compra.Id, tarde.Id], naEntrega.Select(i => i.OrigemId).Order());
        Assert.DoesNotContain(naEntrega, i => i.OrigemId == cedo.Id);
        Assert.Equal("22:30", naEntrega.Single(i => i.OrigemId == tarde.Id).HoraInicio);
    }

    [Fact]
    public async Task A_reminder_reaches_each_responsible_person_once_even_when_asked_at_the_same_time()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var agenda = await TokenDeAsync(api, Garcom, "Agenda lembrete", Permite("calendario:ver"));
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        using var invalido = await SendAsync(client, HttpMethod.Post, "/calendario/itens", t.Dono, new { tipo = "evento", titulo = "X", data = hoje, diaInteiro = true, lembreteMinutos = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
        var vistoria = await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Vistoria", data = hoje, diaInteiro = true, lembreteMinutos = 1440, responsaveis = new[] { DonoA, Garcom } });
        Assert.Equal(1440, vistoria.LembreteMinutos);
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Sem lembrete", data = hoje, diaInteiro = true, responsaveis = new[] { DonoA } });
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Longe", data = hoje.AddDays(30), diaInteiro = true, lembreteMinutos = 60, responsaveis = new[] { DonoA } });
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "De outra pessoa", data = hoje, diaInteiro = true, lembreteMinutos = 60, responsaveis = new[] { Estoquista } });

        var primeira = Assert.Single(await CamReceberAsync(client, t.Dono));
        Assert.Equal((vistoria.Id, "Vistoria", 1440), (primeira.ItemId, primeira.Titulo, primeira.Minutos));
        Assert.Empty(await CamReceberAsync(client, t.Dono));

        // Two devices of the other person at once: exactly one of them gets it.
        var juntos = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => CamReceberAsync(client, agenda)));
        Assert.Equal(1, juntos.Sum(l => l.Count));
        Assert.Empty(await CamReceberAsync(client, agenda));

        // Local day: the unit is UTC-3, so "today" is the local date even in the first hours of the UTC day; tomorrow's item must not fire, today's must.
        var local = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var hojeLocal = await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Hoje local", data = local, diaInteiro = true, lembreteMinutos = 0, responsaveis = new[] { Estoquista } });
        await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Amanha local", data = local.AddDays(1), diaInteiro = true, lembreteMinutos = 0, responsaveis = new[] { Estoquista } });
        var viva = await TokenDeAsync(api, Estoquista, "Agenda lembrete estoquista", Permite("calendario:ver"));
        var dela = await CamReceberAsync(client, viva);
        Assert.Contains(hojeLocal.Id, dela.Select(l => l.ItemId));
        Assert.DoesNotContain("Amanha local", dela.Select(l => l.Titulo));

        // No responsible person named: the one who saves the item gets the reminder.
        var proprio = await CamItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Para mim", data = local, diaInteiro = true, lembreteMinutos = 0 });
        Assert.Equal([proprio.Id], (await CamReceberAsync(client, t.Dono)).Select(l => l.ItemId));

        Assert.Equal(3 + dela.Count, (await QueryAsync("SELECT 1 FROM calendario_lembretes", r => r.GetInt32(0))).Count);
        Assert.Equal(4, (await QueryAsync("SELECT 1 FROM auditoria_registros WHERE acao = 'calendario:receber-lembrete'", r => r.GetInt32(0))).Count);

        using var negado = await SendAsync(client, HttpMethod.Post, "/calendario/lembretes/receber", t.SemCusto);
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        Assert.Empty(await CamReceberAsync(client, t.DonoB));
    }
}
