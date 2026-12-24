using Flow4Tech.Kernel.Importacao;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Equipe.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Equipe.Application;

/// <summary>The template of the open commissions sheet: one row per commission still owed to a waiter by the old system.</summary>
public static class ModeloDaImportacaoDeComissoes
{
    public const string Garcom = "garcom";

    public const string Origem = "origem";

    public const string Valor = "valor";

    public const string Data = "data";

    public const string Motivo = "Importada do sistema antigo";

    public static IReadOnlyList<string> Colunas { get; } = [Garcom, Origem, Valor, Data];

    public static IReadOnlyDictionary<string, string[]> Apelidos { get; } = new Dictionary<string, string[]>
    {
        [Garcom] = ["garçom", "colaborador", "vendedor", "funcionario"],
        [Origem] = ["comanda", "referencia", "documento", "numero"],
        [Valor] = ["comissao", "valor da comissao", "saldo", "valor em aberto"],
        [Data] = ["data da venda", "fechamento", "data da comanda"],
    };

    public const string ExemploCsv =
        "garcom;origem;valor;data\r\n"
        + "Maria Souza;comanda 1020;12,50;15/11/2026\r\n"
        + "Maria Souza;comanda 1031;8,00;16/11/2026\r\n";
}

/// <summary>
/// Open commissions of the old system by spreadsheet (F4-0235). The waiter is the collaborator whose name matches (ignoring case and accents) and who has a linked user: the commission is owed to that
/// account, in the ACTIVE unit of the session, and from then on is listed and paid like any other (it becomes ONE bill to pay with the open ones). The natural key is waiter + origin: the same row again
/// changes nothing, the same key with another value changes the value while the entry is still open and is refused once it was sent to pay. Undo deletes what the import created and puts back the
/// values it changed, refused when any of them was already paid.
/// </summary>
public sealed class ImportadorDeComissoes(IColaboradorStore colaboradores, IComissoesStore store, IClock clock) : IImportadorDeCadastro
{
    public string Tipo => "comissoes";

    public string AcaoDeImportar => EquipeAuditActions.ComissaoImportar;

    public string AcaoDeDesfazer => EquipeAuditActions.ComissaoDesfazerImportacao;

    public string TipoDeObjeto => "comissao";

    private sealed record LinhaLida(int Numero, string Garcom, string Origem, long ValorCentavos, DateOnly? Data);

    private sealed record Escrever(LinhaLida Linha, Colaborador Colaborador, string OrigemChave, LancamentoDeComissao? Existente);

    public async Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (lidas, falhas) = PlanilhaDeCadastro.Ler(linhas, ModeloDaImportacaoDeComissoes.Colunas, [ModeloDaImportacaoDeComissoes.Garcom, ModeloDaImportacaoDeComissoes.Origem, ModeloDaImportacaoDeComissoes.Valor], ModeloDaImportacaoDeComissoes.Apelidos);
        var erros = new List<ErroDeImportacao>(falhas);
        var validas = new List<LinhaLida>();
        foreach (var c in lidas)
        {
            if (Ler(c, erros) is { } linha)
            {
                validas.Add(linha);
            }
        }

        if (erros.Count == 0 && request.Organization.UnitId == Guid.Empty)
        {
            erros.Add(new ErroDeImportacao(1, string.Empty, "Escolha a unidade em que as comissões serão lançadas antes de importar."));
        }

        if (erros.Count > 0)
        {
            return Recusada(erros);
        }

        var org = request.Organization.OrganizationId;
        var equipe = (await colaboradores.ListarAsync(org, cancellationToken)).Where(c => c.Ativo).ToList();
        var itens = new List<ItemDaPreviaDeCadastro>();
        var gravar = new List<Escrever>();
        var vistos = new Dictionary<string, int>();
        var total = 0L;
        foreach (var linha in validas)
        {
            var achados = equipe.Where(c => PlanilhaDeCadastro.Chave(c.Nome) == PlanilhaDeCadastro.Chave(linha.Garcom)).ToList();
            if (achados is not [var colaborador] || colaborador.UsuarioId is null)
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeComissoes.Garcom, achados.Count switch
                {
                    0 => "Garçom não encontrado entre os colaboradores ativos. Cadastre-o em Equipe antes de importar.",
                    1 => "Este colaborador não tem usuário vinculado. Vincule um usuário em Equipe antes de importar.",
                    _ => "Há mais de um colaborador ativo com este nome. Deixe o nome único em Equipe antes de importar.",
                }));
                continue;
            }

            var origemChave = PlanilhaDeCadastro.Chave(linha.Origem);
            if (!vistos.TryAdd(colaborador.Id + "|" + origemChave, linha.Numero))
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeComissoes.Origem, $"O garçom e a origem já aparecem na linha {vistos[colaborador.Id + "|" + origemChave]} desta planilha."));
                continue;
            }

            var existente = await store.AcharLegadoAsync(org, colaborador.UsuarioId.Value, origemChave, cancellationToken);
            if (existente is null)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Garcom, AcoesDeCadastro.Criar));
                gravar.Add(new Escrever(linha, colaborador, origemChave, null));
                total += linha.ValorCentavos;
            }
            else if (existente.ValorCentavos == linha.ValorCentavos)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Garcom, AcoesDeCadastro.SemMudanca));
            }
            else if (existente.Situacao == LancamentoDeComissaoSituacao.Aberta)
            {
                itens.Add(new ItemDaPreviaDeCadastro(linha.Numero, linha.Garcom, AcoesDeCadastro.Atualizar));
                gravar.Add(new Escrever(linha, colaborador, origemChave, existente));
                total += linha.ValorCentavos;
            }
            else
            {
                erros.Add(new ErroDeImportacao(linha.Numero, ModeloDaImportacaoDeComissoes.Valor, "Esta comissão já foi enviada para pagamento e não pode mudar."));
            }
        }

        return erros.Count > 0 ? Recusada(erros) : new EscritaPlanejada(new PlanoDeCadastro([], itens, total), ct => GravarAsync(request, gravar, ct));
    }

    public async Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(desfazer);
        var org = request.Organization.OrganizationId;
        var criados = (desfazer["criados"] as JsonArray ?? []).Select(n => Guid.Parse(n!.GetValue<string>())).ToList();
        var atualizados = (desfazer["atualizados"] as JsonArray ?? []).Select(n => (Id: Guid.Parse(n!["id"]!.GetValue<string>()), Antes: n["antes"]!.GetValue<long>())).ToList();

        // Lock (in id order, as the payout does) and check everything before writing anything: a paid entry blocks the whole undo.
        var abertos = new HashSet<Guid>();
        foreach (var id in criados.Concat(atualizados.Select(a => a.Id)).Order())
        {
            if (await store.TravarEAcharAsync(org, id, cancellationToken) is not { } atual || atual.Situacao == LancamentoDeComissaoSituacao.Excluida)
            {
                continue;
            }

            if (atual.Situacao != LancamentoDeComissaoSituacao.Aberta)
            {
                return new RespostaDoDesfazer(ResultadoDoDesfazer.Bloqueado, Motivo: "comissao-ja-paga");
            }

            abertos.Add(id);
        }

        var revertidos = 0;
        foreach (var id in criados.Where(abertos.Contains))
        {
            revertidos += await store.ExcluirLegadoAsync(org, id, "Importação desfeita", clock.UtcNow, cancellationToken) ? 1 : 0;
        }

        foreach (var (id, antes) in atualizados.Where(a => abertos.Contains(a.Id)))
        {
            revertidos += await store.ReajustarLegadoAsync(org, id, antes, clock.UtcNow, cancellationToken) ? 1 : 0;
        }

        return new RespostaDoDesfazer(ResultadoDoDesfazer.Ok, revertidos);
    }

    private static EscritaPlanejada Recusada(List<ErroDeImportacao> erros) => new(new PlanoDeCadastro([.. erros.OrderBy(e => e.Linha)], []), null);

    private static LinhaLida? Ler(CelulasDaLinha c, List<ErroDeImportacao> erros)
    {
        var antes = erros.Count;
        var garcom = c.Valor(ModeloDaImportacaoDeComissoes.Garcom);
        if (garcom.Length is < 2 or > 80)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeComissoes.Garcom, "Informe o nome do garçom (de 2 a 80 letras)."));
        }

        var origem = c.Valor(ModeloDaImportacaoDeComissoes.Origem);
        if (origem.Length is 0 or > 60 || origem.Any(char.IsControl))
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeComissoes.Origem, "Informe de onde vem a comissão (por exemplo, o número da comanda; até 60 letras)."));
        }

        var valor = PlanilhaDeCadastro.Reais(c.Valor(ModeloDaImportacaoDeComissoes.Valor));
        if (valor is not > 0 || valor > RegrasDeComissao.MaximoDoValor)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeComissoes.Valor, "Valor inválido. Use reais maiores que zero com até duas casas, por exemplo 12,50."));
        }

        DateOnly? data = null;
        var textoDaData = c.Valor(ModeloDaImportacaoDeComissoes.Data);
        if (textoDaData.Length > 0 && (data = PlanilhaDeCadastro.Data(textoDaData)) is null)
        {
            erros.Add(c.Erro(ModeloDaImportacaoDeComissoes.Data, "Data inválida. Use dia/mês/ano, por exemplo 15/11/2026."));
        }

        return erros.Count == antes ? new LinhaLida(c.Linha, garcom, origem, valor!.Value, data) : null;
    }

    private async Task<JsonObject> GravarAsync(IRequestContext request, List<Escrever> escritas, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId;
        var agora = clock.UtcNow;
        var criados = new JsonArray();
        var atualizados = new JsonArray();

        // The payout locks the open entries of a waiter by id: take the ones that change in the same order, not in the order of the sheet.
        foreach (var id in escritas.Select(e => e.Existente?.Id).OfType<Guid>().Order())
        {
            _ = await store.TravarEAcharAsync(org, id, ct);
        }

        foreach (var e in escritas)
        {
            if (e.Existente is { } antes)
            {
                if (!await store.ReajustarLegadoAsync(org, antes.Id, e.Linha.ValorCentavos, agora, ct))
                {
                    throw new CadastroDesatualizadoException("The commission moved after the plan.");
                }

                atualizados.Add(new JsonObject { ["id"] = antes.Id.ToString("D"), ["antes"] = antes.ValorCentavos });
                continue;
            }

            var id = EntityId.New().Value;
            var fechada = e.Linha.Data is { } dia ? RegrasDeComissao.InicioDoDia(dia) : agora;
            var lancamento = new LancamentoDeComissao(id, unidade, Guid.Empty, 1, e.Colaborador.UsuarioId!.Value, e.Colaborador.Id, LancamentoDeComissaoTipo.Legado, 0, 0, 0m, false, false, e.Linha.ValorCentavos, e.Linha.ValorCentavos, 0, LancamentoDeComissaoSituacao.Aberta, ModeloDaImportacaoDeComissoes.Motivo, null, fechada, null, 1);
            await store.InserirLegadoAsync(org, lancamento, e.OrigemChave, agora, ct);
            criados.Add(id.ToString("D"));
        }

        return new JsonObject { ["criados"] = criados, ["atualizados"] = atualizados };
    }
}
