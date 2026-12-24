using System.Text.Json.Nodes;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Importacao;

namespace Flow4Tech.Compras.Application;

/// <summary>The template of the suppliers sheet (F4-0313): the columns, the names the old system may use for them and a small valid example (CSV with ";").</summary>
public static class ModeloDaImportacaoDeFornecedores
{
    public const string Nome = "nome";

    public const string Cnpj = "cnpj";

    public const string Contato = "contato";

    public const string Telefone = "telefone";

    public const string Email = "email";

    public static IReadOnlyList<string> Colunas { get; } = [Nome, Cnpj, Contato, Telefone, Email];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Nome] = ["fornecedor", "razao social", "nome fantasia"],
        [Cnpj] = ["cpf/cnpj", "documento", "cnpj do fornecedor"],
        [Contato] = ["responsavel", "vendedor"],
        [Telefone] = ["celular", "fone", "whatsapp"],
        [Email] = ["e-mail", "correio eletronico"],
    };

    public const string ExemploCsv =
        "nome;cnpj;contato;telefone;email\r\n"
        + "Distribuidora Boa Mesa;11.222.333/0001-81;Carlos;(11) 3333-4444;vendas@exemplo.com\r\n"
        + "Hortifruti do Zé;;;11 98888-7766;\r\n";
}

/// <summary>
/// Suppliers by spreadsheet (F4-0313). The natural key is the CNPJ, else the name (ignoring case and accents). A row that matches a supplier never creates another one: under a mode that updates, it only FILLS what the
/// supplier still lacks (CNPJ and contacts; a filled value is never overwritten, the name is never changed) and reactivates an inactive one, so undoing needs only the names of the fields and the hash of what was written.
/// Undo deactivates what the import created (a supplier is never deleted) and clears what it filled while the field still holds the written value.
/// </summary>
public sealed class ImportadorDeFornecedores(IFornecedorStore fornecedores, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "fornecedores";

    public string AcaoDeImportar => ComprasAuditActions.FornecedorImportar;

    public string AcaoDeDesfazer => ComprasAuditActions.FornecedorDesfazerImportacao;

    public string TipoDeObjeto => "fornecedor";

    public IReadOnlyList<string> Colunas => ModeloDaImportacaoDeFornecedores.Colunas;

    private sealed record LinhaLida(int Numero, string Nome, string? Cnpj, string? Contato, string? Telefone, string? Email);

    private sealed record Escrever(Fornecedor Existente, Fornecedor Novo, IReadOnlyList<string> Campos);

    public Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken) =>
        PlanejarAsync(request, linhas, ModoDeImportacao.CriarEAtualizar, cancellationToken);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, ModoDeImportacao modo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeFornecedores.Colunas, [ModeloDaImportacaoDeFornecedores.Nome], ModeloDaImportacaoDeFornecedores.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            if (Ler(c, erros) is { } linha)
            {
                validas.Add(linha);
            }
        }

        Repetidos(validas, erros);
        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        var org = request.Organization.OrganizationId;
        var cadastrados = await fornecedores.ListarAsync(org, cancellationToken);
        var itens = new List<ItemDaPreviaDeCadastro>();
        var criar = new List<Fornecedor>();
        var alterar = new List<Escrever>();
        foreach (var linha in validas)
        {
            var porCnpj = linha.Cnpj is null ? null : cadastrados.FirstOrDefault(f => f.Cnpj == linha.Cnpj);
            var existente = porCnpj ?? cadastrados.FirstOrDefault(f => PlanilhaDeCadastro.Chave(f.Nome) == PlanilhaDeCadastro.Chave(linha.Nome));
            if (existente is null)
            {
                if (!modo.PodeCriar())
                {
                    itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Nome, AcoesDeCadastro.SemMudanca));
                    continue;
                }

                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Nome, AcoesDeCadastro.Criar));
                criar.Add(new Fornecedor(EntityId.New().Value, linha.Nome, linha.Cnpj, linha.Contato, linha.Telefone, linha.Email, true, 1, []));
                continue;
            }

            if (linha.Cnpj is not null && existente.Cnpj is not null && existente.Cnpj != linha.Cnpj)
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeFornecedores.Cnpj, "O fornecedor com este nome já tem outro CNPJ cadastrado."));
                continue;
            }

            var campos = modo.PodeAtualizar() ? Faltantes(existente, linha) : [];
            itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Nome, campos.Count > 0 ? AcoesDeCadastro.Atualizar : AcoesDeCadastro.SemMudanca));
            if (campos.Count > 0)
            {
                alterar.Add(new Escrever(existente, Preencher(existente, linha, campos), campos));
            }
        }

        if (erros.Count > 0)
        {
            return new EscritaPlanejada(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);
        }

        return new EscritaPlanejada(new PlanoDeCadastro([], itens), ct => GravarAsync(org, criar, alterar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var criados = (desfazer["criados"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())).ToList();
        var atualizados = (desfazer["atualizados"] as JsonArray ?? []).Select(n => (Id: Guid.Parse(n!["id"]!.GetValue<string>()), Campos: (n["campos"] as JsonArray ?? []).ToDictionary(c => c!["campo"]!.GetValue<string>(), c => c!["hash"]!.GetValue<string>()))).ToList();
        var revertidos = 0;
        foreach (var id in criados)
        {
            if (await fornecedores.AcharAsync(org, id, cancellationToken) is { Ativo: true } f && await fornecedores.AlterarAsync(org, f with { Ativo = false, Versao = f.Versao + 1 }, f.Versao, clock.UtcNow, cancellationToken))
            {
                revertidos++;
            }
        }

        foreach (var (id, campos) in atualizados)
        {
            if (await fornecedores.AcharAsync(org, id, cancellationToken) is not { } f)
            {
                continue;
            }

            // A field goes back to empty only while it still holds what the import wrote: what staff edited since is theirs.
            var novo = f with
            {
                Cnpj = Ainda(campos, "cnpj", f.Cnpj) ? null : f.Cnpj,
                Contato = Ainda(campos, "contato", f.Contato) ? null : f.Contato,
                Telefone = Ainda(campos, "telefone", f.Telefone) ? null : f.Telefone,
                Email = Ainda(campos, "email", f.Email) ? null : f.Email,
                Ativo = Ainda(campos, "ativo", f.Ativo ? "sim" : "nao") ? false : f.Ativo,
                Versao = f.Versao + 1,
            };
            if (novo != f with { Versao = f.Versao + 1 } && await fornecedores.AlterarAsync(org, novo, f.Versao, clock.UtcNow, cancellationToken))
            {
                revertidos++;
            }
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private static bool Ainda(Dictionary<string, string> campos, string campo, string? atual) => campos.TryGetValue(campo, out var hash) && atual is not null && PlanilhaDeCadastro.Impressao(atual) == hash;

    private static LinhaLida? Ler(CelulasDaLinha c, List<ErroDeImportacao> erros)
    {
        var antes = erros.Count;
        var nome = RegrasDeFornecedor.Nome(c.Valor(ModeloDaImportacaoDeFornecedores.Nome));
        if (nome is null)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeFornecedores.Nome, "Informe o nome do fornecedor (2 a 80 caracteres)."));
        }

        if (!RegrasDeFornecedor.Cnpj(c.Valor(ModeloDaImportacaoDeFornecedores.Cnpj), out var cnpj))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeFornecedores.Cnpj, "CNPJ inválido."));
        }

        var contatoOk = RegrasDeFornecedor.Opcional(c.Valor(ModeloDaImportacaoDeFornecedores.Contato), 80, out var contato);
        var telefoneOk = RegrasDeFornecedor.Opcional(c.Valor(ModeloDaImportacaoDeFornecedores.Telefone), 30, out var telefone);
        var emailOk = RegrasDeFornecedor.Opcional(c.Valor(ModeloDaImportacaoDeFornecedores.Email), 120, out var email);
        if (!contatoOk)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeFornecedores.Contato, "Contato com mais de 80 caracteres."));
        }

        if (!telefoneOk)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeFornecedores.Telefone, "Telefone com mais de 30 caracteres."));
        }

        if (!emailOk)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeFornecedores.Email, "E-mail com mais de 120 caracteres."));
        }

        return erros.Count > antes ? null : new LinhaLida(c.Linha, nome!, cnpj, contato, telefone, email);
    }

    private static void Repetidos(List<LinhaLida> validas, List<ErroDeImportacao> erros)
    {
        var nomes = new Dictionary<string, int>();
        var cnpjs = new Dictionary<string, int>();
        foreach (var l in validas)
        {
            if (!nomes.TryAdd(PlanilhaDeCadastro.Chave(l.Nome), l.Numero))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeFornecedores.Nome, $"O nome repete a linha {nomes[PlanilhaDeCadastro.Chave(l.Nome)]}."));
            }

            if (l.Cnpj is not null && !cnpjs.TryAdd(l.Cnpj, l.Numero))
            {
                erros.Add(new ErroDeImportacao(l.Numero, ModeloDaImportacaoDeFornecedores.Cnpj, $"O CNPJ repete a linha {cnpjs[l.Cnpj]}."));
            }
        }
    }

    private static List<string> Faltantes(Fornecedor f, LinhaLida l)
    {
        var campos = new List<string>();
        if (!f.Ativo)
        {
            campos.Add("ativo");
        }

        if (f.Cnpj is null && l.Cnpj is not null)
        {
            campos.Add("cnpj");
        }

        if (f.Contato is null && l.Contato is not null)
        {
            campos.Add("contato");
        }

        if (f.Telefone is null && l.Telefone is not null)
        {
            campos.Add("telefone");
        }

        if (f.Email is null && l.Email is not null)
        {
            campos.Add("email");
        }

        return campos;
    }

    private static Fornecedor Preencher(Fornecedor f, LinhaLida l, IReadOnlyList<string> campos) => f with
    {
        Ativo = true,
        Cnpj = campos.Contains("cnpj") ? l.Cnpj : f.Cnpj,
        Contato = campos.Contains("contato") ? l.Contato : f.Contato,
        Telefone = campos.Contains("telefone") ? l.Telefone : f.Telefone,
        Email = campos.Contains("email") ? l.Email : f.Email,
        Versao = f.Versao + 1,
    };

    private async Task<JsonObject> GravarAsync(Guid org, List<Fornecedor> criar, List<Escrever> alterar, CancellationToken ct)
    {
        try
        {
            if (criar.Count > 0)
            {
                await fornecedores.InserirAsync(org, criar, clock.UtcNow, ct);
            }

            foreach (var a in alterar)
            {
                if (a.Novo.Cnpj is { } cnpj && a.Existente.Cnpj != cnpj && await fornecedores.CnpjEmUsoAsync(org, cnpj, a.Existente.Id, ct))
                {
                    throw new CadastroDesatualizadoException("The CNPJ was taken meanwhile.");
                }

                if (!await fornecedores.AlterarAsync(org, a.Novo, a.Existente.Versao, clock.UtcNow, ct))
                {
                    throw new CadastroDesatualizadoException("The supplier changed meanwhile.");
                }
            }
        }
        catch (RegistroRepetidoException e)
        {
            throw new CadastroDesatualizadoException("A name or CNPJ was taken meanwhile.", e);
        }

        return new JsonObject
        {
            ["criados"] = new JsonArray([.. criar.Select(f => (JsonNode)f.Id.ToString("D"))]),
            ["atualizados"] = new JsonArray([.. alterar.Select(a => (JsonNode)new JsonObject
            {
                ["id"] = a.Existente.Id.ToString("D"),
                ["campos"] = new JsonArray([.. a.Campos.Select(c => (JsonNode)new JsonObject { ["campo"] = c, ["hash"] = PlanilhaDeCadastro.Impressao(Valor(a.Novo, c)) })]),
            })]),
        };
    }

    private static string? Valor(Fornecedor f, string campo) => campo switch
    {
        "cnpj" => f.Cnpj,
        "contato" => f.Contato,
        "telefone" => f.Telefone,
        "email" => f.Email,
        _ => "sim",
    };
}
