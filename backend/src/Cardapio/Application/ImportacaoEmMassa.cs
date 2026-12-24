using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Importacao;

namespace Flow4Tech.Cardapio.Application;

/// <summary>Permissions of the bulk import (F4-0313) for the kinds that have no permission of their own (suppliers, tables, payment methods, opening balances).</summary>
[PermissionCatalog]
public static class ImportacaoEmMassaPermissions
{
    /// <summary>Preview, apply and keep the column mapping.</summary>
    public const string Executar = "importacao:executar";

    /// <summary>See the progress and the error report of an import, and the imports already made.</summary>
    public const string VerHistorico = "importacao:ver-historico";

    public const string Desfazer = "importacao:desfazer";

    public const string ModelosBaixar = "importacao:modelos-baixar";
}

[AuditCatalog]
public static class ImportacaoEmMassaAuditActions
{
    public const string MapeamentoSalvar = "importacao:mapeamento-salvar";
}

/// <summary>The kinds that run through the bulk import: the code in the route, the title and the template of each one.</summary>
public sealed record ModeloDaImportacaoEmMassa(string Tipo, IReadOnlyList<string> Colunas, string ExemploCsv);

public static class EstadosDaExecucao
{
    public const string Pendente = "pendente";

    public const string Executando = "executando";

    public const string Concluida = "concluida";

    public const string Falhou = "falhou";
}

/// <summary>A background import as stored. <paramref name="Erros"/> are the lines the owner must fix (never the content of a cell).</summary>
public sealed record ExecucaoDeImportacao(
    Guid Id,
    string Tipo,
    string Estado,
    int Progresso,
    int TotalLinhas,
    string Modo,
    ResumoDeCadastro? Resumo,
    IReadOnlyList<ErroDeImportacao> Erros,
    string? Motivo,
    DateTimeOffset CriadoEm,
    DateTimeOffset? ConcluidoEm,
    Guid UsuarioId);

/// <summary>What the worker needs to run an execution: the file and who asked, in which unit.</summary>
public sealed record ExecucaoParaRodar(Guid Id, string Tipo, FormatoDePlanilha Formato, ReadOnlyMemory<byte> Conteudo, ModoDeImportacao Modo, IReadOnlyDictionary<string, string>? Mapeamento, Guid UnidadeId, Guid UsuarioId, Guid SessaoId, string Estado);

/// <summary>Port: the column mappings saved per organization and kind. Runs inside a unit of work.</summary>
public interface IMapeamentosDeImportacaoStore
{
    Task<IReadOnlyDictionary<string, string>?> LerAsync(Guid organizationId, string tipo, CancellationToken cancellationToken);

    Task SalvarAsync(Guid organizationId, string tipo, IReadOnlyDictionary<string, string> colunas, Guid por, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Port: the background executions. Runs inside a unit of work.</summary>
public interface IExecucoesDeImportacaoStore
{
    /// <summary>False when the id is already taken.</summary>
    Task<bool> InserirAsync(Guid organizationId, ExecucaoParaRodar execucao, string hash, int totalLinhas, DateTimeOffset agora, CancellationToken cancellationToken);

    Task<ExecucaoDeImportacao?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The execution with its file; null when it is unknown or already finished (the file is dropped at the end).</summary>
    Task<ExecucaoParaRodar?> AcharParaRodarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task<bool> IniciarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Ends it: state, summary or errors, progress 100 on success, and the file is dropped.</summary>
    Task ConcluirAsync(Guid organizationId, Guid id, string estado, ResumoDeCadastro? resumo, IReadOnlyList<ErroDeImportacao> erros, string? motivo, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Port: asks the one authorization engine whether the caller holds a permission, so the module reads no profile.</summary>
public interface IPermissaoDeImportacao
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>Port: tells who asked that the background import ended. Optional (the central of notices); never decides anything.</summary>
public interface IAvisoDeImportacao
{
    Task ConcluidaAsync(OrganizationContext unidade, Guid usuarioId, Guid importacaoId, string tipo, bool ok, CancellationToken cancellationToken);
}

public enum ResultadoDaImportacaoEmMassa
{
    Ok,

    /// <summary>Unknown kind, mode or mapping.</summary>
    Invalido,

    ArquivoInvalido,

    ComErros,

    JaAplicada,

    IdReutilizado,

    Desatualizada,

    Ocupada,

    /// <summary>The caller lacks the permission of the module that owns the kind (answered as 403 without reason).</summary>
    Negado,

    NaoEncontrada,

    JaDesfeita,

    NaoRecente,

    Bloqueada,

    /// <summary>Accepted: it runs in the background (the answer carries the execution).</summary>
    EmSegundoPlano,
}

public sealed record RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa Resultado, RespostaDoCadastro? Cadastro = null, LeituraDaPlanilha? Leitura = null, ExecucaoDeImportacao? Execucao = null);

/// <summary>
/// The import of the new kinds (F4-0313) over the one engine: preview and apply under a mode (<c>criar</c>, <c>criar-e-atualizar</c>, <c>so-atualizar</c>) with a column mapping saved per organization and kind, and
/// above <see cref="LinhasParaSegundoPlano"/> data rows the apply is only accepted here and run later by the worker (<see cref="ExecutarAsync"/>), with state, progress and an error report that survive a closed
/// screen. The apply is the same all-or-nothing, idempotent-by-id apply of the engine, so running it twice (a restart) writes once.
/// </summary>
public sealed class ImportacaoEmMassa(
    IUnitOfWork unitOfWork,
    MotorDeImportacaoDeCadastros motor,
    ILeitorDePlanilha leitor,
    IEnumerable<IImportadorDeCadastro> importadores,
    IMapeamentosDeImportacaoStore mapeamentos,
    IExecucoesDeImportacaoStore execucoes,
    IImportacoesDeCadastroStore registros,
    IPermissaoDeImportacao permissoes,
    IAuditLog audit,
    IClock clock,
    IAvisoDeImportacao? aviso = null)
{
    public const int LinhasParaSegundoPlano = 500;

    private const int MapeamentoMaximo = 60;

    private readonly Dictionary<string, IImportadorDeCadastro> _importadores = importadores.Where(i => i.Colunas.Count > 0).ToDictionary(i => i.Tipo, StringComparer.Ordinal);

    /// <summary>The permission of the module that owns the kind: asked besides <c>importacao:*</c>, as the stock import of F4-0209 asks the permission of each action.</summary>
    private static string? PermissaoDoModulo(string tipo) => tipo switch
    {
        "fornecedores" => "fornecedor:gerenciar",
        "mesas" => "mesa:gerenciar",
        "metodos-de-pagamento" => "metodo-pagamento:gerenciar",
        "saldos-iniciais" => "estoque:entrada-manual",
        _ => null,
    };

    private async Task<bool> PodeAsync(IRequestContext request, string tipo, CancellationToken cancellationToken) =>
        PermissaoDoModulo(tipo) is { } p && await permissoes.PodeAsync(request, p, cancellationToken);

    public IReadOnlyList<string> Tipos => [.. _importadores.Keys.Order(StringComparer.Ordinal)];

    public IImportadorDeCadastro? Importador(string? tipo) => tipo is not null && _importadores.TryGetValue(tipo, out var i) ? i : null;

    public Task<IReadOnlyDictionary<string, string>?> LerMapeamentoAsync(IRequestContext request, string tipo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => mapeamentos.LerAsync(request.Organization.OrganizationId, tipo, ct), cancellationToken);
    }

    /// <summary>Saves the mapping of the kind (file column to template column). False when a target is not a column of the template or the mapping is too big; the audit record is in the same unit.</summary>
    public async Task<bool> SalvarMapeamentoAsync(IRequestContext request, string tipo, IReadOnlyDictionary<string, string> colunas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(colunas);
        if (Validar(tipo, colunas) is not { } limpo)
        {
            return false;
        }

        await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                await mapeamentos.SalvarAsync(request.Organization.OrganizationId, tipo, limpo, request.UserId, clock.UtcNow, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = ImportacaoEmMassaAuditActions.MapeamentoSalvar, ObjectType = "importacao-mapeamento", ObjectId = tipo, After = new JsonObject { ["tipo"] = tipo, ["colunas"] = limpo.Count } }, ct);
                return true;
            },
            cancellationToken);
        return true;
    }

    public async Task<RespostaDaImportacaoEmMassa> PreviaAsync(IRequestContext request, string tipo, FormatoDePlanilha formato, byte[] conteudo, string? modo, IReadOnlyDictionary<string, string>? mapeamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Importador(tipo) is not { } importador || ModosDeImportacao.Ler(modo) is not { } m || (mapeamento is not null && Validar(tipo, mapeamento) is null))
        {
            return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Invalido);
        }

        if (!await PodeAsync(request, tipo, cancellationToken))
        {
            return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Negado);
        }

        var usado = mapeamento ?? await LerMapeamentoAsync(request, tipo, cancellationToken);
        var r = await motor.ValidarAsync(request, importador, formato, conteudo, m, usado, cancellationToken);
        return r.Resultado == ResultadoDoCadastro.ArquivoInvalido
            ? new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.ArquivoInvalido, Leitura: r.Leitura)
            : new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Ok, new RespostaDoCadastro(r.Resultado, Leitura: r.Leitura, Plano: r.Plano));
    }

    public async Task<RespostaDaImportacaoEmMassa> AplicarAsync(IRequestContext request, string tipo, Guid importacaoId, FormatoDePlanilha formato, byte[] conteudo, string? modo, IReadOnlyDictionary<string, string>? mapeamento, bool salvarMapeamento, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Importador(tipo) is not { } importador || ModosDeImportacao.Ler(modo) is not { } m || (mapeamento is not null && Validar(tipo, mapeamento) is null))
        {
            return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Invalido);
        }

        if (!await PodeAsync(request, tipo, cancellationToken))
        {
            return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Negado);
        }

        var leitura = leitor.Ler(formato, conteudo);
        if (leitura.Erro != ErroDeLeitura.Nenhum)
        {
            return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.ArquivoInvalido, Leitura: leitura);
        }

        if (mapeamento is not null && salvarMapeamento)
        {
            _ = await SalvarMapeamentoAsync(request, tipo, mapeamento, cancellationToken);
        }

        var usado = mapeamento ?? await LerMapeamentoAsync(request, tipo, cancellationToken);
        var dados = Math.Max(0, leitura.Linhas.Count(l => l.Celulas.Any(c => !string.IsNullOrWhiteSpace(c))) - 1);
        if (dados <= LinhasParaSegundoPlano)
        {
            return De(await motor.AplicarAsync(request, importador, importacaoId, formato, conteudo, m, usado, cancellationToken));
        }

        return await EnfileirarAsync(request, tipo, importacaoId, formato, conteudo, m, usado, dados, cancellationToken);
    }

    public Task<ExecucaoDeImportacao?> ExecucaoAsync(IRequestContext request, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => execucoes.AcharAsync(request.Organization.OrganizationId, id, ct), cancellationToken);
    }

    /// <summary>Every import of the kind already applied, newest first (undone ones included).</summary>
    public Task<IReadOnlyList<ImportacaoDeCadastro>> HistoricoAsync(IRequestContext request, string tipo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => registros.ListarAsync(request.Organization.OrganizationId, tipo, ct), cancellationToken);
    }

    /// <summary>Undoes an import by its id: the record says which kind it is, so the route names none (an id that is not one of the organization's, or not of a bulk kind, is simply not found).</summary>
    public async Task<RespostaDaImportacaoEmMassa> DesfazerAsync(IRequestContext request, Guid importacaoId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var registro = await unitOfWork.ExecuteAsync(request, ct => registros.AcharAsync(request.Organization.OrganizationId, importacaoId, ct), cancellationToken);
        return registro is null || Importador(registro.Tipo) is not { } importador
            ? new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.NaoEncontrada)
            : !await PodeAsync(request, registro.Tipo, cancellationToken)
                ? new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.Negado)
                : De(await motor.DesfazerAsync(request, importador, importacaoId, cancellationToken));
    }

    /// <summary>The worker's turn: applies the import saved under the id as the person who asked and records how it ended. A repeat of a finished one does nothing.</summary>
    public async Task ExecutarAsync(OrganizationContext origem, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(origem);
        var organizationId = origem.OrganizationId;
        var inicial = await unitOfWork.ExecuteAsync(origem, async ct => await execucoes.AcharParaRodarAsync(organizationId, id, ct), cancellationToken);
        if (inicial is null || inicial.UnidadeId != origem.UnitId || Importador(inicial.Tipo) is not { } importador)
        {
            return;
        }

        var unidade = origem;
        var contexto = new ContextoDeJob(inicial.UsuarioId, inicial.SessaoId, unidade);
        _ = await unitOfWork.ExecuteAsync(unidade, async ct => await execucoes.IniciarAsync(organizationId, id, ct), cancellationToken);
        if (!await PodeAsync(contexto, inicial.Tipo, cancellationToken))
        {
            await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    await execucoes.ConcluirAsync(organizationId, id, EstadosDaExecucao.Falhou, null, [], "sem-permissao", clock.UtcNow, ct);
                    return true;
                },
                cancellationToken);
            await AvisarAsync(unidade, inicial, false, cancellationToken);
            return;
        }

        try
        {
            var r = await motor.AplicarAsync(contexto, importador, id, inicial.Formato, inicial.Conteudo.ToArray(), inicial.Modo, inicial.Mapeamento, cancellationToken);
            var ok = r.Resultado is ResultadoDoCadastro.Ok or ResultadoDoCadastro.JaAplicada;
            var erros = r.Plano?.Erros ?? [];
            await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    await execucoes.ConcluirAsync(organizationId, id, ok ? EstadosDaExecucao.Concluida : EstadosDaExecucao.Falhou, ok ? r.Resumo : null, erros, ok ? null : Motivo(r), clock.UtcNow, ct);
                    return true;
                },
                cancellationToken);
            await AvisarAsync(unidade, inicial, ok, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    await execucoes.ConcluirAsync(organizationId, id, EstadosDaExecucao.Falhou, null, [], "erro-inesperado", clock.UtcNow, ct);
                    return true;
                },
                CancellationToken.None);
            await AvisarAsync(unidade, inicial, false, CancellationToken.None);
            throw;
        }
    }

    private async Task<RespostaDaImportacaoEmMassa> EnfileirarAsync(IRequestContext request, string tipo, Guid id, FormatoDePlanilha formato, byte[] conteudo, ModoDeImportacao modo, IReadOnlyDictionary<string, string>? mapeamento, int dados, CancellationToken cancellationToken)
    {
        var org = request.Organization.OrganizationId;
        var hash = Convert.ToHexStringLower(SHA256.HashData(conteudo));
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await registros.AcharAsync(org, id, ct) is { } feita)
                {
                    return feita.Tipo == tipo && feita.Hash == hash
                        ? new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.JaAplicada, new RespostaDoCadastro(ResultadoDoCadastro.JaAplicada, feita.Resumo))
                        : new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.IdReutilizado);
                }

                var nova = new ExecucaoParaRodar(id, tipo, formato, conteudo, modo, mapeamento, request.Organization.UnitId, request.UserId, request.SessionId, EstadosDaExecucao.Pendente);
                if (!await execucoes.InserirAsync(org, nova, hash, dados, clock.UtcNow, ct))
                {
                    var existente = await execucoes.AcharAsync(org, id, ct);
                    return existente is { Tipo: var t } && t == tipo
                        ? new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.EmSegundoPlano, Execucao: existente)
                        : new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.IdReutilizado);
                }

                return new RespostaDaImportacaoEmMassa(ResultadoDaImportacaoEmMassa.EmSegundoPlano, Execucao: await execucoes.AcharAsync(org, id, ct));
            },
            cancellationToken);
    }

    private Task AvisarAsync(OrganizationContext unidade, ExecucaoParaRodar execucao, bool ok, CancellationToken cancellationToken) =>
        aviso is null ? Task.CompletedTask : aviso.ConcluidaAsync(unidade, execucao.UsuarioId, execucao.Id, execucao.Tipo, ok, cancellationToken);

    private static string Motivo(RespostaDoCadastro r) => r.Resultado switch
    {
        ResultadoDoCadastro.ComErros => "com-erros",
        ResultadoDoCadastro.Desatualizada => "cadastro-desatualizado",
        ResultadoDoCadastro.Ocupada => r.Motivo ?? "ocupado",
        ResultadoDoCadastro.IdReutilizado => "importacao-id-reutilizado",
        _ => "arquivo-invalido",
    };

    private static RespostaDaImportacaoEmMassa De(RespostaDoCadastro r) => new(
        r.Resultado switch
        {
            ResultadoDoCadastro.Ok => ResultadoDaImportacaoEmMassa.Ok,
            ResultadoDoCadastro.JaAplicada => ResultadoDaImportacaoEmMassa.JaAplicada,
            ResultadoDoCadastro.ArquivoInvalido => ResultadoDaImportacaoEmMassa.ArquivoInvalido,
            ResultadoDoCadastro.ComErros => ResultadoDaImportacaoEmMassa.ComErros,
            ResultadoDoCadastro.IdReutilizado => ResultadoDaImportacaoEmMassa.IdReutilizado,
            ResultadoDoCadastro.Desatualizada => ResultadoDaImportacaoEmMassa.Desatualizada,
            ResultadoDoCadastro.Ocupada => ResultadoDaImportacaoEmMassa.Ocupada,
            ResultadoDoCadastro.NaoEncontrada => ResultadoDaImportacaoEmMassa.NaoEncontrada,
            ResultadoDoCadastro.JaDesfeita => ResultadoDaImportacaoEmMassa.JaDesfeita,
            ResultadoDoCadastro.NaoRecente => ResultadoDaImportacaoEmMassa.NaoRecente,
            _ => ResultadoDaImportacaoEmMassa.Bloqueada,
        },
        r,
        r.Leitura);

    /// <summary>The mapping with each target spelled as the template column; null when it is empty-keyed, too big, has a control character or a target that is not a column of the kind.</summary>
    private Dictionary<string, string>? Validar(string tipo, IReadOnlyDictionary<string, string> colunas)
    {
        if (Importador(tipo) is not { } importador || colunas.Count is 0 or > MapeamentoMaximo)
        {
            return null;
        }

        var limpo = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (origem, destino) in colunas)
        {
            var nome = origem?.Trim() ?? string.Empty;
            var alvo = importador.Colunas.FirstOrDefault(c => PlanilhaDeCadastro.Chave(c) == PlanilhaDeCadastro.Chave(destino));
            if (nome.Length is 0 or > 80 || nome.Any(char.IsControl) || alvo is null || !limpo.TryAdd(nome, alvo))
            {
                return null;
            }
        }

        return limpo;
    }

    /// <summary>The identity of the person behind a background import: what the audit record and the permission checks of the apply see, as if they were at the screen.</summary>
    private sealed record ContextoDeJob(Guid UserId, Guid SessionId, OrganizationContext Organization) : IRequestContext;
}
