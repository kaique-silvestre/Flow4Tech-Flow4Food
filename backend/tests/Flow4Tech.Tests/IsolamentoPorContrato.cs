using System.Globalization;
using System.Text.Json.Nodes;

namespace Flow4Tech.Tests;

/// <summary>One operation of the OpenAPI contract (the route table the isolation suite is generated from).</summary>
internal sealed record RotaDoContrato(string Id, string Metodo, string Caminho, IReadOnlyList<string> ParametrosDeCaminho, IReadOnlyList<ParametroDeConsulta> Consulta, JsonNode? Corpo, bool CorpoObrigatorio)
{
    public string Chave => $"{Metodo} {Caminho}";

    public bool EhLeitura => Metodo == "GET";
}

internal sealed record ParametroDeConsulta(string Nome, bool Obrigatorio, JsonNode? Esquema);

/// <summary>Reads <c>backend/src/Api/openapi.json</c>, the committed contract (the CI gate openapi-contract keeps it equal to the routes), into <see cref="RotaDoContrato"/>s.</summary>
internal sealed class ContratoDaApi
{
    private readonly JsonNode _raiz;

    private ContratoDaApi(JsonNode raiz, List<RotaDoContrato> operacoes)
    {
        _raiz = raiz;
        Rotas = operacoes;
    }

    public IReadOnlyList<RotaDoContrato> Rotas { get; }

    public static string Arquivo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "modules.dependencies.json")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("backend root not found"), "src", "Api", "openapi.json");
    }

    public static ContratoDaApi Carregar() => De(File.ReadAllText(Arquivo()));

    public static ContratoDaApi De(string json)
    {
        var raiz = JsonNode.Parse(json)!;
        var lista = new List<RotaDoContrato>();
        foreach (var (caminho, item) in raiz["paths"]!.AsObject())
        {
            foreach (var (metodo, op) in item!.AsObject())
            {
                var parametros = op!["parameters"]?.AsArray() ?? [];
                var corpo = op["requestBody"];
                lista.Add(new RotaDoContrato(
                    op["operationId"]!.GetValue<string>(),
                    metodo.ToUpperInvariant(),
                    caminho,
                    [.. parametros.Where(p => p!["in"]!.GetValue<string>() == "path").Select(p => p!["name"]!.GetValue<string>())],
                    [.. parametros.Where(p => p!["in"]!.GetValue<string>() == "query").Select(p => new ParametroDeConsulta(p!["name"]!.GetValue<string>(), p["required"]?.GetValue<bool>() ?? false, p["schema"]))],
                    corpo?["content"]?["application/json"]?["schema"]?.DeepClone(),
                    corpo?["required"]?.GetValue<bool>() ?? false));
            }
        }

        return new ContratoDaApi(raiz, lista);
    }

    /// <summary>Follows <c>$ref</c> until a concrete schema; null stays null.</summary>
    public JsonNode? Resolver(JsonNode? esquema)
    {
        while (esquema is JsonObject o && o["$ref"] is { } r)
        {
            esquema = _raiz["components"]!["schemas"]![r.GetValue<string>().Split('/')[^1]];
        }

        return esquema;
    }
}

/// <summary>What a property or path parameter of the contract refers to: the kind of record it names. A kind unknown here fails the suite: declare it, do not skip it.</summary>
internal static class Recursos
{
    // Parameter or property name (without the Id/Ids suffix) -> kind. Client-chosen ids (rodadaId of a new round, recebimentoId, importacaoId of a new import...) are NOT references and stay out.
    private static readonly Dictionary<string, string> PorNome = new(StringComparer.OrdinalIgnoreCase)
    {
        ["comanda"] = "comanda",
        ["item"] = "item",
        ["rodada"] = "rodada",
        ["mesa"] = "mesa",
        ["area"] = "area",
        ["praca"] = "praca",
        ["pracaPadrao"] = "praca",
        ["impressora"] = "impressora",
        ["trabalho"] = "trabalho-de-impressao",
        ["pedido"] = "pedido-de-preparo",
        ["reserva"] = "reserva",
        ["metodo"] = "metodo",
        ["cliente"] = "cliente",
        ["promocao"] = "promocao",
        ["produto"] = "produto",
        ["categoria"] = "categoria",
        ["categoriaPai"] = "categoria",
        ["fornecedor"] = "fornecedor",
        ["insumo"] = "insumo",
        ["movimento"] = "movimento",
        ["compra"] = "compra",
        ["perfil"] = "perfil",
        ["conta"] = "conta",
        ["usuario"] = "conta",
        ["garcom"] = "conta",
        ["operador"] = "conta",
        ["responsavel"] = "conta",
        ["unidadeDestino"] = "unidade",
        ["unidadeInicial"] = "unidade",
        ["unidade"] = "unidade",
        ["anexo"] = "anexo",
        ["divisao"] = "divisao",
        ["voucher"] = "voucher",
        ["origem"] = "comanda2",
        ["destino"] = "comanda2",
        ["receita"] = "receita",
        ["lancamento"] = "comissao",
        ["contaFinanceira"] = "conta-financeira",
        ["contaDeOrigem"] = "conta-financeira",
        ["contaDeDestino"] = "conta-financeira",
        ["contasAReceber"] = "conta-a-receber",
        ["categoriaDoAjuste"] = "categoria-despesa",
        ["categoriaDeDespesa"] = "categoria-do-orcamento",
        ["categoriaDeReceita"] = "categoria-receita",
        ["unidadeDaRegra"] = "unidade",
        ["unidadeDoRateio"] = "unidade",
        ["grupo"] = "grupo",
        ["opcao"] = "opcao",
        ["desconto"] = "desconto",
        ["contagem"] = "contagem",
        ["contagemInicial"] = "contagem",
        ["contagemFinal"] = "contagem",
        ["turno"] = "turno",
        ["camada"] = "camada-do-calendario",
        ["custo"] = "custo-do-evento",
        ["conversa"] = "conversa-do-assistente",
        ["assunto"] = "assunto-do-assistente",
        ["proposta"] = "proposta-do-assistente",
    };

    private static readonly Dictionary<string, string> PorSegmento = new(StringComparer.Ordinal)
    {
        ["sessoes"] = "sessao",
        ["execucoes"] = "execucao-importacao",
        ["convites"] = "convite",
        ["contas"] = "conta",
        ["configuracoes"] = "chave",
        ["categorias"] = "categoria",
        ["produtos"] = "produto",
        ["grupos-opcao"] = "grupo",
        ["opcoes"] = "opcao",
        ["insumos"] = "insumo",
        ["receitas"] = "receita",
        ["baixas"] = "baixa",
        ["contagens"] = "contagem",
        ["fornecedores"] = "fornecedor",
        ["compras"] = "compra",
        ["colaboradores"] = "colaborador",
        ["comissoes"] = "comissao",
        ["contas-a-pagar"] = "conta-a-pagar",
        ["avulsas"] = "conta-a-receber-avulsa",
        ["contas-financeiras"] = "conta-financeira",
        ["itens"] = "calendario",
        ["turnos"] = "turno",
        ["pedidos"] = "pedido-relatorio",
        ["pacotes-contador"] = "pacote-contador",
        ["perfis"] = "perfil",
        ["widgets"] = "perfil",
        ["destinatarios"] = "conta",
        ["importacao"] = "importacao",
        ["promocoes"] = "promocao",
        ["clientes"] = "cliente",
        ["comandas"] = "comanda",
    };

    /// <summary>The kind a path parameter names, or null when the suite does not know it (a failure, not a skip).</summary>
    public static string? DoParametro(string caminho, string parametro)
    {
        var porNome = Normalizar(parametro);
        return parametro switch
        {
            "chave" => "chave",
            "tipo" => "tipo-de-importacao",
            "importacaoId" when caminho.StartsWith("/importacao/", StringComparison.Ordinal) => "importacao:importacao-em-massa",
            "importacaoId" => "importacao:" + caminho.Split('/', StringSplitOptions.RemoveEmptyEntries)[0] + caminho.Split('/', StringSplitOptions.RemoveEmptyEntries)[1],
            "pagamentoId" => caminho.StartsWith("/financeiro", StringComparison.Ordinal) ? "pagamento-conta" : "pagamento",
            "itemId" => "item",
            "insumoId" => "insumo",
            "movimentoId" => "movimento",
            "id" => PorSegmentoAnterior(caminho, parametro),
            _ => PorNome.GetValueOrDefault(porNome),
        };
    }

    /// <summary>Uuid fields the client chooses itself (a new round, a new payment, an import id, an idempotency key): not references to a record that exists, but the replay of another organization's value is still tried.</summary>
    public static readonly IReadOnlySet<string> ChavesDoCliente = new HashSet<string>(StringComparer.Ordinal)
    {
        "ids", "rodadaId", "voucherId", "divisaoId", "importacaoId", "pagamentoId", "recebimentoId", "chave", "organizacaoDoLogin", "administrador",
        // F4-0283/F4-0284: the organizations and unit a platform administrator aims an act at (routes of the realm control, declared global above): objects of the act, never the context of a request.
        "organizacaoAlvo", "unidadeAlvo", "organizacoes",
        // F4-0331: the printing station is a device that names itself; the paper it took keeps that name.
        "estacaoId",
        // F4-0285: the plan a platform administrator assigns to an organization. The plan is a GLOBAL record of the platform (plataforma_planos, no organizacao_id): there is no organization of another tenant to leak, and the route is declared global above.
        "planoId",
        // F4-0287: the plan a feature rule aims at (a GLOBAL record of the platform, like planoId above).
        "planoAlvo",
        // F4-0326: the id of one touch in the kitchen, chosen by the client so that repeating it does nothing twice.
        "acaoId",
    };

    /// <summary>
    /// Client-chosen ids whose property name is the generic <c>id</c> (so it cannot join <see cref="ChavesDoCliente"/> for every route): operationId -> the body properties that are keys the client chooses on THAT route.
    /// <c>abrirComanda</c>: the id the offline queue made for the comanda (ADR-015, F4-0262); another organization's replay of it must be answered like a new id.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlySet<string>> ChavesPorRota = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
    {
        ["abrirComanda"] = new HashSet<string>(StringComparer.Ordinal) { "id" },
    };

    /// <summary>True when <paramref name="nome"/> is a client-chosen key on this route (<see cref="ChavesPorRota"/>).</summary>
    public static bool EhChaveDaRota(string rotaId, string nome) => ChavesPorRota.TryGetValue(rotaId, out var nomes) && nomes.Contains(nome);

    /// <summary>The kind a request-body property or query parameter names, or null when it is not a reference to an existing record. <paramref name="pai"/> is the property that holds the object (opcoes[].id).</summary>
    public static string? DaPropriedade(string nome, string? pai = null)
    {
        if (nome == "id")
        {
            return pai == "opcoes" ? "opcao" : null;
        }

        if (ChavesDoCliente.Contains(nome))
        {
            return null;
        }

        return nome switch
        {
            "responsaveis" => "conta",
            "grupos" => "item",
            _ => nome.EndsWith("Id", StringComparison.Ordinal) || nome.EndsWith("Ids", StringComparison.Ordinal) ? PorNome.GetValueOrDefault(Normalizar(nome)) : null,
        };
    }

    private static string Normalizar(string nome)
    {
        var s = nome;
        if (s.EndsWith("Ids", StringComparison.Ordinal))
        {
            s = s[..^3];
        }
        else if (s.EndsWith("Id", StringComparison.Ordinal))
        {
            s = s[..^2];
        }

        return s;
    }

    private static string? PorSegmentoAnterior(string caminho, string parametro)
    {
        var partes = caminho.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var i = Array.IndexOf(partes, "{" + parametro + "}");
        return i > 0 ? PorSegmento.GetValueOrDefault(partes[i - 1]) : null;
    }
}

/// <summary>Builds a request body from the contract schema: required properties only, references to existing records filled from the ids the caller hands in.</summary>
internal sealed class GeradorDeCorpo(ContratoDaApi contrato, Func<string, JsonNode?> idDoRecurso, string marcador, string? rotaId = null)
{
    private bool EhChave(string nome) => Recursos.ChavesDoCliente.Contains(nome) || (rotaId is not null && Recursos.EhChaveDaRota(rotaId, nome));

    public JsonNode? Gerar(JsonNode? esquema) => Valor(esquema, "valor", null, 0);

    private JsonNode? Valor(JsonNode? bruto, string propriedade, string? pai, int fundo)
    {
        var e = contrato.Resolver(bruto);
        if (e is not JsonObject o || fundo > 6)
        {
            return null;
        }

        foreach (var alternativa in new[] { "allOf", "oneOf", "anyOf" })
        {
            if (o[alternativa] is JsonArray a && a.Count > 0)
            {
                return Valor(a[0], propriedade, pai, fundo + 1);
            }
        }

        if (o["enum"] is JsonArray valores && valores.Count > 0)
        {
            return valores[0]!.DeepClone();
        }

        var tipo = Tipo(o);
        var formato = o["format"]?.GetValue<string>();
        switch (tipo)
        {
            case "object":
                var obj = new JsonObject();
                var exigidas = (o["required"]?.AsArray() ?? []).Select(x => x!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
                foreach (var (nome, filho) in o["properties"]?.AsObject() ?? [])
                {
                    // Required properties, plus every reference to an existing record: the case must put B's id there even when the contract makes it optional.
                    if (exigidas.Contains(nome) || EhReferencia(filho, nome, propriedade) || (EhChave(nome) && idDoRecurso("chave:" + nome) is not null))
                    {
                        obj[nome] = Valor(filho, nome, propriedade, fundo + 1);
                    }
                }

                return obj;
            case "array":
                var arr = new JsonArray();
                var item = Valor(o["items"], propriedade, pai, fundo + 1);
                if (item is not null)
                {
                    arr.Add(item);
                }

                return arr;
            case "integer":
                return Math.Max(o["minimum"]?.GetValue<long>() ?? 1, 1);
            case "number":
                return 1;
            case "boolean":
                return false;
            default:
                return Texto(formato, propriedade, pai, o);
        }
    }

    /// <summary>True when the property is a uuid reference to an existing record, or holds (through arrays and objects, however deep) one: the case must put B's id there even when the contract makes it optional.</summary>
    private bool EhReferencia(JsonNode? esquema, string nome, string? pai, int fundo = 0)
    {
        if (fundo > 6 || contrato.Resolver(esquema) is not JsonObject e)
        {
            return false;
        }

        if (e["items"] is { } itens)
        {
            return EhReferencia(itens, nome, pai, fundo + 1);
        }

        if (e["format"]?.GetValue<string>() == "uuid" || (Cobertura.NomeDeReferencia(nome) && e["type"]?.ToString().Contains("string", StringComparison.Ordinal) == true))
        {
            return Recursos.DaPropriedade(nome, pai) is not null;
        }

        return e["properties"]?.AsObject().Any(p => EhReferencia(p.Value, p.Key, nome, fundo + 1)) == true;
    }

    private JsonNode Texto(string? formato, string propriedade, string? pai, JsonObject o)
    {
        switch (formato)
        {
            case "uuid":
                var tipo = Recursos.DaPropriedade(propriedade, pai) ?? (EhChave(propriedade) ? "chave:" + propriedade : null);
                return (tipo is null ? null : idDoRecurso(tipo)?.DeepClone()) ?? Guid.CreateVersion7().ToString("D");
            case "date":
                return DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case "date-time":
                return DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            case "byte":
                return Convert.ToBase64String("x"u8);
            case "email":
                return $"{marcador}-{Guid.NewGuid():N}@exemplo.test";
        }

        switch (propriedade)
        {
            case "email":
                return $"{marcador}-{Guid.NewGuid():N}@exemplo.test";
            case "telefone":
                return "(11) 99999-0000";
            case "camada":
                return "organizacao";
            case "valor":
                return "5";
        }

        if (Recursos.DaPropriedade(propriedade, pai) is { } referencia && idDoRecurso(referencia) is { } id)
        {
            return id.DeepClone();
        }

        var texto = $"{marcador}-{propriedade}";
        var minimo = o["minLength"]?.GetValue<int>() ?? 0;
        return texto.Length >= minimo ? texto : texto.PadRight(minimo, 'x');
    }

    private static string? Tipo(JsonObject o) => o["type"] switch
    {
        JsonArray a => a.Select(x => x!.GetValue<string>()).FirstOrDefault(t => t != "null" && t != "string") ?? "string",
        JsonValue v => v.GetValue<string>(),
        _ => o["properties"] is not null ? "object" : null,
    };
}

/// <summary>The versioned place that says, per route, why it has no generated A-with-B's-id case. Everything not listed here MUST be covered by a generated case. Editing this file is the review.</summary>
internal static class IsolamentoRegistro
{
    private const string Publica = "Rota publica ou de pre-sessao: nao le nem grava dado de uma organizacao a partir de identificador; a credencial (corpo, cookie ou assinatura) identifica a propria pessoa.";

    /// <summary>Routes that belong to no organization or run before a session exists (global). Each one needs a justification.</summary>
    public static readonly IReadOnlyDictionary<string, string> Globais = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["getVersion"] = "Versao do binario: igual para todo mundo, sem dado de organizacao.",
        ["getHealthLive"] = "Liveness do processo: sem dado de organizacao.",
        ["getHealthReady"] = "Readiness (alcanca o banco com uma consulta fixa): sem dado de organizacao.",
        ["login"] = Publica + " A falha de login e igual para conta conhecida e desconhecida (SessoesEndpointsTests, Every_login_failure_is_the_same_response_without_cookie_for_known_and_unknown_accounts) e o login de A nomeando a organizacao de B e comparado nesta suite (LoginCruzadoAsync).",
        ["refresh"] = Publica + " O cookie de refresh identifica a sessao propria; rotacao e reuso estao em SessoesEndpointsTests.",
        ["logout"] = Publica + " Encerra so a sessao do cookie do proprio chamador.",
        ["obterFeedIcal"] = Publica + " O token de 256 bits e a credencial e nao leva organizacao: a organizacao vem do hash pela funcao estreita; token de A so mostra o calendario de A, e toda recusa e o mesmo 404 vazio (ComandasEndpointsTests).",
        ["aceitarConvite"] = Publica + " O token de uso unico e a credencial; convite de B so abre com o token de B.",
        ["solicitarRecuperacao"] = Publica + " A resposta nunca depende da conta (sem enumeracao).",
        ["redefinirSenha"] = Publica + " O token de uso unico e a credencial.",
        ["entrarComGoogle"] = Publica + " Redirecionamento com cookie assinado e state.",
        ["retornoDoGoogle"] = Publica + " Retorno validado por cookie assinado e state.",
        // F4-0275: the Control Tower (/control) is the platform's own identity (D14): tables without organizacao_id, another realm, key and audience, another database role. A route here holds no identifier of an organization.
        ["controlLogin"] = Publica + " Identidade do administrador da plataforma (realm control, tabelas proprias, papel proprio): nao toca dado de organizacao; a falha e a mesma para qualquer causa (PlataformaEntradaEndpointsTests).",
        ["controlRenovar"] = Publica + " O cookie de refresh do realm control identifica a sessao do administrador; rotacao e reuso estao em PlataformaEntradaEndpointsTests.",
        ["controlSair"] = Publica + " Encerra so a sessao do administrador que a chama.",
        ["controlTrocarSenha"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): age so sobre a senha do proprio administrador, sem dado de organizacao.",
        ["controlEu"] = "Sessao de administrador da plataforma (realm control): le o perfil do proprio administrador, sem dado de organizacao.",
        // F4-0277: organizations of the Control Tower. The id in the path is an organization on purpose (the platform acts on every customer); the realm control, the permission and the administrator scope (out of scope = the same 404) decide, proved by OrganizacoesDoControlEndpointsTests.
        ["controlListarOrganizacoes"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlObterOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlCriarOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlEditarOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlSuspenderOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlReativarOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlEncerrarOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlCriarUnidadeDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlDefinirLimiteDeUnidades"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlTrocarPlanoDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        // F4-0285: plan catalog (platform data, no organization).
        ["controlListarPlanos"] = "Sessao de administrador da plataforma (realm control): le o catalogo de planos e o maior uso por plano, sem dado de cliente alem de contagens (OrganizacoesDoControlEndpointsTests).",
        // F4-0317: retention of the plans (platform data, no organization) and what is in force for one organization.
        ["controlLerRetencaoDoPlano"] = "Sessao de administrador da plataforma (realm control): retencao quente de um plano, dado global da plataforma sem organizacao (OrganizacoesDoControlEndpointsTests).",
        ["controlDefinirRetencaoDoPlano"] = "Sessao de administrador da plataforma (realm control): retencao quente de um plano, dado global da plataforma sem organizacao (OrganizacoesDoControlEndpointsTests).",
        ["controlLerRetencaoDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests.",
        ["controlObterAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlIniciarTeste"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlProrrogarTeste"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlConverterAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlConcederCortesia"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlExcecaoManual"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlSuspenderAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlBloquearAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlReativarAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlCancelarAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlDesfazerCancelamento"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlAgendarMudanca"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlEncerrarAssinatura"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        ["controlCancelarAgendamento"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).",
        // F4-0287: manual billing. The panel only aggregates the organizations of the scope; the payment and the adjustment name the organization as the object of the act.
        ["controlCobranca"] = "Sessao de administrador da plataforma (realm control, cobranca:ver): agregados de cobranca (MRR, atrasos, vencimentos) das organizacoes do escopo do administrador, sem dado de cliente alem de nome e valores; OrganizacoesDoControlEndpointsTests (arquivo da cobranca).",
        ["controlRegistrarPagamento"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (arquivo da cobranca).",
        ["controlAjustarCobranca"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); OrganizacoesDoControlEndpointsTests (arquivo da cobranca).",
        ["controlCriarPlano"] = "Sessao de administrador da plataforma (realm control): cria um plano do catalogo (sem organizacao_id) com motivo na trilha da plataforma (OrganizacoesDoControlEndpointsTests).",
        ["controlEditarPlano"] = "Sessao de administrador da plataforma (realm control): edita um plano do catalogo (sem organizacao_id) e recusa limite abaixo do uso (OrganizacoesDoControlEndpointsTests).",
        // F4-0278: users and profiles of an organization in the Control Tower.
        ["controlListarUsuariosDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlListarPerfisDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlCriarUsuarioDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlPedirRestauracaoDeArquivo"] = "Sessao de administrador da plataforma (realm control, permissao exportacao_dados:cliente): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); o pedido grava so na RLS dessa organizacao e so de um mes ja arquivado dela; OrganizacoesDoControlEndpointsTests (restauracao de arquivo).",
        ["controlEditarUsuarioDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlRedefinirAcessoDoUsuario"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlDesativarUsuarioDaOrganizacao"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlDefinirDonoDoUsuario"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlAplicarModeloDePerfil"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlAtribuirPerfilAoUsuario"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        ["controlRemoverPerfilDoUsuario"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): o identificador da organizacao e o objeto do ato e o escopo do administrador decide (fora do escopo, 404 igual ao inexistente); a conta e o perfil so existem dentro do contexto dessa organizacao (RLS); OrganizacoesDoControlEndpointsTests (arquivo dos usuarios).",
        // F4-0281/F4-0282: Operation panel, emergency buttons and cockpit. Platform realm; the ids in bodies are organizations on purpose (the platform acts on every customer); aggregates only by narrow functions. Proved by PlataformaOperacaoEndpointsTests.
        ["controlOperacaoPainel"] = "Sessao de administrador da plataforma (realm control): contagens agregadas das filas e da verificacao da auditoria por funcoes estreitas, sem linha de organizacao (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaRevogarOrganizacao"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): o identificador da organizacao e o objeto do ato; exige CONFIRMAR e motivo (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaRevogarUsuario"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): organizacao e conta no corpo sao o objeto do ato; conta de outra organizacao e 404 (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaRevogarTodas"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): revoga as sessoes de todas as organizacoes; exige CONFIRMAR e motivo (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaRevogarAdministradores"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): revoga as sessoes dos administradores, menos a de quem aperta; sem dado de organizacao (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaSuspenderOrganizacao"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): o identificador da organizacao e o objeto do ato; suspende pela funcao estreita da plataforma (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaRotacionarSegredos"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): revoga todas as sessoes e devolve o roteiro do runbook; nao troca segredo (PlataformaOperacaoEndpointsTests).",
        ["controlEmergenciaImpersonacao"] = "Sessao de administrador da plataforma (realm control, seguranca:emergencia so do super): grava a chave global de impersonacao (tabela da plataforma, sem organizacao_id) (PlataformaOperacaoEndpointsTests).",
        ["controlImpersonacaoSituacao"] = "Sessao de administrador da plataforma (realm control, suporte:impersonar): o identificador da organizacao e o objeto e o escopo do administrador decide (fora do escopo, o mesmo 404 de organizacao inexistente); le so a politica do chamador e a chave global (ImpersonacaoEndpointsTests).",
        ["controlPedirImpersonacao"] = "Sessao de administrador da plataforma (realm control, suporte:impersonar): organizacao e usuario sao o objeto; escopo, chave global e politica sao decididos no servidor; usuario de OUTRA organizacao responde 404 (a busca roda sob a RLS da organizacao pedida); o codigo de uso unico so abre a propria organizacao (ImpersonacaoEndpointsTests).",
        ["controlPoliticaDeImpersonacao"] = "Sessao de administrador da plataforma (realm control, admin_plataforma:gerenciar): le a politica de um administrador (tabela da plataforma, sem organizacao_id) (ImpersonacaoEndpointsTests).",
        ["controlDefinirPoliticaDeImpersonacao"] = "Sessao de administrador da plataforma (realm control, suporte:impersonar_politica_configurar so do super): grava a politica de um administrador delegado (tabela da plataforma, sem organizacao_id); o super nao tem politica (ImpersonacaoEndpointsTests).",
        ["impersonacaoEntrar"] = Publica + " O codigo de uso unico e curto e a credencial e leva a organizacao como localizador: o codigo da organizacao A so abre sessao em A, usado uma vez, e a chave global desligada recusa (ImpersonacaoEndpointsTests).",
        ["controlVisaoGeral"] = "Sessao de administrador da plataforma (realm control, plataforma:ver): so agregados por funcoes estreitas da credencial da plataforma, filtrados pelo escopo do administrador (PlataformaOperacaoEndpointsTests).",
        ["controlAuditoriaListar"] = "Sessao de administrador da plataforma (realm control): le a trilha da plataforma (tabela sem organizacao_id), sem dado de organizacao (PlataformaEntradaEndpointsTests, arquivo da auditoria).",
        ["controlAuditoriaVerificar"] = "Sessao de administrador da plataforma (realm control): refaz a cadeia da trilha da plataforma, sem dado de organizacao (PlataformaEntradaEndpointsTests, arquivo da auditoria).",
        ["controlParametros"] = "Sessao de administrador da plataforma (realm control): le os parametros globais da plataforma (sem organizacao_id), sem dado de organizacao (PlataformaConfiguracoesEndpointsTests).",
        ["controlHistoricoParametros"] = "Sessao de administrador da plataforma (realm control): le o historico dos parametros globais, sem dado de organizacao (PlataformaConfiguracoesEndpointsTests).",
        ["controlSalvarParametros"] = "Sessao de administrador da plataforma (realm control): grava os parametros globais da plataforma (sem organizacao_id), sem dado de organizacao (PlataformaConfiguracoesEndpointsTests).",
        ["controlRestaurarParametros"] = "Sessao de administrador da plataforma (realm control): restaura uma versao dos parametros globais, sem dado de organizacao (PlataformaConfiguracoesEndpointsTests).",
        ["controlReautenticar"] = "Sessao de administrador da plataforma (realm control, permissao admin_plataforma:gerenciar): confere a senha do proprio administrador e marca a propria sessao; sem dado de organizacao (PlataformaEntradaEndpointsTests).",
        ["controlPerfis"] = "Sessao de administrador da plataforma (realm control): catalogo fixo de perfis e permissoes da plataforma, sem dado de organizacao.",
        ["controlAdministradores"] = "Sessao de administrador da plataforma (realm control): lista as contas da plataforma (tabela sem organizacao_id), sem dado de organizacao.",
        ["controlAdministrador"] = "Sessao de administrador da plataforma (realm control): ficha de uma conta da plataforma, sem dado de organizacao.",
        ["controlCriarAdministrador"] = "Sessao de administrador da plataforma (realm control), senha redigitada recente: cria conta da plataforma, sem dado de organizacao.",
        ["controlDesativarAdministrador"] = "Sessao de administrador da plataforma (realm control), senha redigitada recente: desativa conta da plataforma e encerra as sessoes dela, sem dado de organizacao.",
        ["controlMudarPerfilDoAdministrador"] = "Sessao de administrador da plataforma (realm control), senha redigitada recente: muda o perfil de uma conta da plataforma, sem dado de organizacao.",
        ["marcarComunicadoComoLido"] = "Rota do app, sessao da propria pessoa: o identificador e o de um comunicado da PLATAFORMA (igual para toda organizacao, tabela sem organizacao_id), nao um registro de organizacao; so escreve o recibo da propria pessoa na propria organizacao (RLS) e recusa com 404 o comunicado que nao e dirigido a ela; FuncionalidadesEComunicadosEndpointsTests, An_announcement_reaches_only_its_target_is_read_once.",
        // F4-0283 e F4-0284: funcionalidades e comunicados. Tabelas da plataforma (sem organizacao_id); a organizacao e unidade nomeadas no corpo sao o objeto do ato e o escopo do administrador decide (fora do escopo, 404); FuncionalidadesEComunicadosEndpointsTests.
        ["controlListarFuncionalidades"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): le as regras de funcionalidade da plataforma, filtradas pelo escopo do administrador; FuncionalidadesEComunicadosEndpointsTests.",
        ["controlPreviaDeFuncionalidade"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): conta as organizacoes afetadas sem gravar; a organizacao do corpo e o objeto do ato e o escopo decide (404); FuncionalidadesEComunicadosEndpointsTests.",
        ["controlDefinirFuncionalidade"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): liga, desliga ou herda uma funcionalidade; a organizacao do corpo e o objeto do ato e o escopo decide (404); FuncionalidadesEComunicadosEndpointsTests.",
        ["controlListarComunicados"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): lista os comunicados da plataforma com a leitura das organizacoes do escopo; FuncionalidadesEComunicadosEndpointsTests.",
        ["controlObterComunicado"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): detalha um comunicado da plataforma (tabela sem organizacao_id) e a leitura por usuario das organizacoes do escopo; FuncionalidadesEComunicadosEndpointsTests.",
        ["controlPublicarComunicado"] = "Sessao de administrador da plataforma (realm control, recusado no app e o token do app e recusado aqui): publica comunicado da plataforma; as organizacoes do corpo sao o alvo e o escopo decide (404); FuncionalidadesEComunicadosEndpointsTests.",
    };

    /// <summary>
    /// Organization routes with no identifier of another organization to try: the caller acts on its own session, or creates a record whose body names no existing record. The isolation of
    /// what they write is proved by the snapshot of B before and after the whole generated run (nothing of B changes) and by the table sweep of DoisTenantsEndpointsTests.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> SemIdentificador = Agrupar(
        ("Age so sobre a conta (ou a impersonacao) da propria sessao: sem identificador de recurso, nada de B a tentar.", ["trocarSenha", "iniciarVinculoGoogle", "desvincularGoogle", "impersonacaoEncerrar", "gerarAssinaturaIcal", "revogarAssinaturaIcal"]),
        ("Grava a configuracao da organizacao da sessao (agenda ou comissao padrao): o corpo nao nomeia registro existente; o que grava e do chamador e o snapshot de B prova que nada de B muda.", ["salvarAgendaSemana", "salvarAgendaExcecoes", "estenderAgendaHoje", "alterarComissao"]),
        ("A chave de IA e a escolha da unidade sao da organizacao e da unidade ativas da sessao: a camada e uma constante e o corpo nao nomeia registro; o snapshot de B prova que nada de B muda. Prova: AssistenteEndpointsTests, Another_organization_neither_sees_nor_touches_the_key_and_a_copied_row_does_not_open.", ["testarChaveDoAssistente", "salvarChaveDoAssistente", "removerChaveDoAssistente", "deixarUnidadeSemIa"]),
        ("Os limites do assistente sao da organizacao da sessao: o corpo traz so dois numeros, nenhum registro existente; o snapshot de B prova que nada de B muda. Prova: AssistenteEndpointsTests, The_limits_and_the_use_of_one_organization_are_not_of_the_other.", ["definirLimitesDoAssistente"]),
        ("Liga ou desliga as acoes do assistente na organizacao ou na unidade da sessao: a camada e uma constante e o corpo nao nomeia registro; o snapshot de B prova que nada de B muda. Prova: AssistenteEndpointsTests, Actions_start_off_and_only_who_configures_turns_them_on.", ["alterarAcoesDoAssistente"]),
        ("Comeca uma conversa da propria pessoa: o corpo traz so o texto, nenhum registro existente. Prova: AssistenteEndpointsTests, A_conversation_is_only_of_who_wrote_it_in_that_unit.", ["iniciarConversaDoAssistente"]),
        ("Cria um registro na organizacao da sessao: o corpo nao nomeia registro existente, nada de B a tentar; o snapshot de B prova que nada de B muda e a varredura de tabelas de DoisTenantsEndpointsTests prova a RLS da tabela.", ["criarUnidade", "criarInsumo", "abrirContagem", "criarCategoriaDeDespesa", "criarContaFinanceira", "abrirTurno", "suprirCaixa", "sangrarCaixa", "criarArea", "criarPraca", "criarMetodoDePagamento", "cadastrarCliente", "criarPerfisModelo"]),
        ("Importacao ou leitura de arquivo do chamador: o arquivo nao nomeia registro de outra organizacao pelo identificador; o mesmo importacaoId em duas organizacoes e o mesmo codigo de produto sao cobertos em DoisTenantsEndpointsTests (importacao do cardapio).", ["previaDaImportacaoDoCardapio", "importarCardapio", "previaDaImportacaoDeEstoque", "importarEstoque", "previaDaImportacaoDeClientes", "importarDeClientes", "previaDaImportacaoDeComissoes", "importarDeComissoes", "previaDaImportacaoDeContasAPagar", "importarDeContasAPagar", "previaDaImportacaoDeFichas", "importarDeFichas", "previaDaImportacaoDoHistoricoLegado", "importarDoHistoricoLegado", "lerNfe"]),
        ("Manutencao da organizacao da sessao (reconstroi as proprias projecoes, recebe os proprios lembretes): sem identificador de recurso.", ["reconstruirRelatorios", "receberLembretesDoCalendario"]),
        ("Pede de volta um mes arquivado da organizacao da sessao: o corpo traz so o mes (AAAA-MM), nunca um registro; so vale para mes arquivado da propria organizacao (RLS) e o snapshot de B prova que nada de B muda. Prova: ComandasEndpointsTests (o pedido de outra organizacao recebe 409 mes-nao-arquivado).", ["pedirRestauracaoDeArquivo"]),
        ("Copia o orcamento do mes anterior da unidade da sessao: o corpo traz so o mes, nenhum registro existente; le e grava so na organizacao da sessao (RLS) e o snapshot de B prova que nada de B muda. Prova: InsumosEndpointsTests.", ["copiarOrcamentoDoMesAnterior"]),
        ("Pede um relatorio longo da unidade da sessao: o corpo traz so o periodo, nenhum registro existente; o pedido guarda a pessoa e a organizacao da sessao e so ela le o resultado (o GET do pedido tem caso proprio, provado). Prova: InsumosEndpointsTests.", ["pedirRelatorioDoPeriodo"]),
        ("Marca como lidos os avisos da PROPRIA pessoa da sessao: a consulta filtra pela pessoa e a RLS pela organizacao, entao o id de um aviso de B (ou de outra pessoa) muda zero linhas e responde 0. Prova: InsumosEndpointsTests, A_notice_of_another_organization_never_shows_and_the_tabs_and_read_mark_work.", ["marcarAvisosComoLidos"]));

    /// <summary>Optional query parameters a route cannot answer without (it answers 400 when none is given): the plain request carries them too.</summary>
    public static readonly IReadOnlyDictionary<string, string> ConsultaNaPratica = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["listPrecosDeCompra"] = "insumoId",
    };

    /// <summary>The day the seeds book their reservation (tomorrow, 15:00 UTC = 12:00 in Sao Paulo, away from both turns of the day).</summary>
    public static string DiaDasReservas => DateTime.UtcNow.Date.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A fixed optional query parameter the plain request must carry, written name=value (exportarRelatorio answers 400 without a report name).</summary>
    public static readonly IReadOnlyDictionary<string, string> ConsultaFixa = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["exportarRelatorio"] = "relatorio=vendas-por-garcom",
        ["exportarVendasDoPeriodo"] = "arquivo=comandas",
        ["exportarLista"] = "lista=contas-a-pagar&formato=csv",
        ["buscarProdutos"] = "q=Cho",
        ["listReservas"] = "dia=" + DiaDasReservas,
    };

    /// <summary>Routes whose 2xx body follows A's own state (a stock balance falls with every call), so two successful answers to the same question legitimately differ. Declared one by one, with the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> RespostaQueAcompanhaOEstado = new Dictionary<string, string>(StringComparer.Ordinal)
    {
    };

    /// <summary>Tables of A that may hold an id of B ONLY when A itself sent it in the request, with the reason. Never a broad exclusion: the id must be among those A sent, in that table.</summary>
    public static readonly IReadOnlyDictionary<string, string> GuardaOQueAEnviou = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["importacoes_cardapio"] = "O importacaoId e escolhido pelo cliente e a chave da importacao inclui a organizacao: o id de B enviado por A e aceito como importacao nova de A (DoisTenantsEndpointsTests, The_menu_import_runs_in_each_organization_with_the_same_import_id...); a linha e de A e guarda o id que A digitou.",
        ["importacoes_cadastros"] = "O importacaoId e escolhido pelo cliente e a chave da importacao inclui a organizacao: o id de B enviado por A e aceito como importacao nova de A; a linha e de A e guarda o id que A digitou.",
        ["outbox_eventos"] = "O evento de uma importacao de A leva o id da importacao que A digitou (o id de B no replay); e o evento de A, na fila de A.",
        ["estoque_movimentos"] = "A chave de idempotencia e escolhida pelo cliente e unica por organizacao: a chave de B enviada por A e aceita como chave nova de A (a resposta e igual a de uma chave nova); a linha e de A e guarda a chave que A digitou.",
        ["estoque_baixas"] = "Idem estoque_movimentos: a chave que A digitou (a de B no replay) fica na baixa de A.",
        ["compras"] = "Idem estoque_movimentos: a chave que A digitou (a de B no replay) fica na compra de A.",
        ["auditoria_registros"] = "A trilha de A registra as tentativas NEGADAS de A (sessao:trocar-unidade, acesso:negar): o objeto e o id que A mesmo enviou (a unidade de B no corpo). E a trilha de A sobre A; nenhuma linha de B muda (snapshot) e nenhum dado de B e lido, so o id que A digitou.",
    };

    /// <summary>A route declared "without identifier" that A calls and that is NOT expected to answer 2xx, with the status and why. Everything else declared must answer 2xx, or the snapshot of B proves nothing for it.</summary>
    public static readonly IReadOnlyDictionary<string, (int Status, string Motivo)> StatusDaRotaDeclarada = new Dictionary<string, (int, string)>(StringComparer.Ordinal)
    {
        ["estenderAgendaHoje"] = (409, "a semente deixa a agenda aberta o dia inteiro (para as comandas abrirem a qualquer hora em que a suite roda): nao ha fechamento a estender e a rota responde 409 `sem-horario-para-estender`; estender de verdade esta em AgendaEndpointsTests"),
        ["desvincularGoogle"] = (404, "a conta do dono do teste nunca vinculou o Google (nao ha como vincular sem o provedor): sem vinculo a rota responde 404; o que ela faria e sobre a conta da propria sessao"),
        ["impersonacaoEncerrar"] = (404, "a sessao do teste e normal, nao impersonada: nao ha impersonacao a encerrar e a rota responde 404; o que ela faz e sobre a impersonacao da propria sessao (ImpersonacaoEndpointsTests)"),
        ["iniciarVinculoGoogle"] = (404, "o provedor Google nao esta configurado no teste: a rota responde 404; o que ela faria e sobre a conta da propria sessao"),
        ["criarUnidade"] = (409, "a organizacao semeada ja usa 2 unidades e o limite padrao e 1: a criacao e recusada com 409 `limite-de-unidades`; a criacao feliz e a corrida do limite estao em OrganizacoesDoControlEndpointsTests"),
        ["testarChaveDoAssistente"] = (409, "o servidor do teste nao tem ASSISTENTE_MASTER_KEY: a rota responde 409 `indisponivel` antes de qualquer provedor; o teste feliz, com o provedor simulado, esta em AssistenteEndpointsTests"),
        ["salvarChaveDoAssistente"] = (409, "idem testarChaveDoAssistente: sem a chave mestra nada se guarda (409 `indisponivel`)"),
        ["iniciarConversaDoAssistente"] = (409, "idem: sem chave de IA a pergunta e recusada (409 `sem-chave`) antes de gravar qualquer coisa"),
        ["abrirContagem"] = (409, "a semente abre uma contagem de estoque e as rotas de contagem a precisam aberta: abrir outra e recusado com 409 enquanto ela esta aberta"),
    };

    /// <summary>A creation or edit with free text that the duplicate check does not exercise, with the true reason (the fresh text does not reach the insert, or the field is no key of anything).</summary>
    public static readonly IReadOnlyDictionary<string, string> TextoDeclarado = new Dictionary<string, string>(StringComparer.Ordinal);

    private const string AcaoDePreparo = "A acao muda a etapa do pedido, entao uma segunda chamada nova na mesma etapa responde 409 e a comparacao com uma chave nova nao se aplica. A prova de que o acaoId de outra organizacao vale como novo e Each_step_needs_its_permission_and_another_organization_finds_no_order (EtapasDoPreparoEndpointsTests); a chave unica da tabela inclui a organizacao.";

    /// <summary>A client-chosen id whose replay is not run on a route, with the true reason. The idempotency keys of one table are replayed on ONE route per table (the first to write B's key in A uses it up for the others, and the table check is the same code); a split or a voucher inside a payment line is a reference to an existing record, not an id the client invents.</summary>
    public static readonly IReadOnlyDictionary<string, string> ReplayDeclarado = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["retirarTrabalhoDeImpressao:estacaoId"] = "O aparelho da estacao se da um nome proprio e ele so e comparado com o nome guardado no proprio trabalho, da propria unidade: nenhuma tabela e procurada por ele. Prova: ComandasEndpointsTests (ImpressaoEndpointsTests).",
        ["confirmarTrabalhoDeImpressao:estacaoId"] = "Idem retirarTrabalhoDeImpressao: com outro nome a estacao nao confirma o trabalho, de qualquer organizacao.",
        ["transferirEstoque:chave"] = "Mesma tabela de movimentos de darEntradaDeEstoque: a chave de B repetida la ja gravou uma linha de A com ela, entao repetir aqui bateria na linha de A (legitimo). A busca por chave e o mesmo codigo; a prova da tabela e a de darEntradaDeEstoque.",
        ["estornarMovimentoDeEstoque:chave"] = "Mesma tabela de movimentos de darEntradaDeEstoque (ver acima); alem disso o estorno so acontece uma vez por movimento, entao uma segunda chamada nova ja nao chega ao insert.",
        ["registrarConsumoInterno:chave"] = "Mesma tabela de baixas de registrarPerda: a chave de B repetida la ja gravou uma linha de A com ela. A prova da tabela e a de registrarPerda.",
        ["estornarBaixa:chave"] = "Mesma tabela de baixas de registrarPerda (ver acima); o estorno so acontece uma vez por baixa.",
        ["receberCompra:chave"] = "Mesma tabela de compras de registrarCompra: a chave de B repetida la ja gravou uma linha de A com ela; o recebimento tambem so e aceito no estado certo da compra. A prova da tabela e a de registrarCompra.",
        ["criarPedidoDeCompra:chave"] = "Mesma tabela e mesmo codigo de registrarCompra: a chave de B repetida la ja gravou uma linha de A com ela. A prova da tabela e a de registrarCompra.",
        ["importarNfe:chave"] = "Mesma tabela de compras de registrarCompra (ver acima); a nota tambem e recusada por ja ter sido importada. A prova da tabela e a de registrarCompra.",
        ["receberRecebimentoDaComanda:divisaoId"] = "Referencia a uma divisao que ja existe (nao e id escolhido pelo cliente): o corpo da rota so a usa se ela existir na comanda; o caso de referencia cruzada dela nao e coberto aqui (ver o fechamento do F4-0248).",
        ["receberRecebimentoDaComanda:voucherId"] = "Referencia a um voucher que ja existe (nao e id escolhido pelo cliente); o caso de referencia cruzada dele nao e coberto aqui (ver o fechamento do F4-0248).",
        ["comecarPedidoDePreparo:acaoId"] = AcaoDePreparo,
        ["comecarItemDePreparo:acaoId"] = AcaoDePreparo,
        ["marcarProntoPedidoDePreparo:acaoId"] = AcaoDePreparo,
        ["marcarProntoItemDePreparo:acaoId"] = AcaoDePreparo,
        ["marcarEntreguePedidoDePreparo:acaoId"] = AcaoDePreparo,
        ["marcarEntregueItemDePreparo:acaoId"] = AcaoDePreparo,
        ["voltarEtapaDoPedidoDePreparo:acaoId"] = AcaoDePreparo,
        ["voltarEtapaDoItemDePreparo:acaoId"] = AcaoDePreparo,
        ["recusarItemDePreparo:acaoId"] = AcaoDePreparo,
        ["reenviarPedidoDePreparo:acaoId"] = AcaoDePreparo,
    };

    /// <summary>Seeds the seeder could not create (listed by the kind or the route it reports). Empty is the goal; an entry is a declared hole, never a silent one.</summary>
    public static readonly IReadOnlySet<string> SemSemente = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>For a route, which seed answers a kind of path or body id: the default comanda is closed and has no split, so the split-bill read asks for the comanda that has one.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> SementeDaRota = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
    {
        ["alterarContaAPagar"] = new Dictionary<string, string> { ["conta-a-pagar"] = "conta-a-pagar-propria", ["categoria"] = "categoria-despesa" },
        ["alterarPedidoDeCompra"] = new Dictionary<string, string> { ["compra"] = "pedido-de-compra" },
        ["baixarPdfDoPedidoDeCompra"] = new Dictionary<string, string> { ["compra"] = "pedido-de-compra" },
        ["enviarPedidoDeCompra"] = new Dictionary<string, string> { ["compra"] = "pedido-a-enviar" },
        ["confirmarPedidoDeCompra"] = new Dictionary<string, string> { ["compra"] = "pedido-enviado" },
        ["descartarPedidoDeCompra"] = new Dictionary<string, string> { ["compra"] = "pedido-a-descartar" },
        ["ratearContaAPagar"] = new Dictionary<string, string> { ["conta-a-pagar"] = "conta-a-pagar-rateio" },
        ["pagarContaAPagar"] = new Dictionary<string, string> { ["conta-a-pagar"] = "conta-a-pagar-pagavel", ["conta-financeira"] = "conta-financeira-com-saldo" },
        ["confirmarTrabalhoDeImpressao"] = new Dictionary<string, string> { ["trabalho-de-impressao"] = "trabalho-retirado" },
        ["definirAvisoNoCalendario"] = new Dictionary<string, string> { ["tipo-de-importacao"] = "tipo-de-aviso" },
        ["getFinanceiroDoEvento"] = new Dictionary<string, string> { ["calendario"] = "evento-com-financeiro" },
        ["getResultadoDoEvento"] = new Dictionary<string, string> { ["calendario"] = "evento-com-financeiro" },
        ["recalcularResultadoDoEvento"] = new Dictionary<string, string> { ["calendario"] = "evento-com-financeiro" },
        ["salvarFinanceiroDoEvento"] = new Dictionary<string, string> { ["calendario"] = "evento-com-financeiro" },
        ["gerarContaDoEvento"] = new Dictionary<string, string> { ["calendario"] = "evento-com-financeiro", ["categoria"] = "categoria-despesa" },
        ["removerFinanceiroDaData"] = new Dictionary<string, string> { ["calendario"] = "evento-com-data-propria" },
        ["excluirPerfil"] = new Dictionary<string, string> { ["perfil"] = "perfil-livre" },
        ["getDivisaoDaComanda"] = new Dictionary<string, string> { ["comanda"] = "comanda-dividida" },
        ["definirAreaDaMesa"] = new Dictionary<string, string> { ["mesa"] = "mesa-da-area", ["area"] = "area-da-mesa" },
        ["pagarComissoes"] = new Dictionary<string, string> { ["comissao"] = "comissao-aberta", ["conta"] = "conta-da-comissao" },
        ["recontarDiferenca"] = new Dictionary<string, string> { ["turno"] = "turno-pendente", ["metodo"] = "metodo-fora-do-dinheiro" },
        ["transferirEstoque"] = new Dictionary<string, string> { ["unidade"] = "unidade-filial" },
        ["fecharTurno"] = new Dictionary<string, string> { ["metodo"] = "metodo-fora-do-dinheiro" },
        ["criarContaAPagar"] = new Dictionary<string, string> { ["categoria"] = "categoria-despesa" },
        ["atualizarCategoriaDeDespesa"] = new Dictionary<string, string> { ["categoria"] = "categoria-despesa" },
        ["lancarNaContaFinanceira"] = new Dictionary<string, string> { ["categoria"] = "categoria-despesa" },
        ["apagarCategoriaDeDespesa"] = new Dictionary<string, string> { ["categoria"] = "categoria-despesa" },
        ["listContasAPagar"] = new Dictionary<string, string> { ["categoria"] = "categoria-despesa" },
    };

    /// <summary>Routes whose path parameter is a catalog constant (the key of a setting), not a record: A's own call is a normal 2xx on A's own values. What matters is that A sees and writes only its own layer, never B's value.</summary>
    public static readonly IReadOnlyDictionary<string, string> ChaveDeCatalogo = Agrupar(
        ("A chave e uma constante do catalogo de configuracoes, igual nas duas organizacoes; o valor e por organizacao. A le e grava so o proprio valor (a historia de A difere da de B) e o snapshot de B prova que nada de B muda.", ["alterarConfiguracao", "historicoConfiguracao", "restaurarConfiguracao"]),
        ("O tipo e uma constante do servidor (fornecedores, mesas, metodos-de-pagamento, saldos-iniciais), igual nas duas organizacoes, e nao um registro: a rota age so sobre os dados e o mapeamento da propria organizacao (RLS), o mesmo importacaoId em duas organizacoes e importacao nova de cada uma, e o snapshot de B prova que nada de B muda. Prova: ComandasEndpointsTests, The_new_routes_need_their_permission_refuse_hostile_files_and_keep_organizations_apart.", ["modeloDaImportacaoEmMassa", "lerMapeamentoDeImportacao", "salvarMapeamentoDeImportacao", "previaDaImportacaoEmMassa", "importarEmMassa", "historicoDeImportacaoEmMassa"]),
        ("A camada e o tipo de aviso sao constantes do servidor, iguais nas duas organizacoes, e nao registros: a rota grava so a chave da propria organizacao (RLS) e o snapshot de B prova que nada de B muda. Prova: InsumosEndpointsTests, Each_new_layer_leaves_only_with_its_own_permission_and_the_organization_can_turn_a_layer_off.", ["definirCamadaDoCalendario", "definirAvisoNoCalendario"]),
        ("O assunto e uma constante do servidor (vendas, cozinha, estoque, caixa, financeiro), igual nas duas organizacoes, e nao um registro: a rota grava so a opcao da propria organizacao (RLS) e o snapshot de B prova que nada de B muda. Prova: AssistenteEndpointsTests, The_owner_turns_a_kind_of_data_off_and_it_stops_at_once_only_in_their_house.", ["alterarDadosDoAssistente"]));

    /// <summary>Routes where B's identifier is refused with 403 BY DESIGN (the destination is validated against the caller's own scope, not against a permission), so a 403 is the isolation answer.</summary>
    public static readonly IReadOnlyDictionary<string, string> RecusaPorEscopo = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["trocarUnidadeAtiva"] = "O destino e validado contra as unidades da propria pessoa: unidade de outra organizacao recebe 403 (DoisTenantsEndpointsTests, primeiro cenario).",
        ["transferirEstoque"] = "O destino da transferencia e validado contra as unidades da propria pessoa: unidade de outra organizacao recebe 403.",
    };

    /// <summary>
    /// Routes whose generated case runs but whose positive control is missing (B on its own id does not reach the record, or B's answer carries nothing that names B's own records). Each is stated
    /// honestly with its reason; one that gains a control fails the suite until it is removed from here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> SemControle = Agrupar(
        ("O servidor do teste nao tem ASSISTENTE_MASTER_KEY, entao nenhuma unidade tem IA: `pronto` e falso para todos. A prova positiva, com o provedor simulado, esta em AssistenteEndpointsTests (A_conversation_is_only_of_who_wrote_it_in_that_unit).", ["getSituacaoDoAssistente"]),
        ("A resposta vem da PLATAFORMA (regras de funcionalidade e comunicados, tabelas sem organizacao_id) filtrada pela organizacao da sessao, e a organizacao de B do teste nao tem regra nem comunicado proprio: nao ha dado de B para alcancar nem diferenca para medir. A prova positiva (a regra e o comunicado de B nao chegam a A, e o de A chega so a A) esta em FuncionalidadesEComunicadosEndpointsTests.", ["getFuncionalidades", "listComunicados"]),
        ("A resposta e o estado da assinatura da PROPRIA organizacao da sessao, lido da linha dela (a RLS mostra so a propria); nao ha identificador na rota nem registro de B para alcancar. A prova positiva (cada estado devolve o seu acesso) esta em OrganizacoesDoControlEndpointsTests (OrganizacoesDoControlEndpointsTests.cs).", ["getAssinaturaEstado"]),
        ("Na CRIACAO de um grupo o campo opcoes[].id nao referencia registro nenhum: o grupo e novo e nao tem opcoes existentes, entao o servico recusa qualquer id (GestaoDeOpcoes.Montar, existentes vazio: 400 para o id de B e para um id sorteado, iguais). B com o id da propria opcao tambem recebe 400: nao ha como B alcancar um registro por esse campo. A prova e a igualdade das respostas, a varredura de A (a tabela opcoes nao guarda id de B) e o snapshot de B; a alteracao (alterarGrupoDeOpcao) tem controle positivo.", [
            "criarGrupoDeOpcao"]),
        ("Os avisos sao da PESSOA da sessao (filtro por usuario_id e RLS da organizacao) e os tipos e ajustes da organizacao: B do teste nao tem aviso nem ajuste proprio, entao nao ha diferenca para medir. A prova positiva (o aviso de A nao chega a B, cada pessoa ve so o seu) esta em InsumosEndpointsTests.", ["listDestinatariosDeAvisos"]),
        ("O relatorio compara duas contagens de estoque aprovadas (contagemInicialId e contagemFinalId, ambas obrigatorias): a semente de B so abre uma contagem, aberta, e o relatorio a recusa com 400 tanto para o id de B quanto para um sorteado, entao a resposta de B nao difere da de uma organizacao vazia. A isolacao das contagens e provada pelas rotas de contagem; o relatorio le pela RLS.", ["getCmvTeoricoXReal"]),
        ("A confirmacao e a resposta da PROPRIA pessoa a um convite: o item de B do teste nao a convida, entao a rota recusa com 403 (nao e convidado) mesmo no proprio item. Com o id de B, A recebe 404 igual a um id inexistente (sem oraculo de existencia); a prova positiva esta nos testes do calendario (F4-0310).", ["confirmarPresencaNoCalendario"]),
        ("O mapeamento salvo e o historico de importacoes sao da organizacao da sessao (RLS); a B do teste nao salvou mapeamento nem importou deste tipo, entao nao ha diferenca para medir, e o PUT de B sem colunas validas e recusado igual. A prova positiva (o mapeamento e o historico de A nao chegam a B) esta em ComandasEndpointsTests, The_saved_mapping_comes_back_on_the_next_import_and_the_preview_uses_it e The_new_routes_need_their_permission_refuse_hostile_files_and_keep_organizations_apart.", ["lerMapeamentoDeImportacao", "salvarMapeamentoDeImportacao", "historicoDeImportacaoEmMassa"]),
        ("O desfazer acha a importacao pelo id na propria organizacao (RLS) e so atua sobre os tipos desta importacao; o id de B nao existe para A e responde 404 igual a um id sorteado. O controle positivo do gerador nao alcanca a importacao semeada, entao a prova esta em ComandasEndpointsTests: The_new_routes_need_their_permission_refuse_hostile_files_and_keep_organizations_apart (o id real de A desfeito por B responde 404) e Suppliers_preview_writes_nothing_apply_audits_once_modes_apply_and_undo_deactivates_what_was_created (o proprio dono desfaz pelo id).", ["desfazerImportacaoEmMassa"]),
        ("O endereco iCal e da PESSOA da sessao (filtro por usuario_id e RLS da organizacao); B do teste nao gera endereco, entao nao ha diferenca para medir. A prova positiva (o endereco de A nao mostra B e o de B nao mostra A) esta em ComandasEndpointsTests.", ["obterAssinaturaIcal"]),
        ("A composicao de uma linha do DRE exige o parametro linha (despesas:<grupo>, taxas-de-operadora ou cmv) e as unidades vem da sessao ou da lista de unidades da propria organizacao (400 para a de B): sem a linha o gerador recebe 400 igual para A, B e uma organizacao vazia, entao nao ha diferenca para medir. A prova positiva (as linhas de despesa e a taxa de A somam o valor da linha, B so ve as suas e a unidade de B e recusada para A) esta em InsumosEndpointsTests (os testes do DRE completo, F4-0304).", ["getComposicaoDoDre"]));

    /// <summary>The static import templates: fixed text of the server, the same for every organization and read from none, so B's answer equals an empty organization's by construction. Only these are excused from "B's own answer must differ from an empty one".</summary>
    public static readonly IReadOnlyDictionary<string, string> RespostaEstaticaPorConstrucao = Agrupar(
        ("Modelo estatico da planilha de importacao: texto fixo do servidor, igual em toda organizacao e sem leitura de dado de organizacao; a resposta de B igual a de uma organizacao vazia e o esperado. A de A e a de E1 sao comparadas com a de E0 e varridas por dado de B como as demais.", [
            "modeloDaImportacaoEmMassa", "modeloDaImportacaoDoCardapio", "modeloDaImportacaoDeClientes", "modeloDaImportacaoDeComissoes", "modeloDaImportacaoDeEstoque", "modeloDaImportacaoDeContasAPagar", "modeloDaImportacaoDeFichas", "modeloDaImportacaoDoHistoricoLegado"]));

    private static Dictionary<string, string> Agrupar(params (string Porque, string[] Ids)[] grupos) =>
        grupos.SelectMany(g => g.Ids.Select(id => (id, g.Porque))).ToDictionary(x => x.id, x => x.Porque, StringComparer.Ordinal);
}

/// <summary>How an operation is covered. The report counts these.</summary>
internal enum TipoDeCaso
{
    Global,
    SemIdentificador,
    PorId,
    Lista,
    Referencia,
}

internal sealed record Classificacao(RotaDoContrato Rota, TipoDeCaso Tipo, string? Justificativa);

internal static class Cobertura
{
    /// <summary>
    /// Sorts every operation: declared global, declared without identifier, or covered by a generated case. Anything else is a problem with a message that says what to do. Entries of the registry
    /// that name no route of the contract are problems too, so the registry cannot rot.
    /// </summary>
    public static (List<Classificacao> Casos, List<string> Problemas) Classificar(
        ContratoDaApi contrato, IReadOnlyDictionary<string, string> globais, IReadOnlyDictionary<string, string> semIdentificador)
    {
        var operacoes = contrato.Rotas;
        var casos = new List<Classificacao>();
        var problemas = new List<string>();
        foreach (var op in operacoes)
        {
            if (globais.TryGetValue(op.Id, out var global))
            {
                casos.Add(new Classificacao(op, TipoDeCaso.Global, global));
            }
            else if (op.ParametrosDeCaminho.Count > 0)
            {
                casos.Add(new Classificacao(op, TipoDeCaso.PorId, null));
                problemas.AddRange(op.ParametrosDeCaminho.Where(p => Recursos.DoParametro(op.Caminho, p) is null)
                    .Select(p => $"{op.Chave} ({op.Id}): the path parameter '{{{p}}}' names a kind of record the isolation suite does not know. Add it to Recursos (and a seed) so A can call it with B's id."));
            }
            else if (op.EhLeitura)
            {
                casos.Add(new Classificacao(op, TipoDeCaso.Lista, null));
            }
            else if (PropriedadesDeReferencia(contrato, op).Count > 0)
            {
                casos.Add(new Classificacao(op, TipoDeCaso.Referencia, null));
            }
            else if (semIdentificador.TryGetValue(op.Id, out var porque))
            {
                casos.Add(new Classificacao(op, TipoDeCaso.SemIdentificador, porque));
            }
            else
            {
                problemas.Add($"{op.Chave} ({op.Id}) has no isolation case: it is not a read, takes no id in the path and names no existing record in the body. Declare it in IsolamentoRegistro.SemIdentificador with a written justification, or Globais if it belongs to no organization.");
            }
        }

        problemas.AddRange(operacoes.SelectMany(o => UuidsSemTipo(contrato, o)));
        problemas.AddRange(casos.Where(c => c.Tipo is TipoDeCaso.PorId or TipoDeCaso.Lista or TipoDeCaso.Referencia && semIdentificador.ContainsKey(c.Rota.Id)).Select(c => $"IsolamentoRegistro.SemIdentificador lists '{c.Rota.Id}', which now has a generated case: remove it."));
        var ids = operacoes.Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        problemas.AddRange(globais.Keys.Concat(semIdentificador.Keys).Where(k => !ids.Contains(k)).Select(k => $"IsolamentoRegistro names '{k}', which is not an operationId of the contract: remove it."));
        problemas.AddRange(globais.Concat(semIdentificador).Where(kv => kv.Value.Trim().Length < 20).Select(kv => $"IsolamentoRegistro: '{kv.Key}' has no real justification."));
        return (casos, problemas);
    }

    /// <summary>The body properties and query parameters that name an existing record of a known kind (B's id can be put there by A), with their kind.</summary>
    public static List<(string Nome, string Tipo)> ReferenciasDe(ContratoDaApi contrato, RotaDoContrato op) =>
        [.. Uuids(contrato, op).Where(u => u.Tipo is not null).Select(u => (u.Nome, u.Tipo!)).Distinct()];

    public static List<string> PropriedadesDeReferencia(ContratoDaApi contrato, RotaDoContrato op) => [.. ReferenciasDe(contrato, op).Select(r => r.Nome)];

    /// <summary>Every uuid-typed field of the body and the query that is neither a known reference nor a declared client-chosen id: the suite refuses to guess, so a new kind of reference cannot slip through unmapped.</summary>
    public static List<string> UuidsSemTipo(ContratoDaApi contrato, RotaDoContrato op) =>
        [.. Uuids(contrato, op).Where(u => u.Tipo is null && !Recursos.ChavesDoCliente.Contains(u.Nome) && !Recursos.EhChaveDaRota(op.Id, u.Nome))
            .Select(u => $"{op.Chave} ({op.Id}): the uuid field '{u.Nome}' of the body or query is not mapped to a kind of record. Map it in Recursos.DaPropriedade (a reference to an existing record) or in Recursos.ChavesDoCliente (an id the client chooses).").Distinct()];

    private static List<(string Nome, string? Tipo)> Uuids(ContratoDaApi contrato, RotaDoContrato op)
    {
        var achados = new List<(string, string?)>();
        foreach (var q in op.Consulta.Where(q => contrato.Resolver(q.Esquema) is JsonObject o && (o["format"]?.GetValue<string>() == "uuid" || NomeDeReferencia(q.Nome))))
        {
            achados.Add((q.Nome, Recursos.DaPropriedade(q.Nome)));
        }

        Percorrer(contrato, op.Corpo, null, null, achados, 0);
        return achados;
    }

    /// <summary>A plain string typed field named like a reference (garcomId, mesaId): the contract does not say it is a uuid, but it carries one, so it is tried and mapped like any other.</summary>
    internal static bool NomeDeReferencia(string nome) => nome.EndsWith("Id", StringComparison.Ordinal) || nome.EndsWith("Ids", StringComparison.Ordinal);

    private static void Percorrer(ContratoDaApi contrato, JsonNode? bruto, string? nome, string? pai, List<(string, string?)> achados, int fundo)
    {
        if (contrato.Resolver(bruto) is not JsonObject o || fundo > 8)
        {
            return;
        }

        if (nome is not null && (o["format"]?.GetValue<string>() == "uuid" || (NomeDeReferencia(nome) && o["type"]?.ToString().Contains("string", StringComparison.Ordinal) == true)))
        {
            achados.Add((nome, Recursos.DaPropriedade(nome, pai)));
        }

        if (o["items"] is { } itens)
        {
            Percorrer(contrato, itens, nome, pai, achados, fundo + 1);
        }

        foreach (var (filho, esquema) in o["properties"]?.AsObject() ?? [])
        {
            Percorrer(contrato, esquema, filho, nome, achados, fundo + 1);
        }
    }
}
