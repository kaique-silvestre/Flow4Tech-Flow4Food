using Flow4Tech.Kernel.Importacao;
using System.Text.Json.Nodes;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Compras.Application;

public enum ResultadoDaImportacaoDeEstoque
{
    /// <summary>Read and planned (the preview), or read, planned and written (the apply). A sheet that changes nothing is Ok too.</summary>
    Ok,

    /// <summary>The file could not be read (see the reading in the result).</summary>
    ArquivoInvalido,

    /// <summary>At least one row is wrong; nothing was written.</summary>
    ComErros,

    /// <summary>The caller lacks a permission a row needs (create supply, manage suppliers, manual entry); nothing was written. Answered as 403 without reason.</summary>
    Negado,

    /// <summary>The stock changed between reading it and writing (a name was taken meanwhile); nothing was written. Preview again.</summary>
    Desatualizada,
}

/// <summary>What one row does. <c>Tipo</c> is insumo, fornecedor or saldo; <c>Acao</c> is <c>criar</c> (written now) or <c>sem-mudanca</c> (already there, left as it is).</summary>
public sealed record ItemDaPreviaDeEstoque(string Tipo, string Chave, string Acao, int Linha);

/// <summary>Counts only. The "already" counts are rows found already in the system (a repeat of the same sheet has only these).</summary>
public sealed record ResumoDaImportacaoDeEstoque(int InsumosCriados, int InsumosExistentes, int FornecedoresCriados, int FornecedoresExistentes, int SaldosLancados, int SaldosJaLancados)
{
    public bool SemMudanca => InsumosCriados + FornecedoresCriados + SaldosLancados == 0;
}

public sealed record PlanoDaImportacaoDeEstoque(IReadOnlyList<ErroDaPlanilha> Erros, IReadOnlyList<ItemDaPreviaDeEstoque> Itens, ResumoDaImportacaoDeEstoque Resumo)
{
    public bool Valido => Erros.Count == 0;
}

public sealed record ResultadoDaValidacaoDeEstoque(ResultadoDaImportacaoDeEstoque Resultado, LeituraDaPlanilha? Leitura = null, PlanoDaImportacaoDeEstoque? Plano = null);

public sealed record ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque Resultado, ResumoDaImportacaoDeEstoque? Resumo = null, LeituraDaPlanilha? Leitura = null, PlanoDaImportacaoDeEstoque? Plano = null);

/// <summary>A write that the plan did not foresee (a name or key taken in between): aborts the unit of work, so nothing of the sheet is written.</summary>
public sealed class ImportacaoDeEstoqueDesatualizadaException : Exception
{
    public ImportacaoDeEstoqueDesatualizadaException()
    {
    }

    public ImportacaoDeEstoqueDesatualizadaException(string message)
        : base(message)
    {
    }

    public ImportacaoDeEstoqueDesatualizadaException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Spreadsheet import of supplies, suppliers and opening balances (F4-0209). Who may call is the route's job (<c>estoque:importar</c>); each kind of row also asks the permission of its own action. The file is
/// untrusted: it is read BEFORE any unit of work opens (no formula is evaluated, no macro opened, size and rows limited by the reader) and every row is validated again on the server. The preview writes nothing.
/// The apply is ONE unit of work: supplies and suppliers through their own services, in sets, every opening balance through the stock book (<see cref="LivroDeEstoque"/>, never straight into the balance) and ONE audit
/// record, at the end, with the counts and what was created. Importing the same file again changes nothing: names are matched ignoring case and accents, and an opening balance has one idempotency key per unit and item, so the same value is
/// answered by the first movement. An item that already moved in the unit takes no opening balance (use a count or a manual entry).
/// </summary>
public sealed class GestaoDaImportacaoDeEstoque(
    IUnitOfWork unitOfWork,
    ILeitorDePlanilha leitor,
    CatalogoDeInsumos catalogo,
    GestaoDeInsumos gestaoDeInsumos,
    IFornecedorStore fornecedores,
    GestaoDeFornecedores gestaoDeFornecedores,
    LivroDeEstoque livro,
    IPermissaoDeCompras permissoes,
    IAuditLog audit)
{
    public const string Motivo = "Saldo inicial por planilha";

    public Task<ResultadoDaValidacaoDeEstoque> ValidarAsync(IRequestContext request, FormatoDePlanilha formato, byte[] conteudo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(conteudo);
        var leitura = leitor.Ler(formato, conteudo);
        if (leitura.Erro != ErroDeLeitura.Nenhum)
        {
            return Task.FromResult(new ResultadoDaValidacaoDeEstoque(ResultadoDaImportacaoDeEstoque.ArquivoInvalido, leitura));
        }

        var linhas = Linhas(leitura);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var plano = await PlanejarAsync(request, RegrasDaImportacaoDeEstoque.Ler(linhas), ct);
                if (plano.Plano.Valido && !await PodeAsync(request, plano, ct))
                {
                    return new ResultadoDaValidacaoDeEstoque(ResultadoDaImportacaoDeEstoque.Negado, leitura);
                }

                return new ResultadoDaValidacaoDeEstoque(plano.Plano.Valido ? ResultadoDaImportacaoDeEstoque.Ok : ResultadoDaImportacaoDeEstoque.ComErros, leitura, plano.Plano);
            },
            cancellationToken);
    }

    public async Task<ResultadoDaAplicacaoDeEstoque> AplicarAsync(IRequestContext request, FormatoDePlanilha formato, byte[] conteudo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(conteudo);
        var leitura = leitor.Ler(formato, conteudo);
        if (leitura.Erro != ErroDeLeitura.Nenhum)
        {
            return new ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque.ArquivoInvalido, Leitura: leitura);
        }

        var linhas = Linhas(leitura);
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    var plano = await PlanejarAsync(request, RegrasDaImportacaoDeEstoque.Ler(linhas), ct);
                    if (!plano.Plano.Valido)
                    {
                        return new ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque.ComErros, Plano: plano.Plano);
                    }

                    if (!await PodeAsync(request, plano, ct))
                    {
                        return new ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque.Negado);
                    }

                    if (!plano.Plano.Resumo.SemMudanca)
                    {
                        var criado = await GravarAsync(request, plano, ct);
                        await audit.RecordAsync(request, new AuditEntry { Action = EstoqueAuditActions.Importar, ObjectType = "estoque", ObjectId = request.Organization.UnitId.ToString("D"), After = criado }, ct);
                    }

                    return new ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque.Ok, plano.Plano.Resumo, Plano: plano.Plano);
                },
                cancellationToken);
        }
        catch (Exception e) when (e is ImportacaoDeEstoqueDesatualizadaException or InsumoRepetidoException or RegistroRepetidoException or MovimentoRecusadoException)
        {
            return new ResultadoDaAplicacaoDeEstoque(ResultadoDaImportacaoDeEstoque.Desatualizada);
        }
    }

    // The reader's rows are plain text: only their number and cells cross to the pure rules.
    private static List<LinhaDeTexto> Linhas(LeituraDaPlanilha leitura) => [.. leitura.Linhas.Select(l => new LinhaDeTexto(l.Numero, l.Celulas))];

    private static string ChaveDoSaldo(Guid unidade, Guid insumo) => $"saldo-inicial:{unidade:N}:{insumo:N}";

    /// <summary>The plan and what the write needs from it.</summary>
    private sealed record Planejado(PlanoDaImportacaoDeEstoque Plano, LeituraDaImportacaoDeEstoque Leitura, IReadOnlyList<InsumoDaPlanilha> InsumosNovos, IReadOnlyList<FornecedorDaPlanilha> FornecedoresNovos, IReadOnlyList<SaldoAPlanejar> SaldosNovos);

    /// <summary><paramref name="InsumoId"/> is null while the item is still to be created by the same sheet.</summary>
    private sealed record SaldoAPlanejar(SaldoDaPlanilha Linha, Guid? InsumoId, string Nome, decimal NaBase);

    private async Task<bool> PodeAsync(IRequestContext request, Planejado p, CancellationToken ct)
    {
        return (p.InsumosNovos.Count == 0 || await permissoes.PodeAsync(request, EstoquePermissions.CriarInsumo, ct))
            && (p.FornecedoresNovos.Count == 0 || await permissoes.PodeAsync(request, ComprasPermissions.GerenciarFornecedores, ct))
            && (p.SaldosNovos.Count == 0 || await permissoes.PodeAsync(request, EstoquePermissions.EntradaManual, ct));
    }

    private async Task<Planejado> PlanejarAsync(IRequestContext request, LeituraDaImportacaoDeEstoque leitura, CancellationToken ct)
    {
        if (leitura.Erros.Count > 0)
        {
            return new Planejado(new PlanoDaImportacaoDeEstoque(leitura.Erros, [], new ResumoDaImportacaoDeEstoque(0, 0, 0, 0, 0, 0)), leitura, [], [], []);
        }

        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId;
        var erros = new List<ErroDaPlanilha>();
        var itens = new List<ItemDaPreviaDeEstoque>();

        var catalogados = (await catalogo.TodosAsync(request, ct)).Values;
        var existentes = catalogados
            .GroupBy(i => RegrasDaImportacaoDeEstoque.Chave(i.Nome))
            .ToDictionary(g => g.Key, g => g.First());
        var codigosEmUso = catalogados.Select(i => i.CodigoDeBarras).OfType<string>().ToHashSet();
        var cadastrados = await fornecedores.ListarAsync(org, ct);
        var fornecedoresDeHoje = cadastrados.Select(f => RegrasDaImportacaoDeEstoque.Chave(f.Nome)).ToHashSet();
        var cnpjsEmUso = cadastrados.Select(f => f.Cnpj).OfType<string>().ToHashSet();

        var insumosNovos = new List<InsumoDaPlanilha>();
        foreach (var linha in leitura.Insumos)
        {
            if (existentes.ContainsKey(RegrasDaImportacaoDeEstoque.Chave(linha.Nome)))
            {
                itens.Add(new ItemDaPreviaDeEstoque("insumo", linha.Nome, "sem-mudanca", linha.Linha));
                continue;
            }

            if (linha.CodigoDeBarras is { } barras && codigosEmUso.Contains(barras))
            {
                erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.CodigoDeBarras, "Este código de barras já é de outro insumo."));
                continue;
            }

            insumosNovos.Add(linha);
            itens.Add(new ItemDaPreviaDeEstoque("insumo", linha.Nome, "criar", linha.Linha));
        }

        var fornecedoresNovos = new List<FornecedorDaPlanilha>();
        foreach (var linha in leitura.Fornecedores)
        {
            if (fornecedoresDeHoje.Contains(RegrasDaImportacaoDeEstoque.Chave(linha.Nome)))
            {
                itens.Add(new ItemDaPreviaDeEstoque("fornecedor", linha.Nome, "sem-mudanca", linha.Linha));
                continue;
            }

            if (linha.Cnpj is { } cnpj && cnpjsEmUso.Contains(cnpj))
            {
                erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.Cnpj, "Este CNPJ já é de outro fornecedor."));
                continue;
            }

            fornecedoresNovos.Add(linha);
            itens.Add(new ItemDaPreviaDeEstoque("fornecedor", linha.Nome, "criar", linha.Linha));
        }

        var saldosNovos = new List<SaldoAPlanejar>();
        var jaLancados = 0;
        var movidos = await livro.InsumosMovidosAsync(request, ct);
        var novosPorChave = insumosNovos.ToDictionary(i => RegrasDaImportacaoDeEstoque.Chave(i.Nome));
        var saldosGravados = await livro.PorChavesAsync(
            request,
            [.. leitura.Saldos.Select(s => existentes.GetValueOrDefault(RegrasDaImportacaoDeEstoque.Chave(s.Nome))).OfType<InsumoDoCatalogo>().Select(i => ChaveDoSaldo(unidade, i.Id))],
            ct);
        foreach (var linha in leitura.Saldos)
        {
            var chave = RegrasDaImportacaoDeEstoque.Chave(linha.Nome);
            if (novosPorChave.TryGetValue(chave, out var nova))
            {
                // The item is created by this same sheet, so it has no movement yet.
                if (new InsumoDoCatalogo(Guid.Empty, nova.Nome, nova.Unidade, true, true, []).NaBase(linha.Quantidade, linha.Medida) is not { } novaNaBase)
                {
                    erros.Add(MedidaInvalida(linha));
                    continue;
                }

                saldosNovos.Add(new SaldoAPlanejar(linha, null, nova.Nome, novaNaBase));
                itens.Add(new ItemDaPreviaDeEstoque("saldo", linha.Nome, "criar", linha.Linha));
                continue;
            }

            if (!existentes.TryGetValue(chave, out var insumo))
            {
                erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.Nome, "Insumo não encontrado. Cadastre-o antes ou inclua uma linha do tipo insumo com este nome."));
                continue;
            }

            if (insumo.NaBase(linha.Quantidade, linha.Medida) is not { } naBase)
            {
                erros.Add(MedidaInvalida(linha));
                continue;
            }

            if (saldosGravados.TryGetValue(ChaveDoSaldo(unidade, insumo.Id), out var gravado))
            {
                if (gravado.Quantidade == naBase && gravado.ValorPagoCentavos == linha.ValorTotalCentavos)
                {
                    jaLancados++;
                    itens.Add(new ItemDaPreviaDeEstoque("saldo", linha.Nome, "sem-mudanca", linha.Linha));
                }
                else
                {
                    erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.Quantidade, "Este insumo já recebeu um saldo inicial com outros valores. Corrija com uma contagem ou uma entrada manual."));
                }

                continue;
            }

            if (!insumo.Ativo || !insumo.ControlaEstoque)
            {
                erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.Nome, insumo.Ativo ? "Este insumo não controla estoque." : "Este insumo está inativo."));
                continue;
            }

            if (movidos.Contains(insumo.Id))
            {
                erros.Add(new ErroDaPlanilha(linha.Linha, ModeloDaImportacaoDeEstoque.Nome, "Este insumo já tem movimentos nesta unidade. Saldo inicial só vale para insumo sem movimento; use uma contagem ou uma entrada manual."));
                continue;
            }

            saldosNovos.Add(new SaldoAPlanejar(linha, insumo.Id, insumo.Nome, naBase));
            itens.Add(new ItemDaPreviaDeEstoque("saldo", linha.Nome, "criar", linha.Linha));
        }

        var resumo = new ResumoDaImportacaoDeEstoque(
            insumosNovos.Count,
            itens.Count(i => i is { Tipo: "insumo", Acao: "sem-mudanca" }),
            fornecedoresNovos.Count,
            itens.Count(i => i is { Tipo: "fornecedor", Acao: "sem-mudanca" }),
            saldosNovos.Count,
            jaLancados);
        return new Planejado(new PlanoDaImportacaoDeEstoque([.. erros.OrderBy(e => e.Linha)], [.. itens.OrderBy(i => i.Linha)], resumo), leitura, insumosNovos, fornecedoresNovos, saldosNovos);
    }

    private static ErroDaPlanilha MedidaInvalida(SaldoDaPlanilha linha) =>
        new(linha.Linha, ModeloDaImportacaoDeEstoque.Medida, "A medida não serve para este insumo. Deixe em branco para a unidade base, ou use kg (para g) e L (para ml).");

    /// <summary>
    /// Writes the plan and returns what the audit record says. In the order of ADR-003: the items whose balance is opened (no rename until the end), their balances, the new items and suppliers in sets, every
    /// opening balance in ONE call to the stock book. Nothing here audits: the only record is written by the caller after the last of these writes, so the audit chain is held for one record however large the
    /// sheet is. What the plan read of an existing item is read again once its row and balance are locked; a difference refuses the sheet.
    /// </summary>
    private async Task<JsonObject> GravarAsync(IRequestContext request, Planejado p, CancellationToken ct)
    {
        var unidade = request.Organization.UnitId;
        await TravarEConferirAsync(request, p.SaldosNovos.Where(s => s.InsumoId is not null).ToDictionary(s => s.InsumoId!.Value), ct);

        IReadOnlyList<InsumoCriado> insumosCriados = p.InsumosNovos.Count == 0
            ? []
            : await gestaoDeInsumos.CriarVariosAsync(request, [.. p.InsumosNovos.Select(i => new NovoInsumo(new DadosDoInsumo(i.Nome, i.Categoria, i.CodigoDeBarras, true, []), i.Unidade))], ct)
                ?? throw new ImportacaoDeEstoqueDesatualizadaException("Supply refused after the plan.");
        IReadOnlyList<FornecedorCriado> fornecedoresCriados = p.FornecedoresNovos.Count == 0
            ? []
            : await gestaoDeFornecedores.CriarVariosAsync(request, [.. p.FornecedoresNovos.Select(f => new DadosDoFornecedor(f.Nome, f.Cnpj, f.Contato, f.Telefone, f.Email, true, null))], ct)
                ?? throw new ImportacaoDeEstoqueDesatualizadaException("Supplier refused after the plan.");

        var criados = p.InsumosNovos.Zip(insumosCriados).ToDictionary(c => RegrasDaImportacaoDeEstoque.Chave(c.First.Nome), c => c.Second.Id);
        var lancamentos = p.SaldosNovos
            .Select(s =>
            {
                var insumoId = s.InsumoId ?? criados[RegrasDaImportacaoDeEstoque.Chave(s.Nome)];
                return (Lancamento)new LancamentoDeEntrada(unidade, insumoId, ChaveDoSaldo(unidade, insumoId), Motivo, TiposDeMovimento.SaldoInicial, s.NaBase, s.Linha.ValorTotalCentavos);
            })
            .ToList();
        if (lancamentos.Count > 0)
        {
            await livro.LancarAsync(request, lancamentos, ct);
        }

        return new JsonObject
        {
            ["insumosCriados"] = p.Plano.Resumo.InsumosCriados,
            ["fornecedoresCriados"] = p.Plano.Resumo.FornecedoresCriados,
            ["saldosLancados"] = p.Plano.Resumo.SaldosLancados,
            ["insumos"] = new JsonArray([.. insumosCriados.Select(i => (JsonNode)ComId(i.Id, i.Retrato))]),
            ["fornecedores"] = new JsonArray([.. fornecedoresCriados.Select(f => (JsonNode)ComId(f.Id, f.Retrato))]),
        };
    }

    private static JsonObject ComId(Guid id, JsonObject retrato)
    {
        retrato["id"] = id.ToString("D");
        return retrato;
    }

    private async Task TravarEConferirAsync(IRequestContext request, Dictionary<Guid, SaldoAPlanejar> saldos, CancellationToken ct)
    {
        if (saldos.Count == 0)
        {
            return;
        }

        await catalogo.TravarAsync(request, saldos.Keys, ct);
        var travados = await livro.TravarAsync(request, saldos.Keys.Select(id => new ChaveDoSaldo(request.Organization.UnitId, id)), ct);
        var atuais = await catalogo.TodosAsync(request, ct);
        var iguais = travados.Values.All(s => s.UltimaSequencia == 0)
            && saldos.All(s => atuais.TryGetValue(s.Key, out var insumo)
                && insumo is { Ativo: true, ControlaEstoque: true }
                && RegrasDaImportacaoDeEstoque.Chave(insumo.Nome) == RegrasDaImportacaoDeEstoque.Chave(s.Value.Linha.Nome)
                && insumo.NaBase(s.Value.Linha.Quantidade, s.Value.Linha.Medida) == s.Value.NaBase);
        if (!iguais)
        {
            throw new ImportacaoDeEstoqueDesatualizadaException("An item moved or changed after the plan.");
        }
    }
}
