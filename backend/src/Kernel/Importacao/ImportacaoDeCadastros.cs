using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Kernel.Importacao;

// The shared engine of the imports of registers (F4-0235: customers, open commissions, open bills). It lives beside the sheet reader (also shared) and every kind plugs in as an
// IImportadorDeCadastro owned by its own module: the engine knows nothing of customers, commissions or bills.

/// <summary>A problem found in a row: the line of the file, the template column ("" when about the whole sheet) and a message the owner can act on.</summary>
public sealed record ErroDeImportacao(int Linha, string Coluna, string Mensagem);

/// <summary>What one data row does: <c>criar</c>, <c>atualizar</c> or <c>sem-mudanca</c>. <paramref name="Chave"/> is a label safe to show (never a contact or a document).</summary>
public sealed record ItemDaPreviaDeCadastro(int Linha, string Chave, string Acao);

public static class AcoesDeCadastro
{
    public const string Criar = "criar";

    public const string Atualizar = "atualizar";

    public const string SemMudanca = "sem-mudanca";
}

/// <summary>Counts of an import. <paramref name="TotalCentavos"/> is the money the created rows add (0 for customers): the owner conferences it against the old system.</summary>
public sealed record ResumoDeCadastro(int Criados, int Atualizados, int SemMudanca, long TotalCentavos)
{
    public bool SemEscrita => Criados + Atualizados == 0;
}

public sealed record PlanoDeCadastro(IReadOnlyList<ErroDeImportacao> Erros, IReadOnlyList<ItemDaPreviaDeCadastro> Itens, long TotalCentavos = 0)
{
    public bool Valido => Erros.Count == 0;

    public ResumoDeCadastro Resumo => new(
        Itens.Count(i => i.Acao == AcoesDeCadastro.Criar),
        Itens.Count(i => i.Acao == AcoesDeCadastro.Atualizar),
        Itens.Count(i => i.Acao == AcoesDeCadastro.SemMudanca),
        TotalCentavos);
}

/// <summary>
/// The plan of a sheet plus the write it implies. <paramref name="Gravar"/> runs inside the apply's unit of work and returns what is needed to undo it (ids and field names, nothing personal); it is
/// null when the plan is invalid.
/// </summary>
public sealed record EscritaPlanejada(PlanoDeCadastro Plano, Func<CancellationToken, Task<JsonObject>>? Gravar);

/// <summary>One data row of the sheet as text.</summary>
public sealed record LinhaDeCadastro(int Numero, IReadOnlyList<string> Celulas);

public enum ResultadoDoDesfazer
{
    Ok,

    /// <summary>What was created or changed moved on (paid, settled, owes): nothing was undone.</summary>
    Bloqueado,
}

public sealed record RespostaDoDesfazer(ResultadoDoDesfazer Resultado, int Revertidos = 0, string? Motivo = null);

/// <summary>What a row may do to a record that exists or not: <c>criar</c> only creates, <c>criar-e-atualizar</c> does both, <c>so-atualizar</c> only changes what exists (a row without a record is left out).</summary>
public enum ModoDeImportacao
{
    Criar,

    CriarEAtualizar,

    SoAtualizar,
}

public static class ModosDeImportacao
{
    /// <summary>Blank is the default (<c>criar-e-atualizar</c>); null for a code that is not a mode.</summary>
    public static ModoDeImportacao? Ler(string? codigo) => codigo switch
    {
        null or "" or "criar-e-atualizar" => ModoDeImportacao.CriarEAtualizar,
        "criar" => ModoDeImportacao.Criar,
        "so-atualizar" => ModoDeImportacao.SoAtualizar,
        _ => null,
    };

    public static string Codigo(ModoDeImportacao modo) => modo switch
    {
        ModoDeImportacao.Criar => "criar",
        ModoDeImportacao.SoAtualizar => "so-atualizar",
        _ => "criar-e-atualizar",
    };

    public static bool PodeCriar(this ModoDeImportacao modo) => modo != ModoDeImportacao.SoAtualizar;

    public static bool PodeAtualizar(this ModoDeImportacao modo) => modo != ModoDeImportacao.Criar;
}

/// <summary>One kind of import: its template, how rows are read and planned against the stored data, and how a recorded import is undone. Runs inside the engine's unit of work.</summary>
public interface IImportadorDeCadastro
{
    /// <summary>Stable kind code stored with the import (<c>clientes</c>, <c>comissoes</c>, <c>contas-a-pagar</c>).</summary>
    string Tipo { get; }

    string AcaoDeImportar { get; }

    string AcaoDeDesfazer { get; }

    /// <summary>True when the audit record of the import also carries the SHA-256 of the stored undo data (the per-recipe detail would otherwise sit outside the audit chain). Off for the other kinds.</summary>
    bool AtestaODesfazer => false;

    string TipoDeObjeto { get; }

    /// <summary>True when ANY import of the kind can be undone at any time, not only the newest within a day (the summarized sales history, whose undo removes exactly the days it created and nothing else moves on).</summary>
    bool DesfazQualquerImportacao => false;

    Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, CancellationToken cancellationToken);

    /// <summary>The same plan under a mode (F4-0313). A kind that ignores the mode (the first kinds) keeps its single behaviour: the default calls the plan above.</summary>
    Task<EscritaPlanejada> PlanejarAsync(IRequestContext request, IReadOnlyList<LinhaDeCadastro> linhas, ModoDeImportacao modo, CancellationToken cancellationToken) => PlanejarAsync(request, linhas, cancellationToken);

    /// <summary>The template columns, for the saved column mapping (F4-0313). Empty: the kind has no mapping.</summary>
    IReadOnlyList<string> Colunas => [];

    /// <summary>Checks first and writes only when nothing blocks it.</summary>
    Task<RespostaDoDesfazer> DesfazerAsync(IRequestContext request, JsonObject desfazer, CancellationToken cancellationToken);
}

/// <summary>An applied import. <paramref name="Hash"/> fingerprints the file so the same id sent with another file is told apart from a repeat.</summary>
public sealed record ImportacaoDeCadastro(Guid Id, string Tipo, string Hash, ResumoDeCadastro Resumo, JsonObject Desfazer, Guid CriadoPor, DateTimeOffset CriadoEm, DateTimeOffset? DesfeitaEm = null);

/// <summary>Port: the record of applied imports (idempotency by id, and what is needed to undo). Runs inside a unit of work.</summary>
public interface IImportacoesDeCadastroStore
{
    Task<ImportacaoDeCadastro?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Every import of the kind, newest first, undone or not.</summary>
    Task<IReadOnlyList<ImportacaoDeCadastro>> ListarAsync(Guid organizationId, string tipo, CancellationToken cancellationToken);

    /// <summary>The newest import of the kind that is not undone.</summary>
    Task<ImportacaoDeCadastro?> UltimaAsync(Guid organizationId, string tipo, CancellationToken cancellationToken);

    /// <summary>Takes a transaction-scoped lock for the kind in the organization: two imports of one kind take turns, so the natural keys are read and written without a race.</summary>
    Task TravarAsync(Guid organizationId, string tipo, CancellationToken cancellationToken);

    /// <summary>False when the id is already taken.</summary>
    Task<bool> RegistrarAsync(Guid organizationId, ImportacaoDeCadastro importacao, CancellationToken cancellationToken);

    /// <summary>SHA-256 (lower-case hex) of <c>desfazer::text</c> of the import as the database holds it: anyone can recompute it with <c>encode(sha256(convert_to(desfazer::text, 'UTF8')), 'hex')</c>.</summary>
    Task<string> ImpressaoDoDesfazerAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>False when it was already undone.</summary>
    Task<bool> MarcarDesfeitaAsync(Guid organizationId, Guid id, Guid usuarioId, DateTimeOffset quando, CancellationToken cancellationToken);
}

public enum ResultadoDoCadastro
{
    Ok,

    JaAplicada,

    ArquivoInvalido,

    ComErros,

    IdReutilizado,

    /// <summary>A write the plan did not foresee (a concurrent change) aborted the unit of work: nothing was written. Preview again.</summary>
    Desatualizada,

    NaoEncontrada,

    JaDesfeita,

    /// <summary>Only the newest import of the kind, within <see cref="MotorDeImportacaoDeCadastros.JanelaParaDesfazer"/>, can be undone.</summary>
    NaoRecente,

    /// <summary>See <see cref="RespostaDoCadastro.Motivo"/>.</summary>
    Bloqueada,

    /// <summary>What the write needs (a lock held by sales in flight) stayed busy: nothing was written, try again. <see cref="RespostaDoCadastro.Motivo"/> is the code.</summary>
    Ocupada,
}

public sealed record RespostaDaPrevia(ResultadoDoCadastro Resultado, LeituraDaPlanilha? Leitura = null, PlanoDeCadastro? Plano = null);

public sealed record RespostaDoCadastro(ResultadoDoCadastro Resultado, ResumoDeCadastro? Resumo = null, LeituraDaPlanilha? Leitura = null, PlanoDeCadastro? Plano = null, int Revertidos = 0, string? Motivo = null);

/// <summary>Signal that aborts the unit of work because a resource the write needs stayed busy; the message is the error code to show.</summary>
public sealed class CadastroOcupadoException : Exception
{
    public CadastroOcupadoException()
    {
    }

    public CadastroOcupadoException(string message)
        : base(message)
    {
    }

    public CadastroOcupadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Signal that aborts the unit of work when the write found something the plan did not foresee.</summary>
public sealed class CadastroDesatualizadoException : Exception
{
    public CadastroDesatualizadoException()
    {
    }

    public CadastroDesatualizadoException(string message)
        : base(message)
    {
    }

    public CadastroDesatualizadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Preview, apply and undo of an import of registers. The file is untrusted: it is read BEFORE any unit of work opens (no formula evaluated, no macro opened, size and rows limited by the reader). The
/// preview writes nothing at all. The apply is ONE unit of work: the lock of the kind, the plan against the stored data, the writes, the record of the import and ONE audit record with counts; a repeat of
/// the same file plans only "sem-mudanca" and writes nothing. Undo is allowed for the newest import of the kind, once, within a day, and only when nothing it created has moved on.
/// </summary>
public sealed class MotorDeImportacaoDeCadastros(IUnitOfWork unitOfWork, ILeitorDePlanilha leitor, IImportacoesDeCadastroStore store, IAuditLog audit, IClock clock)
{
    public static readonly TimeSpan JanelaParaDesfazer = TimeSpan.FromHours(24);

    public Task<RespostaDaPrevia> ValidarAsync(IRequestContext request, IImportadorDeCadastro importador, FormatoDePlanilha formato, byte[] conteudo, CancellationToken cancellationToken = default) =>
        ValidarAsync(request, importador, formato, conteudo, ModoDeImportacao.CriarEAtualizar, null, cancellationToken);

    /// <summary>The preview under a mode, with the columns of the file mapped to the template columns (<paramref name="mapeamento"/>: file column to template column).</summary>
    public async Task<RespostaDaPrevia> ValidarAsync(IRequestContext request, IImportadorDeCadastro importador, FormatoDePlanilha formato, byte[] conteudo, ModoDeImportacao modo, IReadOnlyDictionary<string, string>? mapeamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(importador);
        ArgumentNullException.ThrowIfNull(conteudo);
        var leitura = leitor.Ler(formato, conteudo);
        if (leitura.Erro != ErroDeLeitura.Nenhum)
        {
            return new RespostaDaPrevia(ResultadoDoCadastro.ArquivoInvalido, leitura);
        }

        var linhas = Mapeadas(Linhas(leitura), mapeamento);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var escrita = await importador.PlanejarAsync(request, linhas, modo, ct);
                return new RespostaDaPrevia(escrita.Plano.Valido ? ResultadoDoCadastro.Ok : ResultadoDoCadastro.ComErros, leitura, escrita.Plano);
            },
            cancellationToken);
    }

    public Task<RespostaDoCadastro> AplicarAsync(IRequestContext request, IImportadorDeCadastro importador, Guid importacaoId, FormatoDePlanilha formato, byte[] conteudo, CancellationToken cancellationToken = default) =>
        AplicarAsync(request, importador, importacaoId, formato, conteudo, ModoDeImportacao.CriarEAtualizar, null, false, cancellationToken);

    /// <summary>The apply under a mode and a column mapping; the audit record then also says the mode.</summary>
    public Task<RespostaDoCadastro> AplicarAsync(IRequestContext request, IImportadorDeCadastro importador, Guid importacaoId, FormatoDePlanilha formato, byte[] conteudo, ModoDeImportacao modo, IReadOnlyDictionary<string, string>? mapeamento, CancellationToken cancellationToken) =>
        AplicarAsync(request, importador, importacaoId, formato, conteudo, modo, mapeamento, true, cancellationToken);

    private async Task<RespostaDoCadastro> AplicarAsync(IRequestContext request, IImportadorDeCadastro importador, Guid importacaoId, FormatoDePlanilha formato, byte[] conteudo, ModoDeImportacao modo, IReadOnlyDictionary<string, string>? mapeamento, bool registrarModo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(importador);
        ArgumentNullException.ThrowIfNull(conteudo);
        var leitura = leitor.Ler(formato, conteudo);
        if (leitura.Erro != ErroDeLeitura.Nenhum)
        {
            return new RespostaDoCadastro(ResultadoDoCadastro.ArquivoInvalido, Leitura: leitura);
        }

        var linhas = Mapeadas(Linhas(leitura), mapeamento);
        var hash = Convert.ToHexStringLower(SHA256.HashData(conteudo));
        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.TravarAsync(org, importador.Tipo, ct);
                    if (await store.AcharAsync(org, importacaoId, ct) is { } anterior)
                    {
                        return anterior.Tipo == importador.Tipo && anterior.Hash == hash
                            ? new RespostaDoCadastro(ResultadoDoCadastro.JaAplicada, anterior.Resumo)
                            : new RespostaDoCadastro(ResultadoDoCadastro.IdReutilizado);
                    }

                    var escrita = await importador.PlanejarAsync(request, linhas, modo, ct);
                    if (!escrita.Plano.Valido)
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.ComErros, Plano: escrita.Plano);
                    }

                    var resumo = escrita.Plano.Resumo;
                    if (resumo.SemEscrita)
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.Ok, resumo, Plano: escrita.Plano);
                    }

                    var desfazer = await escrita.Gravar!(ct);
                    var registro = new ImportacaoDeCadastro(importacaoId, importador.Tipo, hash, resumo, desfazer, request.UserId, clock.UtcNow);
                    if (!await store.RegistrarAsync(org, registro, ct))
                    {
                        throw new CadastroDesatualizadoException("The import id was taken meanwhile.");
                    }

                    var contagens = ComUnidade(Contagens(resumo), desfazer);
                    if (registrarModo)
                    {
                        contagens["modo"] = ModosDeImportacao.Codigo(modo);
                    }

                    if (importador.AtestaODesfazer)
                    {
                        contagens["desfazerSha256"] = await store.ImpressaoDoDesfazerAsync(org, importacaoId, ct);
                    }

                    await audit.RecordAsync(request, new AuditEntry { Action = importador.AcaoDeImportar, ObjectType = importador.TipoDeObjeto, ObjectId = importacaoId.ToString("D"), After = contagens }, ct);
                    return new RespostaDoCadastro(ResultadoDoCadastro.Ok, resumo, Plano: escrita.Plano);
                },
                cancellationToken);
        }
        catch (CadastroDesatualizadoException)
        {
            return new RespostaDoCadastro(ResultadoDoCadastro.Desatualizada);
        }
        catch (CadastroOcupadoException ocupado)
        {
            return new RespostaDoCadastro(ResultadoDoCadastro.Ocupada, Motivo: ocupado.Message);
        }
    }

    public async Task<RespostaDoCadastro> DesfazerAsync(IRequestContext request, IImportadorDeCadastro importador, Guid importacaoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(importador);
        var org = request.Organization.OrganizationId;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    await store.TravarAsync(org, importador.Tipo, ct);
                    if (await store.AcharAsync(org, importacaoId, ct) is not { } registro || registro.Tipo != importador.Tipo)
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.NaoEncontrada);
                    }

                    if (registro.DesfeitaEm is not null)
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.JaDesfeita);
                    }

                    var agora = clock.UtcNow;
                    if (!importador.DesfazQualquerImportacao && (await store.UltimaAsync(org, importador.Tipo, ct) is not { } ultima || ultima.Id != importacaoId || agora - registro.CriadoEm > JanelaParaDesfazer))
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.NaoRecente);
                    }

                    var feito = await importador.DesfazerAsync(request, registro.Desfazer, ct);
                    if (feito.Resultado != ResultadoDoDesfazer.Ok)
                    {
                        return new RespostaDoCadastro(ResultadoDoCadastro.Bloqueada, Motivo: feito.Motivo);
                    }

                    if (!await store.MarcarDesfeitaAsync(org, importacaoId, request.UserId, agora, ct))
                    {
                        throw new CadastroDesatualizadoException("Already undone.");
                    }

                    await audit.RecordAsync(request, new AuditEntry { Action = importador.AcaoDeDesfazer, ObjectType = importador.TipoDeObjeto, ObjectId = importacaoId.ToString("D"), After = ComUnidade(new JsonObject { ["revertidos"] = feito.Revertidos }, registro.Desfazer) }, ct);
                    return new RespostaDoCadastro(ResultadoDoCadastro.Ok, registro.Resumo, Revertidos: feito.Revertidos);
                },
                cancellationToken);
        }
        catch (CadastroDesatualizadoException)
        {
            return new RespostaDoCadastro(ResultadoDoCadastro.JaDesfeita);
        }
    }

    /// <summary>The header row (the first with content) renamed by the mapping (file column to template column, compared without case or accent); every other row is untouched.</summary>
    private static List<LinhaDeCadastro> Mapeadas(List<LinhaDeCadastro> linhas, IReadOnlyDictionary<string, string>? mapeamento)
    {
        if (mapeamento is not { Count: > 0 } || linhas.FindIndex(l => l.Celulas.Any(c => !string.IsNullOrWhiteSpace(c))) is not (>= 0 and var i))
        {
            return linhas;
        }

        var chaves = mapeamento.ToDictionary(m => PlanilhaDeCadastro.Chave(m.Key), m => m.Value);
        var cabecalho = linhas[i];
        linhas[i] = cabecalho with { Celulas = [.. cabecalho.Celulas.Select(c => chaves.TryGetValue(PlanilhaDeCadastro.Chave(c), out var alvo) ? alvo : c)] };
        return linhas;
    }

    // The reader's rows are plain text: only their number and cells cross to the importers.
    private static List<LinhaDeCadastro> Linhas(LeituraDaPlanilha leitura) => [.. leitura.Linhas.Select(l => new LinhaDeCadastro(l.Numero, l.Celulas))];

    /// <summary>An import that is made in one unit (its undo record says which, as <c>unidadeId</c>) audits that unit too: the undo acts on the unit of the record, not on the one of the session.</summary>
    private static JsonObject ComUnidade(JsonObject detalhes, JsonObject desfazer)
    {
        if (desfazer["unidadeId"] is JsonValue unidade && unidade.TryGetValue<string>(out var id))
        {
            detalhes["unidadeId"] = id;
        }

        return detalhes;
    }

    private static JsonObject Contagens(ResumoDeCadastro r) => new()
    {
        ["criados"] = r.Criados,
        ["atualizados"] = r.Atualizados,
        ["semMudanca"] = r.SemMudanca,
        ["totalCentavos"] = r.TotalCentavos,
    };
}

/// <summary>The text of a row by template column, with the problems found while reading it.</summary>
public sealed class CelulasDaLinha(int numero, IReadOnlyList<string> celulas, IReadOnlyDictionary<string, int> colunas)
{
    public int Linha => numero;

    public string Valor(string coluna) => colunas.TryGetValue(coluna, out var i) && i < celulas.Count ? celulas[i].Trim() : string.Empty;

    public ErroDeImportacao Erro(string coluna, string mensagem) => new(numero, coluna, mensagem);
}

/// <summary>Pure helpers every register import shares: the header (with the names the old system may use), keys that ignore case and accents, money in integer cents and dates.</summary>
public static class PlanilhaDeCadastro
{
    public const int LinhasMaximas = 2000;

    public const int BytesMaximos = 1_048_576;

    /// <summary>The comparison key of a text: no accents, upper case, single spaces.</summary>
    public static string Chave(string? texto)
    {
        var decomposto = (texto ?? string.Empty).Normalize(NormalizationForm.FormD);
        var limpo = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            limpo.Append(c);
        }

        return string.Join(' ', limpo.ToString().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Reads the sheet: the first non-blank row is the header (each column is matched to the template by its name or one of its <paramref name="apelidos"/>, ignoring case and accents), the others are
    /// data rows. Returns the rows or the errors that refuse the sheet.
    /// </summary>
    public static (IReadOnlyList<CelulasDaLinha> Linhas, IReadOnlyList<ErroDeImportacao> Erros) Ler(
        IReadOnlyList<LinhaDeCadastro> linhas,
        IReadOnlyList<string> colunas,
        IReadOnlyCollection<string> obrigatorias,
        IReadOnlyDictionary<string, string[]> apelidos)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var dados = linhas.Where(l => l.Celulas.Any(c => !string.IsNullOrWhiteSpace(c))).ToList();
        if (dados.Count == 0)
        {
            return ([], [new ErroDeImportacao(1, string.Empty, "A planilha está vazia.")]);
        }

        if (dados.Count - 1 > LinhasMaximas)
        {
            return ([], [new ErroDeImportacao(1, string.Empty, $"A planilha passa do limite de {LinhasMaximas} linhas de dados.")]);
        }

        var erros = new List<ErroDeImportacao>();
        var mapa = new Dictionary<string, int>();
        var cabecalho = dados[0];
        for (var i = 0; i < cabecalho.Celulas.Count; i++)
        {
            var texto = cabecalho.Celulas[i].Trim();
            if (texto.Length == 0)
            {
                continue;
            }

            var nome = colunas.FirstOrDefault(c => Chave(c) == Chave(texto) || (apelidos.TryGetValue(c, out var outros) && outros.Any(o => Chave(o) == Chave(texto))));
            if (nome is null)
            {
                erros.Add(new ErroDeImportacao(cabecalho.Numero, Seguro(texto), $"Coluna desconhecida. As colunas do modelo são: {string.Join(", ", colunas)}."));
            }
            else if (!mapa.TryAdd(nome, i))
            {
                erros.Add(new ErroDeImportacao(cabecalho.Numero, nome, "Coluna repetida."));
            }
        }

        erros.AddRange(obrigatorias.Where(c => !mapa.ContainsKey(c)).Select(c => new ErroDeImportacao(cabecalho.Numero, c, "A coluna obrigatória não está na planilha.")));
        return erros.Count > 0 ? ([], erros) : ([.. dados.Skip(1).Select(l => new CelulasDaLinha(l.Numero, l.Celulas, mapa))], []);
    }

    /// <summary>"12,90", "12.9" or "R$ 10" as integer cents; null when it is not money with at most two decimals or is above R$ 1.000.000,00. A "1.500" is refused (one and a half, or one thousand five hundred).</summary>
    public static long? Reais(string? texto)
    {
        var t = texto?.Trim() ?? string.Empty;
        if (t.StartsWith("R$", StringComparison.OrdinalIgnoreCase))
        {
            t = t[2..].Trim();
        }

        var separador = t.IndexOfAny([',', '.']);
        var inteiro = separador < 0 ? t : t[..separador];
        var fracao = separador < 0 ? string.Empty : t[(separador + 1)..];
        if (inteiro.Length is 0 or > 9 || fracao.Length > 2 || (separador >= 0 && fracao.Length == 0) || !(inteiro + fracao).All(char.IsAsciiDigit))
        {
            return null;
        }

        var centavos = (long.Parse(inteiro, CultureInfo.InvariantCulture) * 100) + (fracao.Length == 0 ? 0 : long.Parse(fracao.PadRight(2, '0'), CultureInfo.InvariantCulture));
        return centavos <= 100_000_000 ? centavos : null;
    }

    /// <summary>A civil date as <c>dd/MM/yyyy</c> or <c>yyyy-MM-dd</c>; null otherwise.</summary>
    public static DateOnly? Data(string? texto) =>
        DateOnly.TryParseExact(texto?.Trim(), ["dd/MM/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? data : null;

    /// <summary>SHA-256 (lower-case hex) of a text: what an undo record keeps instead of a value that may be personal.</summary>
    public static string Impressao(string? texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto ?? string.Empty)));

    /// <summary>"sim"/"nao" style answer: true, false, or null when blank or not recognized.</summary>
    public static bool? SimNao(string? texto) => Chave(texto) switch
    {
        "SIM" or "S" or "TRUE" or "1" or "X" or "ATIVO" or "ATIVA" => true,
        "NAO" or "N" or "FALSE" or "0" or "INATIVO" or "INATIVA" => false,
        _ => null,
    };

    /// <summary>True for "sim", "s", "true", "1", "x" (any case).</summary>
    public static bool Afirmativo(string? texto) => Chave(texto) is "SIM" or "S" or "TRUE" or "1" or "X";

    /// <summary>A header cell echoed back in an error: control characters out, short (the text only ever travels as JSON).</summary>
    private static string Seguro(string texto)
    {
        var limpo = new string([.. texto.Where(c => !char.IsControl(c))]);
        return limpo.Length > 40 ? limpo[..40] : limpo;
    }
}
