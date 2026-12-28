using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Settings;

namespace Flow4Tech.Estoque.Application;

[SettingsCatalog]
public static class InventarioSettings
{
    /// <summary>Off (the default): nobody approves a count they took part in. For houses where one person does both.</summary>
    public static readonly SettingDefinition PermitirAutoaprovacao = new(
        "estoque.permitir-autoaprovacao-de-inventario",
        SettingType.Booleano,
        "false",
        SettingLayers.OrganizacaoEUnidade,
        "Permite que quem contou o estoque aprove a própria contagem.");
}

[AuditCatalog]
public static class InventarioAuditActions
{
    public const string Abrir = "estoque:inventario-abrir";

    public const string Registrar = "estoque:inventario-registrar";

    public const string Enviar = "estoque:inventario-enviar";

    public const string Aprovar = "estoque:inventario-aprovar";

    public const string Recusar = "estoque:inventario-recusar";
}

/// <summary>The states of a count, as stored and sent.</summary>
public static class SituacaoDaContagem
{
    public const string Aberta = "aberta";

    public const string Enviada = "enviada";

    public const string Aprovada = "aprovada";

    public const string Recusada = "recusada";
}

public sealed record Contagem(
    Guid Id,
    Guid UnidadeId,
    string Situacao,
    Guid AbertaPor,
    DateTimeOffset AbertaEm,
    Guid? EnviadaPor = null,
    DateTimeOffset? EnviadaEm = null,
    Guid? DecididaPor = null,
    DateTimeOffset? DecididaEm = null,
    string? Motivo = null);

/// <summary>One counted item and the balance of the instant it was saved.</summary>
public sealed record LinhaDaContagem(
    Guid InsumoId,
    decimal Contado,
    decimal SaldoNoMomento,
    decimal ReservadoNoMomento,
    long SequenciaNoMomento,
    Guid ContadoPor,
    DateTimeOffset ContadoEm,
    long? ValorDoAjusteCentavos = null)
{
    public decimal Diferenca => Contado - SaldoNoMomento;
}

/// <summary>Port: the counts of the current organization. Runs inside a unit of work (RLS filters).</summary>
public interface IContagemStore
{
    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<Contagem>> ListarAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);

    /// <summary>With <paramref name="travar"/> the row stays locked until the unit of work ends, so writers of one count take turns.</summary>
    Task<Contagem?> AcharAsync(Guid organizationId, Guid id, bool travar, CancellationToken cancellationToken);

    /// <summary>False when the unit already has a count not yet decided.</summary>
    Task<bool> AbrirAsync(Guid organizationId, Contagem contagem, CancellationToken cancellationToken);

    Task GravarAsync(Guid organizationId, Contagem contagem, CancellationToken cancellationToken);

    /// <summary>The sequence of the last movement of an item in a unit (0 while none).</summary>
    Task<long> UltimaSequenciaAsync(Guid organizationId, Guid unitId, Guid insumoId, CancellationToken cancellationToken);

    Task<IReadOnlyList<LinhaDaContagem>> LinhasAsync(Guid organizationId, Guid contagemId, CancellationToken cancellationToken);

    /// <summary>Inserts the line or replaces the one of the same item.</summary>
    Task GravarLinhaAsync(Guid organizationId, Guid contagemId, LinhaDaContagem linha, CancellationToken cancellationToken);
}

/// <summary>Port: may the caller adjust stock worth this much (<c>estoque:ajustar</c>, limited by value and daily cap)?</summary>
public interface IDecisaoDeAjuste
{
    Task<bool> PodeAjustarAsync(IRequestContext request, long valorCentavos, CancellationToken cancellationToken);
}

public enum ResultadoDaContagem
{
    Ok,

    NaoEncontrado,

    Invalido,

    EmAndamento,

    SituacaoNaoPermite,

    Vazia,

    AutoaprovacaoNegada,

    Negado,
}

public sealed record RespostaDaContagem(ResultadoDaContagem Resultado, Guid? Id = null);

/// <summary>A count in the list. The differences are null for whoever may not approve and while the count is open: the count is blind.</summary>
public sealed record ResumoDaContagem(Contagem Contagem, int Itens, int? Divergencias, long? ValorCentavos);

/// <summary>An item of a count. Everything after <paramref name="Contado"/> is null for whoever may not approve and while the count is open.</summary>
public sealed record ItemDaContagem(
    Insumo Insumo,
    decimal? Contado,
    decimal? Saldo = null,
    decimal? Diferenca = null,
    decimal? Reservado = null,
    long? ValorCentavos = null,
    bool MovimentadoDepois = false);

public sealed record ContagemCompleta(Contagem Contagem, IReadOnlyList<ItemDaContagem> Itens);

/// <summary>The approval is refused after it began to write: it aborts the unit of work.</summary>
public sealed class AjusteNegadoException : Exception
{
    public AjusteNegadoException()
    {
    }

    public AjusteNegadoException(string message)
        : base(message)
    {
    }

    public AjusteNegadoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The blind count (stories 38 and 39). Who may call is the route's job; each change and its audit record are ONE unit of work. The adjustment is written only on approval, through the stock book.
/// </summary>
public sealed class GestaoDeContagens(
    IUnitOfWork unitOfWork,
    IContagemStore store,
    IInsumoStore insumos,
    LivroDeEstoque livro,
    IAuditLog audit,
    IPermissaoDoEstoque permissoes,
    IDecisaoDeAjuste decisao,
    ISettings settings,
    IClock clock)
{
    public const int NaLista = 30;

    /// <summary>The approval's reason; the movement's reason is this one after "Inventário aprovado: ".</summary>
    public const int MaximoDoMotivo = 170;

    public Task<IReadOnlyList<ResumoDaContagem>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<ResumoDaContagem>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var (aprova, veCusto) = await OQueVeAsync(request, ct);
                var saldos = await insumos.SaldosAsync(org, request.Organization.UnitId, ct);
                var resumos = new List<ResumoDaContagem>();
                foreach (var contagem in await store.ListarAsync(org, request.Organization.UnitId, NaLista, ct))
                {
                    var linhas = await store.LinhasAsync(org, contagem.Id, ct);
                    var abre = aprova && contagem.Situacao != SituacaoDaContagem.Aberta;
                    resumos.Add(new ResumoDaContagem(
                        contagem,
                        linhas.Count,
                        abre ? linhas.Count(l => l.Diferenca != 0) : null,
                        abre && veCusto && contagem.Situacao != SituacaoDaContagem.Recusada ? linhas.Sum(l => Valor(contagem, l, saldos)) : null));
                }

                return resumos;
            },
            cancellationToken);
    }

    /// <summary>An open count lists every item that can be counted; afterwards only the counted ones.</summary>
    public Task<ContagemCompleta?> VerAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<ContagemCompleta?>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await DaUnidadeAsync(request, id, false, ct) is not { } contagem)
                {
                    return null;
                }

                var linhas = (await store.LinhasAsync(org, id, ct)).ToDictionary(l => l.InsumoId);
                var aberta = contagem.Situacao == SituacaoDaContagem.Aberta;
                var (aprova, veCusto) = await OQueVeAsync(request, ct);
                var saldos = await insumos.SaldosAsync(org, request.Organization.UnitId, ct);
                var sequencias = new Dictionary<Guid, long>();
                if (aprova && contagem.Situacao == SituacaoDaContagem.Enviada)
                {
                    foreach (var linha in linhas.Values)
                    {
                        sequencias[linha.InsumoId] = await store.UltimaSequenciaAsync(org, contagem.UnidadeId, linha.InsumoId, ct);
                    }
                }

                var itens = (await insumos.ListarAsync(org, ct))
                    .Where(i => linhas.ContainsKey(i.Id) || (aberta && i.Ativo && i.ControlaEstoque))
                    .Select(i =>
                    {
                        if (!linhas.TryGetValue(i.Id, out var linha))
                        {
                            return new ItemDaContagem(i, null);
                        }

                        return aprova && !aberta
                            ? new ItemDaContagem(
                                i,
                                linha.Contado,
                                linha.SaldoNoMomento,
                                linha.Diferenca,
                                linha.ReservadoNoMomento,
                                veCusto && contagem.Situacao != SituacaoDaContagem.Recusada ? Valor(contagem, linha, saldos) : null,
                                sequencias.TryGetValue(i.Id, out var atual) && atual != linha.SequenciaNoMomento)
                            : new ItemDaContagem(i, linha.Contado);
                    });
                return new ContagemCompleta(contagem, [.. itens]);
            },
            cancellationToken);
    }

    public Task<RespostaDaContagem> AbrirAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var contagem = new Contagem(EntityId.New().Value, request.Organization.UnitId, SituacaoDaContagem.Aberta, request.UserId, clock.UtcNow);
                if (!await store.AbrirAsync(request.Organization.OrganizationId, contagem, ct))
                {
                    return new RespostaDaContagem(ResultadoDaContagem.EmAndamento);
                }

                await RegistrarAsync(request, InventarioAuditActions.Abrir, contagem.Id, [], ct);
                return new RespostaDaContagem(ResultadoDaContagem.Ok, contagem.Id);
            },
            cancellationToken);
    }

    /// <summary>
    /// Saves what was counted of one item (zero included), with the balance of this instant. Counting again replaces it. With <paramref name="aberta"/>, <paramref name="quantidade"/> is the closed
    /// bottles of the package <paramref name="medida"/>.
    /// </summary>
    public Task<RespostaDaContagem> ContarAsync(IRequestContext request, Guid id, Guid insumoId, decimal quantidade, string? medida, GarrafaAberta? aberta = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await DaUnidadeAsync(request, id, true, ct) is not { } contagem || await insumos.AcharAsync(org, insumoId, ct) is not { } insumo)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.NaoEncontrado);
                }

                if (contagem.Situacao != SituacaoDaContagem.Aberta)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.SituacaoNaoPermite);
                }

                var naBase = aberta is not null ? CatalogoDeInsumos.Mapa(insumo).NaBase(quantidade, medida, aberta)
                    : quantidade == 0 ? 0
                    : CatalogoDeInsumos.Mapa(insumo).NaBase(quantidade, medida);
                if (naBase is not { } contado || !insumo.Ativo || !insumo.ControlaEstoque)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.Invalido);
                }

                var chave = new ChaveDoSaldo(contagem.UnidadeId, insumoId);
                var saldo = (await livro.TravarAsync(request, [chave], ct))[chave];
                await store.GravarLinhaAsync(org, id, new LinhaDaContagem(insumoId, contado, saldo.Quantidade, saldo.Reservado, saldo.UltimaSequencia, request.UserId, clock.UtcNow), ct);
                var depois = new JsonObject { ["insumoId"] = insumoId.ToString("D"), ["contado"] = contado };
                if (aberta is not null)
                {
                    depois["fechadas"] = quantidade;
                    depois["abertaEmQuartos"] = aberta.Quartos;
                    depois["abertaEmMl"] = aberta.Ml;
                }

                await RegistrarAsync(request, InventarioAuditActions.Registrar, id, depois, ct);
                return new RespostaDaContagem(ResultadoDaContagem.Ok, id);
            },
            cancellationToken);
    }

    public Task<RespostaDaContagem> EnviarAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await DaUnidadeAsync(request, id, true, ct) is not { } contagem)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.NaoEncontrado);
                }

                if (contagem.Situacao != SituacaoDaContagem.Aberta)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.SituacaoNaoPermite);
                }

                var linhas = await store.LinhasAsync(org, id, ct);
                if (linhas.Count == 0)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.Vazia);
                }

                await store.GravarAsync(org, contagem with { Situacao = SituacaoDaContagem.Enviada, EnviadaPor = request.UserId, EnviadaEm = clock.UtcNow }, ct);
                await RegistrarAsync(request, InventarioAuditActions.Enviar, id, new JsonObject { ["itens"] = linhas.Count }, ct);
                return new RespostaDaContagem(ResultadoDaContagem.Ok, id);
            },
            cancellationToken);
    }

    /// <summary>Turns every difference into a stock movement, all or none. The value limit measures the SERVER's number: what the movements actually moved, in either direction.</summary>
    public async Task<RespostaDaContagem> AprovarAsync(IRequestContext request, Guid id, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Motivo(motivo) is not { } texto)
        {
            return new RespostaDaContagem(ResultadoDaContagem.Invalido);
        }

        var negativa = ResultadoDaContagem.Negado;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    var org = request.Organization;
                    if (await DaUnidadeAsync(request, id, true, ct) is not { } contagem)
                    {
                        return new RespostaDaContagem(ResultadoDaContagem.NaoEncontrado);
                    }

                    if (contagem.Situacao != SituacaoDaContagem.Enviada)
                    {
                        return new RespostaDaContagem(ResultadoDaContagem.SituacaoNaoPermite);
                    }

                    var linhas = await store.LinhasAsync(org.OrganizationId, id, ct);
                    var contou = contagem.AbertaPor == request.UserId || contagem.EnviadaPor == request.UserId || linhas.Any(l => l.ContadoPor == request.UserId);
                    if (contou && !(await settings.ResolveAsync(InventarioSettings.PermitirAutoaprovacao, org.OrganizationId, org.UnitId, clock.UtcNow, ct)).AsBoolean())
                    {
                        negativa = ResultadoDaContagem.AutoaprovacaoNegada;
                        throw new AjusteNegadoException();
                    }

                    var comDiferenca = linhas.Where(l => l.Diferenca != 0).ToList();
                    await livro.TravarAsync(request, comDiferenca.Select(l => new ChaveDoSaldo(contagem.UnidadeId, l.InsumoId)), ct);
                    var razao = $"Inventário aprovado: {texto}";
                    var origem = new OrigemDoMovimento("contagem", id);
                    var lancamentos = comDiferenca.Select(l =>
                    {
                        var chave = $"inventario:{id:N}:{l.InsumoId:N}";
                        return l.Diferenca > 0
                            ? (Lancamento)new LancamentoDeEntrada(contagem.UnidadeId, l.InsumoId, chave, razao, TiposDeMovimento.AjusteDeInventario, l.Diferenca) { Origem = origem }
                            : new LancamentoDeSaida(contagem.UnidadeId, l.InsumoId, chave, razao, TiposDeMovimento.AjusteDeInventario, -l.Diferenca) { Origem = origem };
                    }).ToList();
                    var movimentos = await livro.LancarAsync(request, lancamentos, ct);
                    var total = movimentos.Sum(m => Math.Abs(m.Movimento.ValorCentavos));

                    // Asked after the movements, so the value is the real one; a refusal throws and takes them back.
                    if (comDiferenca.Count > 0 && !await decisao.PodeAjustarAsync(request, total, ct))
                    {
                        throw new AjusteNegadoException();
                    }

                    foreach (var (linha, feito) in comDiferenca.Zip(movimentos))
                    {
                        await store.GravarLinhaAsync(org.OrganizationId, id, linha with { ValorDoAjusteCentavos = Math.Abs(feito.Movimento.ValorCentavos) }, ct);
                    }

                    await store.GravarAsync(org.OrganizationId, contagem with { Situacao = SituacaoDaContagem.Aprovada, DecididaPor = request.UserId, DecididaEm = clock.UtcNow, Motivo = texto }, ct);
                    await RegistrarAsync(request, InventarioAuditActions.Aprovar, id, new JsonObject { ["motivo"] = texto, ["ajustes"] = comDiferenca.Count, ["valorCentavos"] = total }, ct);
                    return new RespostaDaContagem(ResultadoDaContagem.Ok, id);
                },
                cancellationToken);
        }
        catch (AjusteNegadoException)
        {
            await audit.RecordDetachedAsync(
                request,
                new AuditEntry { Action = PlatformAuditActions.AcessoNegar, Result = AuditResult.Negado, ObjectType = "contagem-de-estoque", ObjectId = id.ToString("D"), After = new JsonObject { ["permissao"] = EstoquePermissions.AprovarInventario } },
                cancellationToken);
            return new RespostaDaContagem(negativa);
        }
    }

    /// <summary>Closes the count without touching the stock (also the way to give up an open one).</summary>
    public Task<RespostaDaContagem> RecusarAsync(IRequestContext request, Guid id, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Motivo(motivo) is not { } texto)
        {
            return Task.FromResult(new RespostaDaContagem(ResultadoDaContagem.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await DaUnidadeAsync(request, id, true, ct) is not { } contagem)
                {
                    return new RespostaDaContagem(ResultadoDaContagem.NaoEncontrado);
                }

                if (contagem.Situacao is not (SituacaoDaContagem.Aberta or SituacaoDaContagem.Enviada))
                {
                    return new RespostaDaContagem(ResultadoDaContagem.SituacaoNaoPermite);
                }

                await store.GravarAsync(request.Organization.OrganizationId, contagem with { Situacao = SituacaoDaContagem.Recusada, DecididaPor = request.UserId, DecididaEm = clock.UtcNow, Motivo = texto }, ct);
                await RegistrarAsync(request, InventarioAuditActions.Recusar, id, new JsonObject { ["motivo"] = texto }, ct);
                return new RespostaDaContagem(ResultadoDaContagem.Ok, id);
            },
            cancellationToken);
    }

    private static string? Motivo(string? motivo) =>
        motivo?.Trim() is { Length: >= LivroDeEstoque.MinimoDoMotivo and <= MaximoDoMotivo } texto ? texto : null;

    /// <summary>What the difference of a line is worth: what the approval moved, or what it would move on today's balance.</summary>
    private static long Valor(Contagem contagem, LinhaDaContagem linha, IReadOnlyDictionary<Guid, Saldo> saldos)
    {
        if (contagem.Situacao != SituacaoDaContagem.Enviada)
        {
            return linha.ValorDoAjusteCentavos ?? 0;
        }

        var atual = saldos.TryGetValue(linha.InsumoId, out var s) ? new Posicao(s.Quantidade, s.ValorCentavos) : new Posicao(0, 0);
        var depois = linha.Diferenca >= 0 ? RegrasDeSaldo.Entrar(atual, linha.Diferenca, null) : RegrasDeSaldo.Sair(atual, -linha.Diferenca);
        return Math.Abs(depois.ValorCentavos - atual.ValorCentavos);
    }

    private async Task<(bool Aprova, bool VeCusto)> OQueVeAsync(IRequestContext request, CancellationToken ct) =>
        (await permissoes.PodeAsync(request, EstoquePermissions.AprovarInventario, ct), await permissoes.PodeAsync(request, EstoquePermissions.VerCusto, ct));

    /// <summary>The count, only if it is of the session's unit.</summary>
    private async Task<Contagem?> DaUnidadeAsync(IRequestContext request, Guid id, bool travar, CancellationToken ct) =>
        await store.AcharAsync(request.Organization.OrganizationId, id, travar, ct) is { } contagem && contagem.UnidadeId == request.Organization.UnitId ? contagem : null;

    private Task RegistrarAsync(IRequestContext request, string acao, Guid id, JsonObject depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "contagem-de-estoque", ObjectId = id.ToString("D"), After = depois }, ct);
}
