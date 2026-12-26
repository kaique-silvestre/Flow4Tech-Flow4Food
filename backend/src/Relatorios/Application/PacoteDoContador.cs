using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Flow4Tech.Compras.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

[AuditCatalog]
public static class PacoteDoContadorAuditActions
{
    /// <summary>The package was ASKED for (a request, no data left yet).</summary>
    public const string Solicitar = "financeiro:pacote-solicitar";

    /// <summary>The package was DOWNLOADED: the one record that says who took the books out and when (F4-0316).</summary>
    public const string Exportar = "financeiro:exportar";
}

public static class EstadosDoPacote
{
    public const string Pendente = "pendente";

    public const string Pronto = "pronto";

    public const string Falhou = "falhou";

    public const string Expirado = "expirado";
}

/// <summary>One request for the accountant package of a month. <paramref name="Unidades"/> are sorted. <paramref name="ChaveFria"/>, <paramref name="UnidadeId"/> and <paramref name="SessaoId"/> never leave the server.</summary>
public sealed record PacoteDoContador(
    Guid Id,
    Guid UnidadeId,
    Guid UsuarioId,
    Guid SessaoId,
    DateOnly Mes,
    IReadOnlyList<Guid> Unidades,
    string Estado,
    DateTimeOffset CriadoEm,
    DateTimeOffset? ProntoEm = null,
    DateTimeOffset? ExpiraEm = null,
    string? ChaveFria = null,
    long? TamanhoBytes = null,
    string? Sha256 = null,
    int? Arquivos = null);

public enum ResultadoDoPacote
{
    Ok,

    /// <summary>A month that is not the first day of a month already started, or a unit that does not exist.</summary>
    Invalido,

    Negado,

    NaoEncontrado,

    /// <summary>The cold layer is not configured: there is nowhere to keep the package.</summary>
    Indisponivel,

    /// <summary>The package is past its validity (the file is gone).</summary>
    Expirado,

    /// <summary>Still being prepared, or it failed.</summary>
    NaoPronto,
}

public sealed record RespostaDoPacote(ResultadoDoPacote Resultado, PacoteDoContador? Pacote = null);

public sealed record RespostaDosPacotes(IReadOnlyList<PacoteDoContador> Pacotes);

public sealed record RespostaDoDownloadDoPacote(ResultadoDoPacote Resultado, ArquivoExportado? Arquivo = null);

/// <summary>Port: where the finished ZIP is kept (the cold layer, encrypted per organization). The host adapts it; <see cref="Disponivel"/> false when the layer is not configured.</summary>
public interface IArquivoDoPacote
{
    bool Disponivel { get; }

    Task GravarAsync(Guid organizationId, string chave, byte[] conteudo, CancellationToken cancellationToken);

    /// <summary>Null when the file does not exist.</summary>
    Task<byte[]?> LerAsync(Guid organizationId, string chave, CancellationToken cancellationToken);

    /// <summary>Idempotent.</summary>
    Task ApagarAsync(string chave, CancellationToken cancellationToken);
}

/// <summary>Port: the requests of the package. Runs inside a unit of work; RLS filters, nothing here names the organization.</summary>
public interface IPacotesStore
{
    Task InserirAsync(Guid organizationId, PacoteDoContador pacote, CancellationToken cancellationToken);

    Task<PacoteDoContador?> ObterAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>The newest request of the same person, month and units that is still pending, or null.</summary>
    Task<PacoteDoContador?> AcharPendenteAsync(Guid organizationId, Guid usuarioId, DateOnly mes, IReadOnlyList<Guid> unidades, CancellationToken cancellationToken);

    /// <summary>The newest requests of a person, newest first.</summary>
    Task<IReadOnlyList<PacoteDoContador>> ListarDoUsuarioAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PacoteDoContador>> PendentesAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    /// <summary>Ready packages whose validity ended.</summary>
    Task<IReadOnlyList<PacoteDoContador>> VencidosAsync(Guid organizationId, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>False when the request was no longer pending (another instance finished it first).</summary>
    Task<bool> ConcluirAsync(Guid organizationId, Guid id, string chaveFria, long tamanhoBytes, string sha256, int arquivos, DateTimeOffset prontoEm, DateTimeOffset expiraEm, CancellationToken cancellationToken);

    Task FalharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task ExpirarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);
}

/// <summary>
/// The monthly accountant package (F4-0316). Asking is a REQUEST (<c>financeiro:exportar</c> on the route, <c>financeiro:ver-dre</c> here, <c>relatorio:ver-todas-unidades</c> for units other than the session's): it
/// is saved and the job prepares one ZIP for the month and the chosen units, reading the SAME sources as the reports (sales read model, bills, receivables, ledger, DRE, CMV, purchase notes) as the person who asked,
/// keeps it in the cold layer for <see cref="RegrasDoPacoteDoContador.Validade"/>, and tells that person in the center of notices. Only the person who asked downloads it; each download is audited in the same unit
/// of work as the read (a download that fails leaves no record).
/// </summary>
public sealed class GestaoDoPacoteDoContador(
    IUnitOfWork unitOfWork,
    IPacotesStore store,
    IArquivoDoPacote arquivos,
    IRelatoriosStore vendas,
    GestaoDeRelatorios relatorios,
    IAgregadosStore unidadesStore,
    IContaPagarStore contasAPagar,
    IContaReceberStore contasAReceber,
    IContaFinanceiraStore contasFinanceiras,
    IDespesasPagasStore despesas,
    IArquivosDeNota notas,
    IUnidadesDoResumo unidadesDoResumo,
    IDiaDoRelatorio dias,
    IPermissaoDeRelatorios permissoes,
    IAvisos avisos,
    IAuditLog audit,
    ITechnicalLog log,
    IClock clock)
{
    private const int NaLista = 20;

    private sealed record ContextoDeJob(Guid UserId, Guid SessionId, OrganizationContext Organization) : IRequestContext;

    // ----- asking and reading ----------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Asks for the package of <paramref name="mes"/> (its first day) for <paramref name="unidades"/> (none: the session's unit). The same request again, while the first is still being prepared, answers the first one; once it is ready a new request reads the books again.</summary>
    public Task<RespostaDoPacote> SolicitarAsync(IRequestContext request, DateOnly mes, IReadOnlyList<Guid>? unidades, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var (org, propria) = (request.Organization.OrganizationId, request.Organization.UnitId);
                var hoje = await dias.DoInstanteAsync(request.Organization, clock.UtcNow, ct);
                if (!RegrasDoPacoteDoContador.MesValido(mes, hoje))
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Invalido);
                }

                if (!arquivos.Disponivel)
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Indisponivel);
                }

                if (!await permissoes.PodeAsync(request, FinanceiroPermissions.VerDre, ct))
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Negado);
                }

                List<Guid> ids = unidades is { Count: > 0 } ? [.. unidades.Distinct().Order()] : [propria];
                if ((ids.Count > 1 || ids[0] != propria) && !await permissoes.PodeAsync(request, RelatoriosPermissions.VerTodasUnidades, ct))
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Negado);
                }

                var existentes = (await unidadesStore.UnidadesAsync(org, ct)).Select(u => u.UnidadeId).ToHashSet();
                if (!ids.TrueForAll(existentes.Contains))
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Invalido);
                }

                var agora = clock.UtcNow;
                if (await store.AcharPendenteAsync(org, request.UserId, mes, ids, ct) is { } igual)
                {
                    return new RespostaDoPacote(ResultadoDoPacote.Ok, igual);
                }

                var novo = new PacoteDoContador(EntityId.New().Value, propria, request.UserId, request.SessionId, mes, ids, EstadosDoPacote.Pendente, agora);
                await store.InserirAsync(org, novo, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry { Action = PacoteDoContadorAuditActions.Solicitar, ObjectType = "pacote-contador", ObjectId = novo.Id.ToString("D"), After = new JsonObject { ["mes"] = RegrasDoPacoteDoContador.Rotulo(mes), ["unidades"] = new JsonArray([.. ids.Select(i => (JsonNode?)i.ToString("D"))]) } },
                    ct);
                return new RespostaDoPacote(ResultadoDoPacote.Ok, novo);
            },
            cancellationToken);
    }

    public Task<RespostaDosPacotes> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, async ct => new RespostaDosPacotes([.. (await store.ListarDoUsuarioAsync(request.Organization.OrganizationId, request.UserId, ct)).Take(NaLista).Select(p => Valido(p, clock.UtcNow))]), cancellationToken);
    }

    /// <summary>One request of the caller (anyone else's, or another organization's, is not found).</summary>
    public Task<RespostaDoPacote> ObterAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await store.ObterAsync(request.Organization.OrganizationId, id, ct) is { } p && p.UsuarioId == request.UserId
                ? new RespostaDoPacote(ResultadoDoPacote.Ok, Valido(p, clock.UtcNow))
                : new RespostaDoPacote(ResultadoDoPacote.NaoEncontrado),
            cancellationToken);
    }

    /// <summary>Downloads the ZIP. Audited in the same unit of work as the read.</summary>
    public Task<RespostaDoDownloadDoPacote> BaixarAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await store.ObterAsync(org, id, ct) is not { } p || p.UsuarioId != request.UserId)
                {
                    return new RespostaDoDownloadDoPacote(ResultadoDoPacote.NaoEncontrado);
                }

                p = Valido(p, clock.UtcNow);
                if (p.Estado == EstadosDoPacote.Expirado)
                {
                    return new RespostaDoDownloadDoPacote(ResultadoDoPacote.Expirado);
                }

                if (p.Estado != EstadosDoPacote.Pronto)
                {
                    return new RespostaDoDownloadDoPacote(ResultadoDoPacote.NaoPronto);
                }

                var conteudo = await arquivos.LerAsync(org, p.ChaveFria!, ct);
                if (conteudo is null || RegrasDoPacoteDoContador.Sha256(conteudo) != p.Sha256)
                {
                    return new RespostaDoDownloadDoPacote(ResultadoDoPacote.Expirado);
                }

                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = PacoteDoContadorAuditActions.Exportar,
                        ObjectType = "pacote-contador",
                        ObjectId = p.Id.ToString("D"),
                        After = new JsonObject { ["mes"] = RegrasDoPacoteDoContador.Rotulo(p.Mes), ["unidades"] = new JsonArray([.. p.Unidades.Select(i => (JsonNode?)i.ToString("D"))]), ["arquivos"] = p.Arquivos, ["bytes"] = p.TamanhoBytes, ["sha256"] = p.Sha256 },
                    },
                    ct);
                return new RespostaDoDownloadDoPacote(ResultadoDoPacote.Ok, new ArquivoExportado(RegrasDoPacoteDoContador.NomeDoZip(p.Mes), "application/zip", conteudo));
            },
            cancellationToken);
    }

    /// <summary>A ready package past its validity reads as expired even before the round removes the file.</summary>
    private static PacoteDoContador Valido(PacoteDoContador p, DateTimeOffset agora) => p.Estado == EstadosDoPacote.Pronto && p.ExpiraEm <= agora ? p with { Estado = EstadosDoPacote.Expirado } : p;

    // ----- the job ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>One round: for every unit, remove the expired files and prepare the pending requests; one unit failing never stops the others.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One unit failing (database away) is logged and must not stop the other units; the next round tries again.")]
    public async Task RodarAsync(CancellationToken cancellationToken = default)
    {
        foreach (var unidade in await unidadesDoResumo.ListarAsync(cancellationToken))
        {
            try
            {
                await ProcessarAsync(unidade, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Write(LogSeverity.Error, "relatorios.pacote-contador.rodada-falhou", new Dictionary<string, object?> { ["organizacaoId"] = unidade.OrganizationId, ["unidadeId"] = unidade.UnitId, ["erro"] = ex.GetType().Name });
            }
        }
    }

    /// <summary>Removes the files past their validity and prepares the pending requests of the unit. A request that fails is marked failed and logged; the others go on.</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One failed request is marked failed and logged; the other requests of the round are still prepared.")]
    public async Task ProcessarAsync(OrganizationContext unidade, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        var org = unidade.OrganizationId;
        foreach (var vencido in await unitOfWork.ExecuteAsync(unidade, ct => store.VencidosAsync(org, clock.UtcNow, ct), cancellationToken))
        {
            await arquivos.ApagarAsync(vencido.ChaveFria!, cancellationToken);
            await unitOfWork.ExecuteAsync(unidade, async ct => { await store.ExpirarAsync(org, vencido.Id, ct); return true; }, cancellationToken);
        }

        foreach (var pedido in await unitOfWork.ExecuteAsync(unidade, ct => store.PendentesAsync(org, unidade.UnitId, ct), cancellationToken))
        {
            try
            {
                await PrepararAsync(unidade, pedido, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await unitOfWork.ExecuteAsync(unidade, async ct => { await store.FalharAsync(org, pedido.Id, ct); return true; }, cancellationToken);
                log.Write(LogSeverity.Error, "relatorios.pacote-contador.falhou", new Dictionary<string, object?> { ["organizacaoId"] = org, ["pacoteId"] = pedido.Id, ["erro"] = ex.GetType().Name });
            }
        }
    }

    private async Task PrepararAsync(OrganizationContext unidade, PacoteDoContador pedido, CancellationToken cancellationToken)
    {
        var org = unidade.OrganizationId;
        var contexto = new ContextoDeJob(pedido.UsuarioId, pedido.SessaoId, unidade);
        var (de, ate) = (pedido.Mes, RegrasDoPacoteDoContador.UltimoDia(pedido.Mes));

        // The sources that read plain tables, in ONE unit of work as the person who asked (the permissions are checked again: they may have changed since the request).
        var lidos = await unitOfWork.ExecuteAsync(unidade, ct => LerAsync(contexto, pedido, de, ate, ct), cancellationToken);
        if (lidos is null)
        {
            await unitOfWork.ExecuteAsync(unidade, async ct => { await store.FalharAsync(org, pedido.Id, ct); return true; }, cancellationToken);
            return;
        }

        // The DRE is the report itself, asked as that person (it opens its own unit of work).
        var dre = await relatorios.DreAsync(contexto, de, ate, new ConsultaDoDre(null, pedido.Unidades), cancellationToken);
        if (dre.Resultado != ResultadoDoRelatorio.Ok || dre.Dre is null)
        {
            throw new InvalidOperationException("The DRE of the package was refused.");
        }

        var arquivosDoZip = new List<(string Nome, byte[] Conteudo)>(lidos.Arquivos) { (RegrasDoPacoteDoContador.Dre, RegrasDoPacoteDoContador.Csv(LinhasDoDre(dre.Dre, lidos.Nomes))) };
        var comCmv = arquivosDoZip.Exists(a => a.Nome == RegrasDoPacoteDoContador.Cmv);

        var agora = clock.UtcNow;
        var nomesDasUnidades = pedido.Unidades.Select(i => lidos.Nomes[i]).ToList();
        arquivosDoZip.Insert(0, (RegrasDoPacoteDoContador.Leiame, RegrasDoPacoteDoContador.TextoDoLeiame(pedido.Mes, nomesDasUnidades, dre.Dre.RegimeDaReceita, dre.Dre.RegimeDasDespesas, agora, comCmv, lidos.Notas.Count)));
        arquivosDoZip.AddRange(lidos.Notas);
        arquivosDoZip.Add((RegrasDoPacoteDoContador.Indice, RegrasDoPacoteDoContador.IndiceDosArquivos(arquivosDoZip)));

        var zip = Compactar(arquivosDoZip, agora);
        // One key per attempt: two instances preparing the same request never overwrite each other's file (the hash saved is of the file saved).
        var chave = $"pacotes-contador/{org:N}/{pedido.Id:N}-{EntityId.New().Value:N}.zip";
        await arquivos.GravarAsync(org, chave, zip, cancellationToken);
        try
        {
            var concluido = await unitOfWork.ExecuteAsync(
                unidade,
                async ct =>
                {
                    if (!await store.ConcluirAsync(org, pedido.Id, chave, zip.Length, RegrasDoPacoteDoContador.Sha256(zip), arquivosDoZip.Count, agora, agora + RegrasDoPacoteDoContador.Validade, ct))
                    {
                        return false;
                    }

                    await avisos.PublicarAsync(
                        unidade,
                        new PedidoDeAviso(TiposDoAviso.PacoteDoContadorPronto, $"pacote-contador:{pedido.Id:D}", unidade.UnitId, "Seu pacote do contador está pronto", $"O pacote de {RegrasDoPacoteDoContador.Rotulo(pedido.Mes)} está pronto e fica disponível por 7 dias.", $"/financeiro?pacote={pedido.Id:D}", pedido.UsuarioId),
                        ct);
                    return true;
                },
                cancellationToken);
            if (!concluido)
            {
                await arquivos.ApagarAsync(chave, cancellationToken);
            }
        }
        catch
        {
            await arquivos.ApagarAsync(chave, CancellationToken.None);
            throw;
        }
    }

    private sealed record Lidos(IReadOnlyDictionary<Guid, string> Nomes, IReadOnlyList<(string Nome, byte[] Conteudo)> Arquivos, IReadOnlyList<(string Nome, byte[] Conteudo)> Notas);

    /// <summary>The CSVs of the plain tables and the purchase notes, or null when the person no longer holds the permissions the package needs.</summary>
    private async Task<Lidos?> LerAsync(IRequestContext contexto, PacoteDoContador pedido, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var org = contexto.Organization.OrganizationId;
        if (!await permissoes.PodeAsync(contexto, FinanceiroPermissions.Exportar, ct) || !await permissoes.PodeAsync(contexto, FinanceiroPermissions.VerDre, ct)
            || ((pedido.Unidades.Count > 1 || pedido.Unidades[0] != contexto.Organization.UnitId) && !await permissoes.PodeAsync(contexto, RelatoriosPermissions.VerTodasUnidades, ct)))
        {
            return null;
        }

        var nomes = (await unidadesStore.UnidadesAsync(org, ct)).ToDictionary(u => u.UnidadeId, u => u.Nome);
        var unidades = pedido.Unidades.OrderBy(i => nomes[i], StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i).ToList();

        List<IReadOnlyList<string>> venda = [["Unidade", "Dia", "Método", "Pagamentos", "Estornos", "Aplicado", "Estornado", "Líquido", "Gorjeta"]];
        List<IReadOnlyList<string>> repasses = [["Unidade", "Previsto em", "Origem", "Operadora", "Método", "Descrição", "Bruto", "Taxa", "Líquido", "Recebido", "Situação"]];
        List<IReadOnlyList<string>> aPagar = [["Unidade", "Vencimento", "Descrição", "Tipo", "Parcela", "Valor", "Pago", "Em aberto"]];
        List<IReadOnlyList<string>> aReceber = [["Unidade", "Previsto em", "Origem", "Operadora", "Descrição", "Bruto", "Taxa", "Líquido", "Recebido"]];
        List<IReadOnlyList<string>> extratos = [["Conta", "Tipo", "Unidade", "Data", "Origem", "Motivo", "Valor", "Saldo"]];
        foreach (var unidade in unidades)
        {
            var nome = CsvDeRelatorio.Texto(nomes[unidade]);
            for (var dia = de; dia <= ate; dia = dia.AddDays(1))
            {
                venda.AddRange((await vendas.VendasPorMetodoAsync(org, new FiltroDeVendas(dia, unidade, null, null), ct)).Select(m => (IReadOnlyList<string>)[nome, Dia(dia), CsvDeRelatorio.Texto(m.Metodo), CsvDeRelatorio.Numero(m.Pagamentos), CsvDeRelatorio.Numero(m.Estornos), CsvDeRelatorio.Dinheiro(m.AplicadoCentavos), CsvDeRelatorio.Dinheiro(m.EstornadoCentavos), CsvDeRelatorio.Dinheiro(m.LiquidoCentavos), CsvDeRelatorio.Dinheiro(m.GorjetaCentavos)]));
            }

            repasses.AddRange((await contasAReceber.ListarAsync(org, unidade, null, null, de, ate, ct)).Select(c => (IReadOnlyList<string>)[nome, Dia(c.PrevistoEm), CsvDeRelatorio.Texto(c.Origem), CsvDeRelatorio.Texto(c.Operadora), CsvDeRelatorio.Texto(c.MetodoNome), CsvDeRelatorio.Texto(c.Descricao), CsvDeRelatorio.Dinheiro(c.BrutoCentavos), CsvDeRelatorio.Dinheiro(c.TaxaCentavos), CsvDeRelatorio.Dinheiro(c.LiquidoCentavos), CsvDeRelatorio.Dinheiro(c.RecebidoCentavos), CsvDeRelatorio.Texto(c.Situacao)]));
            aPagar.AddRange((await contasAPagar.AbertasAteAsync(org, unidade, ate, ct)).Select(c => (IReadOnlyList<string>)[nome, Dia(c.VenceEm), CsvDeRelatorio.Texto(c.Descricao), CsvDeRelatorio.Texto(c.Tipo), $"{c.Parcela}/{c.Parcelas}", CsvDeRelatorio.Dinheiro(c.ValorCentavos), CsvDeRelatorio.Dinheiro(c.PagoCentavos), CsvDeRelatorio.Dinheiro(c.ValorCentavos - c.PagoCentavos)]));
            aReceber.AddRange((await contasAReceber.ListarAsync(org, unidade, "aberta", null, null, ate, ct)).Select(c => (IReadOnlyList<string>)[nome, Dia(c.PrevistoEm), CsvDeRelatorio.Texto(c.Origem), CsvDeRelatorio.Texto(c.Operadora), CsvDeRelatorio.Texto(c.Descricao), CsvDeRelatorio.Dinheiro(c.BrutoCentavos), CsvDeRelatorio.Dinheiro(c.TaxaCentavos), CsvDeRelatorio.Dinheiro(c.LiquidoCentavos), CsvDeRelatorio.Dinheiro(c.RecebidoCentavos)]));
        }

        // An account of the whole organization shows in every unit's list: it goes once.
        var vistas = new HashSet<Guid>();
        foreach (var unidade in unidades)
        {
            foreach (var conta in (await contasFinanceiras.ListarAsync(org, unidade, true, ct)).Where(c => vistas.Add(c.Id)))
            {
                var saldo = await contasFinanceiras.SaldoAntesDeAsync(org, conta.Id, de, ct);
                var (nomeDaConta, unidadeDaConta) = (CsvDeRelatorio.Texto(conta.Nome), conta.UnidadeId is { } u && nomes.TryGetValue(u, out var n) ? CsvDeRelatorio.Texto(n) : "Todas");
                extratos.Add([nomeDaConta, CsvDeRelatorio.Texto(conta.Tipo), unidadeDaConta, Dia(de), "saldo-anterior", string.Empty, string.Empty, CsvDeRelatorio.Dinheiro(saldo)]);
                foreach (var l in await contasFinanceiras.ExtratoAsync(org, conta.Id, de, ate, ct))
                {
                    saldo += l.ValorCentavos;
                    extratos.Add([nomeDaConta, CsvDeRelatorio.Texto(conta.Tipo), unidadeDaConta, Dia(l.CaixaEm), CsvDeRelatorio.Texto(l.Origem), CsvDeRelatorio.Texto(l.Motivo), CsvDeRelatorio.Dinheiro(l.ValorCentavos), CsvDeRelatorio.Dinheiro(saldo)]);
                }
            }
        }

        List<IReadOnlyList<string>> pagas = [["Unidade", "Data", "Descrição", "Categoria", "Grupo", "Valor"]];
        pagas.AddRange((await despesas.LinhasAsync(org, pedido.Unidades, de, ate, false, ct)).OrderBy(l => nomes[l.UnidadeId], StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Data).ThenBy(l => l.ContaId).Select(l => (IReadOnlyList<string>)[CsvDeRelatorio.Texto(nomes[l.UnidadeId]), Dia(l.Data), CsvDeRelatorio.Texto(l.Descricao), CsvDeRelatorio.Texto(l.Categoria), CsvDeRelatorio.Texto(l.Grupo), CsvDeRelatorio.Dinheiro(l.ValorCentavos)]));

        var primeiro = new DateTimeOffset(de.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var xmls = (await notas.DoPeriodoAsync(org, pedido.Unidades, primeiro, primeiro.AddMonths(1), ct)).Select(n => (RegrasDoPacoteDoContador.NomeDaNota(n.Numero, n.ChaveDeAcesso), n.Conteudo.ToArray())).ToList();

        List<(string Nome, byte[] Conteudo)> csvs =
        [
            (RegrasDoPacoteDoContador.Vendas, RegrasDoPacoteDoContador.Csv(venda)),
            (RegrasDoPacoteDoContador.Recebimentos, RegrasDoPacoteDoContador.Csv(repasses)),
            (RegrasDoPacoteDoContador.ContasPagas, RegrasDoPacoteDoContador.Csv(pagas)),
            (RegrasDoPacoteDoContador.ContasAPagarAbertas, RegrasDoPacoteDoContador.Csv(aPagar)),
            (RegrasDoPacoteDoContador.ContasAReceberAbertas, RegrasDoPacoteDoContador.Csv(aReceber)),
            (RegrasDoPacoteDoContador.Extratos, RegrasDoPacoteDoContador.Csv(extratos)),
        ];
        // The CMV by product of each unit, the same lines as the report; without relatorio:ver-custos the file is left out (the README says so).
        if (await permissoes.PodeAsync(contexto, RelatoriosPermissions.VerCustos, ct))
        {
            List<IReadOnlyList<string>> cmv = [["Unidade", "Produto", "Quantidade", "Receita", "Custo", "Margem", "CMV (%)"]];
            foreach (var unidade in unidades)
            {
                cmv.AddRange((await vendas.CmvAsync(org, new FiltroDePeriodo(de, ate, unidade, null), ct)).Select(p => (IReadOnlyList<string>)[CsvDeRelatorio.Texto(nomes[unidade]), CsvDeRelatorio.Texto(p.ProdutoNome), CsvDeRelatorio.Numero(p.Quantidade), CsvDeRelatorio.Dinheiro(p.ReceitaCentavos), CsvDeRelatorio.Dinheiro(p.CustoCentavos), Dinheiro(RegrasDeRelatorio.MargemCentavos(p.ReceitaCentavos, p.CustoCentavos, p.CustoCompleto)), p.CustoCompleto && RegrasDeRelatorio.CmvEmPontosBase(p.CustoCentavos, p.ReceitaCentavos) is { } bp ? CsvDeRelatorio.Percentual(bp) : string.Empty]));
            }

            csvs.Add((RegrasDoPacoteDoContador.Cmv, RegrasDoPacoteDoContador.Csv(cmv)));
        }

        return new Lidos(nomes, csvs, xmls);
    }

    private static List<IReadOnlyList<string>> LinhasDoDre(DreGerencial dre, IReadOnlyDictionary<Guid, string> nomes)
    {
        var p = dre.Atual.Plano;
        List<IReadOnlyList<string>> linhas =
        [
            ["Linha", "Valor"],
            ["Regime da receita e do CMV", CsvDeRelatorio.Texto(dre.RegimeDaReceita)],
            ["Regime das despesas", CsvDeRelatorio.Texto(dre.RegimeDasDespesas)],
            ["Período", $"{Dia(dre.Atual.De)} a {Dia(dre.Atual.Ate)}"],
            ["Unidades", CsvDeRelatorio.Texto(string.Join(", ", dre.Unidades.Select(u => nomes[u]).Order(StringComparer.CurrentCultureIgnoreCase)))],
            ["Receita bruta", CsvDeRelatorio.Dinheiro(p.ReceitaBrutaCentavos)],
            ["(-) Descontos", CsvDeRelatorio.Dinheiro(p.DescontosCentavos)],
            ["(-) Cortesias", CsvDeRelatorio.Dinheiro(p.CortesiasCentavos)],
            ["(-) Estornos", CsvDeRelatorio.Dinheiro(p.EstornosCentavos)],
            ["(-) Taxas de operadora", CsvDeRelatorio.Dinheiro(p.TaxasDeOperadoraCentavos)],
            ["(-) Outras deduções", CsvDeRelatorio.Dinheiro(p.OutrasDeducoesCentavos)],
            ["Receita líquida", CsvDeRelatorio.Dinheiro(p.ReceitaLiquidaCentavos)],
            ["(-) CMV", Dinheiro(p.CmvCentavos)],
            ["Margem de contribuição", Dinheiro(p.MargemDeContribuicaoCentavos)],
        ];
        linhas.AddRange(p.Grupos.Select(g => (IReadOnlyList<string>)[CsvDeRelatorio.Texto("(-) Despesas: " + g.Grupo), CsvDeRelatorio.Dinheiro(g.TotalCentavos)]));
        linhas.Add(["(-) Total de despesas", CsvDeRelatorio.Dinheiro(p.DespesasCentavos)]);
        linhas.Add(["Resultado", Dinheiro(p.ResultadoCentavos)]);
        return linhas;
    }

    private static byte[] Compactar(IReadOnlyList<(string Nome, byte[] Conteudo)> arquivos, DateTimeOffset quando)
    {
        using var saida = new MemoryStream();
        using (var zip = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (nome, conteudo) in arquivos)
            {
                var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
                entrada.LastWriteTime = quando;
                using var fluxo = entrada.Open();
                fluxo.Write(conteudo);
            }
        }

        return saida.ToArray();
    }

    private static string Dia(DateOnly dia) => dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Empty when the amount is not known (a cost the person may not see or that is incomplete).</summary>
    private static string Dinheiro(long? centavos) => centavos is { } c ? CsvDeRelatorio.Dinheiro(c) : string.Empty;
}
