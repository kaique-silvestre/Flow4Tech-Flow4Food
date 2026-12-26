using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Infrastructure.Archive;

[AuditCatalog]
public static class ArquivamentoAuditActions
{
    public const string MesExportado = "arquivamento:mes-exportado";

    public const string MesApagado = "arquivamento:mes-apagado";
}

/// <summary>Port: makes sure the monthly aggregates of every unit exist for the month (step 1). Adapted in the host over the reports module, so this project reads no module.</summary>
public interface IGarantidorDeAgregadosDoMes
{
    Task GarantirAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken);
}

/// <summary>What one run did: <see cref="Apagado"/> the month left the database; <see cref="SoExportado"/> the files are written and checked but nothing was deleted (deletion off); <see cref="JaArquivado"/> nothing to do.</summary>
public enum ResultadoDoArquivamento
{
    Apagado,
    SoExportado,
    JaArquivado,

    /// <summary>The month was asked back and waits for the restoration, or was restored and its deadline has not passed: it stays in the database until then (F4-0319).</summary>
    EmRestauracao,

    /// <summary>A table gained or lost a column since the export: the files no longer describe the whole row, so nothing is deleted.</summary>
    EsquemaMudou,
}

/// <summary>One cold file of the month and what it must hold (the register the routine checks again before it deletes).</summary>
public sealed record ArquivoDaTabela(string Tabela, string Chave, int Contagem, string Sha256Puro, string Sha256Cifrado);

internal sealed class ArquivoDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class LinhaExportada
{
    public Guid Primeira { get; set; }

    public string Linha { get; set; } = "";
}

internal sealed class LinhaDoRegistro
{
    public string Estado { get; set; } = "";

    public string Arquivos { get; set; } = "";

    /// <summary>Asked back or restored within the deadline: the archiving must not delete it.</summary>
    public bool Retido { get; set; }
}

internal sealed class ResultadoDoLote
{
    public long Apagadas { get; set; }

    public long Restantes { get; set; }
}

internal sealed class LinhaDeDia
{
    public DateOnly? Dia { get; set; }
}

/// <summary>
/// Monthly archiving of one organization and month (F4-0318, ADR-036), in the order the spec fixes: (1) the monthly aggregates exist; (2) every table of the month is exported as JSON lines, gzip and AES-GCM into the
/// cold layer; (3) the files are READ BACK and checked (count and hash) against what was exported and recorded; (4) the register `arquivamentos` is written; (5) only then the rows leave the database, in batches,
/// children before parents, under the RLS of the organization, and ONLY the rows that are in the verified file (a row added or changed after the export stays); (6) audit. Any failure stops before the next step; a
/// run that stopped after (4) resumes from the files. Never invoked by a route: a routine of the platform. <paramref name="apagar"/> false = export and check only.
/// </summary>
public sealed class ArquivamentoMensal(IUnitOfWork unitOfWork, CamadaFria camada, IGarantidorDeAgregadosDoMes agregados, IAuditLog audit, IClock clock, bool apagar)
{
    public const string Categoria = "vendas";

    private const int Lote = 500;
    private const string Exportado = "exportado";
    private const string Apagado = "apagado";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Order of the export: parents first (their ids select the children).</summary>
    private static readonly string[] Tabelas =
    [
        "comandas", "rodadas", "itens_comanda", "pagamentos", "estornos_pagamento", "descontos_comanda", "divisoes", "divisao_partes", "item_opcoes", "item_consumos",
        "pedidos_de_preparo", "itens_de_preparo", "transicoes_de_preparo", "reenvios_de_preparo", "trabalhos_de_impressao", "outbox_eventos", "avisos", "calendario_lembretes",
    ];

    /// <summary>Order of the deletion: children before parents (payments before the parts of a split, items before rounds, rounds before comandas).</summary>
    internal static readonly string[] OrdemDeApagar =
    [
        "calendario_lembretes", "avisos", "outbox_eventos", "trabalhos_de_impressao", "reenvios_de_preparo", "transicoes_de_preparo", "itens_de_preparo", "pedidos_de_preparo", "item_consumos", "item_opcoes", "estornos_pagamento", "descontos_comanda", "pagamentos", "divisao_partes", "divisoes", "itens_comanda", "rodadas", "comandas",
    ];

    private static readonly Dictionary<string, string> PrimeiraColuna = new(StringComparer.Ordinal)
    {
        ["item_opcoes"] = "item_id",
        ["item_consumos"] = "item_id",
        ["calendario_lembretes"] = "item_id",
        ["divisao_partes"] = "divisao_id",
        ["itens_de_preparo"] = "item_id",
        ["reenvios_de_preparo"] = "acao_id",
    };

    public static string ChaveDoArquivo(Guid organizacaoId, DateOnly mes, string tabela) => $"arquivo/{organizacaoId:N}/{Categoria}/{mes:yyyy-MM}/{tabela}";

    public async Task<ResultadoDoArquivamento> ArquivarMesAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(organizacao);
        mes = new DateOnly(mes.Year, mes.Month, 1);
        var registro = await unitOfWork.ExecuteAsync(organizacao, ct => LerRegistroAsync(organizacao, mes, clock.UtcNow, ct), cancellationToken);
        if (registro?.Estado == Apagado)
        {
            return ResultadoDoArquivamento.JaArquivado;
        }

        if (registro is { Retido: true })
        {
            return ResultadoDoArquivamento.EmRestauracao;
        }

        IReadOnlyList<ArquivoDaTabela> arquivos;
        if (registro is null)
        {
            await agregados.GarantirAsync(organizacao, mes, cancellationToken);
            arquivos = await ExportarAsync(organizacao, mes, cancellationToken);
        }
        else
        {
            arquivos = JsonSerializer.Deserialize<List<ArquivoDaTabela>>(registro.Arquivos, Json)!;
        }

        if (!apagar)
        {
            return ResultadoDoArquivamento.SoExportado;
        }

        // Step 3 again, right before deleting: the files are read from the cold layer and compared with the register, so a file that changed since the export (or a register that does not match it) stops here.
        var lidos = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var arquivo in arquivos)
        {
            lidos[arquivo.Tabela] = await LerConferidoAsync(camada, organizacao.OrganizationId, arquivo, cancellationToken);
        }

        // A row is only deleted when its JSON equals a line of the file, so after a column came or went no row would match and the month would be marked deleted with everything still there.
        // The month is frozen BEFORE the first row goes: a rebuild of the read model can no longer redo it from events that are about to leave.
        if (!await unitOfWork.ExecuteAsync(organizacao, async ct => await MesmasColunasAsync(organizacao, lidos, ct) && await CongelarAsync(organizacao, mes, ct), cancellationToken))
        {
            return ResultadoDoArquivamento.EsquemaMudou;
        }

        foreach (var tabela in OrdemDeApagar.Where(lidos.ContainsKey))
        {
            foreach (var lote in lidos[tabela].Chunk(Lote))
            {
                if (!await unitOfWork.ExecuteAsync(organizacao, ct => ApagarLoteAsync(organizacao, mes, tabela, lote, ct), cancellationToken))
                {
                    return ResultadoDoArquivamento.EmRestauracao;
                }
            }
        }

        var apagado = await unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                if (await RetidoSobTravaAsync(organizacao, mes, ct))
                {
                    return false;
                }

                await using var context = Contexto(organizacao);
                var agora = clock.UtcNow;
                _ = await context.Database.ExecuteSqlAsync($"UPDATE arquivamentos SET estado = {Apagado}, apagado_em = {agora} WHERE categoria = {Categoria} AND mes = {mes}", ct);
                await audit.RecordAsync(organizacao, Entrada(ArquivamentoAuditActions.MesApagado, mes, arquivos), ct);
                return true;
            },
            cancellationToken);
        return apagado ? ResultadoDoArquivamento.Apagado : ResultadoDoArquivamento.EmRestauracao;
    }

    /// <summary>The first month that has a comanda, or null (the round starts there).</summary>
    public Task<DateOnly?> PrimeiroMesAsync(OrganizationContext organizacao, CancellationToken cancellationToken = default) =>
        unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                await using var context = Contexto(organizacao);
                var dia = (await context.Database.SqlQuery<LinhaDeDia>($"""SELECT MIN(dia_operacional) AS "Dia" FROM comandas""").ToListAsync(ct)).Single().Dia;
                return dia is { } d ? new DateOnly(d.Year, d.Month, 1) : (DateOnly?)null;
            },
            cancellationToken);

    private static string Hex(string[] linhas) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(linhas.Select(l => l + "\n")))));

    private static AuditEntry Entrada(string acao, DateOnly mes, IReadOnlyList<ArquivoDaTabela> arquivos) =>
        new()
        {
            Action = acao,
            ObjectType = "arquivamento",
            ObjectId = $"{Categoria}:{mes:yyyy-MM}",
            After = new JsonObject
            {
                ["mes"] = $"{mes:yyyy-MM}",
                ["tabelas"] = new JsonObject(arquivos.Select(a => KeyValuePair.Create(a.Tabela, (JsonNode?)JsonValue.Create(a.Contagem)))),
            },
        };

    internal static ArquivoDbContext Contexto(OrganizationContext organizacao) => new(TenantUnitOfWork.Require(organizacao.OrganizationId));

    internal static async Task<LinhaDoRegistro?> LerRegistroAsync(OrganizationContext organizacao, DateOnly mes, DateTimeOffset agora, CancellationToken ct)
    {
        await using var context = Contexto(organizacao);
        return (await context.Database.SqlQuery<LinhaDoRegistro>(
            $"""
            SELECT a.estado AS "Estado", a.arquivos::text AS "Arquivos",
                   EXISTS (SELECT 1 FROM restauracoes_arquivo r WHERE r.categoria = a.categoria AND r.mes = a.mes AND (r.estado = 'pedida' OR (r.estado = 'restaurada' AND r.expira_em > {agora}))) AS "Retido"
            FROM arquivamentos a WHERE a.categoria = {Categoria} AND a.mes = {mes}
            """).ToListAsync(ct)).SingleOrDefault();
    }

    /// <summary>Locks the register of the month until the end of the unit of work: the restoration and each batch of the deletion exclude each other through it.</summary>
    internal static async Task TravarRegistroAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken ct)
    {
        await using var context = Contexto(organizacao);
        _ = await context.Database.SqlQuery<string>($"SELECT estado FROM arquivamentos WHERE categoria = {Categoria} AND mes = {mes} FOR UPDATE").ToListAsync(ct);
    }

    /// <summary>Under the lock of the register: was the month asked back (or restored) while the deletion was running?</summary>
    private async Task<bool> RetidoSobTravaAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken ct)
    {
        await TravarRegistroAsync(organizacao, mes, ct);
        return await LerRegistroAsync(organizacao, mes, clock.UtcNow, ct) is { Retido: true };
    }

    /// <summary>Does every table still have exactly the columns its file has?</summary>
    private static async Task<bool> MesmasColunasAsync(OrganizationContext organizacao, Dictionary<string, IReadOnlyList<string>> lidos, CancellationToken ct)
    {
        await using var context = Contexto(organizacao);
        foreach (var (tabela, linhas) in lidos)
        {
            var nome = $"public.{tabela}";
            var colunas = await context.Database.SqlQuery<string>($"SELECT attname::text FROM pg_attribute WHERE attrelid = to_regclass({nome}) AND attnum > 0 AND NOT attisdropped").ToListAsync(ct);
            using var linha = JsonDocument.Parse(linhas[0]);
            if (!linha.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(colunas))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Steps 2 to 4: the lines of the month (a consistent read of the closed comandas and what hangs from them), the cold files written and read back, then the register.</summary>
    private async Task<IReadOnlyList<ArquivoDaTabela>> ExportarAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken cancellationToken)
    {
        var fim = mes.AddMonths(1);
        var linhasDasTabelas = await unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                await using var context = Contexto(organizacao);

                // Only the comandas that are over (closed or cancelled) and that nothing outside the archived set points to: a merged comanda, a credit or voucher entry or a reservation keeps its comanda in the database.
                var ids = await context.Database.SqlQuery<Guid>(
                    $"""
                    SELECT c.id AS "Value" FROM comandas c
                    WHERE c.dia_operacional >= {mes} AND c.dia_operacional < {fim} AND c.estado IN ('fechada', 'cancelada') AND c.juntada_na_comanda_id IS NULL
                      AND NOT EXISTS (SELECT 1 FROM comandas j WHERE j.juntada_na_comanda_id = c.id)
                      AND NOT EXISTS (SELECT 1 FROM lancamentos_fiado f WHERE f.comanda_id = c.id)
                      AND NOT EXISTS (SELECT 1 FROM lancamentos_voucher v WHERE v.comanda_id = c.id)
                      AND NOT EXISTS (SELECT 1 FROM reservas r WHERE r.comanda_id = c.id)
                    ORDER BY c.id
                    """).ToListAsync(ct);
                var resultado = new List<(string Tabela, List<LinhaExportada> Linhas)>();
                var comandas = ids.ToArray();
                foreach (var tabela in Tabelas)
                {
                    var linhas = await context.Database.SqlQuery<LinhaExportada>($"""SELECT primeira AS "Primeira", linha AS "Linha" FROM arquivamento_exportar({tabela}, {comandas}, {mes}, {fim})""").ToListAsync(ct);
                    if (linhas.Count > 0)
                    {
                        resultado.Add((tabela, linhas));
                    }
                }

                return resultado;
            },
            cancellationToken);

        var arquivos = new List<ArquivoDaTabela>();
        foreach (var (tabela, linhas) in linhasDasTabelas)
        {
            var chave = ChaveDoArquivo(organizacao.OrganizationId, mes, tabela);
            var manifesto = await camada.ArquivarAsync(organizacao.OrganizationId, chave, [.. linhas.Select(l => (l.Primeira.ToString("D"), l.Linha))], cancellationToken);
            arquivos.Add(new ArquivoDaTabela(tabela, chave, manifesto.Contagem, manifesto.Sha256Puro, manifesto.Sha256Cifrado));
        }

        var json = JsonSerializer.Serialize(arquivos, Json);
        await unitOfWork.ExecuteAsync(
            organizacao,
            async ct =>
            {
                await using var context = Contexto(organizacao);
                var agora = clock.UtcNow;
                _ = await context.Database.ExecuteSqlAsync(
                    $"INSERT INTO arquivamentos (organizacao_id, categoria, mes, estado, arquivos, exportado_em) VALUES ({organizacao.OrganizationId}, {Categoria}, {mes}, {Exportado}, {json}::jsonb, {agora})",
                    ct);
                await audit.RecordAsync(organizacao, Entrada(ArquivamentoAuditActions.MesExportado, mes, arquivos), ct);
                return true;
            },
            cancellationToken);
        return arquivos;
    }

    internal static async Task<IReadOnlyList<string>> LerConferidoAsync(CamadaFria camada, Guid organizacaoId, ArquivoDaTabela arquivo, CancellationToken cancellationToken)
    {
        var linhas = (await camada.LerAsync(organizacaoId, arquivo.Chave, cancellationToken)).ToArray();
        if (linhas.Length != arquivo.Contagem || Hex(linhas) != arquivo.Sha256Puro)
        {
            throw new ArquivoFrioInvalidoException($"Cold archive of {arquivo.Tabela} does not match the register; nothing was deleted.");
        }

        return linhas;
    }

    private static async Task<bool> CongelarAsync(OrganizationContext organizacao, DateOnly mes, CancellationToken ct)
    {
        await using var context = Contexto(organizacao);
        _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_mes SET congelado = true WHERE mes = {mes}", ct);
        return true;
    }

    /// <summary>One batch in its own transaction. Deletes only rows whose JSON equals a verified line. Lines that are already gone (a resumed run) count as done; if any identical line is still there afterwards the batch rolls back. False = the month was asked back meanwhile and nothing was deleted.</summary>
    private async Task<bool> ApagarLoteAsync(OrganizationContext organizacao, DateOnly mes, string tabela, string[] lote, CancellationToken ct)
    {
        if (await RetidoSobTravaAsync(organizacao, mes, ct))
        {
            return false;
        }

        await using var context = Contexto(organizacao);
        var primeiras = lote.Select(l => Primeira(tabela, l)).Distinct().ToArray();
        var resultado = (await context.Database.SqlQuery<ResultadoDoLote>($"""SELECT apagadas AS "Apagadas", restantes AS "Restantes" FROM arquivamento_apagar({tabela}, {mes}, {primeiras}, {lote})""").ToListAsync(ct)).Single();
        return resultado.Restantes == 0
            ? true
            : throw new InvalidOperationException($"Archiving {tabela}: {resultado.Restantes} verified lines are still in the database after the delete; the batch was rolled back and nothing else will be deleted.");
    }

    /// <summary>The first key of a line (the column the delete is indexed by; the same the database functions use).</summary>
    internal static Guid Primeira(string tabela, string linha)
    {
        using var doc = JsonDocument.Parse(linha);
        return doc.RootElement.GetProperty(PrimeiraColuna.GetValueOrDefault(tabela, "id")).GetGuid();
    }
}
