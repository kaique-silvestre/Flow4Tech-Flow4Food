using System.Net;
using System.Net.Http.Json;
using System.Text;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0366: the routine of a supplier and the preferred supplier of an item through the real routes (same fixture as the stock items).</summary>
public sealed partial class InsumosEndpointsTests
{
    private static readonly int[] SextaETerca = [5, 2];
    private static readonly int[] TodosOsDias = [0, 1, 2, 3, 4, 5, 6];
    private static readonly int[] Segunda = [1];

    private sealed record RotinaNaTela(List<int> DiasDeEntrega, string? HorarioLimite, int AntecedenciaDias, string? CondicaoDePagamento, bool MostraPrecosNoPedido);

    private sealed record ProximoNaTela(DateTimeOffset PrazoEm, DateOnly PedirAte, string? HorarioLimite, int EmDias, DateOnly EntregaEm);

    private sealed record FornecedorComRotina(Guid Id, bool Ativo, int Versao, List<Guid> InsumoIds, RotinaNaTela Rotina, ProximoNaTela? ProximoPedido);

    private sealed record PreferidoNaTela(string Origem, Guid? FornecedorId, string? Fornecedor);

    private static string Preferido(Guid insumo) => $"/compras/insumos/{insumo}/fornecedor-preferido";

    private static async Task<PreferidoNaTela> LerPreferidoAsync(HttpClient client, string token, Guid insumo)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Preferido(insumo), token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PreferidoNaTela>())!;
    }

    private static async Task<PreferidoNaTela> PreferirAsync(HttpClient client, string token, Guid insumo, Guid? fornecedor)
    {
        using var response = await SendAsync(client, HttpMethod.Put, Preferido(insumo), token, new { fornecedorId = fornecedor });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PreferidoNaTela>())!;
    }

    private static async Task<FornecedorComRotina> ComRotinaAsync(HttpClient client, string token, Guid id)
    {
        using var response = await SendAsync(client, HttpMethod.Get, Fornecedores, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<FornecedorComRotina>>())!.Single(f => f.Id == id);
    }

    private static async Task<FornecedorComRotina> SalvarAsync(HttpClient client, string token, Guid id, object body)
    {
        using var response = await SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{id}", token, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<FornecedorComRotina>())!;
    }

    [Fact]
    public async Task The_routine_is_optional_stays_when_not_sent_and_a_bad_part_is_refused()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var criado = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Ambev" });
        var vazia = await ComRotinaAsync(client, tokens.Estoquista, criado.Id);
        Assert.Equal((0, null, 1, null, false), (vazia.Rotina.DiasDeEntrega.Count, vazia.Rotina.HorarioLimite, vazia.Rotina.AntecedenciaDias, vazia.Rotina.CondicaoDePagamento, vazia.Rotina.MostraPrecosNoPedido));
        Assert.Null(vazia.ProximoPedido);

        await SalvarAsync(client, tokens.Estoquista, criado.Id, new { nome = "Ambev", versao = 1, rotina = new { diasDeEntrega = SextaETerca, horarioLimite = "16:00", antecedenciaDias = 2, condicaoDePagamento = " Boleto 28 dias ", mostraPrecosNoPedido = true } });
        // An app from before the routine edits the phone: the routine stays.
        await SalvarAsync(client, tokens.Estoquista, criado.Id, new { nome = "Ambev", telefone = "1199", versao = 2 });
        var lida = await ComRotinaAsync(client, tokens.Estoquista, criado.Id);
        Assert.Equal([2, 5], lida.Rotina.DiasDeEntrega);
        Assert.Equal(("16:00", 2, "Boleto 28 dias", true, 3), (lida.Rotina.HorarioLimite, lida.Rotina.AntecedenciaDias, lida.Rotina.CondicaoDePagamento, lida.Rotina.MostraPrecosNoPedido, lida.Versao));
        Assert.Contains(lida.ProximoPedido!.EntregaEm.DayOfWeek, new[] { DayOfWeek.Tuesday, DayOfWeek.Friday });
        Assert.Equal(1L, await ContarAsync($"auditoria_registros WHERE objeto_id = '{criado.Id:D}' AND depois::text LIKE '%Boleto 28 dias%' AND antes::text NOT LIKE '%Boleto%'"));

        foreach (var rotina in new object[] { new { diasDeEntrega = new[] { 7 } }, new { horarioLimite = "25:00" }, new { antecedenciaDias = 31 }, new { condicaoDePagamento = new string('x', 81) } })
        {
            await AssertErrorAsync(client, HttpMethod.Put, $"{Fornecedores}/{criado.Id}", tokens.Estoquista, new { nome = "Ambev", versao = 3, rotina }, HttpStatusCode.BadRequest, "invalido");
            await AssertErrorAsync(client, HttpMethod.Post, Fornecedores, tokens.Estoquista, new { nome = "Novo", rotina }, HttpStatusCode.BadRequest, "invalido");
        }

        Assert.Null((await SalvarAsync(client, tokens.Estoquista, criado.Id, new { nome = "Ambev", versao = 3, ativo = false })).ProximoPedido);
    }

    [Fact]
    public async Task The_deadline_is_judged_on_the_clock_of_the_unit()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var todoDia = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Pão", rotina = new { diasDeEntrega = TodosOsDias, antecedenciaDias = 0 } });

        // Every day, no hour: until the end of today, which is midnight of the unit.
        var casa = (await ComRotinaAsync(client, tokens.Estoquista, todoDia.Id)).ProximoPedido!;
        Assert.Equal((0, casa.PedirAte, TimeSpan.FromHours(3)), (casa.EmDias, casa.EntregaEm, casa.PrazoEm.UtcDateTime.TimeOfDay));

        // Written as a version already in force: through the route a new time zone only starts later.
        await AsOwnerAsync(OrgA, UnitA, async tx =>
        {
            await using var command = new NpgsqlCommand(
                $"INSERT INTO configuracoes_versoes (id, organizacao_id, unidade_id, chave, versao, valor, vigente_a_partir_de, criado_em) VALUES (gen_random_uuid(), '{OrgA:D}', '{UnitA:D}', 'dia-operacional.fuso', 1, 'Pacific/Kiritimati', now() - interval '1 day', now() - interval '1 day')",
                tx.Connection,
                tx.Transaction);
            await command.ExecuteNonQueryAsync();
        });
        Assert.Equal(TimeSpan.FromHours(10), (await ComRotinaAsync(client, tokens.Estoquista, todoDia.Id)).ProximoPedido!.PrazoEm.UtcDateTime.TimeOfDay);
    }

    [Fact]
    public async Task The_preferred_supplier_is_the_choice_else_the_only_one_and_leaves_with_the_link_or_the_deactivation()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var sal = await CreateAsync(client, tokens.Estoquista, Novo("Sal"));
        Assert.Equal(new PreferidoNaTela("nenhum", null, null), await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));

        var a = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { limao.Id } });
        Assert.Equal(new PreferidoNaTela("unico", a.Id, "Alvorada"), await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));
        var b = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Boa Safra", insumoIds = new[] { limao.Id, sal.Id } });
        Assert.Equal(new PreferidoNaTela("varios", null, null), await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));

        var escolhido = new PreferidoNaTela("escolhido", b.Id, "Boa Safra");
        Assert.Equal(escolhido, await PreferirAsync(client, tokens.Estoquista, limao.Id, b.Id));
        Assert.Equal(escolhido, await PreferirAsync(client, tokens.Estoquista, limao.Id, b.Id));
        Assert.Equal(1L, await ContarAsync("auditoria_registros WHERE acao = 'fornecedor:preferir'"));

        // Editing something else keeps the choice; dropping the item from the supplier drops it.
        await SalvarAsync(client, tokens.Estoquista, b.Id, new { nome = "Boa Safra", insumoIds = new[] { sal.Id, limao.Id }, versao = 1 });
        Assert.Equal(escolhido, await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));
        await SalvarAsync(client, tokens.Estoquista, b.Id, new { nome = "Boa Safra", insumoIds = new[] { sal.Id }, versao = 2 });
        Assert.Equal("unico", (await LerPreferidoAsync(client, tokens.Estoquista, limao.Id)).Origem);

        // Choosing one that did not bring the item links it, with a new version.
        Assert.Equal(escolhido, await PreferirAsync(client, tokens.Estoquista, limao.Id, b.Id));
        var ligado = await ComRotinaAsync(client, tokens.Estoquista, b.Id);
        Assert.Equal(4, ligado.Versao);
        Assert.Equal(new[] { limao.Id, sal.Id }.Order(), ligado.InsumoIds.Order());
        await AssertErrorAsync(client, HttpMethod.Put, $"{Fornecedores}/{b.Id}", tokens.Estoquista, new { nome = "Boa Safra", insumoIds = new[] { sal.Id }, versao = 3 }, HttpStatusCode.Conflict, "versao-desatualizada");

        // Deactivated it stops being the preferred one, also after it comes back.
        await SalvarAsync(client, tokens.Estoquista, b.Id, new { nome = "Boa Safra", insumoIds = new[] { sal.Id, limao.Id }, ativo = false, versao = 4 });
        Assert.Equal(new PreferidoNaTela("unico", a.Id, "Alvorada"), await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));
        await AssertErrorAsync(client, HttpMethod.Put, Preferido(limao.Id), tokens.Estoquista, new { fornecedorId = b.Id }, HttpStatusCode.Conflict, "fornecedor-inativo");
        await SalvarAsync(client, tokens.Estoquista, b.Id, new { nome = "Boa Safra", insumoIds = new[] { sal.Id, limao.Id }, ativo = true, versao = 5 });
        Assert.Equal("varios", (await LerPreferidoAsync(client, tokens.Estoquista, limao.Id)).Origem);

        // Null clears the choice.
        Assert.Equal("escolhido", (await PreferirAsync(client, tokens.Estoquista, limao.Id, a.Id)).Origem);
        Assert.Equal("varios", (await PreferirAsync(client, tokens.Estoquista, limao.Id, null)).Origem);
        Assert.Equal(0L, await ContarAsync("insumo_fornecedor_preferido"));
    }

    [Fact]
    public async Task Choosing_and_deactivating_at_the_same_time_never_leaves_an_inactive_preferred_supplier()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        for (var i = 0; i < 5; i++)
        {
            var f = await FornecedorAsync(client, tokens.Estoquista, new { nome = $"Fornecedor {i}", insumoIds = new[] { limao.Id } });

            var respostas = await Task.WhenAll(
                SendAsync(client, HttpMethod.Put, Preferido(limao.Id), tokens.Estoquista, new { fornecedorId = f.Id }),
                SendAsync(client, HttpMethod.Put, $"{Fornecedores}/{f.Id}", tokens.Estoquista, new { nome = $"Fornecedor {i}", insumoIds = new[] { limao.Id }, ativo = false, versao = 1 }));

            Assert.Equal(HttpStatusCode.OK, respostas[1].StatusCode);
            Assert.Contains(respostas[0].StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
            Assert.Equal(0L, await ContarAsync("insumo_fornecedor_preferido"));
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }
    }

    [Fact]
    public async Task The_preferred_supplier_needs_session_permission_and_stays_in_its_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var nosso = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { limao.Id } });
        var deles = await FornecedorAsync(client, tokens.DonoB, new { nome = "Deles" });
        var corpo = new { fornecedorId = nosso.Id };
        foreach (var metodo in new[] { HttpMethod.Get, HttpMethod.Put })
        {
            using var anonimo = await SendAsync(client, metodo, Preferido(limao.Id), null, metodo == HttpMethod.Put ? corpo : null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonimo.StatusCode);
            using var garcom = await SendAsync(client, metodo, Preferido(limao.Id), tokens.Garcom, metodo == HttpMethod.Put ? corpo : null);
            Assert.Equal(HttpStatusCode.Forbidden, garcom.StatusCode);
        }

        var soVe = await PerfilAsync(api, "So ve", "fornecedor:ver");
        Assert.Equal("unico", (await LerPreferidoAsync(client, soVe, limao.Id)).Origem);
        using (var negado = await SendAsync(client, HttpMethod.Put, Preferido(limao.Id), soVe, corpo))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        using (var alheio = await SendAsync(client, HttpMethod.Get, Preferido(limao.Id), tokens.DonoB))
        {
            Assert.Equal(HttpStatusCode.NotFound, alheio.StatusCode);
        }

        await AssertErrorAsync(client, HttpMethod.Put, Preferido(limao.Id), tokens.DonoB, new { fornecedorId = deles.Id }, HttpStatusCode.NotFound, "nao-encontrado");
        await AssertErrorAsync(client, HttpMethod.Put, Preferido(limao.Id), tokens.Estoquista, new { fornecedorId = deles.Id }, HttpStatusCode.NotFound, "nao-encontrado");
        Assert.Equal(0L, await ContarAsync("insumo_fornecedor_preferido"));
    }

    [Fact]
    public async Task The_spreadsheet_import_fills_and_undoes_without_touching_the_routine_or_the_choice()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var tokens = await SeedAsync(api);
        var limao = await CreateAsync(client, tokens.Estoquista, Novo("Limão"));
        var f = await FornecedorAsync(client, tokens.Estoquista, new { nome = "Alvorada", insumoIds = new[] { limao.Id }, rotina = new { diasDeEntrega = Segunda, horarioLimite = "10:30", condicaoDePagamento = "À vista" } });
        await PreferirAsync(client, tokens.Estoquista, limao.Id, f.Id);
        var id = Guid.NewGuid();
        var csv = Convert.ToBase64String(Encoding.UTF8.GetBytes("nome;cnpj;contato;telefone;email\r\nAlvorada;;Rui;;\r\nNova;;;;\r\n"));

        async Task Intacto(string? contato)
        {
            Assert.Equal(contato, (await FornecedoresAsync(client, tokens.Estoquista)).Single(x => x.Id == f.Id).Contato);
            var lido = await ComRotinaAsync(client, tokens.Estoquista, f.Id);
            Assert.Equal(("10:30", "À vista"), (lido.Rotina.HorarioLimite, lido.Rotina.CondicaoDePagamento));
            Assert.Equal([1], lido.Rotina.DiasDeEntrega);
            Assert.Equal(new PreferidoNaTela("escolhido", f.Id, "Alvorada"), await LerPreferidoAsync(client, tokens.Estoquista, limao.Id));
        }

        using (var importar = await SendAsync(client, HttpMethod.Post, "/importacao/fornecedores", tokens.Dono, new { importacaoId = id, formato = "csv", conteudoBase64 = csv }))
        {
            Assert.Equal(HttpStatusCode.Created, importar.StatusCode);
        }

        await Intacto("Rui");
        using (var desfazer = await SendAsync(client, HttpMethod.Post, $"/importacao/{id}/desfazer", tokens.Dono))
        {
            Assert.Equal(HttpStatusCode.OK, desfazer.StatusCode);
        }

        await Intacto(null);
    }
}
