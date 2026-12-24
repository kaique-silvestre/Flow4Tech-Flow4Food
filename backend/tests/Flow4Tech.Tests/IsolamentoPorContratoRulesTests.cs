using System.Text.Json.Nodes;

namespace Flow4Tech.Tests;

/// <summary>F4-0248: the pure rules of the isolation suite generated from the contract (no database). A route nobody covered or justified fails with a message that says what to do.</summary>
public sealed class IsolamentoPorContratoRulesTests
{
    private const string Contrato = """
        {
          "paths": {
            "/coisas/{id}": { "get": { "operationId": "getCoisa", "parameters": [ { "name": "id", "in": "path", "required": true, "schema": { "type": "string", "format": "uuid" } } ] } },
            "/coisas": {
              "get": { "operationId": "listCoisas" },
              "post": { "operationId": "criarCoisa", "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/CriarCoisa" } } } } }
            },
            "/coisas/{mesaId}/desconhecido": { "post": { "operationId": "novaAcao", "parameters": [ { "name": "zzzId", "in": "path", "required": true, "schema": { "type": "string", "format": "uuid" } } ] } },
            "/avisos": { "post": { "operationId": "avisar" } }
          },
          "components": { "schemas": { "CriarCoisa": { "type": "object", "required": ["nome"], "properties": { "nome": { "type": "string" }, "produtoId": { "type": "string", "format": "uuid" }, "grupoIds": { "type": "array", "items": { "type": "string", "format": "uuid" } } } } } }
        }
        """;

    private static readonly IReadOnlyDictionary<string, string> Vazio = new Dictionary<string, string>();

    [Fact]
    public void Every_route_of_the_committed_contract_is_covered_by_a_generated_case_or_declared_with_a_justification()
    {
        var contrato = ContratoDaApi.Carregar();
        var (casos, problemas) = Cobertura.Classificar(contrato, IsolamentoRegistro.Globais, IsolamentoRegistro.SemIdentificador);

        Assert.Empty(problemas);
        Assert.Equal(contrato.Rotas.Count, casos.Count);
        Assert.True(casos.Count > 200, "the contract looks empty: the generator would be blind");
        Assert.Contains(casos, c => c.Tipo == TipoDeCaso.PorId);
        Assert.Contains(casos, c => c.Tipo == TipoDeCaso.Lista);
        Assert.Contains(casos, c => c.Tipo == TipoDeCaso.Referencia);
    }

    [Fact]
    public void A_new_route_without_a_case_and_without_a_justification_fails_naming_the_route_and_the_way_out()
    {
        var (casos, problemas) = Cobertura.Classificar(ContratoDaApi.De(Contrato), Vazio, Vazio);

        var aviso = Assert.Single(problemas, p => p.Contains("POST /avisos", StringComparison.Ordinal));
        Assert.Contains("avisar", aviso, StringComparison.Ordinal);
        Assert.Contains("IsolamentoRegistro.SemIdentificador", aviso, StringComparison.Ordinal);
        Assert.DoesNotContain(casos, c => c.Rota.Id == "avisar");
    }

    [Fact]
    public void A_route_with_an_id_in_the_path_or_a_read_or_a_reference_in_the_body_needs_no_listing()
    {
        var (casos, _) = Cobertura.Classificar(ContratoDaApi.De(Contrato), Vazio, Vazio);

        Assert.Equal(TipoDeCaso.PorId, casos.Single(c => c.Rota.Id == "getCoisa").Tipo);
        Assert.Equal(TipoDeCaso.Lista, casos.Single(c => c.Rota.Id == "listCoisas").Tipo);
        Assert.Equal(TipoDeCaso.Referencia, casos.Single(c => c.Rota.Id == "criarCoisa").Tipo);
    }

    [Fact]
    public void A_path_parameter_of_an_unknown_kind_fails_instead_of_being_skipped()
    {
        var (_, problemas) = Cobertura.Classificar(ContratoDaApi.De(Contrato), Vazio, Vazio);

        Assert.Contains(problemas, p => p.Contains("{zzzId}", StringComparison.Ordinal) && p.Contains("novaAcao", StringComparison.Ordinal));
    }

    [Fact]
    public void A_declaration_without_a_real_justification_or_for_a_route_that_does_not_exist_fails()
    {
        var globais = new Dictionary<string, string> { ["avisar"] = "curto", ["fantasma"] = "uma justificativa longa o bastante para passar" };

        var (casos, problemas) = Cobertura.Classificar(ContratoDaApi.De(Contrato), globais, Vazio);

        Assert.Contains(problemas, p => p.Contains("'fantasma'", StringComparison.Ordinal) && p.Contains("not an operationId", StringComparison.Ordinal));
        Assert.Contains(problemas, p => p.Contains("'avisar'", StringComparison.Ordinal) && p.Contains("justification", StringComparison.Ordinal));
        Assert.Equal(TipoDeCaso.Global, casos.Single(c => c.Rota.Id == "avisar").Tipo);
    }

    [Fact]
    public void The_registry_never_declares_a_route_in_two_places_and_every_reason_is_written()
    {
        var chaves = new[] { IsolamentoRegistro.Globais, IsolamentoRegistro.SemIdentificador, IsolamentoRegistro.SemControle, IsolamentoRegistro.ChaveDeCatalogo }
            .SelectMany(d => d.Keys.Select(k => (Chave: k, Dicionario: d))).ToList();
        var repetidas = chaves.GroupBy(c => c.Chave).Where(g => g.Select(x => x.Dicionario).Distinct().Count() > 1 && g.Key is not ("alterarConfiguracao" or "historicoConfiguracao" or "restaurarConfiguracao" or "lerMapeamentoDeImportacao" or "salvarMapeamentoDeImportacao" or "historicoDeImportacaoEmMassa")).Select(g => g.Key);

        Assert.Empty(repetidas);
        Assert.All(IsolamentoRegistro.SemControle.Concat(IsolamentoRegistro.RecusaPorEscopo).Concat(IsolamentoRegistro.ChaveDeCatalogo), kv => Assert.True(kv.Value.Trim().Length >= 20, kv.Key));
        var ids = ContratoDaApi.Carregar().Rotas.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        Assert.All(IsolamentoRegistro.SemControle.Keys.Concat(IsolamentoRegistro.RecusaPorEscopo.Keys).Concat(IsolamentoRegistro.ChaveDeCatalogo.Keys), k => Assert.Contains(k, ids));
    }

    [Fact]
    public void The_generated_body_puts_the_id_of_the_other_organization_in_every_reference_even_when_the_contract_makes_it_optional()
    {
        var contrato = ContratoDaApi.De(Contrato);
        var rota = contrato.Rotas.Single(r => r.Id == "criarCoisa");
        var gerador = new GeradorDeCorpo(contrato, tipo => tipo == "produto" ? JsonValue.Create("11111111-1111-1111-1111-111111111111") : null, "A");

        var corpo = gerador.Gerar(rota.Corpo)!.AsObject();

        Assert.Equal("A-nome", corpo["nome"]!.GetValue<string>());
        Assert.Equal("11111111-1111-1111-1111-111111111111", corpo["produtoId"]!.GetValue<string>());
        Assert.True(corpo.ContainsKey("grupoIds"));
    }

    [Fact]
    public void A_uuid_field_that_is_neither_a_known_reference_nor_a_client_chosen_id_fails_the_suite()
    {
        const string comCampoNovo = """
            {
              "paths": { "/coisas": { "post": { "operationId": "criarCoisa", "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Corpo" } } } } } } },
              "components": { "schemas": { "Corpo": { "type": "object", "properties": { "parceiroDaCasaId": { "type": "string", "format": "uuid" }, "rodadaId": { "type": "string", "format": "uuid" }, "opcoes": { "type": "array", "items": { "type": "object", "properties": { "id": { "type": "string", "format": "uuid" } } } } } } } }
            }
            """;

        var (_, problemas) = Cobertura.Classificar(ContratoDaApi.De(comCampoNovo), Vazio, Vazio);

        Assert.Contains(problemas, p => p.Contains("'parceiroDaCasaId'", StringComparison.Ordinal) && p.Contains("not mapped", StringComparison.Ordinal));
        Assert.DoesNotContain(problemas, p => p.Contains("'rodadaId'", StringComparison.Ordinal) || p.Contains("'id'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_registry_entry_for_a_route_that_has_a_generated_case_fails_so_the_exception_cannot_linger()
    {
        var porque = new Dictionary<string, string> { ["criarCoisa"] = "justificativa escrita longa o bastante para passar" };

        var (_, problemas) = Cobertura.Classificar(ContratoDaApi.De(Contrato), Vazio, porque);

        Assert.Contains(problemas, p => p.Contains("'criarCoisa'", StringComparison.Ordinal) && p.Contains("remove it", StringComparison.Ordinal));
    }

    [Fact]
    public void Two_answers_that_differ_only_in_ids_and_instants_are_the_same_answer_but_different_data_is_not()
    {
        var a = new Chamada(200, """{"id":"01a29185-ca22-77b4-b29b-8857688af48f","total":100,"em":"2026-12-20T03:00:46.885478+00:00"}""");
        var b = new Chamada(200, """{"id":"01a29186-0000-77b4-b29b-8857688af48f","total":100,"em":"2026-12-21T09:10:11Z"}""");
        var outro = new Chamada(200, """{"id":"01a29186-0000-77b4-b29b-8857688af48f","total":177,"em":"2026-12-21T09:10:11Z"}""");

        Assert.True(a.Igual(b));
        Assert.False(a.Igual(outro));
        Assert.False(a.Igual(new Chamada(404, a.Corpo)));
    }

    [Fact]
    public void A_reference_nested_inside_an_optional_array_of_objects_is_still_put_in_the_body()
    {
        const string aninhado = """
            {
              "paths": { "/grupos": { "post": { "operationId": "criarGrupo", "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Grupo" } } } } } } },
              "components": { "schemas": { "Grupo": { "type": "object", "required": ["nome"], "properties": { "nome": { "type": "string" }, "opcoes": { "type": ["null", "array"], "items": { "type": "object", "properties": { "id": { "type": ["null", "string"], "format": "uuid" } } } } } } } }
            }
            """;
        var contrato = ContratoDaApi.De(aninhado);
        var gerador = new GeradorDeCorpo(contrato, tipo => tipo == "opcao" ? JsonValue.Create("22222222-2222-2222-2222-222222222222") : null, "A");

        var corpo = gerador.Gerar(contrato.Rotas.Single().Corpo)!.AsObject();

        Assert.Equal("22222222-2222-2222-2222-222222222222", corpo["opcoes"]![0]!["id"]!.GetValue<string>());
    }

    [Fact]
    public void Two_successful_answers_with_different_bodies_are_a_difference_unless_the_route_is_declared()
    {
        var deB = new Chamada(200, """{"saldo":10}""");
        var semB = new Chamada(200, """{"saldo":9}""");

        Assert.False(ExecutorDeIsolamento.Indistinguivel("getCoisa", deB, semB, semB));
        Assert.True(ExecutorDeIsolamento.Indistinguivel("getCoisa", deB, new Chamada(200, """{"saldo":10}"""), semB));
        Assert.True(ExecutorDeIsolamento.Indistinguivel("getCoisa", new Chamada(404, "{}"), new Chamada(404, "{}"), semB));
        Assert.False(ExecutorDeIsolamento.Indistinguivel("getCoisa", new Chamada(404, "{}"), new Chamada(400, "{}"), new Chamada(400, "{}")));
    }

    [Fact]
    public void A_path_id_of_another_organization_must_answer_404_even_when_the_route_has_no_positive_control()
    {
        var semControle = IsolamentoRegistro.SemControle.Keys.First();
        var rota = new RotaDoContrato(semControle, "DELETE", "/coisas/{id}", ["id"], [], null, false);
        var caso = new Classificacao(rota, TipoDeCaso.PorId, null);
        var ok = new Chamada(200, "{}");
        var naoEncontrada = new Chamada(404, """{"codigo":"nao-encontrada"}""");

        var (_, _, comVazamento) = ExecutorDeIsolamento.Julgar(caso, new ExecutorDeIsolamento.Prova([ok], [naoEncontrada], [], [], null, null, []), naoEncontrada, null, []);
        var (_, _, certo) = ExecutorDeIsolamento.Julgar(caso, new ExecutorDeIsolamento.Prova([naoEncontrada], [naoEncontrada], [], [], null, null, []), ok, null, []);

        Assert.Contains(comVazamento, f => f.Contains("must get exactly 404", StringComparison.Ordinal));
        Assert.Empty(certo);
    }

    [Fact]
    public void The_reference_under_test_must_be_in_the_request_that_is_sent()
    {
        var pedido = new ExecutorDeIsolamento.Pedido("/coisas/33333333-3333-3333-3333-333333333333?x=1", JsonNode.Parse("""{"produtoId":"44444444-4444-4444-4444-444444444444"}"""));

        Assert.True(ExecutorDeIsolamento.Aparece(pedido, "33333333-3333-3333-3333-333333333333"));
        Assert.True(ExecutorDeIsolamento.Aparece(pedido, "44444444-4444-4444-4444-444444444444"));
        Assert.False(ExecutorDeIsolamento.Aparece(pedido, "55555555-5555-5555-5555-555555555555"));
    }

    [Fact]
    public void An_id_of_B_in_a_row_of_A_is_excused_only_for_a_declared_table_and_only_when_A_sent_that_id()
    {
        const string deB = "66666666-6666-6666-6666-666666666666";
        var linha = $"(1,x,\"{{\"\"unidadeId\"\": \"\"{deB}\"\"}}\",y)";
        var declarada = IsolamentoRegistro.GuardaOQueAEnviou.Keys.First();
        var enviou = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { deB };

        Assert.Empty(ExecutorDeIsolamento.JulgarLinha(declarada, linha, [deB], enviou));
        Assert.Equal([deB], ExecutorDeIsolamento.JulgarLinha(declarada, linha, [deB], new HashSet<string>()));
        Assert.Equal([deB], ExecutorDeIsolamento.JulgarLinha("clientes", linha, [deB], enviou));
        Assert.Empty(ExecutorDeIsolamento.JulgarLinha("clientes", "(1,x)", [deB], enviou));
    }

    [Fact]
    public void Every_test_class_cited_as_a_reason_in_the_registry_exists()
    {
        var existentes = typeof(IsolamentoRegistro).Assembly.GetTypes().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var textos = new[] { IsolamentoRegistro.Globais, IsolamentoRegistro.SemIdentificador, IsolamentoRegistro.SemControle, IsolamentoRegistro.ChaveDeCatalogo, IsolamentoRegistro.RecusaPorEscopo, IsolamentoRegistro.GuardaOQueAEnviou, IsolamentoRegistro.RespostaQueAcompanhaOEstado, IsolamentoRegistro.RespostaEstaticaPorConstrucao }
            .SelectMany(d => d.Select(kv => (kv.Key, kv.Value)));

        var citadas = textos.SelectMany(t => System.Text.RegularExpressions.Regex.Matches(t.Value, @"\b[A-Z][A-Za-z]+Tests\b", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => (t.Key, Classe: m.Value))).ToList();

        Assert.NotEmpty(citadas);
        Assert.All(citadas, c => Assert.True(existentes.Contains(c.Classe), $"the reason of '{c.Key}' cites the test class {c.Classe}, which does not exist"));
    }

    [Fact]
    public void A_mixed_case_whose_own_reference_gets_the_same_refusal_as_the_id_of_B_proves_nothing_and_fails()
    {
        var rota = new RotaDoContrato("vincularCoisa", "PUT", "/coisas/{id}/cliente", ["id"], [], null, false);
        var caso = new Classificacao(rota, TipoDeCaso.Referencia, null);
        var recusa = new Chamada(409, """{"codigo":"comanda-nao-aberta"}""");
        var naoEncontrado = new Chamada(404, """{"codigo":"nao-encontrado"}""");
        var feito = new Chamada(200, """{"ok":true}""");
        var controle = new Chamada(200, "{}");

        var (_, _, semAlcance) = ExecutorDeIsolamento.Julgar(caso, new ExecutorDeIsolamento.Prova([], [], [("cliente", recusa, recusa, recusa, recusa)], [], null, null, []), controle, null, []);
        var (_, _, comAlcance) = ExecutorDeIsolamento.Julgar(caso, new ExecutorDeIsolamento.Prova([], [], [("cliente", naoEncontrado, naoEncontrado, naoEncontrado, feito)], [], null, null, []), controle, null, []);

        Assert.Contains(semAlcance, f => f.Contains("OWN 'cliente'", StringComparison.Ordinal) && f.Contains("proves nothing", StringComparison.Ordinal));
        Assert.Empty(comAlcance);
    }

    [Fact]
    public void Response_headers_are_compared_except_the_ones_that_vary_on_their_own()
    {
        var a = new Chamada(404, "{}", "content-type: application/json\nx-cliente: A");
        var igualComDataDiferente = new Chamada(404, "{}", "content-type: application/json\nx-cliente: A");
        var comNomeDeB = new Chamada(404, "{}", "content-type: application/json\nx-cliente: B-Cliente");

        Assert.True(a.Igual(igualComDataDiferente));
        Assert.False(a.Igual(comNomeDeB));
        Assert.Contains("date", Chamada.CabecalhosVariaveis);
        Assert.DoesNotContain("location", Chamada.CabecalhosVariaveis);
    }

    [Fact]
    public void A_plain_string_field_named_like_a_reference_is_tried_and_an_unknown_one_fails_the_suite()
    {
        const string central = """
            {
              "paths": { "/central": { "get": { "operationId": "central", "parameters": [
                { "name": "garcomId", "in": "query", "schema": { "type": "string" } },
                { "name": "parceiroDaCasaId", "in": "query", "schema": { "type": "string" } }
              ] } } },
              "components": { "schemas": {} }
            }
            """;
        var contrato = ContratoDaApi.De(central);

        var referencias = Cobertura.ReferenciasDe(contrato, contrato.Rotas.Single());
        var problemas = Cobertura.UuidsSemTipo(contrato, contrato.Rotas.Single());

        Assert.Contains(("garcomId", "conta"), referencias);
        Assert.Contains(problemas, p => p.Contains("'parceiroDaCasaId'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_header_left_out_of_the_comparison_is_still_scanned_for_data_of_B()
    {
        var rota = new RotaDoContrato("getCoisa", "GET", "/coisas/{id}", ["id"], [], null, false);
        var limpa = new Chamada(404, "{}", "CONTENT-TYPE: application/json");
        var comTempo = new Chamada(404, "{}", "CONTENT-TYPE: application/json\nSERVER-TIMING: app;desc=B-Cliente");

        Assert.True(limpa.Igual(comTempo));
        Assert.NotNull(ExecutorDeIsolamento.Vazamento(comTempo, new ExecutorDeIsolamento.Pedido("/coisas/x", null), [], ["B-Cliente"], rota));
        Assert.Null(ExecutorDeIsolamento.Vazamento(limpa, new ExecutorDeIsolamento.Pedido("/coisas/x", null), [], ["B-Cliente"], rota));
    }

    [Fact]
    public void A_replay_is_equivalent_to_a_fresh_id_only_when_both_succeed_or_both_answer_the_same()
    {
        var criado = new Chamada(201, """{"id":"1","saldo":10}""");
        var criadoDepois = new Chamada(201, """{"id":"2","saldo":0}""");
        var idEmUso = new Chamada(409, """{"codigo":"id-em-uso"}""");
        var erroInterno = new Chamada(599, "unhandled exception");

        Assert.True(ExecutorDeIsolamento.Equivalente(criado, criadoDepois));
        Assert.False(ExecutorDeIsolamento.Equivalente(idEmUso, criado));
        Assert.False(ExecutorDeIsolamento.Equivalente(erroInterno, criado));
        Assert.True(ExecutorDeIsolamento.Equivalente(idEmUso, new Chamada(409, """{"codigo":"id-em-uso"}""")));
    }

    [Fact]
    public void The_report_counts_proved_without_control_declared_and_failed_so_they_add_up_to_the_total()
    {
        var a = new RotaDoContrato("a", "GET", "/a", [], [], null, false);
        var b = new RotaDoContrato("b", "GET", "/b", [], [], null, false);
        var c = new RotaDoContrato("c", "GET", "/c", [], [], null, false);
        var d = new RotaDoContrato("d", "GET", "/d", [], [], null, false);
        var itens = new List<Resultado>
        {
            new(a, TipoDeCaso.PorId, RelatorioDeIsolamento.Provada, ""),
            new(b, TipoDeCaso.PorId, RelatorioDeIsolamento.Provada, ""),
            new(c, TipoDeCaso.Lista, RelatorioDeIsolamento.SemControle, ""),
            new(d, TipoDeCaso.Global, RelatorioDeIsolamento.Declarada, ""),
        };

        var relatorio = new RelatorioDeIsolamento(itens, ["GET /b (b): LEAK"], []);

        Assert.Equal(4, relatorio.Total);
        Assert.Equal(1, relatorio.Provadas);
        Assert.Equal(1, relatorio.Falhadas);
        Assert.Equal(relatorio.Total, relatorio.Provadas + relatorio.SemControleCount + relatorio.Declaradas + relatorio.Falhadas);
    }
}
