using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Flow4Tech.Tests;

/// <summary>Bodies of the generated requests that the contract alone cannot make valid (a value the business rule accepts, an enum the schema does not declare). Used by the cases and by the seeds.</summary>
internal static class IsolamentoRegistroCorpos
{
    private static string Hoje => DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The first day of the month before: started everywhere, also while the first hours of a month in UTC are still the last day of the previous one on the clock of the unit.</summary>
    internal static string MesPassado => DateTime.UtcNow.AddMonths(-1).ToString("yyyy-MM-01", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>One station, in the list and as the default: the same id in both, also when the seed gives none.</summary>
    private static object SoEsta(Guid? praca) => new { pracaIds = new[] { praca }, pracaPadraoId = praca };

    private static object Importacao(string operationId, Func<string, string?> s, string marcador)
    {
        var caminho = operationId switch
        {
            "importarCardapio" or "previaDaImportacaoDoCardapio" => "/cardapio/importacao",
            "importarEmMassa" or "previaDaImportacaoEmMassa" => "/importacao/fornecedores",
            "importarDeClientes" or "previaDaImportacaoDeClientes" => "/clientes/importacao",
            "importarDeComissoes" or "previaDaImportacaoDeComissoes" => "/equipe/comissoes/importacao",
            "importarDeContasAPagar" or "previaDaImportacaoDeContasAPagar" => "/financeiro/contas-a-pagar/importacao",
            "importarDeFichas" or "previaDaImportacaoDeFichas" => "/estoque/fichas/importacao",
            "importarDoHistoricoLegado" or "previaDaImportacaoDoHistoricoLegado" => "/relatorios/historico-legado/importacao",
            _ => "/estoque/importacao",
        };
        var conteudo = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(PlanilhasDeImportacao[caminho].Replace("B-", marcador + "-", StringComparison.Ordinal)));
        return operationId.StartsWith("importar", StringComparison.Ordinal) && operationId != "importarEstoque"
            ? new { importacaoId = s("chave:importacaoId") is { } v ? Guid.Parse(v) : Guid.CreateVersion7(), formato = "csv", conteudoBase64 = conteudo }
            : new { importacaoId = (Guid?)null, formato = "csv", conteudoBase64 = conteudo };
    }

    /// <summary>B's phone as is; every other tenant gets another one, so a duplicate check that finds B's number is B's and not the tenant's own.</summary>
    internal static string Telefone(string deB, string marcador) => marcador == "B" ? deB : deB[..^1] + "9";

    private static string Pdf => Convert.ToBase64String("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n"u8.ToArray());

    /// <summary>The sheet each import route reads (the same ones the seeder applies), with the marker "B-" that <see cref="Para"/> swaps for the tenant's own.</summary>
    internal static readonly IReadOnlyDictionary<string, string> PlanilhasDeImportacao = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["/clientes/importacao"] = "nome;telefone;email;documento;consentimento\r\nB-Importado;11 98888-1100;;;sim\r\n",
        ["/financeiro/contas-a-pagar/importacao"] = "fornecedor;documento;vencimento;valor;categoria;descricao\r\nB-Distribuidora;NF 1;01/10/2026;10,00;Insumos e mercadorias (CMV);\r\n",
        ["/equipe/comissoes/importacao"] = "garcom;origem;valor;data\r\nB-Colaborador;comanda 1;12,50;15/11/2026\r\n",
        ["/cardapio/importacao"] = DoisTenantsEndpointsTests.PlanilhaDeImportacao,
        ["/estoque/fichas/importacao"] = "produto;insumo;quantidade;unidade\r\nB-ProdutoSemFicha;B-Insumo;1;un\r\n",
        ["/relatorios/historico-legado/importacao"] = "dia;tipo;nome;quantidade;valor\r\n15/11/2025;dia;;42;2100,00\r\n15/11/2025;produto;B-Burger;30;2100,00\r\n",
        ["/importacao/fornecedores"] = "nome;cnpj;contato;telefone;email\r\nB-Fornecedor;;;;\r\n",
        ["/estoque/importacao"] = "tipo;nome;categoria;unidade\r\ninsumo;B-Importado;bebidas;un\r\n",
    };

    public static JsonNode? Para(string operationId, Func<string, string?> s, string marcador = "B", string? foco = null)
    {
        // The control with A's OWN record carries ":proprio" after the focus: some overrides need a different record there (a category cannot be its own parent).
        var proprio = foco?.EndsWith(":proprio", StringComparison.Ordinal) == true;
        foco = proprio ? foco![..^":proprio".Length] : foco;
        Guid? Id(string k) => s(k) is { } v ? Guid.Parse(v) : Guid.CreateVersion7();
        object? corpo = operationId switch
        {
            "criarReceita" or "salvarReceita" => foco == "receita"
                ? new { nome = "B-Receita", medida = "un", rendimento = 1.0, itens = new[] { new { insumoId = (Guid?)null, receitaId = (Guid?)Id("receita"), quantidade = 1.0, medida = "un" } }, versao = 1 }
                : new { nome = "B-Receita", medida = "un", rendimento = 1.0, itens = new[] { new { insumoId = (Guid?)Id("insumo"), receitaId = (Guid?)null, quantidade = 1.0, medida = "un" } }, versao = 1 },
            "definirLimitesDoAssistente" => new { mensagensPorDia = 40, tetoMensal = 1_000_000 },
            "alterarAcoesDoAssistente" => new { ligada = false, camada = "organizacao" },
            "testarChaveDoAssistente" or "salvarChaveDoAssistente" => new { camada = "organizacao", provedor = "anthropic", chave = "chave-inventada-do-teste-0001", modelo = "modelo", avisoVersao = Flow4Tech.Assistente.Domain.AvisoDeEnvio.Versao },
            "registrarPerda" => foco == "produto"
                ? new { quantidade = 1m, motivo = "quebra", chave = Id("chave:chave"), insumoId = (Guid?)null, produtoId = (Guid?)Id("produto") }
                : new { quantidade = 1m, motivo = "quebra", chave = Id("chave:chave"), insumoId = Id("insumo"), produtoId = (Guid?)null },
            "registrarConsumoInterno" => foco == "produto"
                ? new { quantidade = 1m, motivo = "consumo", chave = Id("chave:chave"), insumoId = (Guid?)null, produtoId = (Guid?)Id("produto"), consumidor = "B-equipe" }
                : new { quantidade = 1m, motivo = "consumo", chave = Id("chave:chave"), insumoId = Id("insumo"), produtoId = (Guid?)null, consumidor = "B-equipe" },
            "salvarFichaDoProduto" or "salvarFichaDaOpcao" => new
            {
                itens = foco == "receita"
                    ? new[] { new { insumoId = (Guid?)null, receitaId = (Guid?)Id("receita"), quantidade = 1.0 } }
                    : new[] { new { insumoId = (Guid?)Id("insumo"), receitaId = (Guid?)null, quantidade = 1.0 } },
                versao = 0,
                rendimento = 1.0,
            },
            "alterarCategoria" when foco == "duplicidade" => new { nome = "B-C" + Guid.NewGuid().ToString("N")[..8], ativa = true, versao = 1, categoriaPaiId = (Guid?)null },
            "alterarPromocao" when foco == "duplicidade" => new { versao = 1, nome = "B-Promo", percentual = (decimal?)10m, valorCentavos = (long?)null, todasAsUnidades = true, ativo = true, validoDe = (string?)null, validoAte = (string?)null, diasDaSemana = (int[]?)null, horaInicio = (string?)null, horaFim = (string?)null },
            "alterarCategoria" => new
            {
                nome = "B-C" + Guid.NewGuid().ToString("N")[..8],
                ativa = true,
                versao = 1,
                categoriaPaiId = foco == "categoria" && !proprio ? Id("categoria") : Id("categoria-pai"),
            },
            "pagarComissoes" => new
            {
                garcomId = Id("conta"),
                lancamentoIds = new[] { foco == "comissao" && proprio ? Id("comissao-2") : Id("comissao") },
                venceEm = DateTime.UtcNow.Date.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            },
            "receberRecebimentoDaComanda" => new
            {
                versao = 1,
                linhas = new[]
                {
                    new
                    {
                        pagamentoId = Id("chave:pagamentoId"),
                        metodoId = foco == "cliente" ? Id("metodo-credito") : Id("metodo"),
                        recebidoCentavos = 100L,
                        gorjetaCentavos = (long?)null,
                        divisaoId = s("chave:divisaoId") is { } divisao ? Guid.Parse(divisao) : (Guid?)null,
                        divisaoParte = (int?)null,
                        clienteId = foco == "cliente" ? Id("cliente") : null,
                        voucherId = s("chave:voucherId") is { } voucher ? Guid.Parse(voucher) : (Guid?)null,
                    },
                },
            },
            "comecarPedidoDePreparo" or "marcarProntoPedidoDePreparo" or "marcarEntreguePedidoDePreparo" or "voltarEtapaDoPedidoDePreparo"
                or "comecarItemDePreparo" or "marcarProntoItemDePreparo" or "marcarEntregueItemDePreparo" or "voltarEtapaDoItemDePreparo" => new { acaoId = Guid.CreateVersion7(), de = "novo" },
            "reenviarPedidoDePreparo" => new { acaoId = Guid.CreateVersion7() },
            "recusarItemDePreparo" => new { acaoId = Guid.CreateVersion7(), de = "novo", motivo = "problema" },
            "marcarAcabouNaUnidade" => new { acabou = true },
            "criarFornecedor" or "alterarFornecedor" => new { nome = "B-Fornecedor", cnpj = NfeDeExemplo.Cnpj, insumoIds = new[] { Id("insumo") }, versao = 1 },
            "escolherFornecedorPreferido" => new { fornecedorId = Id("fornecedor") },
            "registrarCompra" => new { fornecedorId = Id("fornecedor"), chave = Id("chave:chave"), itens = new[] { new { insumoId = Id("insumo"), quantidade = 5m, valorTotalCentavos = 1_000L } } },
            "criarPedidoDeCompra" => new { fornecedorId = Id("fornecedor"), chave = Id("chave:chave"), itens = new[] { new { insumoId = Id("insumo"), quantidade = 5m } }, observacao = "B-Observacao" },
            // Not the contents of the seed: the same contents write nothing.
            "alterarPedidoDeCompra" => new { versao = 1, itens = new[] { new { insumoId = Id("insumo"), quantidade = 7m } } },
            "enviarPedidoDeCompra" or "confirmarPedidoDeCompra" or "descartarPedidoDeCompra" => new { versao = 1 },
            "receberCompra" => new { chave = Id("chave:chave"), itens = new[] { new { linha = 1, quantidade = 1.0, valorTotalCentavos = 100L } }, encerrar = false },
            "criarColaborador" or "alterarColaborador" => new { nome = "B-Colaborador", funcao = "garcom", telefone = Telefone("(11) 97777-0001", marcador), usuarioId = foco == "conta" ? Id("conta") : null, unidadeIds = new[] { Id("unidade") }, ativo = true, versao = 1 },
            "criarContaAPagar" or "alterarContaAPagar" => new { categoriaId = Id("categoria"), valorCentavos = 10_000L, venceEm = DateTime.UtcNow.Date.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao = "B-Conta", versao = 1 },
            "definirDestinatariosDeAviso" => new { tipo = "conta-pagar-vence-hoje", perfis = new[] { new { perfilId = Id("perfil"), recebe = true } } },
            "pagarContaAPagar" => new { valorCentavos = 100L, contaFinanceiraId = Id("conta-financeira"), metodo = "dinheiro" },
            "criarContaAReceberAvulsa" => new { valorCentavos = 100L, venceEm = DateTime.UtcNow.Date.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao = "B-AvulsaNova", categoriaDeReceitaId = Id("categoria-receita") },
            "receberContaAReceberAvulsa" => new { valorCentavos = 1L, contaFinanceiraId = Id("conta-financeira") },
            "cancelarContaAReceberAvulsa" => new { motivo = "B-Cancelada" },
            "definirPrazoDeFiado" => new { prazoDias = 7 },
            "baixarContasAReceber" => new { contasAReceberIds = new[] { Id("conta-a-receber") }, valorRecebidoCentavos = 1L, contaFinanceiraId = Id("conta-financeira"), categoriaDoAjusteId = Id("categoria-despesa") },
            "criarContaFinanceira" => new { nome = "B-ContaNova", tipo = "banco", saldoInicialCentavos = 0L, daOrganizacao = true },
            "atualizarContaFinanceira" => new { nome = "B-ContaRenomeada" },
            "lancarNaContaFinanceira" => new { sentido = "entrada", valorCentavos = 100L, categoriaId = Id("categoria"), motivo = "B-Lancamento" },
            "transferirEntreContasFinanceiras" => new { contaDeOrigemId = Id("conta-financeira"), contaDeDestinoId = Id("conta-financeira2"), valorCentavos = 100L, motivo = "B-Transferencia" },
            "atualizarCategoriaDeDespesa" => new { nome = "B-Renomeada" },
            "pedirPacoteDoContador" => new { mes = MesPassado, unidadeIds = new[] { Id("unidade") } },
            "ratearContaAPagar" => new { partilhas = new[] { new { unidadeDoRateioId = Id("unidade"), percentualBp = 10_000 } } },
            "anexarArquivoNaConta" => new { nome = "B-boleto.pdf", conteudoBase64 = Pdf },
            "criarItemDoCalendario" => new { tipo = "evento", titulo = "B-Evento", data = Hoje, diaInteiro = true, responsaveis = new[] { Id("conta") } },
            // The control of the cost, tried before the one of the product, saved the event once: the product is only looked up with the version it left.
            "salvarFinanceiroDoEvento" => new { tipo = "B-Pagode", atracao = "B-Banda", custos = new[] { new { custoId = Id("custo-do-evento"), descricao = "B-Cache", previstoCentavos = 80_000L } }, couvertCentavos = 1_500L, produtoId = foco == "produto" ? Id("produto") : null, versao = foco == "produto" ? 2 : 1 },
            "gerarContaDoEvento" => new { custoId = Id("custo-do-evento"), valorCentavos = 80_000L, venceEm = Hoje, categoriaId = Id("categoria") },
            "confirmarPresencaNoCalendario" => new { resposta = "aceito" },
            "alterarItemDoCalendario" => new { item = new { tipo = "tarefa", titulo = "B-Tarefa", data = Hoje, diaInteiro = true }, escopo = "esta-e-seguintes", dataOcorrencia = Hoje, versao = 1 },
            "importarNfe" => new
            {
                arquivo = Convert.ToBase64String(NfeDeExemplo.Bytes(NfeDeExemplo.Xml(100000 + (Environment.TickCount64 % 800000)))),
                chave = Id("chave:chave"),
                itens = new[] { new { linha = 1, insumoId = (Guid?)Id("insumo"), quantidade = (decimal?)1m } },
                compraId = foco == "compra" ? Id("compra") : null,
            },
            "definirPracasDaUnidade" => SoEsta(Id("praca")),
            "alterarPraca" => new { nome = "B-Cozinha", ordem = 1, ativa = true },
            "simularPrecos" => foco == "categoria"
                ? new { produtoIds = (Guid?[]?)null, categoriaId = (Guid?)Id("categoria"), modo = "alvo" }
                : new { produtoIds = (Guid?[]?)new[] { Id("produto") }, categoriaId = (Guid?)null, modo = "alvo" },
            "aplicarPrecosSimulados" => new { precos = new[] { new { produtoId = Id("produto"), versao = 1, precoAtualCentavos = 1_000L, precoCentavos = 1_000L } } },
            "definirAlvoDeMargemDeProduto" or "definirAlvoDeMargemDeCategoria" => new { percentual = 40 },
            "definirDestinoDePreparoDeProduto" or "definirDestinoDePreparoDeCategoria" => new { modo = "praca", pracaId = Id("praca") },
            "retirarTrabalhoDeImpressao" => new { estacaoId = Id("chave:estacaoId") },
            "confirmarTrabalhoDeImpressao" => new { estacaoId = Id("chave:estacaoId"), tentativa = 1 },
            "criarImpressora" or "alterarImpressora" => new { nome = "B-Impressora", largura = 80, pracaIds = new[] { Id("praca") }, ativa = true },
            "criarReserva" => new { nome = "B-Reserva", telefone = Telefone("11999990000", marcador), pessoas = 2, horario = DateTime.UtcNow.AddDays(1).ToString("O", System.Globalization.CultureInfo.InvariantCulture), mesaId = Id("mesa"), observacao = "B-obs" },
            "criarPromocao" => new { nome = "B-Promo", tipo = "percentual", percentual = 10m, todasAsUnidades = true, ativo = true, produtos = new[] { new { produtoId = Id("produto") } } },
            "abrirComanda" => new { id = Id("chave:id"), identificacao = (string?)null, mesaId = Id("mesa"), pessoas = 1 },
            "aplicarDescontoNaComanda" => new { versao = 1, percentual = 5m, motivo = "B-cliente", itemId = foco == "item" ? Id("item") : null },
            "previaDivisaoDaConta" => foco == "item"
                ? new { modo = "item", grupos = (object?)new[] { new[] { Id("item") }, new[] { Id("item2") } }, gorjetaCentavos = 100 }
                : new { modo = "assento", grupos = (object?)null, gorjetaCentavos = 100 },
            "dividirContaDaComanda" => foco == "assento"
                ? new { divisaoId = Id("chave:divisaoId"), versao = 1, pedido = new { modo = "assento", grupos = (object?)null, gorjetaCentavos = 100 } }
                : new { divisaoId = Id("chave:divisaoId"), versao = 1, pedido = new { modo = "item", grupos = (object?)new[] { new[] { Id("item") }, new[] { Id("item2") } }, gorjetaCentavos = 100 } },
            "cancelarItem" or "cancelarComanda" => new { versao = 1, motivo = "erro-de-lancamento" },
            "editarCliente" => new { nome = "B-Cliente", telefone = Telefone("11987654321", marcador) },
            "pedirRestauracaoDeArquivo" => new { meses = new[] { "2020-01" } },
            "salvarAgendaSemana" => new { semana = Enumerable.Range(0, 7).Select(_ => new { abre = "06:00", fecha = "06:00" }).ToArray(), motivo = "B-agenda" },
            "salvarAgendaExcecoes" => new { excecoes = new[] { new { dia = DateTime.UtcNow.Date.AddDays(3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), janela = new { abre = "12:00", fecha = "20:00" } } }, motivo = "B-excecao" },
            "estenderAgendaHoje" => new { fecha = "23:59", motivo = "B-evento" },
            "cadastrarCliente" => new { nome = "B-Novo" + Guid.NewGuid().ToString("N")[..6], telefone = "119" + Guid.NewGuid().ToString("N").Where(char.IsDigit).Take(8).Aggregate("", (a, c) => a + c).PadRight(8, '1'), email = (string?)null, documento = (string?)null, consentimento = new { concedido = true, finalidade = "relacionamento", versaoDoTexto = "v1" } },
            "criarInsumo" => new { nome = "B-Insumo" + Guid.NewGuid().ToString("N")[..6], categoria = "bebidas", unidadeBase = "un", controlaEstoque = true },
            "lerNfe" => new { arquivo = Convert.ToBase64String(NfeDeExemplo.Bytes(NfeDeExemplo.Xml(100000 + (Environment.TickCount64 % 800000)))) },
            "trocarSenha" => new { senhaAtual = DoisTenantsEndpointsTests.NovaSenha, novaSenha = "outra-senha-longa-2026" },
            "receberPagamento" => new { pagamentoId = Id("chave:pagamentoId"), recebidoCentavos = 100L, versao = 1 },
            "receberFiado" => new { recebimentoId = Id("chave:recebimentoId"), metodoId = foco == "metodo" && !proprio ? Id("metodo") : Id("metodo-dinheiro"), valorCentavos = 10L },
            "substituirRegrasDoPerfil" or "definirOverridesDaConta" => new { regras = new[] { new { efeito = "allow", permissao = "organizacao:ver-unidades", unidadeDaRegraId = foco == "unidade" ? Id("unidade") : null } } },
            "definirWidgetsDoDashboard" => new { widgets = Array.Empty<string>() },
            "definirDestinatarioDoResumoDoDia" => new { secoes = new[] { "vendas" }, porEmail = false },
            "alterarConfiguracao" => new { camada = "organizacao", valor = "7", motivo = "B-turno" },
            "restaurarConfiguracao" => new { camada = "organizacao", versao = 1 },
            "importarDeFichas" or "importarDoHistoricoLegado" or "previaDaImportacaoDeFichas" or "previaDaImportacaoDoHistoricoLegado" or "importarCardapio" or "importarDeClientes" or "importarDeComissoes" or "importarDeContasAPagar" or "importarEstoque" or "importarEmMassa" or "previaDaImportacaoEmMassa" or "previaDaImportacaoDoCardapio" or "previaDaImportacaoDeClientes" or "previaDaImportacaoDeComissoes" or "previaDaImportacaoDeContasAPagar" or "previaDaImportacaoDeEstoque" => Importacao(operationId, s, marcador),
            "emitirVoucher" => new { voucherId = Id("chave:voucherId"), valorCentavos = 100, motivo = "B-fidelidade" },
            _ => null,
        };
        return corpo is null ? null : JsonNode.Parse(JsonSerializer.Serialize(corpo).Replace("\"B-", $"\"{marcador}-", StringComparison.Ordinal));
    }
}

/// <summary>
/// Gives a tenant one record of every kind a route can name, through the real routes of the API as its founder (the ids come from the database afterwards, so no response shape is guessed). A kind it
/// cannot create is listed in <see cref="Pendentes"/>: the suite fails on it unless the registry declares it.
/// </summary>
internal sealed class SemeadorDeIsolamento(DoisTenantsEndpointsTests suporte, HttpClient client, DoisTenantsEndpointsTests.Tenant tenant, string token, string marcador)
{
    private static readonly string[] SaudeDoDia = ["saude-do-dia"];

    private static readonly string[] Vendas = ["vendas"];

    private readonly Dictionary<string, string> _ids = new(StringComparer.Ordinal);

    public List<string> Pendentes { get; } = [];

    /// <summary>The free texts this tenant sent through the seeding routes, by the route ("POST /compras/fornecedores", ids as {id}) and the field of the body ("nome"): the text a duplicate check of another organization would collide with.</summary>
    public Dictionary<string, Dictionary<string, string>> TextosPorRota { get; } = new(StringComparer.Ordinal);

    internal static string NormalizarCaminho(string caminho) => System.Text.RegularExpressions.Regex.Replace(caminho.Split('?')[0], "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|\\{[^}]+\\}", "{id}", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));

    private void Registrar(HttpMethod metodo, string caminho, JsonNode? corpo)
    {
        if (corpo is not JsonObject objeto)
        {
            return;
        }

        var chave = $"{metodo.Method} {NormalizarCaminho(caminho)}";
        foreach (var (campo, valor) in objeto)
        {
            if (valor is JsonValue v && v.TryGetValue<string>(out var texto) && texto.Length >= 3 && !Guid.TryParse(texto, out _) && !DateTime.TryParse(texto, System.Globalization.CultureInfo.InvariantCulture, out _))
            {
                if (!TextosPorRota.TryGetValue(chave, out var campos))
                {
                    TextosPorRota[chave] = campos = new Dictionary<string, string>(StringComparer.Ordinal);
                }

                campos.TryAdd(campo, texto);
            }
        }
    }

    public async Task<Dictionary<string, string>> SemearAsync()
    {
        _ids["unidade"] = tenant.Unit.ToString("D");
        _ids["conta"] = tenant.Operational.Id.ToString("D");
        _ids["chave"] = "sessao.inatividade-horas";
        _ids["tipo-de-importacao"] = "fornecedores";
        _ids["camada-do-calendario"] = "assinatura";
        _ids["assunto-do-assistente"] = "caixa";
        _ids["tipo-de-aviso"] = "calendario-lembrete";
        _ids["sessao"] = (await DoisTenantsEndpointsTests.LoginAsync(client, tenant.OwnerEmail, DoisTenantsEndpointsTests.DonoSenha)).SessaoId.ToString("D");

        // A commission rate BEFORE the salão flow, so the comanda it closes books a commission entry for its waiter (the founder).
        await Ok(HttpMethod.Put, "/equipe/comissao", new { camada = "organizacao", percentual = 7.5 });

        // The kitchen BEFORE the salão flow, so the rounds of the flow become its orders.
        if (await Criar(HttpMethod.Post, "/cozinha/pracas", new { nome = "B-Cozinha" }) is { } praca)
        {
            _ids["praca"] = praca.ToString("D");
        }

        await Ok(HttpMethod.Put, "/configuracoes/cozinha.fila-de-preparo", new { camada = "organizacao", valor = "true" });

        // The salão flow: shift, category, product, option group, comanda with a round, payment, closing; then a discount comanda and a split comanda.
        var salao = await DoisTenantsEndpointsTests.RunSalaoAsync(client, tenant);
        _ = await DoisTenantsEndpointsTests.RunDescontoAsync(client, salao);
        _ = await DoisTenantsEndpointsTests.RunDivisaoAsync(client, salao);
        await Ok(HttpMethod.Put, "/configuracoes/sessao.inatividade-horas", new { camada = "organizacao", valor = "5" });
        await SemearCaixaAsync();

        var area = await Criar(HttpMethod.Post, "/mesas/areas", new { nome = "B-Varanda" });
        var mesa = await Criar(HttpMethod.Post, "/mesas", new { identificacao = "B-M1", capacidade = 6, areaId = area });
        if (area is { } areaCriada && mesa is { } mesaCriada)
        {
            _ids["area"] = areaCriada.ToString("D");
            _ids["mesa"] = mesaCriada.ToString("D");
        }

        // A table and an area of their own for definirAreaDaMesa: the generated calls of the other table and area routes deactivate or move the default ones.
        var areaLivre = await Criar(HttpMethod.Post, "/mesas/areas", new { nome = "B-Salao" });
        var mesaLivre = await Criar(HttpMethod.Post, "/mesas", new { identificacao = "B-M2", capacidade = 4 });
        if (areaLivre is { } areaLivreCriada && mesaLivre is { } mesaLivreCriada)
        {
            _ids["area-da-mesa"] = areaLivreCriada.ToString("D");
            _ids["mesa-da-area"] = mesaLivreCriada.ToString("D");
        }

        await Criar(HttpMethod.Post, "/reservas", new { nome = "B-Reserva", telefone = IsolamentoRegistroCorpos.Telefone("11999990000", marcador), pessoas = 2, horario = DateTime.UtcNow.Date.AddDays(1).AddHours(15).ToString("O", System.Globalization.CultureInfo.InvariantCulture), mesaId = mesa, observacao = "B-obs" });
        var cliente = await Criar(HttpMethod.Post, "/clientes", new { nome = "B-Cliente", telefone = IsolamentoRegistroCorpos.Telefone("11987654321", marcador), consentimento = new { concedido = true, finalidade = "relacionamento", versaoDoTexto = "v1" } });
        if (cliente is { } clienteCriado)
        {
            _ids["cliente"] = clienteCriado.ToString("D");
        }

        await Criar(HttpMethod.Post, $"/clientes/{cliente}/vouchers", new { voucherId = Guid.CreateVersion7(), valorCentavos = 500, motivo = "B-fidelidade" });
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        await Criar(HttpMethod.Post, "/promocoes", new { nome = "B-Promo", tipo = "percentual", percentual = 10m, todasAsUnidades = true, ativo = true, produtos = new[] { new { produtoId = produto } } });

        var insumo = await Criar(HttpMethod.Post, "/estoque/insumos", new { nome = "B-Insumo", categoria = "bebidas", unidadeBase = "un", controlaEstoque = true });
        var chaveDoMovimento = Guid.CreateVersion7();
        _ids["chave:movimento"] = chaveDoMovimento.ToString("D");
        await Criar(HttpMethod.Post, $"/estoque/insumos/{insumo}/entradas", new { quantidade = 50m, motivo = "Compra", chave = chaveDoMovimento });
        await Criar(HttpMethod.Post, "/estoque/perdas", new { quantidade = 1m, motivo = "quebra", chave = Guid.CreateVersion7(), insumoId = insumo });
        await Criar(HttpMethod.Post, "/estoque/contagens", null);
        await Criar(HttpMethod.Post, "/estoque/fichas/receitas", new { nome = "B-Receita", medida = "un", rendimento = 1.0, itens = new[] { new { insumoId = insumo, quantidade = 1.0, medida = "un" } } });
        var fornecedor = await Criar(HttpMethod.Post, "/compras/fornecedores", new { nome = "B-Fornecedor", cnpj = NfeDeExemplo.Cnpj, insumoIds = new[] { insumo } });
        var chaveDaCompra = Guid.CreateVersion7();
        _ids["chave:compra"] = chaveDaCompra.ToString("D");
        await Criar(HttpMethod.Post, "/compras", new { fornecedorId = fornecedor, chave = chaveDaCompra, itens = new[] { new { insumoId = insumo, quantidade = 5m, valorTotalCentavos = 1_000L } } });
        // F4-0368: one order per route that moves it along.
        foreach (var chave in new[] { "pedido-de-compra", "pedido-a-enviar", "pedido-enviado", "pedido-a-descartar" })
        {
            if (await Criar(HttpMethod.Post, "/compras/pedidos", new { fornecedorId = fornecedor, chave = Guid.CreateVersion7(), itens = new[] { new { insumoId = insumo, quantidade = 5m, valorTotalCentavos = 1_000L } } }) is { } pedido)
            {
                _ids[chave] = pedido.ToString("D");
            }
        }

        await Ok(HttpMethod.Post, $"/compras/{_ids.GetValueOrDefault("pedido-enviado")}/pedido/envio", new { versao = 1 });

        // A supplier of its own whose price doubled: the purchases the other routes register at the first supplier would bring the price back down, and the list of what rose would have nothing of B to tell.
        var fornecedorQueSubiu = await Criar(HttpMethod.Post, "/compras/fornecedores", new { nome = "B-FornecedorCaro", cnpj = (string?)null, insumoIds = new[] { insumo } });
        foreach (var valorTotalCentavos in new[] { 1_000L, 2_000L })
        {
            await Criar(HttpMethod.Post, "/compras", new { fornecedorId = fornecedorQueSubiu, chave = Guid.CreateVersion7(), itens = new[] { new { insumoId = insumo, quantidade = 5m, valorTotalCentavos } } });
        }

        await Criar(HttpMethod.Post, "/equipe/colaboradores", new { nome = "B-Colaborador", funcao = "garcom", telefone = IsolamentoRegistroCorpos.Telefone("(11) 97777-0001", marcador), usuarioId = tenant.Operational.Id, unidadeIds = new[] { tenant.Unit } });

        var categoriaDespesa = await Criar(HttpMethod.Post, "/financeiro/categorias", new { nome = "B-Aluguel" });
        await Criar(HttpMethod.Post, "/financeiro/contas-a-pagar", new { categoriaId = categoriaDespesa, valorCentavos = 10_000L, venceEm = DateTime.UtcNow.Date.AddDays(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao = "B-Conta" });
        _ids["categoria-do-orcamento"] = categoriaDespesa?.ToString("D") ?? "";
        await Ok(HttpMethod.Put, "/financeiro/orcamento", new { mes = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), itens = new[] { new { categoriaDeDespesaId = categoriaDespesa, valorCentavos = 43_210L } } });
        var conta = await Um("SELECT id FROM contas_pagar ORDER BY id LIMIT 1");
        // A bill of its own for the route that edits one: the other routes pay, cancel and attach to the first bill, and an edit refused as "closed" would prove nothing.
        await Criar(HttpMethod.Post, "/financeiro/contas-a-pagar", new { categoriaId = categoriaDespesa, valorCentavos = 12_000L, venceEm = DateTime.UtcNow.Date.AddDays(12).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao = "B-ContaPropria" });
        if (await Um($"SELECT id FROM contas_pagar WHERE id <> '{conta}' ORDER BY id LIMIT 1") is { } propria)
        {
            _ids["conta-a-pagar-propria"] = propria.ToString("D");
        }
        // Bills of their own for the split and the payment routes (an earlier route may close the first bill), and the funded drawer for the payment: the first account by name is the one the transfer route drains.
        foreach (var (descricao, chave) in new[] { ("B-ContaRateio", "conta-a-pagar-rateio"), ("B-ContaPagavel", "conta-a-pagar-pagavel") })
        {
            await Criar(HttpMethod.Post, "/financeiro/contas-a-pagar", new { categoriaId = categoriaDespesa, valorCentavos = 50_000L, venceEm = DateTime.UtcNow.Date.AddDays(14).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao });
            if (await Um($"SELECT id FROM contas_pagar WHERE descricao LIKE '%-{descricao[2..]}'") is { } daConta)
            {
                _ids[chave] = daConta.ToString("D");
            }
        }

        var contaFinanceira = await Criar(HttpMethod.Post, "/financeiro/contas-financeiras", new { nome = "B-Caixa", tipo = "caixa", saldoInicialCentavos = 100_000L, daOrganizacao = true });
        var contaFinanceira2 = await Criar(HttpMethod.Post, "/financeiro/contas-financeiras", new { nome = "B-Banco", tipo = "banco", saldoInicialCentavos = 0L, daOrganizacao = true });
        _ids["conta-financeira-com-saldo"] = contaFinanceira?.ToString("D") ?? "";
        await Criar(HttpMethod.Post, $"/financeiro/contas-financeiras/{contaFinanceira}/lancamentos", new { sentido = "entrada", valorCentavos = 500L, categoriaId = categoriaDespesa, motivo = "B-Rendimento" });
        await Criar(HttpMethod.Post, "/financeiro/transferencias", new { contaDeOrigemId = contaFinanceira, contaDeDestinoId = contaFinanceira2, valorCentavos = 700L, motivo = "B-Deposito" });
        await Criar(HttpMethod.Post, $"/financeiro/contas-a-pagar/{conta}/pagamentos", new { valorCentavos = 1_000L, contaFinanceiraId = contaFinanceira, metodo = "dinheiro" });
        await Criar(HttpMethod.Post, $"/financeiro/contas-a-pagar/{conta}/anexos", IsolamentoRegistroCorpos.Para("anexarArquivoNaConta", k => _ids.GetValueOrDefault(k)));
        await Ok(HttpMethod.Put, "/calendario/configuracao/avisos/calendario-lembrete", new { mostrar = true });
        await Criar(HttpMethod.Post, "/calendario/itens", new { tipo = "tarefa", titulo = "B-Tarefa", data = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), diaInteiro = true });
        // F4-0361: an event with money, and a series where today has values of its own (the route that gives them back needs one).
        var diaDoEvento = DateTime.UtcNow.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (await Criar(HttpMethod.Post, "/calendario/itens", new { tipo = "evento", titulo = "B-Show", data = diaDoEvento, horaInicio = "20:00", horaFim = "23:00" }) is { } show)
        {
            _ids["evento-com-financeiro"] = show.ToString("D");
            await Ok(HttpMethod.Put, $"/calendario/itens/{show}/financeiro", new { tipo = "B-Pagode", atracao = "B-Banda", custos = new[] { new { descricao = "B-Cache", previstoCentavos = 80_000L } }, couvertCentavos = 1_500L, produtoId = produto });
        }

        if (await Criar(HttpMethod.Post, "/calendario/itens", new { tipo = "evento", titulo = "B-Roda", data = diaDoEvento, horaInicio = "20:00", horaFim = "23:00", recorrencia = new { frequencia = "semanal", intervalo = 1 } }) is { } roda)
        {
            _ids["evento-com-data-propria"] = roda.ToString("D");
            await Ok(HttpMethod.Put, $"/calendario/itens/{roda}/financeiro", new { data = diaDoEvento, tipo = "B-Samba" });
        }

        // F4-0364: one that is over, for the ranking of events. Read once here, so the reading that freezes its sales is not a change of the test.
        var diaPassado = DateTime.UtcNow.Date.AddDays(-2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (await Criar(HttpMethod.Post, "/calendario/itens", new { tipo = "evento", titulo = "B-Passado", data = diaPassado, horaInicio = "10:00", horaFim = "11:00" }) is { } passado)
        {
            await Ok(HttpMethod.Put, $"/calendario/itens/{passado}/financeiro", new { tipo = "B-Samba", atracao = "B-Trio", custos = new[] { new { descricao = "B-Som", previstoCentavos = 20_000L } } });
            await Ok(HttpMethod.Get, "/relatorios/eventos", null);
        }

        await Criar(HttpMethod.Post, "/perfis/modelos", new { });
        await Criar(HttpMethod.Post, "/convites", new { email = $"{marcador.ToUpperInvariant()}-{Guid.NewGuid():N}@exemplo.test", nome = "B-Convidado" });

        var categoriaDoProduto = await Um("SELECT id FROM categorias ORDER BY id LIMIT 1");
        await Criar(HttpMethod.Post, "/cardapio/produtos", new { codigo = "SEMFICHA1", nome = "B-ProdutoSemFicha", precoCentavos = 700, categoriaId = categoriaDoProduto });
        // Applied imports, with ids this seeder chose, so another organization can replay them and so the undo routes have something to undo.
        await Importar("/clientes/importacao", "importacao:clientesimportacao", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/clientes/importacao"]);
        await Importar("/financeiro/contas-a-pagar/importacao", "importacao:financeirocontas-a-pagar", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/financeiro/contas-a-pagar/importacao"]);
        await Importar("/equipe/comissoes/importacao", "importacao:equipecomissoes", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/equipe/comissoes/importacao"]);
        await Importar("/estoque/fichas/importacao", "importacao:estoquefichas", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/estoque/fichas/importacao"]);
        await Importar("/relatorios/historico-legado/importacao", "importacao:relatorioshistorico-legado", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/relatorios/historico-legado/importacao"]);
        await Importar("/cardapio/importacao", "importacao:cardapioimportacao", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/cardapio/importacao"]);
        await Importar("/importacao/fornecedores", "importacao:importacao-em-massa", IsolamentoRegistroCorpos.PlanilhasDeImportacao["/importacao/fornecedores"]);
        await SemearExecucaoDeImportacaoAsync();

        await SemearTudoQueAindaEstaVazioAsync(insumo);
        await AguardarOutboxAsync();
        await SemearPapelRetiradoAsync();
        await DoDatabase();
        await SemearComandasAbertasAsync();
        return _ids;
    }

    /// <summary>Shift 1 is closed by the salão flow. Shift 2 gets a supply and is closed R$ 10,00 short (pending a decision), shift 3 stays open with a supply: the open shift has movements and a pending one exists.</summary>
    private async Task SemearCaixaAsync()
    {
        await Ok(HttpMethod.Put, "/configuracoes/caixa.permitir-autoaprovacao", new { camada = "organizacao", valor = "true" });
        await Ok(HttpMethod.Post, "/caixa/turnos", new { fundoCentavos = 5_000 });
        await Ok(HttpMethod.Post, "/caixa/turnos/atual/suprimentos", new { valorCentavos = 2_000, motivo = "B-Troco", destino = "Gaveta" });
        await Ok(HttpMethod.Post, "/caixa/turnos/atual/fechar", new { contadoCentavos = 6_000 });
        await Ok(HttpMethod.Post, "/caixa/turnos", new { fundoCentavos = 5_000 });
        await Ok(HttpMethod.Post, "/caixa/turnos/atual/suprimentos", new { valorCentavos = 1_000, motivo = "B-Reforco", destino = "Gaveta" });
    }

    /// <summary>What an aggregate or a list needs to answer something other than "nothing": an agenda of its own, a low-stock alert, a recipe card with stock for production, the dashboard of the profile, a summary recipient, a second unit, a second category, a booking tomorrow.</summary>
    private async Task SemearTudoQueAindaEstaVazioAsync(Guid? insumo)
    {
        // Open the whole day (opens and closes at the rollover) yet different from the default agenda: the comandas seeded below open at any hour the suite runs (F4-0289).
        var semana = Enumerable.Range(0, 7).Select(_ => new { abre = "05:00", fecha = "05:00" }).ToArray();
        await Ok(HttpMethod.Put, "/agenda/semana", new { semana, motivo = "B-agenda" });
        if (insumo is { } insumoId)
        {
            await Ok(HttpMethod.Put, $"/estoque/insumos/{insumoId}/alerta", new { tipo = "fixo", valor = 1_000m, versao = 0 });
            var categoria = await Um("SELECT id FROM categorias ORDER BY id LIMIT 1");
            var produtoComFicha = await Criar(HttpMethod.Post, "/cardapio/produtos", new { codigo = "FICHA1", nome = "B-ProdutoComFicha", precoCentavos = 900, categoriaId = categoria });
            if (produtoComFicha is { } produtoId)
            {
                await Ok(HttpMethod.Put, $"/estoque/fichas/produtos/{produtoId}", new { itens = new[] { new { insumoId, quantidade = 1.0 } }, versao = 0, rendimento = 1.0 });
            }
        }

        if (await Um("SELECT id FROM perfis ORDER BY id LIMIT 1") is { } perfilId)
        {
            await Ok(HttpMethod.Put, $"/relatorios/dashboard/widgets/{perfilId}", new { widgets = SaudeDoDia });
        }
        else
        {
            Pendentes.Add("perfil for the dashboard widgets");
        }

        await Ok(HttpMethod.Put, $"/relatorios/resumo-do-dia/destinatarios/{tenant.Operational.Id}", new { secoes = Vendas, porEmail = false });
        await Ok(HttpMethod.Post, "/relatorios/periodo", new { de = "2025-01-01", ate = "2025-12-31" });
        await Ok(HttpMethod.Post, "/financeiro/pacotes-contador", new { mes = IsolamentoRegistroCorpos.MesPassado });
        _ids["unidade-filial"] = (await suporte.NewUnitAsync(tenant, marcador + "-Filial")).ToString("D");
        await SemearImpressoraAsync();
        await Ok(HttpMethod.Put, "/assistente/unidade/sem-ia", null);
        await Ok(HttpMethod.Put, "/assistente/dados/caixa", new { ligada = false });
        // Written straight to the tables: with no AI key in this host no question is answered.
        await Ok(HttpMethod.Put, "/assistente/acoes", new { ligada = true, camada = "organizacao" });
        var conversa = await suporte.NewConversationAsync(tenant, marcador + "-Conversa");
        _ids["conversa-do-assistente"] = conversa.ToString("D");
        _ids["proposta-do-assistente"] = (await suporte.NewProposalAsync(tenant, conversa, marcador + "-Mesa")).ToString("D");
        await FecharComandaAsync();
        var credito = await suporte.QueryAsync(tenant, "SELECT id, nome FROM metodos_pagamento WHERE chave = 'conta-credito' ORDER BY id LIMIT 1", r => (r.GetGuid(0), r.GetString(1)));
        if (credito.Count > 0)
        {
            using var ativado = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Put, $"/pagamentos/metodos/{credito[0].Item1}", token, new { nome = credito[0].Item2, ativo = true });
            if (!ativado.IsSuccessStatusCode)
            {
                Pendentes.Add($"activate the credit method: {(int)ativado.StatusCode}");
            }
        }

        await SemearFiadoAsync();
        await SemearRepasseAsync();
        await SemearAvulsaAsync();
        await SemearIdsEscolhidosAsync();
        var pai = await Criar(HttpMethod.Post, "/cardapio/categorias", new { nome = "B-Pai" });
        if (pai is { } paiId)
        {
            _ids["categoria-pai"] = paiId.ToString("D");
        }
    }

    /// <summary>A printer and automatic printing, only AFTER the first orders were made: those have no paper yet (the route that prints one on request needs that), the ones launched from here on do.</summary>
    private async Task SemearImpressoraAsync()
    {
        await AguardarOutboxAsync();
        await Ok(HttpMethod.Put, "/configuracoes/cozinha.confirmacao-impressao-segundos", new { camada = "organizacao", valor = "600" });
        await Ok(HttpMethod.Put, "/configuracoes/cozinha.impressao", new { camada = "organizacao", valor = "automatica" });
        if (await Criar(HttpMethod.Post, "/cozinha/impressoras", new { nome = "B-Balcao", largura = 80, pracaIds = Array.Empty<Guid>(), ativa = true }) is { } impressora)
        {
            _ids["impressora"] = impressora.ToString("D");
        }
    }

    /// <summary>One paper taken by a station of this organization and not confirmed yet, for the route that confirms; the other papers stay to be taken.</summary>
    private async Task SemearPapelRetiradoAsync()
    {
        var estacao = Guid.CreateVersion7();
        if (await Um("SELECT id FROM trabalhos_de_impressao WHERE estado = 'pendente' ORDER BY id DESC LIMIT 1") is not { } trabalho)
        {
            Pendentes.Add("paper of an order");
            return;
        }

        await Ok(HttpMethod.Post, $"/cozinha/estacao/trabalhos/{trabalho}/retirar", new { estacaoId = estacao });
        _ids["trabalho-retirado"] = trabalho.ToString("D");
        _ids["chave:estacaoId"] = estacao.ToString("D");
    }

    /// <summary>A customer with a limit and a debt (a sale on credit) and one settlement whose id this seeder chose: the settlement route has a debt to settle, and another organization can replay the id.</summary>
    private async Task SemearFiadoAsync()
    {
        var cliente = _ids.TryGetValue("cliente", out var doTenant) ? Guid.Parse(doTenant) : (Guid?)null;
        var credito = await Um("SELECT id FROM metodos_pagamento WHERE chave = 'conta-credito' ORDER BY id LIMIT 1");
        var dinheiro = await Um("SELECT id FROM metodos_pagamento WHERE tipo = 'dinheiro' AND ativo ORDER BY id LIMIT 1");
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        var opcao = await Um("SELECT id FROM opcoes ORDER BY id LIMIT 1");
        if (cliente is null || credito is null || dinheiro is null || produto is null || opcao is null || await AbrirAsync("Fiado") is not { } comanda)
        {
            Pendentes.Add("credit sale");
            return;
        }

        _ids["metodo-dinheiro"] = dinheiro.Value.ToString("D");
        await Ok(HttpMethod.Put, $"/clientes/{cliente}/fiado/limite", new { limiteCentavos = 100_000L });
        if (await LancarAsync(comanda, produto.Value, opcao.Value) is not { } versao)
        {
            Pendentes.Add("round of the credit sale");
            return;
        }

        await Ok(HttpMethod.Post, $"/comandas/{comanda}/recebimentos", new { versao, linhas = new[] { new { pagamentoId = Guid.CreateVersion7(), metodoId = credito, recebidoCentavos = 100L, clienteId = cliente } } });
        var recebimento = Guid.CreateVersion7();
        await Ok(HttpMethod.Post, $"/clientes/{cliente}/fiado/recebimentos", new { recebimentoId = recebimento, metodoId = dinheiro, valorCentavos = 10L });
        _ids["chave:recebimento"] = recebimento.ToString("D");
    }

    /// <summary>A card payment of the organization: the outbox turns it into a receivable of the operator (F4-0301), waited for here so the receivable routes have a record of their own.</summary>
    private async Task SemearRepasseAsync()
    {
        var cartao = await Um("SELECT id FROM metodos_pagamento WHERE chave = 'credito' ORDER BY id LIMIT 1");
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        var opcao = await Um("SELECT id FROM opcoes ORDER BY id LIMIT 1");
        if (cartao is null || produto is null || opcao is null || await AbrirAsync("Cartao") is not { } comanda || await LancarAsync(comanda, produto.Value, opcao.Value) is not { } versao)
        {
            Pendentes.Add("card sale");
            return;
        }

        await Ok(HttpMethod.Post, $"/comandas/{comanda}/recebimentos", new { versao, linhas = new[] { new { pagamentoId = Guid.CreateVersion7(), metodoId = cartao, recebidoCentavos = 100L } } });
        for (var tentativa = 0; tentativa < 100 && await Um("SELECT id FROM contas_receber LIMIT 1") is null; tentativa++)
        {
            await Task.Delay(100);
        }
    }

    /// <summary>A receivable entered by hand (F4-0302) with its own revenue category: the avulsa routes and the unified list have a record of their own.</summary>
    private async Task SemearAvulsaAsync()
    {
        if (await Criar(HttpMethod.Post, "/financeiro/categorias", new { nome = "B-Eventos", tipo = "receita", grupo = "receitas" }) is not { } categoria)
        {
            return;
        }

        _ = await Criar(HttpMethod.Post, "/financeiro/contas-a-receber/avulsas", new { valorCentavos = 5_000L, venceEm = DateTime.UtcNow.Date.AddDays(7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), descricao = "B-Evento da firma", categoriaDeReceitaId = categoria });
    }

    /// <summary>Launches a round of one item on the comanda (version 1) and returns the version after it.</summary>
    private async Task<int?> LancarAsync(Guid comanda, Guid produto, Guid opcao, Guid? rodadaId = null) =>
        await VersaoDaAsync(HttpMethod.Post, $"/comandas/{comanda}/rodadas", new { rodadaId = rodadaId ?? Guid.CreateVersion7(), versao = 1, itens = new[] { new { produtoId = produto, quantidade = 1, opcaoIds = new[] { opcao } }, new { produtoId = produto, quantidade = 1, opcaoIds = new[] { opcao } } } });

    /// <summary>Sends the request and returns the version of the comanda after it ("comandaVersao" of the answer), null when the route refused.</summary>
    private async Task<int?> VersaoDaAsync(HttpMethod metodo, string caminho, object corpo)
    {
        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, metodo, caminho, token, corpo);
        var texto = await resposta.Content.ReadAsStringAsync();
        if (resposta.IsSuccessStatusCode && JsonNode.Parse(texto) is JsonObject o && int.TryParse((o["comandaVersao"] ?? o["rodada"]?["comandaVersao"] ?? (o["pagamentos"] as JsonArray)?.FirstOrDefault()?["comandaVersao"])?.ToString(), out var v))
        {
            return v;
        }

        Pendentes.Add($"{metodo} {caminho} -> {(int)resposta.StatusCode} {texto}");
        return null;
    }

    /// <summary>The ids this seeder CHOSE (round, repeated round, payment, payment line, split, voucher): another organization replays them. They are records no path case uses (those take the first one of the table), so what the replay writes in A never changes another case.</summary>
    private async Task SemearIdsEscolhidosAsync()
    {
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        var opcao = await Um("SELECT id FROM opcoes ORDER BY id LIMIT 1");
        var dinheiro = await Um("SELECT id FROM metodos_pagamento WHERE tipo = 'dinheiro' AND ativo ORDER BY id LIMIT 1");
        var cliente = _ids.TryGetValue("cliente", out var doTenant) ? Guid.Parse(doTenant) : (Guid?)null;
        if (produto is null || opcao is null || dinheiro is null || cliente is null || await AbrirAsync("Escolhidos") is not { } comanda)
        {
            Pendentes.Add("chosen ids");
            return;
        }

        var rodada = Guid.CreateVersion7();
        var repetida = Guid.CreateVersion7();
        var pagamento = Guid.CreateVersion7();
        var linha = Guid.CreateVersion7();
        var voucher = Guid.CreateVersion7();
        var v = await LancarAsync(comanda, produto.Value, opcao.Value, rodada);
        v = v is { } v1 ? await VersaoDaAsync(HttpMethod.Post, $"/comandas/{comanda}/rodadas/repetir", new { rodadaId = repetida, versao = v1 }) : null;
        v = v is { } v2 ? await VersaoDaAsync(HttpMethod.Post, $"/comandas/{comanda}/pagamentos", new { pagamentoId = pagamento, recebidoCentavos = 100L, versao = v2 }) : null;
        v = v is { } v3 ? await VersaoDaAsync(HttpMethod.Post, $"/comandas/{comanda}/recebimentos", new { versao = v3, linhas = new[] { new { pagamentoId = linha, metodoId = dinheiro, recebidoCentavos = 100L } } }) : null;
        if (v is null)
        {
            Pendentes.Add("chosen round and payments");
            return;
        }

        _ids["chave:rodada"] = rodada.ToString("D");
        _ids["chave:rodada-repetida"] = repetida.ToString("D");
        _ids["chave:pagamento"] = pagamento.ToString("D");
        _ids["chave:pagamento-linha"] = linha.ToString("D");
        await Ok(HttpMethod.Post, $"/clientes/{cliente}/vouchers", new { voucherId = voucher, valorCentavos = 100, motivo = "B-escolhido" });
        _ids["chave:voucher"] = voucher.ToString("D");

        // The id the client chose for a comanda (abrirComanda, offline queue): a comanda no path case uses, so A claiming the id in a replay changes nothing else.
        var daComanda = Guid.CreateVersion7();
        await Ok(HttpMethod.Post, "/comandas", new { id = daComanda });
        _ids["chave:comanda"] = daComanda.ToString("D");

        var outra = await AbrirAsync("Dividida");
        if (outra is { } dividida && await LancarAsync(dividida, produto.Value, opcao.Value) is { } vd
            && await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{dividida}' ORDER BY id LIMIT 1") is { } item1
            && await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{dividida}' ORDER BY id OFFSET 1 LIMIT 1") is { } item2)
        {
            var divisao = Guid.CreateVersion7();
            using var feita = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, $"/comandas/{dividida}/divisao", token, new { divisaoId = divisao, versao = vd, pedido = new { modo = "item", grupos = (object?)new[] { new[] { item1 }, new[] { item2 } }, gorjetaCentavos = 100 } });
            if (feita.IsSuccessStatusCode)
            {
                _ids["chave:divisao"] = divisao.ToString("D");
            }
            else
            {
                Pendentes.Add($"chosen split: {(int)feita.StatusCode}");
            }
        }
    }

    /// <summary>A second comanda, paid in cash and closed: it books a second open commission entry, so a route that spends an entry has another to try.</summary>
    private async Task FecharComandaAsync()
    {
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        var opcao = await Um("SELECT id FROM opcoes ORDER BY id LIMIT 1");
        if (await AbrirAsync("Quitada") is not { } comanda || produto is null || opcao is null)
        {
            Pendentes.Add("paid comanda");
            return;
        }

        async Task<int?> VersaoAsync(HttpResponseMessage resposta) => JsonNode.Parse(await resposta.Content.ReadAsStringAsync()) is JsonObject o && int.TryParse(o["comandaVersao"]?.ToString(), out var v) ? v : null;
        using var rodada = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/rodadas", token, new { rodadaId = Guid.CreateVersion7(), versao = 1, itens = new[] { new { produtoId = produto, quantidade = 1, opcaoIds = new[] { opcao } } } });
        if (await VersaoAsync(rodada) is not { } v1)
        {
            Pendentes.Add($"round of the paid comanda: {(int)rodada.StatusCode}");
            return;
        }

        using var pago = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/pagamentos", token, new { pagamentoId = Guid.CreateVersion7(), recebidoCentavos = 5_000, versao = v1 });
        if (await VersaoAsync(pago) is not { } v2)
        {
            Pendentes.Add($"payment of the paid comanda: {(int)pago.StatusCode}");
            return;
        }

        await Ok(HttpMethod.Post, $"/comandas/{comanda}/fechar", new { versao = v2 });
    }

    /// <summary>One open comanda (with a launched item, and a second open comanda to receive items) per route that needs a comanda still open, so a version, a closed comanda or a spent item never refuses the request before the reference is looked up. Keys: kind@operationId.</summary>
    private async Task SemearComandasAbertasAsync()
    {
        var produto = await Um("SELECT id FROM produtos ORDER BY id LIMIT 1");
        var opcao = await Um("SELECT id FROM opcoes ORDER BY id LIMIT 1");
        foreach (var rota in new[] { "trocarMesaDaComanda", "lancarRodada", "vincularClienteAComanda", "trocarGarcomDaComanda", "aplicarDescontoNaComanda", "repetirUltimaRodada", "receberPagamento", "transferirItensDaComanda", "separarItensDaComanda", "previaDivisaoDaConta", "dividirContaDaComanda", "receberRecebimentoDaComanda" })
        {
            var comanda = await AbrirAsync(rota + "-1");
            if (comanda is null || produto is null || opcao is null)
            {
                Pendentes.Add($"open comanda for {rota}");
                continue;
            }

            using var rodada = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, $"/comandas/{comanda}/rodadas", token, new { rodadaId = Guid.CreateVersion7(), versao = 1, itens = new[] { new { produtoId = produto, quantidade = 1, opcaoIds = new[] { opcao } }, new { produtoId = produto, quantidade = 1, opcaoIds = new[] { opcao } } } });
            if (!rodada.IsSuccessStatusCode)
            {
                Pendentes.Add($"round for {rota}: {(int)rodada.StatusCode} {await rodada.Content.ReadAsStringAsync()}");
                continue;
            }

            _ids[$"comanda@{rota}"] = comanda.Value.ToString("D");
            if (await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{comanda}' ORDER BY id LIMIT 1") is { } item)
            {
                _ids[$"item@{rota}"] = item.ToString("D");
            }

            if (await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{comanda}' ORDER BY id OFFSET 1 LIMIT 1") is { } segundo)
            {
                _ids[$"item2@{rota}"] = segundo.ToString("D");
            }

            if (rota == "transferirItensDaComanda" && await AbrirAsync(rota + "-2") is { } destino)
            {
                _ids[$"comanda2@{rota}"] = destino.ToString("D");
            }

            // A second comanda, untouched, for the route that can be used once per comanda (one split): the replay of B's id is asked there.
            if (rota == "dividirContaDaComanda" && await AbrirAsync(rota + "-3") is { } outra && await LancarAsync(outra, produto.Value, opcao.Value) is not null)
            {
                _ids[$"comanda#2@{rota}"] = outra.ToString("D");
                if (await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{outra}' ORDER BY id LIMIT 1") is { } primeiro)
                {
                    _ids[$"item#2@{rota}"] = primeiro.ToString("D");
                }

                if (await Um($"SELECT id FROM itens_comanda WHERE comanda_id = '{outra}' ORDER BY id OFFSET 1 LIMIT 1") is { } segundo2)
                {
                    _ids[$"item2#2@{rota}"] = segundo2.ToString("D");
                }
            }
        }
    }

    /// <summary>The consumers of the events (commissions, reports) write after the request: wait until the outbox of the tenant has nothing left to deliver, so the ids read from the database exist.</summary>
    private async Task AguardarOutboxAsync()
    {
        for (var i = 0; i < 300; i++)
        {
            if ((await suporte.QueryAsync(tenant, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL AND falhou_em IS NULL", r => r.GetInt64(0))).Single() == 0)
            {
                return;
            }

            await Task.Delay(100);
        }
    }

    private async Task<Guid?> AbrirAsync(string identificacao)
    {
        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, "/comandas", token, DoTenant(new { identificacao = "B-" + identificacao, mesaId = (Guid?)null, pessoas = (int?)null }));
        if (!resposta.IsSuccessStatusCode)
        {
            return null;
        }

        return JsonNode.Parse(await resposta.Content.ReadAsStringAsync()) is JsonObject o && Guid.TryParse(o["id"]?.ToString(), out var id) ? id : null;
    }

    /// <summary>A background import of its own (501 tables), waited for, so the route that reads one has a record of this organization to be refused for the other.</summary>
    private async Task SemearExecucaoDeImportacaoAsync()
    {
        var id = Guid.CreateVersion7();
        var csv = new System.Text.StringBuilder("identificacao;capacidade\r\n");
        for (var i = 1; i <= 501; i++)
        {
            csv.Append(marcador).Append("-M").Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(";2\r\n");
        }

        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, "/importacao/mesas", token, DoisTenantsEndpointsTests.PedidoDeImportacao(id, csv.ToString()));
        if (resposta.StatusCode != HttpStatusCode.Accepted)
        {
            Pendentes.Add($"POST /importacao/mesas -> {(int)resposta.StatusCode}");
            return;
        }

        for (var i = 0; i < 120; i++)
        {
            if ((await suporte.QueryAsync(tenant, $"SELECT estado FROM importacao_execucoes WHERE id = '{id:D}'", r => r.GetString(0))).FirstOrDefault() is "concluida" or "falhou")
            {
                break;
            }

            await Task.Delay(250);
        }

        _ids["execucao-importacao"] = id.ToString("D");
    }

    private async Task Importar(string caminho, string chave, string csv)
    {
        var id = Guid.CreateVersion7();
        var csvDoTenant = csv.Replace("B-", marcador + "-", StringComparison.Ordinal);
        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, HttpMethod.Post, caminho, token, DoisTenantsEndpointsTests.PedidoDeImportacao(id, csvDoTenant));
        if (resposta.IsSuccessStatusCode)
        {
            _ids[chave] = id.ToString("D");
        }
        else
        {
            Pendentes.Add($"POST {caminho} -> {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync()}");
        }
    }

    private async Task DoDatabase()
    {
        foreach (var (tipo, sql) in new (string, string)[]
        {
            ("comanda", "SELECT id FROM comandas ORDER BY id LIMIT 1"),
            ("comanda2", "SELECT id FROM comandas ORDER BY id OFFSET 1 LIMIT 1"),
            ("trabalho-de-impressao", "SELECT id FROM trabalhos_de_impressao WHERE estado = 'pendente' ORDER BY id LIMIT 1"),
            ("pedido-de-preparo", "SELECT p.id FROM pedidos_de_preparo p WHERE NOT EXISTS (SELECT 1 FROM trabalhos_de_impressao t WHERE t.pedido_id = p.id) AND EXISTS (SELECT 1 FROM itens_de_preparo i WHERE i.pedido_id = p.id AND i.etapa = 'novo') ORDER BY p.id LIMIT 1"),
            ("comanda-dividida", "SELECT comanda_id FROM divisoes ORDER BY id LIMIT 1"),
            ("rodada", "SELECT id FROM rodadas ORDER BY id LIMIT 1"),
            ("item", "SELECT id FROM itens_comanda ORDER BY id LIMIT 1"),
            ("pagamento", "SELECT id FROM pagamentos ORDER BY id LIMIT 1"),
            ("turno", "SELECT id FROM turnos_caixa ORDER BY id LIMIT 1"),
            ("pedido-relatorio", "SELECT id FROM relatorio_pedidos ORDER BY id LIMIT 1"),
            ("pacote-contador", "SELECT id FROM pacotes_contador ORDER BY id LIMIT 1"),
            ("comissao-aberta", "SELECT id FROM comissoes_lancamentos WHERE situacao = 'aberta' AND tipo = 'venda' AND valor_centavos > 0 ORDER BY id LIMIT 1"),
            ("comissao-2", "SELECT id FROM comissoes_lancamentos WHERE situacao = 'aberta' AND tipo = 'venda' AND valor_centavos > 0 ORDER BY id OFFSET 1 LIMIT 1"),
            ("metodo-dinheiro", "SELECT id FROM metodos_pagamento WHERE tipo = 'dinheiro' AND ativo ORDER BY id LIMIT 1"),
            ("metodo-credito", "SELECT id FROM metodos_pagamento WHERE chave = 'conta-credito' ORDER BY id LIMIT 1"),
            ("conta-da-comissao", "SELECT garcom_id FROM comissoes_lancamentos WHERE situacao = 'aberta' AND tipo = 'venda' AND valor_centavos > 0 ORDER BY id LIMIT 1"),
            ("turno-pendente", "SELECT id FROM turnos_caixa WHERE situacao_conferencia = 'pendente' ORDER BY id LIMIT 1"),
            ("metodo", "SELECT id FROM metodos_pagamento ORDER BY id LIMIT 1"),
            ("metodo-fora-do-dinheiro", "SELECT id FROM metodos_pagamento WHERE tipo <> 'dinheiro' AND ativo ORDER BY id LIMIT 1"),
            ("categoria", "SELECT id FROM categorias ORDER BY id LIMIT 1"),
            ("produto", "SELECT id FROM produtos ORDER BY id LIMIT 1"),
            ("grupo", "SELECT id FROM grupos_opcao ORDER BY id LIMIT 1"),
            ("opcao", "SELECT id FROM opcoes ORDER BY id LIMIT 1"),
            ("divisao", "SELECT id FROM divisoes ORDER BY id LIMIT 1"),
            ("desconto", "SELECT id FROM descontos_comanda ORDER BY id LIMIT 1"),
            ("cliente", "SELECT id FROM clientes ORDER BY id LIMIT 1"),
            ("voucher", "SELECT id FROM vouchers ORDER BY id LIMIT 1"),
            ("mesa", "SELECT id FROM mesas ORDER BY id LIMIT 1"),
            ("area", "SELECT id FROM areas ORDER BY id LIMIT 1"),
            ("reserva", "SELECT id FROM reservas ORDER BY id LIMIT 1"),
            ("promocao", "SELECT id FROM promocoes ORDER BY id LIMIT 1"),
            ("insumo", "SELECT id FROM insumos ORDER BY id LIMIT 1"),
            ("movimento", "SELECT id FROM estoque_movimentos ORDER BY id LIMIT 1"),
            ("baixa", "SELECT id FROM estoque_baixas ORDER BY id LIMIT 1"),
            ("contagem", "SELECT id FROM estoque_contagens ORDER BY id LIMIT 1"),
            ("receita", "SELECT id FROM fichas ORDER BY id LIMIT 1"),
            ("compra", "SELECT id FROM compras ORDER BY id LIMIT 1"),
            ("fornecedor", "SELECT id FROM fornecedores ORDER BY id LIMIT 1"),
            ("colaborador", "SELECT id FROM colaboradores ORDER BY id LIMIT 1"),
            ("comissao", "SELECT id FROM comissoes_lancamentos ORDER BY id LIMIT 1"),
            ("categoria-despesa", "SELECT id FROM plano_contas WHERE tipo = 'despesa' ORDER BY id LIMIT 1"),
            ("conta-a-pagar", "SELECT id FROM contas_pagar ORDER BY id LIMIT 1"),
            ("conta-a-receber", "SELECT id FROM contas_receber WHERE situacao = 'aberta' AND origem = 'repasse' ORDER BY id LIMIT 1"),
            ("conta-a-receber-avulsa", "SELECT id FROM contas_receber WHERE situacao = 'aberta' AND origem = 'avulsa' ORDER BY id LIMIT 1"),
            ("categoria-receita", "SELECT id FROM plano_contas WHERE tipo = 'receita' ORDER BY id LIMIT 1"),
            ("conta-financeira", "SELECT id FROM contas_financeiras ORDER BY nome_busca LIMIT 1"),
            ("conta-financeira2", "SELECT id FROM contas_financeiras ORDER BY nome_busca OFFSET 1 LIMIT 1"),
            ("pagamento-conta", "SELECT id FROM contas_pagar_pagamentos ORDER BY id LIMIT 1"),
            ("anexo", "SELECT id FROM contas_pagar_anexos ORDER BY id LIMIT 1"),
            ("calendario", "SELECT id FROM calendario_itens ORDER BY id LIMIT 1"),
            ("custo-do-evento", "SELECT id FROM eventos_financeiro_custos ORDER BY id LIMIT 1"),
            ("convite", "SELECT id FROM convites ORDER BY id LIMIT 1"),
            ("perfil", "SELECT id FROM perfis ORDER BY id LIMIT 1"),
            // Nobody holds it and no invitation names it, so its deletion goes through (F4-0264): the other one answers 409.
            ("perfil-livre", "SELECT id FROM perfis p WHERE NOT EXISTS (SELECT 1 FROM usuario_perfis u WHERE u.perfil_id = p.id) AND NOT EXISTS (SELECT 1 FROM convites c WHERE c.perfil_id = p.id) ORDER BY id DESC LIMIT 1"),
        })
        {
            if (_ids.ContainsKey(tipo))
            {
                continue;
            }

            var achado = await suporte.QueryAsync(tenant, sql, r => r.GetGuid(0));
            if (achado.Count > 0)
            {
                _ids[tipo] = achado[0].ToString("D");
            }
            else
            {
                Pendentes.Add(tipo);
            }
        }
    }

    private async Task<Guid?> Um(string sql) => (await suporte.QueryAsync(tenant, sql, r => (Guid?)r.GetGuid(0))).FirstOrDefault();

    private async Task Ok(HttpMethod metodo, string caminho, object? corpo)
    {
        var enviado = DoTenant(corpo);
        Registrar(metodo, caminho, enviado);
        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, metodo, caminho, token, enviado);
        if (!resposta.IsSuccessStatusCode)
        {
            Pendentes.Add($"{metodo} {caminho} -> {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync()}");
        }
    }

    /// <summary>The seed bodies are written with the marker "B-"; each tenant gets its own marker so a text only B has is a text only B owns.</summary>
    private JsonNode? DoTenant(object? corpo) => corpo is null ? null : JsonNode.Parse(JsonSerializer.Serialize(corpo).Replace("\"B-", $"\"{marcador}-", StringComparison.Ordinal));

    /// <summary>Creates through the route and returns the id of the answer (null and a note in <see cref="Pendentes"/> when the route refuses).</summary>
    private async Task<Guid?> Criar(HttpMethod metodo, string caminho, object? corpo)
    {
        var enviado = DoTenant(corpo ?? new { });
        Registrar(metodo, caminho, enviado);
        using var resposta = await DoisTenantsEndpointsTests.SendAsync(client, metodo, caminho, token, enviado);
        var texto = await resposta.Content.ReadAsStringAsync();
        if (resposta.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK))
        {
            Pendentes.Add($"{metodo} {caminho} -> {(int)resposta.StatusCode} {texto}");
            return null;
        }

        return JsonNode.Parse(texto) is JsonObject o && o["id"] is { } id && Guid.TryParse(id.ToString(), out var g) ? g : null;
    }
}
