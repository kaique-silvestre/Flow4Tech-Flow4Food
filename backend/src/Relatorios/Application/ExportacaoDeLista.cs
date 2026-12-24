using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Exportacao;
using Flow4Tech.Notificacoes.Application;

namespace Flow4Tech.Relatorios.Application;

[PermissionCatalog]
public static class ExportacaoPermissions
{
    /// <summary>Export any list as CSV or Excel (F4-0314). It never replaces the permission to SEE the list: both are needed, and every export is audited.</summary>
    public const string Executar = "exportacao:executar";
}

[AuditCatalog]
public static class ExportacaoAuditActions
{
    public const string Executar = "exportacao:executar";
}

/// <summary>Rows an export may carry before the owner is told (a critical notice): a normal day's list is far below it. Mutable so a test can lower it.</summary>
public sealed class OpcoesDeExportacao
{
    public int LimiarDeAviso { get; set; } = 1000;
}

/// <summary>A list that can be exported: its name (the route key), the permission to SEE it, and how to read it with the same filters the screen sends (the query values). Runs inside the unit of work in progress.</summary>
public interface IListaExportavel
{
    string Nome { get; }

    string Permissao { get; }

    /// <summary>The rows (at most <paramref name="limite"/>) or null when a filter is invalid.</summary>
    Task<TabelaExportavel?> LerAsync(IRequestContext request, IReadOnlyDictionary<string, string> filtros, int limite, CancellationToken cancellationToken);
}

public enum ResultadoDaExportacaoDeLista
{
    Ok,

    /// <summary>Unknown list, unknown format or an invalid filter.</summary>
    Invalido,

    Negado,

    ExcedeOLimite,
}

public sealed record ArquivoExportado(string Nome, string TipoDoConteudo, ReadOnlyMemory<byte> Conteudo);

public sealed record RespostaDaExportacaoDeLista(ResultadoDaExportacaoDeLista Resultado, ArquivoExportado? Arquivo = null);

/// <summary>
/// The generic export of a list (F4-0314): the route names the list and the format (csv or xlsx) and sends the filters of the screen. The caller needs <c>exportacao:executar</c> (the route) AND the permission
/// to see that list (here). Audited in the same unit of work; above the threshold the owner gets a critical notice. Too many rows: refused, never cut, and the audit record rolls back with it.
/// </summary>
public sealed class ExportacaoDeLista(IEnumerable<IListaExportavel> listas, IUnitOfWork unitOfWork, IPermissaoDeRelatorios permissoes, IAvisos avisos, IAuditLog audit, OpcoesDeExportacao opcoes)
{
    public const int MaximoDeLinhas = 50_000;

    private readonly Dictionary<string, IListaExportavel> _listas = listas.ToDictionary(l => l.Nome, StringComparer.Ordinal);

    public async Task<RespostaDaExportacaoDeLista> ExportarAsync(IRequestContext request, string? lista, string? formato, IReadOnlyDictionary<string, string> filtros, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(filtros);
        var xlsx = string.Equals(formato, "xlsx", StringComparison.Ordinal);
        if (lista is null || !_listas.TryGetValue(lista, out var fonte) || !(xlsx || string.Equals(formato, "csv", StringComparison.Ordinal)))
        {
            return new RespostaDaExportacaoDeLista(ResultadoDaExportacaoDeLista.Invalido);
        }

        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    if (!await permissoes.PodeAsync(request, fonte.Permissao, ct))
                    {
                        return new RespostaDaExportacaoDeLista(ResultadoDaExportacaoDeLista.Negado);
                    }

                    var tabela = await fonte.LerAsync(request, filtros, MaximoDeLinhas + 1, ct);
                    if (tabela is null)
                    {
                        return new RespostaDaExportacaoDeLista(ResultadoDaExportacaoDeLista.Invalido);
                    }

                    if (tabela.Linhas.Count > MaximoDeLinhas)
                    {
                        throw new ExportacaoGrandeDemaisException();
                    }

                    var depois = new JsonObject { ["lista"] = fonte.Nome, ["formato"] = xlsx ? "xlsx" : "csv", ["linhas"] = tabela.Linhas.Count };
                    foreach (var (chave, valor) in filtros.OrderBy(f => f.Key, StringComparer.Ordinal))
                    {
                        depois["filtro:" + chave] = valor;
                    }

                    await audit.RecordAsync(request, new AuditEntry { Action = ExportacaoAuditActions.Executar, ObjectType = "lista", ObjectId = fonte.Nome, After = depois }, ct);
                    if (tabela.Linhas.Count > opcoes.LimiarDeAviso)
                    {
                        await avisos.PublicarAsync(
                            request.Organization,
                            new PedidoDeAviso(TiposDoAviso.ExportacaoIncomum, "exportacao:" + EntityId.New().Value.ToString("D"), request.Organization.UnitId, "Exportação em volume incomum", string.Create(CultureInfo.InvariantCulture, $"Uma exportação de {tabela.Linhas.Count} linhas da lista {fonte.Nome} foi feita."), "/relatorios"),
                            ct);
                    }

                    var nome = $"{fonte.Nome}.{(xlsx ? "xlsx" : "csv")}";
                    return new RespostaDaExportacaoDeLista(
                        ResultadoDaExportacaoDeLista.Ok,
                        xlsx
                            ? new ArquivoExportado(nome, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", EscritorDePlanilha.Xlsx(tabela))
                            : new ArquivoExportado(nome, "text/csv; charset=utf-8", EscritorDePlanilha.Csv(tabela)));
                },
                cancellationToken);
        }
        catch (ExportacaoGrandeDemaisException)
        {
            return new RespostaDaExportacaoDeLista(ResultadoDaExportacaoDeLista.ExcedeOLimite);
        }
    }
}

/// <summary>The bills payable as an exportable list (<c>conta-pagar:ver</c>): the filters of the bills screen (<c>situacao</c>, <c>de</c>, <c>ate</c>, <c>categoriaId</c>), in the session's active unit.</summary>
public sealed class ContasAPagarExportaveis(IContaPagarStore store, IDiaDoRelatorio dias, IClock clock) : IListaExportavel
{
    public string Nome => "contas-a-pagar";

    public string Permissao => FinanceiroPermissions.VerContas;

    public async Task<TabelaExportavel?> LerAsync(IRequestContext request, IReadOnlyDictionary<string, string> filtros, int limite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(filtros);
        var situacao = filtros.GetValueOrDefault("situacao");
        if (situacao is not null && !FiltroDeContas.Situacoes.Contains(situacao))
        {
            return null;
        }

        if (!Data(filtros, "de", out var de) || !Data(filtros, "ate", out var ate) || !Identificador(filtros, out var categoria))
        {
            return null;
        }

        var org = request.Organization;
        var hoje = await dias.DoInstanteAsync(org, clock.UtcNow, cancellationToken);
        var contas = await store.ListarAsync(org.OrganizationId, org.UnitId, new FiltroDeContas(situacao, de, ate, categoria, limite), hoje, cancellationToken);
        return new TabelaExportavel(
            ["Descricao", "Tipo", "Parcela", "Vencimento", "Valor", "Pago", "Situacao"],
            [.. contas.Select(c => (IReadOnlyList<object?>)[c.Descricao, c.Tipo, $"{c.Parcela}/{c.Parcelas}", c.VenceEm, c.ValorCentavos / 100m, c.PagoCentavos / 100m, c.Situacao == "aberta" && c.VenceEm < hoje ? "atrasada" : c.Situacao])]);
    }

    private static bool Data(IReadOnlyDictionary<string, string> filtros, string chave, out DateOnly? data)
    {
        data = null;
        if (!filtros.TryGetValue(chave, out var texto))
        {
            return true;
        }

        var ok = DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d);
        data = ok ? d : null;
        return ok;
    }

    private static bool Identificador(IReadOnlyDictionary<string, string> filtros, out Guid? id)
    {
        id = null;
        if (!filtros.TryGetValue("categoriaId", out var texto))
        {
            return true;
        }

        var ok = Guid.TryParse(texto, out var g);
        id = ok ? g : null;
        return ok;
    }
}
