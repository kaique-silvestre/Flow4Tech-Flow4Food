using Flow4Tech.Kernel.Importacao;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Clientes.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Clientes.Application;

/// <summary>The template of the customers sheet: the columns, the names the old system may use for them and a small valid example (CSV with ";").</summary>
public static class ModeloDaImportacaoDeClientes
{
    public const string Nome = "nome";

    public const string Telefone = "telefone";

    public const string Email = "email";

    public const string Documento = "documento";

    public const string Consentimento = "consentimento";

    public const string Finalidade = "importacao-legado";

    public const string VersaoDoTexto = "legado";

    public static IReadOnlyList<string> Colunas { get; } = [Nome, Telefone, Email, Documento, Consentimento];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Nome] = ["cliente", "nome completo", "razao social"],
        [Telefone] = ["celular", "fone", "whatsapp", "telefone celular"],
        [Email] = ["e-mail", "correio eletronico"],
        [Documento] = ["cpf", "cnpj", "cpf/cnpj", "cpf_cnpj", "cpf ou cnpj"],
        [Consentimento] = ["lgpd", "aceite", "autorizou contato"],
    };

    public const string ExemploCsv =
        "nome;telefone;email;documento;consentimento\r\n"
        + "Maria Souza;(11) 98888-7766;maria@exemplo.com;123.456.789-09;sim\r\n"
        + "João Pereira;11 3333-4455;;;sim\r\n";
}

/// <summary>
/// Customers by spreadsheet. The natural key is the document, else the phone: a row that matches an active customer never creates another one, it only FILLS the contacts the customer still lacks (a filled
/// value is never overwritten, the name is never changed), so undoing needs only the names of the fields, not their values. A row without the consent marked "sim" is refused: the consent is the proof of
/// the old system, declared by whoever imports (registered as purpose <c>importacao-legado</c>, text version <c>legado</c>, by the person who imported). A customer whose consent was revoked is left alone.
/// Undo anonymizes what the import created (a customer is never deleted) and clears the contacts it filled; it is refused while a created customer owes.
/// </summary>
public sealed class ImportadorDeClientes(IClientesStore clientes, IPendenciaDoCliente pendencias, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "clientes";

    public string AcaoDeImportar => ClientesAuditActions.Importar;

    public string AcaoDeDesfazer => ClientesAuditActions.DesfazerImportacao;

    public string TipoDeObjeto => "cliente";

    private sealed record LinhaLida(int Numero, string Nome, string? Telefone, string? Email, string? Documento);

    private sealed record Escrever(LinhaLida Linha, Cliente? Existente, IReadOnlyList<string> Campos);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeClientes.Colunas, [ModeloDaImportacaoDeClientes.Nome, ModeloDaImportacaoDeClientes.Consentimento], ModeloDaImportacaoDeClientes.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            if (Ler(c, erros) is { } linha)
            {
                validas.Add(linha);
            }
        }

        RepetidosNoArquivo(validas, erros);
        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        var org = request.Organization.OrganizationId;
        var itens = new List<ItemDaPreviaDeCadastro>();
        var gravar = new List<Escrever>();
        foreach (var linha in validas)
        {
            var existente = await AcharAsync(org, linha, cancellationToken);
            if (existente is null)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Nome, AcoesDeCadastro.Criar));
                gravar.Add(new Escrever(linha, null, []));
                continue;
            }

            var campos = existente.Consentimento.Vigente ? Faltantes(existente, linha) : [];
            itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Nome, campos.Count > 0 ? AcoesDeCadastro.Atualizar : AcoesDeCadastro.SemMudanca));
            if (campos.Count > 0)
            {
                gravar.Add(new Escrever(linha, existente, campos));
            }
        }

        return new EscritaPlanejada(new PlanoDeCadastro([], itens), ct => GravarAsync(request, gravar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var criados = (desfazer["criados"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())).ToList();
        var atualizados = (desfazer["atualizados"] as JsonArray ?? []).Select(n => (Id: Guid.Parse(n!["id"]!.GetValue<string>()), Campos: (n["campos"] as JsonArray ?? []).ToDictionary(c => c!["campo"]!.GetValue<string>(), c => c!["hash"]!.GetValue<string>()))).ToList();

        var ativosCriados = new List<Guid>();
        foreach (var id in criados)
        {
            if (await clientes.AcharAsync(org, id, cancellationToken) is not { Estado: EstadoDoCliente.Ativo })
            {
                continue;
            }

            if (await pendencias.DeveTravandoAsync(org, id, cancellationToken))
            {
                return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: "cliente-com-fiado");
            }

            ativosCriados.Add(id);
        }

        var revertidos = 0;
        foreach (var id in ativosCriados)
        {
            if (await clientes.AnonimizarAsync(org, id, clock.UtcNow, cancellationToken))
            {
                revertidos++;
            }
        }

        foreach (var (id, campos) in atualizados)
        {
            if (await clientes.AcharAsync(org, id, cancellationToken) is not { Estado: EstadoDoCliente.Ativo } cliente)
            {
                continue;
            }

            // A field goes back to empty only while it still holds what the import wrote: what staff edited since is theirs.
            var telefone = AindaImportado(campos, "telefone", cliente.Telefone) ? null : cliente.Telefone;
            var email = AindaImportado(campos, "email", cliente.Email) ? null : cliente.Email;
            var documento = AindaImportado(campos, "documento", cliente.Documento) ? null : cliente.Documento;
            if (telefone == cliente.Telefone && email == cliente.Email && documento == cliente.Documento)
            {
                continue;
            }

            if (await clientes.AtualizarAsync(org, id, cliente.Nome, telefone, email, documento, cancellationToken))
            {
                revertidos++;
            }
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private static string Hash(string valor) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(valor)));

    private static bool AindaImportado(Dictionary<string, string> campos, string campo, string? atual) => atual is not null && campos.TryGetValue(campo, out var hash) && hash == Hash(atual);

    private static LinhaLida? Ler(CelulasDaLinha c, List<ErroDeImportacao> erros)
    {
        var antes = erros.Count;
        var nome = RegrasDeCliente.NomeValido(c.Valor(ModeloDaImportacaoDeClientes.Nome));
        if (nome is null)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeClientes.Nome, $"Informe o nome (até {RegrasDeCliente.NomeMaximo} letras, sem caracteres de controle)."));
        }

        var telefone = Contato(c, ModeloDaImportacaoDeClientes.Telefone, RegrasDeCliente.Telefone, "Telefone inválido. Use DDD mais 8 ou 9 números.", erros);
        var email = Contato(c, ModeloDaImportacaoDeClientes.Email, RegrasDeCliente.Email, "E-mail inválido.", erros);
        var documento = Contato(c, ModeloDaImportacaoDeClientes.Documento, RegrasDeCliente.Documento, "Documento inválido. Use 11 números (CPF) ou 14 (CNPJ).", erros);
        if (erros.Count == antes && telefone is null && documento is null)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeClientes.Documento, "Informe o documento ou o telefone: é com eles que a importação reconhece um cliente que já existe."));
        }

        if (!PlanilhaDeCadastro.Afirmativo(c.Valor(ModeloDaImportacaoDeClientes.Consentimento)))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeClientes.Consentimento, "O consentimento (LGPD) do cliente precisa estar marcado como \"sim\"."));
        }

        return erros.Count == antes ? new LinhaLida(c.Linha, nome!, telefone, email, documento) : null;
    }

    private static string? Contato(CelulasDaLinha c, string coluna, Func<string?, string?> normalizar, string mensagem, List<ErroDeImportacao> erros)
    {
        var texto = c.Valor(coluna);
        if (RegrasDeCliente.Ausente(texto))
        {
            return null;
        }

        var valor = normalizar(texto);
        if (valor is null)
        {
            erros.Add(c.Erro(coluna, mensagem));
        }

        return valor;
    }

    private static void RepetidosNoArquivo(List<LinhaLida> linhas, List<ErroDeImportacao> erros)
    {
        var documentos = new Dictionary<string, int>();
        var telefones = new Dictionary<string, int>();
        foreach (var l in linhas)
        {
            if (l.Documento is not null && !documentos.TryAdd(l.Documento, l.Numero))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeClientes.Documento, $"O documento já aparece na linha {documentos[l.Documento]} desta planilha."));
            }
            else if (l.Telefone is not null && !telefones.TryAdd(l.Telefone, l.Numero))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeClientes.Telefone, $"O telefone já aparece na linha {telefones[l.Telefone]} desta planilha."));
            }
        }
    }

    private async Task<Cliente?> AcharAsync(Guid org, LinhaLida linha, CancellationToken ct)
    {
        if (linha.Documento is not null && await clientes.AcharDuplicadosAsync(org, null, null, linha.Documento, null, ct) is [var porDocumento, ..])
        {
            return porDocumento;
        }

        return linha.Telefone is not null && await clientes.AcharDuplicadosAsync(org, linha.Telefone, null, null, null, ct) is [var porTelefone, ..] ? porTelefone : null;
    }

    private static List<string> Faltantes(Cliente existente, LinhaLida linha)
    {
        var campos = new List<string>();
        if (existente.Telefone is null && linha.Telefone is not null)
        {
            campos.Add("telefone");
        }

        if (existente.Email is null && linha.Email is not null)
        {
            campos.Add("email");
        }

        if (existente.Documento is null && linha.Documento is not null)
        {
            campos.Add("documento");
        }

        return campos;
    }

    private static string ValorDe(LinhaLida l, string campo) => (campo switch { "telefone" => l.Telefone, "email" => l.Email, _ => l.Documento })!;

    private async Task<JsonObject> GravarAsync(IRequestContext request, List<Escrever> escritas, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var agora = clock.UtcNow;
        var criados = new JsonArray();
        var atualizados = new JsonArray();
        foreach (var e in escritas)
        {
            if (e.Existente is null)
            {
                var consentimento = new Consentimento(true, agora, ModeloDaImportacaoDeClientes.Finalidade, ModeloDaImportacaoDeClientes.VersaoDoTexto, request.UserId, null);
                var cliente = new Cliente(EntityId.New().Value, e.Linha.Nome, e.Linha.Telefone, e.Linha.Email, e.Linha.Documento, consentimento, EstadoDoCliente.Ativo, agora);
                await clientes.InserirAsync(org, cliente, ct);
                criados.Add(cliente.Id.ToString("D"));
                continue;
            }

            var antes = e.Existente;
            var telefone = e.Campos.Contains("telefone") ? e.Linha.Telefone : antes.Telefone;
            var email = e.Campos.Contains("email") ? e.Linha.Email : antes.Email;
            var documento = e.Campos.Contains("documento") ? e.Linha.Documento : antes.Documento;
            if (!await clientes.AtualizarAsync(org, antes.Id, antes.Nome, telefone, email, documento, ct))
            {
                throw new CadastroDesatualizadoException("The customer changed after the plan.");
            }

            atualizados.Add(new JsonObject { ["id"] = antes.Id.ToString("D"), ["campos"] = new JsonArray([.. e.Campos.Select(c => (JsonNode)new JsonObject { ["campo"] = c, ["hash"] = Hash(ValorDe(e.Linha, c)) })]) });
        }

        return new JsonObject { ["criados"] = criados, ["atualizados"] = atualizados };
    }
}
