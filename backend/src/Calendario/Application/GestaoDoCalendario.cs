using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Calendario.Domain;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Compras.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Calendario.Application;

[PermissionCatalog]
public static class CalendarioPermissions
{
    /// <summary>See events and tasks.</summary>
    public const string Ver = "calendario:ver";

    /// <summary>Create, edit and delete events and tasks (any of them, including marking any task done).</summary>
    public const string Gerenciar = "calendario:gerenciar";

    /// <summary>Mark done the tasks the caller is responsible for (whoever also manages may mark any).</summary>
    public const string ConcluirTarefa = "calendario:concluir-tarefa";

    /// <summary>See the personal items of other people.</summary>
    public const string VerDeOutros = "calendario:ver-de-outros";

    /// <summary>Make an item visible to the unit or the organization.</summary>
    public const string Compartilhar = "calendario:compartilhar";

    /// <summary>Generate, revoke and use the read-only iCal address of the caller (the public feed re-reads it on every access).</summary>
    public const string ExportarIcal = "calendario:exportar-ical";

    /// <summary>See the receivables layer (due dates of what is owed to the house).</summary>
    public const string VerRecebiveis = "calendario:ver-recebiveis";

    /// <summary>See the promotions layer (the days the menu promotions are in force).</summary>
    public const string VerPromocoes = "calendario:ver-promocoes";

    /// <summary>See the cash register layer (shift openings and closings).</summary>
    public const string VerCaixa = "calendario:ver-caixa";

    /// <summary>See the subscription layer (the due date of the organization's subscription).</summary>
    public const string VerAssinatura = "calendario:ver-assinatura";

    /// <summary>Turn the system layers of the calendar on or off for the whole organization.</summary>
    public const string ConfigurarCamadas = "calendario:configurar-camadas";

    /// <summary>Choose which kinds of notice show on the calendar as markers.</summary>
    public const string ConfigurarNotificacoes = "calendario:configurar-notificacoes";
}

[AuditCatalog]
public static class CalendarioAuditActions
{
    public const string Criar = "calendario:criar";

    public const string Alterar = "calendario:alterar";

    public const string Excluir = "calendario:excluir";

    public const string ConcluirTarefa = "calendario:concluir-tarefa";

    /// <summary>A reminder was handed to a person (once per occurrence and person).</summary>
    public const string ReceberLembrete = "calendario:receber-lembrete";

    /// <summary>A responsible person answered an invitation.</summary>
    public const string ConfirmarPresenca = "calendario:confirmar-presenca";

    public const string GerarAssinaturaIcal = "calendario:gerar-assinatura-ical";

    public const string RevogarAssinaturaIcal = "calendario:revogar-assinatura-ical";

    public const string ConfigurarCamada = "calendario:configurar-camada";

    public const string ConfigurarAviso = "calendario:configurar-aviso";
}

/// <summary>Port: asks the one authorization engine for the caller (adapted in Api). Decides WHAT the handler may do, not whether the route runs.</summary>
public interface IPermissaoDoCalendario
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>An item with the exceptions already materialized for its series.</summary>
public sealed record ItemComExcecoes(ItemDoCalendario Item, IReadOnlyList<ExcecaoDoCalendario> Excecoes);

/// <summary>Port: the calendar of the current organization. Runs inside a unit of work; never filters on the organization (RLS does).</summary>
public interface ICalendarioStore
{
    /// <summary>The live items that may have an occurrence in the window (units: the unit or the whole organization), with their exceptions.</summary>
    Task<IReadOnlyList<ItemComExcecoes>> ListarAsync(Guid organizationId, DateOnly de, DateOnly ate, Guid? unidadeId, Guid? responsavelId, CancellationToken cancellationToken);

    /// <summary>A live item with its exceptions.</summary>
    Task<ItemComExcecoes?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, ItemDoCalendario item, Guid autor, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Rewrites the item and its responsible people when the stored version is <paramref name="versaoEsperada"/>; false otherwise.</summary>
    Task<bool> AtualizarAsync(Guid organizationId, ItemDoCalendario item, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    Task ExcluirAsync(Guid organizationId, Guid id, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Creates or replaces the exception of one occurrence; an exception that says nothing (not skipped, not edited, not done) is removed.</summary>
    Task GravarExcecaoAsync(Guid organizationId, Guid itemId, ExcecaoDoCalendario excecao, CancellationToken cancellationToken);

    /// <summary>Drops the exceptions the given original dates left behind.</summary>
    Task RemoverExcecoesAsync(Guid organizationId, Guid itemId, IReadOnlyCollection<DateOnly> datas, CancellationToken cancellationToken);

    /// <summary>Records that the reminder of one occurrence was handed to a person. True only for the call that recorded it: the same occurrence is never handed twice, even by two devices at once.</summary>
    Task<bool> EntregarLembreteAsync(Guid organizationId, Guid itemId, DateOnly dataOriginal, Guid usuarioId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Writes the answer of one responsible person; false when they are not responsible for the item.</summary>
    Task<bool> ConfirmarAsync(Guid organizationId, Guid itemId, Guid usuarioId, string estado, CancellationToken cancellationToken);

    /// <summary>How many of the accounts exist in the organization.</summary>
    Task<int> ContasExistentesAsync(Guid organizationId, IReadOnlyCollection<Guid> contaIds, CancellationToken cancellationToken);

    /// <summary>The switches of the organization (grupo <see cref="GruposDeChave.Camada"/> or <see cref="GruposDeChave.Aviso"/>); what has no row keeps its default.</summary>
    Task<IReadOnlyList<ChaveDoCalendario>> LerChavesAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>The previous value (null = no row) of the switch, now replaced.</summary>
    Task<bool?> GravarChaveAsync(Guid organizationId, string grupo, string chave, bool mostrar, Guid por, DateTimeOffset now, CancellationToken cancellationToken);
}

public static class GruposDeChave
{
    public const string Camada = "camada";

    public const string Aviso = "aviso";
}

public sealed record ChaveDoCalendario(string Grupo, string Chave, bool Mostrar);

/// <summary>The switches as the screen reads them: every layer and every kind of notice with its current value.</summary>
public sealed record ConfiguracaoDoCalendario(IReadOnlyList<ChaveDoCalendario> Camadas, IReadOnlyList<AvisoConfiguravel> Avisos);

public sealed record AvisoConfiguravel(string Chave, string Area, bool Mostrar);

public enum ResultadoDoCalendario
{
    Ok,

    NaoEncontrado,

    /// <summary>Data that does not make an event, a task, a series or an occurrence.</summary>
    Invalido,

    VersaoDesatualizada,

    /// <summary>The caller may not do this to this item (marking a task they are not responsible for).</summary>
    Negado,
}

/// <summary>How far an edit or a delete reaches in a series.</summary>
public enum EscopoDaSerie
{
    /// <summary>Every occurrence (and the only choice for an item that does not repeat).</summary>
    Todas,

    /// <summary>Only the occurrence of <c>DataOcorrencia</c>.</summary>
    Esta,

    /// <summary>The occurrence of <c>DataOcorrencia</c> and every later one.</summary>
    EstaESeguintes,
}

public sealed record DadosDoItem(
    string? Tipo,
    string? Titulo,
    string? Descricao,
    DateOnly? Data,
    bool DiaInteiro,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    string? Cor,
    bool? DaOrganizacao,
    Recorrencia? Recorrencia,
    IReadOnlyList<Guid>? Responsaveis,
    int? LembreteMinutos = null,
    string? Visibilidade = null,
    bool? PedeConfirmacao = null);

/// <summary>The layers of the system the calendar shows next to the house's own events (read only).</summary>
public static class CamadasDoCalendario
{
    /// <summary>Due dates of the bills payable (needs <c>conta-pagar:ver</c>).</summary>
    public const string Pagamentos = "pagamentos";

    /// <summary>Scheduled purchase deliveries (needs <c>fornecedor:ver</c>).</summary>
    public const string Entregas = "entregas";

    /// <summary>Receivables due dates (needs <c>calendario:ver-recebiveis</c>).</summary>
    public const string Recebiveis = "recebiveis";

    /// <summary>Days of the menu promotions (needs <c>calendario:ver-promocoes</c>).</summary>
    public const string Promocoes = "promocoes";

    /// <summary>Shift openings and closings of the unit (needs <c>calendario:ver-caixa</c>).</summary>
    public const string Caixa = "caixa";

    /// <summary>The subscription due date (needs <c>calendario:ver-assinatura</c>).</summary>
    public const string Assinatura = "assinatura";

    /// <summary>The caller's own dated notices of the kinds marked to show here (needs only <c>calendario:ver</c>).</summary>
    public const string Avisos = "avisos";

    public static readonly IReadOnlyList<string> Todas = [Pagamentos, Entregas, Recebiveis, Promocoes, Caixa, Assinatura, Avisos];

    /// <summary>The permission that opens each layer.</summary>
    public static string Permissao(string camada) => camada switch
    {
        Pagamentos => FinanceiroPermissions.VerContas,
        Entregas => ComprasPermissions.VerFornecedores,
        Recebiveis => CalendarioPermissions.VerRecebiveis,
        Promocoes => CalendarioPermissions.VerPromocoes,
        Caixa => CalendarioPermissions.VerCaixa,
        Assinatura => CalendarioPermissions.VerAssinatura,
        _ => CalendarioPermissions.Ver,
    };
}

/// <summary>
/// One thing the system puts on the calendar. It is never an item of the calendar: it cannot be edited, moved or deleted here, only at its origin (<paramref name="Origem"/> + <paramref name="OrigemId"/>).
/// Money only on the payments layer. <paramref name="Situacao"/> is the origin's own word (aberta, atrasada, paga; aguardando, parcial).
/// </summary>
public sealed record ItemDoSistema(string Camada, string Origem, Guid OrigemId, string Titulo, DateOnly Data, TimeOnly? HoraInicio, string Situacao, long? ValorCentavos, long? PagoCentavos);

public sealed record ConsultaDoSistema(IReadOnlyList<ItemDoSistema> Itens);

/// <summary>A reminder handed to the caller, once.</summary>
public sealed record LembreteDoCalendario(Guid ItemId, string Tipo, string Titulo, DateOnly Data, DateOnly DataOriginal, bool DiaInteiro, TimeOnly? HoraInicio, int Minutos);

public sealed record RespostaDoItem(ResultadoDoCalendario Resultado, ItemDoCalendario? Item = null);

public sealed record ConsultaDoCalendario(IReadOnlyList<OcorrenciaDoCalendario> Ocorrencias);

/// <summary>
/// Events and tasks with recurrence. Occurrences are computed on read inside the requested window; an exception row exists only for an occurrence that was skipped, edited or completed. Who may
/// call is the route's job (and, for marking a task, the handler's); each change and its audit record are ONE unit of work.
/// </summary>
public sealed class GestaoDoCalendario(IUnitOfWork unitOfWork, ICalendarioStore store, IAuditLog audit, IClock clock, IPermissaoDoCalendario permissoes, AgendaDaUnidade agenda, GestaoDeContasAPagar contas, GestaoDeCompras compras, GestaoDeContasAReceber receber, GestaoDoCardapio cardapio, GestaoDoCaixa caixa, CentralDeAvisos central, IFinanceiroDoEventoStore financeiro)
{
    /// <summary>The occurrences in [<paramref name="de"/>, <paramref name="ate"/>] (at most <see cref="RegrasDoCalendario.JanelaMaximaEmDias"/> days); null when the window is not valid.</summary>
    public async Task<ConsultaDoCalendario?> ConsultarAsync(IRequestContext request, DateOnly de, DateOnly ate, bool soUnidadeAtiva, Guid? responsavelId, string? tipo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ate < de || ate.DayNumber - de.DayNumber >= RegrasDoCalendario.JanelaMaximaEmDias || (tipo is not null && RegrasDoCalendario.Tipo(tipo) is null))
        {
            return null;
        }

        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var local = await agenda.HoraLocalAsync(org, unidade, clock.UtcNow, cancellationToken);
        var hoje = DateOnly.FromDateTime(local);
        var agora = TimeOnly.FromDateTime(local);
        var filtro = RegrasDoCalendario.Tipo(tipo);
        var itens = await unitOfWork.ExecuteAsync(request, async ct => await SoVisiveisAsync(request, await store.ListarAsync(org, de, ate, soUnidadeAtiva ? unidade : null, responsavelId, ct), ct), cancellationToken);
        return new ConsultaDoCalendario([
            .. itens
                .Where(i => filtro is null || i.Item.Tipo == filtro)
                .SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, de, ate, hoje, agora))
                .OrderBy(o => o.Data)
                .ThenBy(o => o.HoraInicio ?? TimeOnly.MinValue)
                .ThenBy(o => o.Titulo, StringComparer.Ordinal),
        ]);
    }

    /// <summary>
    /// The system layers inside the window, each only when the caller holds the permission of ITS origin (a layer without it, or turned off by the organization, is simply absent). <paramref name="camadas"/>:
    /// null = all, or a list of <see cref="CamadasDoCalendario.Todas"/>; null result when the window or a layer name is not valid. Follows the active unit. <paramref name="assinatura"/> is the subscription
    /// the session already read (the subscription layer is empty without it).
    /// </summary>
    public async Task<ConsultaDoSistema?> ConsultarSistemaAsync(IRequestContext request, DateOnly de, DateOnly ate, IReadOnlyCollection<string>? camadas, AssinaturaDaOrganizacao? assinatura = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ate < de || ate.DayNumber - de.DayNumber >= RegrasDoCalendario.JanelaMaximaEmDias || (camadas is not null && camadas.Any(c => !CamadasDoCalendario.Todas.Contains(c))))
        {
            return null;
        }

        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var chaves = await unitOfWork.ExecuteAsync(request, ct => store.LerChavesAsync(org, ct), cancellationToken);
        var desligadas = chaves.Where(c => c is { Grupo: GruposDeChave.Camada, Mostrar: false }).Select(c => c.Chave).ToHashSet(StringComparer.Ordinal);
        var pedidas = (camadas is { Count: > 0 } ? camadas : CamadasDoCalendario.Todas).Where(c => !desligadas.Contains(c)).ToList();
        var itens = new List<ItemDoSistema>();
        async Task<bool> PodeCamadaAsync(string camada) => pedidas.Contains(camada) && await PodeAsync(request, CamadasDoCalendario.Permissao(camada), cancellationToken);

        if (await PodeCamadaAsync(CamadasDoCalendario.Pagamentos))
        {
            var lista = await contas.ListarAsync(request, new FiltroDeContas(De: de, Ate: ate, Limite: FiltroDeContas.LimiteMaximo, SemCanceladas: true), cancellationToken);
            itens.AddRange(lista.Contas
                .Select(c => new ItemDoSistema(
                    CamadasDoCalendario.Pagamentos,
                    "conta-pagar",
                    c.Conta.Id,
                    c.Conta.Parcelas > 1 ? $"{c.Conta.Descricao} ({c.Conta.Parcela}/{c.Conta.Parcelas})" : c.Conta.Descricao,
                    c.Conta.VenceEm,
                    null,
                    c.Situacao,
                    c.Conta.ValorCentavos,
                    c.Conta.PagoCentavos)));
        }

        if (await PodeCamadaAsync(CamadasDoCalendario.Entregas))
        {
            // The window is in the unit's wall clock; the expected instant is absolute, so ask a day wider on each side and cut by the local date.
            var inicio = new DateTimeOffset(de.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var fim = new DateTimeOffset(ate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var fuso = await agenda.FusoAsync(org, unidade, clock.UtcNow, cancellationToken);
            foreach (var entrega in await compras.EntregasAgendadasAsync(request, inicio, fim, cancellationToken))
            {
                var local = TimeZoneInfo.ConvertTime(entrega.PrevistoPara, fuso).DateTime;
                var dia = DateOnly.FromDateTime(local);
                if (dia >= de && dia <= ate)
                {
                    itens.Add(new ItemDoSistema(CamadasDoCalendario.Entregas, "compra", entrega.CompraId, $"Entrega: {entrega.Fornecedor} (compra {entrega.Numero})", dia, TimeOnly.FromDateTime(local), entrega.Situacao, null, null));
                }
            }
        }

        // The layers below carry no money: the layer permission is the only gate, so it never opens the amounts of the origin module.
        if (await PodeCamadaAsync(CamadasDoCalendario.Recebiveis))
        {
            itens.AddRange((await receber.DoCalendarioAsync(request, de, ate, cancellationToken))
                .Select(i => new ItemDoSistema(CamadasDoCalendario.Recebiveis, "conta-receber", i.Id, i.Descricao, i.VenceEm, null, i.Situacao, null, null)));
        }

        if (await PodeCamadaAsync(CamadasDoCalendario.Promocoes))
        {
            var fuso = await agenda.FusoAsync(org, unidade, clock.UtcNow, cancellationToken);
            var agora = clock.UtcNow;
            foreach (var produto in await cardapio.ListarProdutosAsync(request, false, cancellationToken))
            {
                if (produto.Promocao is not { } promocao)
                {
                    continue;
                }

                var primeiro = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(promocao.Inicio, fuso).DateTime);
                var ultimo = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(promocao.Fim, fuso).DateTime);
                var situacao = agora < promocao.Inicio ? "agendada" : agora <= promocao.Fim ? "vigente" : "encerrada";
                for (var dia = primeiro > de ? primeiro : de; dia <= ate && dia <= ultimo; dia = dia.AddDays(1))
                {
                    itens.Add(new ItemDoSistema(CamadasDoCalendario.Promocoes, "produto", produto.Id, $"Promoção: {produto.Nome}", dia, null, situacao, null, null));
                }
            }
        }

        if (await PodeCamadaAsync(CamadasDoCalendario.Caixa))
        {
            var fuso = await agenda.FusoAsync(org, unidade, clock.UtcNow, cancellationToken);
            var inicio = new DateTimeOffset(de.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var fim = new DateTimeOffset(ate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            foreach (var turno in await caixa.HistoricoAsync(request, null, inicio, fim, null, cancellationToken))
            {
                AdicionarTurno(itens, turno.Id, "Abertura do caixa", "aberto", turno.AbertoEm, fuso, de, ate);
                if (turno.FechadoEm is { } fechado)
                {
                    AdicionarTurno(itens, turno.Id, "Fechamento do caixa", "fechado", fechado, fuso, de, ate);
                }
            }
        }

        if (await PodeCamadaAsync(CamadasDoCalendario.Assinatura) && assinatura is not null)
        {
            var fuso = await agenda.FusoAsync(org, unidade, clock.UtcNow, cancellationToken);
            var agora = clock.UtcNow;
            var (instante, titulo) = assinatura.Estado == EstadosDaAssinatura.EmTeste ? (assinatura.TesteFim, "Fim do período de teste") : (assinatura.PeriodoPagoAte, "Vencimento da assinatura");
            if (instante is { } quando)
            {
                var local = TimeZoneInfo.ConvertTime(quando, fuso).DateTime;
                var dia = DateOnly.FromDateTime(local);
                if (dia >= de && dia <= ate)
                {
                    itens.Add(new ItemDoSistema(CamadasDoCalendario.Assinatura, "assinatura", org, titulo, dia, TimeOnly.FromDateTime(local), quando <= agora ? "vencida" : "em-dia", null, null));
                }
            }
        }

        if (pedidas.Contains(CamadasDoCalendario.Avisos))
        {
            var tipos = chaves.Where(c => c is { Grupo: GruposDeChave.Aviso, Mostrar: true }).Select(c => c.Chave).ToList();
            foreach (var aviso in await central.MarcadoresAsync(request, de, ate, tipos, cancellationToken))
            {
                itens.Add(new ItemDoSistema(CamadasDoCalendario.Avisos, "aviso", aviso.Id, aviso.Titulo, aviso.Data!.Value, null, aviso.LidaEm is null ? "nao-lido" : "lido", null, null));
            }
        }

        return new ConsultaDoSistema([.. itens.OrderBy(i => i.Data).ThenBy(i => i.HoraInicio ?? TimeOnly.MinValue).ThenBy(i => i.Titulo, StringComparer.Ordinal)]);
    }

    private static void AdicionarTurno(List<ItemDoSistema> itens, Guid turnoId, string titulo, string situacao, DateTimeOffset instante, TimeZoneInfo fuso, DateOnly de, DateOnly ate)
    {
        var local = TimeZoneInfo.ConvertTime(instante, fuso).DateTime;
        var dia = DateOnly.FromDateTime(local);
        if (dia >= de && dia <= ate)
        {
            itens.Add(new ItemDoSistema(CamadasDoCalendario.Caixa, "turno", turnoId, titulo, dia, TimeOnly.FromDateTime(local), situacao, null, null));
        }
    }

    /// <summary>The switches of the organization with their current value: every layer (on by default) and every kind of notice (off until marked).</summary>
    public Task<ConfiguracaoDoCalendario> ConfiguracaoAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, async ct => Montar(await store.LerChavesAsync(request.Organization.OrganizationId, ct)), cancellationToken);
    }

    private static ConfiguracaoDoCalendario Montar(IReadOnlyList<ChaveDoCalendario> chaves) =>
        new(
            [.. CamadasDoCalendario.Todas.Select(c => new ChaveDoCalendario(GruposDeChave.Camada, c, !chaves.Any(k => k is { Grupo: GruposDeChave.Camada, Mostrar: false } && k.Chave == c)))],
            [.. TiposDoAviso.Catalogo.Select(t => new AvisoConfiguravel(t.Chave, t.Area, chaves.Any(k => k is { Grupo: GruposDeChave.Aviso, Mostrar: true } && k.Chave == t.Chave)))]);

    /// <summary>Turns a layer on or off for the organization; null when the layer is not one of <see cref="CamadasDoCalendario.Todas"/>.</summary>
    public Task<ConfiguracaoDoCalendario?> DefinirCamadaAsync(IRequestContext request, string? camada, bool mostrar, CancellationToken cancellationToken = default) =>
        DefinirChaveAsync(request, GruposDeChave.Camada, camada is not null && CamadasDoCalendario.Todas.Contains(camada) ? camada : null, mostrar, CalendarioAuditActions.ConfigurarCamada, cancellationToken);

    /// <summary>Marks (or unmarks) a kind of notice to show on the calendar; null when the kind does not exist.</summary>
    public Task<ConfiguracaoDoCalendario?> DefinirAvisoAsync(IRequestContext request, string? tipo, bool mostrar, CancellationToken cancellationToken = default) =>
        DefinirChaveAsync(request, GruposDeChave.Aviso, TiposDoAviso.Existe(tipo) ? tipo : null, mostrar, CalendarioAuditActions.ConfigurarAviso, cancellationToken);

    private Task<ConfiguracaoDoCalendario?> DefinirChaveAsync(IRequestContext request, string grupo, string? chave, bool mostrar, string acao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (chave is null)
        {
            return Task.FromResult<ConfiguracaoDoCalendario?>(null);
        }

        var padrao = grupo == GruposDeChave.Camada;
        return unitOfWork.ExecuteAsync<ConfiguracaoDoCalendario?>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var antes = await store.GravarChaveAsync(org, grupo, chave, mostrar, request.UserId, clock.UtcNow, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "calendario_chave", ObjectId = chave, Before = new JsonObject { ["mostrar"] = antes ?? padrao }, After = new JsonObject { ["mostrar"] = mostrar } }, ct);
                return Montar(await store.LerChavesAsync(org, ct));
            },
            cancellationToken);
    }

    /// <summary>
    /// Hands the caller the reminders that are due now (an item they are responsible for, in the active unit or the whole organization) and records each one in the same unit of work as its audit
    /// record, so a reminder arrives once per occurrence and person, however many devices ask.
    /// </summary>
    public async Task<IReadOnlyList<LembreteDoCalendario>> ReceberLembretesAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        var unidade = request.Organization.UnitId == Guid.Empty ? (Guid?)null : request.Organization.UnitId;
        var agora = clock.UtcNow;
        var local = await agenda.HoraLocalAsync(org, unidade, agora, cancellationToken);
        var hoje = DateOnly.FromDateTime(local);
        var hora = TimeOnly.FromDateTime(local);
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                // An event that started yesterday may still be going on after midnight.
                var candidatos = (await store.ListarAsync(org, hoje.AddDays(-1), hoje.AddDays(RegrasDoCalendario.LembreteMaximoEmMinutos / 1440), unidade, request.UserId, ct))
                    .Where(i => i.Item.LembreteMinutos is not null)
                    .SelectMany(i => RegrasDoCalendario.Materializar(i.Item, i.Excecoes, hoje.AddDays(-1), hoje.AddDays(RegrasDoCalendario.LembreteMaximoEmMinutos / 1440), hoje, hora))
                    .Where(o => RegrasDoCalendario.LembreteDevido(o, local))
                    .OrderBy(o => o.Data)
                    .ThenBy(o => o.HoraInicio ?? TimeOnly.MinValue)
                    .ToList();
                var entregues = new List<LembreteDoCalendario>();
                foreach (var o in candidatos)
                {
                    if (await store.EntregarLembreteAsync(org, o.ItemId, o.DataOriginal, request.UserId, agora, ct))
                    {
                        // The screen asked before the round: the same single delivery still reaches the center and the e-mail.
                        await central.PublicarAsync(request.Organization, LembretesEntregues.Pedido(o, request.UserId), ct);
                        entregues.Add(new LembreteDoCalendario(o.ItemId, o.Tipo, o.Titulo, o.Data, o.DataOriginal, o.DiaInteiro, o.HoraInicio, o.LembreteMinutos!.Value));
                    }
                }

                if (entregues.Count > 0)
                {
                    var depois = new JsonObject { ["itens"] = new JsonArray([.. entregues.Select(e => (JsonNode)new JsonObject { ["itemId"] = e.ItemId.ToString("D"), ["dataOriginal"] = e.DataOriginal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) })]) };
                    await audit.RecordAsync(request, new AuditEntry { Action = CalendarioAuditActions.ReceberLembrete, ObjectType = "calendario_lembrete", ObjectId = request.UserId.ToString("D"), After = depois }, ct);
                }

                return (IReadOnlyList<LembreteDoCalendario>)entregues;
            },
            cancellationToken);
    }

    /// <summary>A reminder needs someone to receive it: with no responsible person named, the one who saves the item is it.</summary>
    private static DadosDoItem ComDestinatario(IRequestContext request, DadosDoItem dados) =>
        dados.LembreteMinutos is not null && (dados.Responsaveis is null || dados.Responsaveis.Count == 0) ? dados with { Responsaveis = [request.UserId] } : dados;

    /// <summary>Drops the personal items of other people unless the caller may see them: they never leave the server otherwise. Asks the engine only when there is one to hide.</summary>
    internal async Task<IReadOnlyList<ItemComExcecoes>> SoVisiveisAsync(IRequestContext request, IReadOnlyList<ItemComExcecoes> itens, CancellationToken ct)
    {
        if (!itens.Any(i => !RegrasDoCalendario.Visivel(i.Item, request.UserId, false)))
        {
            return itens;
        }

        var pode = await permissoes.PodeAsync(request, CalendarioPermissions.VerDeOutros, ct);
        return [.. itens.Where(i => RegrasDoCalendario.Visivel(i.Item, request.UserId, pode))];
    }

    internal async Task<ItemComExcecoes?> AcharVisivelAsync(IRequestContext request, Guid id, CancellationToken ct) =>
        await store.AcharAsync(request.Organization.OrganizationId, id, ct) is { } achado && (await SoVisiveisAsync(request, [achado], ct)).Count == 1 ? achado : null;

    private Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(request, ct => permissoes.PodeAsync(request, permission, ct), cancellationToken);

    public async Task<ItemDoCalendario?> ObterAsync(IRequestContext request, Guid id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await unitOfWork.ExecuteAsync(request, ct => AcharVisivelAsync(request, id, ct), cancellationToken))?.Item;
    }

    public Task<RespostaDoItem> CriarAsync(IRequestContext request, DadosDoItem dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        dados = ComDestinatario(request, dados);
        var unidade = Unidade(request, dados, UnidadeAtiva(request));
        if (Montar(EntityId.New().Value, 1, dados, dados.Data, unidade, Visibilidade(dados, null, unidade), request.UserId) is not { } novo)
        {
            return Task.FromResult(new RespostaDoItem(ResultadoDoCalendario.Invalido));
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await PodeCompartilharAsync(request, dados, null, ct))
                {
                    return new RespostaDoItem(ResultadoDoCalendario.Negado);
                }

                if (!await ReferenciasValidasAsync(request.Organization.OrganizationId, novo, ct))
                {
                    return new RespostaDoItem(ResultadoDoCalendario.Invalido);
                }

                await store.InserirAsync(request.Organization.OrganizationId, novo, request.UserId, clock.UtcNow, ct);
                await RegistrarAsync(request, CalendarioAuditActions.Criar, novo.Id, null, Retrato(novo), ct);
                return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
            },
            cancellationToken);
    }

    /// <summary>
    /// Edits per <paramref name="escopo"/>. <c>Esta</c> keeps the series' responsible people, color, unit and repetition (only what the occurrence shows changes); <c>EstaESeguintes</c> ends the old
    /// series the day before and starts a new one from the data given (its repetition is the one in <paramref name="dados"/>); <c>Todas</c> rewrites the series.
    /// </summary>
    public Task<RespostaDoItem> AlterarAsync(IRequestContext request, Guid id, DadosDoItem dados, EscopoDaSerie escopo, DateOnly? dataOcorrencia, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        dados = ComDestinatario(request, dados);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await AcharVisivelAsync(request, id, ct) is not { } atual)
                {
                    return new RespostaDoItem(ResultadoDoCalendario.NaoEncontrado);
                }

                if (atual.Item.Versao != versao)
                {
                    return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
                }

                var item = atual.Item;
                var serie = item.Recorrencia is not null;
                if (serie && escopo != EscopoDaSerie.Todas && (dataOcorrencia is not { } d || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, d)))
                {
                    return new RespostaDoItem(ResultadoDoCalendario.Invalido);
                }

                if (!serie || escopo == EscopoDaSerie.Todas || (escopo == EscopoDaSerie.EstaESeguintes && dataOcorrencia == item.Data))
                {
                    return await AlterarTodasAsync(request, atual, dados, ct);
                }

                var ocorrencia = dataOcorrencia!.Value;
                return escopo == EscopoDaSerie.Esta
                    ? await AlterarEstaAsync(request, atual, dados, ocorrencia, ct)
                    : await AlterarEstaESeguintesAsync(request, atual, dados, ocorrencia, ct);
            },
            cancellationToken);
    }

    /// <summary>Deletes per <paramref name="escopo"/>; <c>Esta</c> skips one occurrence (the series stays). Returns <see cref="ResultadoDoCalendario.Ok"/> or why not.</summary>
    public Task<ResultadoDoCalendario> ExcluirAsync(IRequestContext request, Guid id, EscopoDaSerie escopo, DateOnly? dataOcorrencia, int? versao = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await AcharVisivelAsync(request, id, ct) is not { } atual)
                {
                    return ResultadoDoCalendario.NaoEncontrado;
                }

                var item = atual.Item;
                if (versao is { } esperada && item.Versao != esperada)
                {
                    return ResultadoDoCalendario.VersaoDesatualizada;
                }

                var serie = item.Recorrencia is not null;
                if (serie && escopo != EscopoDaSerie.Todas && (dataOcorrencia is not { } d || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, d)))
                {
                    return ResultadoDoCalendario.Invalido;
                }

                var antes = Retrato(item);
                if (!serie || escopo == EscopoDaSerie.Todas || (escopo == EscopoDaSerie.EstaESeguintes && dataOcorrencia == item.Data))
                {
                    await store.ExcluirAsync(org, id, clock.UtcNow, ct);
                    await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "todas", null), ct);
                    return ResultadoDoCalendario.Ok;
                }

                var ocorrencia = dataOcorrencia!.Value;
                if (escopo == EscopoDaSerie.Esta)
                {
                    await store.GravarExcecaoAsync(org, id, new ExcecaoDoCalendario(ocorrencia, true, false, null, null, null, null, null, null, false), ct);
                    await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "esta", ocorrencia), ct);
                    return ResultadoDoCalendario.Ok;
                }

                if (!await EncerrarAntesDeAsync(org, atual, ocorrencia, ct))
                {
                    return ResultadoDoCalendario.VersaoDesatualizada;
                }

                await RegistrarAsync(request, CalendarioAuditActions.Excluir, id, antes, Escopo(antes, "esta-e-seguintes", ocorrencia), ct);
                return ResultadoDoCalendario.Ok;
            },
            cancellationToken);
    }

    /// <summary>Marks (or unmarks) a task done on <paramref name="data"/>, the day of the occurrence (any day for a task that does not repeat). Only the responsible people, or who manages the calendar.</summary>
    public Task<ResultadoDoCalendario> ConcluirAsync(IRequestContext request, Guid id, DateOnly? data, bool concluida, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await AcharVisivelAsync(request, id, ct) is not { } atual || atual.Item.Tipo != RegrasDoCalendario.Tarefa)
                {
                    return ResultadoDoCalendario.NaoEncontrado;
                }

                var item = atual.Item;
                if (!item.Responsaveis.Contains(request.UserId) && !await permissoes.PodeAsync(request, CalendarioPermissions.Gerenciar, ct))
                {
                    return ResultadoDoCalendario.Negado;
                }

                var antes = Retrato(item);
                if (item.Recorrencia is null)
                {
                    if (!await store.AtualizarAsync(org, item with { Concluida = concluida, Versao = item.Versao + 1 }, item.Versao, clock.UtcNow, ct))
                    {
                        return ResultadoDoCalendario.VersaoDesatualizada;
                    }
                }
                else
                {
                    if (data is not { } dia || !RegrasDoCalendario.EhOcorrencia(item.Data, item.Recorrencia, dia))
                    {
                        return ResultadoDoCalendario.Invalido;
                    }

                    var anterior = atual.Excecoes.FirstOrDefault(e => e.DataOriginal == dia) ?? new ExcecaoDoCalendario(dia, false, false, null, null, null, null, null, null, false);
                    await store.GravarExcecaoAsync(org, id, anterior with { Concluida = concluida }, ct);
                }

                var depois = Retrato(item);
                depois["concluida"] = concluida;
                depois["dataOcorrencia"] = data?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                await RegistrarAsync(request, CalendarioAuditActions.ConcluirTarefa, id, antes, depois, ct);
                return ResultadoDoCalendario.Ok;
            },
            cancellationToken);
    }

    private async Task<RespostaDoItem> AlterarTodasAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var unidade = Unidade(request, dados, atual.Item.UnidadeId);
        if (Montar(atual.Item.Id, atual.Item.Versao + 1, dados, dados.Data, unidade, Visibilidade(dados, atual.Item, unidade), atual.Item.CriadoPor) is not { } novo || novo.Tipo != atual.Item.Tipo || !await ReferenciasValidasAsync(org, novo, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        if (!await PodeCompartilharAsync(request, dados, atual.Item, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Negado);
        }

        novo = novo with { PedeConfirmacao = dados.PedeConfirmacao ?? atual.Item.PedeConfirmacao };

        // Completion of a plain task survives an edit; a series keeps no completion on the item.
        novo = novo with { Concluida = novo.Recorrencia is null && atual.Item.Recorrencia is null && atual.Item.Concluida };
        if (!await store.AtualizarAsync(org, novo, atual.Item.Versao, clock.UtcNow, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
        }

        // An exception whose date the series no longer produces would show nothing: drop it.
        var orfas = atual.Excecoes.Where(e => !RegrasDoCalendario.EhOcorrencia(novo.Data, novo.Recorrencia, e.DataOriginal)).Select(e => e.DataOriginal).ToList();
        if (orfas.Count > 0)
        {
            await store.RemoverExcecoesAsync(org, novo.Id, orfas, ct);
        }

        await FinanceiroNaSerie.ConverterAsync(financeiro, org, atual.Item, novo, request.UserId, clock.UtcNow, ct);

        // Who stays keeps their answer (the store does the same), so the reply shows it instead of an empty list.
        novo = novo with
        {
            Confirmacoes = [.. novo.Responsaveis.Select(r => atual.Item.Confirmacoes?.FirstOrDefault(c => c.UsuarioId == r) ?? new ConfirmacaoDoResponsavel(r, RegrasDoCalendario.SemResposta))],
        };
        await RegistrarAsync(request, CalendarioAuditActions.Alterar, novo.Id, Retrato(atual.Item), Escopo(Retrato(novo), "todas", null), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
    }

    private async Task<RespostaDoItem> AlterarEstaAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, DateOnly ocorrencia, CancellationToken ct)
    {
        var item = atual.Item;
        var novo = Montar(item.Id, item.Versao, dados with { Recorrencia = item.Recorrencia, Cor = item.Cor, Responsaveis = item.Responsaveis, Tipo = item.Tipo, Visibilidade = null }, item.Data, item.UnidadeId, item.Visibilidade, item.CriadoPor);
        if (novo is null)
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        var data = dados.Data ?? ocorrencia;
        var anterior = atual.Excecoes.FirstOrDefault(e => e.DataOriginal == ocorrencia);
        await store.GravarExcecaoAsync(
            request.Organization.OrganizationId,
            item.Id,
            new ExcecaoDoCalendario(ocorrencia, false, true, novo.Titulo, novo.Descricao, data, novo.DiaInteiro, novo.HoraInicio, novo.HoraFim, anterior?.Concluida ?? false),
            ct);
        await RegistrarAsync(request, CalendarioAuditActions.Alterar, item.Id, Retrato(item), Escopo(Retrato(novo with { Data = data }), "esta", ocorrencia), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, item);
    }

    private async Task<RespostaDoItem> AlterarEstaESeguintesAsync(IRequestContext request, ItemComExcecoes atual, DadosDoItem dados, DateOnly ocorrencia, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        var unidade = Unidade(request, dados, atual.Item.UnidadeId);
        if (Montar(EntityId.New().Value, 1, dados, dados.Data ?? ocorrencia, unidade, Visibilidade(dados, atual.Item, unidade), atual.Item.CriadoPor) is not { } novo || novo.Tipo != atual.Item.Tipo || !await ReferenciasValidasAsync(org, novo, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Invalido);
        }

        if (!await PodeCompartilharAsync(request, dados, atual.Item, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.Negado);
        }

        novo = novo with { PedeConfirmacao = dados.PedeConfirmacao ?? atual.Item.PedeConfirmacao };

        if (!await EncerrarAntesDeAsync(org, atual, ocorrencia, ct))
        {
            return new RespostaDoItem(ResultadoDoCalendario.VersaoDesatualizada);
        }

        // Completions are the work people did: they follow the occurrences the new series still produces.
        var concluidas = atual.Excecoes.Where(e => e.DataOriginal >= ocorrencia && e.Concluida && !e.Pulada && RegrasDoCalendario.EhOcorrencia(novo.Data, novo.Recorrencia, e.DataOriginal)).ToList();
        if (novo.Recorrencia is null && concluidas.Count > 0)
        {
            novo = novo with { Concluida = true };
        }

        await store.InserirAsync(org, novo, request.UserId, clock.UtcNow, ct);
        if (novo.Recorrencia is not null)
        {
            foreach (var e in concluidas)
            {
                await store.GravarExcecaoAsync(org, novo.Id, new ExcecaoDoCalendario(e.DataOriginal, false, false, null, null, null, null, null, null, true), ct);
            }
        }

        await FinanceiroNaSerie.DividirAsync(financeiro, org, atual.Item.Id, novo, ocorrencia, request.UserId, clock.UtcNow, ct);
        await RegistrarAsync(request, CalendarioAuditActions.Alterar, atual.Item.Id, Retrato(atual.Item), Escopo(Retrato(novo), "esta-e-seguintes", ocorrencia), ct);
        return new RespostaDoItem(ResultadoDoCalendario.Ok, novo);
    }

    /// <summary>The series stops the day before <paramref name="ocorrencia"/> (a count becomes an end date) and the exceptions from it on go away with the occurrences they belonged to.</summary>
    private async Task<bool> EncerrarAntesDeAsync(Guid org, ItemComExcecoes atual, DateOnly ocorrencia, CancellationToken ct)
    {
        var item = atual.Item;
        var encerrada = item with { Recorrencia = item.Recorrencia! with { TerminaEm = ocorrencia.AddDays(-1), Ocorrencias = null }, Versao = item.Versao + 1 };
        if (!await store.AtualizarAsync(org, encerrada, item.Versao, clock.UtcNow, ct))
        {
            return false;
        }

        var depois = atual.Excecoes.Where(e => e.DataOriginal >= ocorrencia).Select(e => e.DataOriginal).ToList();
        if (depois.Count > 0)
        {
            await store.RemoverExcecoesAsync(org, item.Id, depois, ct);
        }

        return true;
    }

    private async Task<bool> ReferenciasValidasAsync(Guid org, ItemDoCalendario item, CancellationToken ct) =>
        item.Responsaveis.Count == 0 || await store.ContasExistentesAsync(org, [.. item.Responsaveis], ct) == item.Responsaveis.Count;

    /// <summary>The unit comes from the session, never from the client: an item is the active unit's, or the whole organization's when the data says so.</summary>
    private static Guid? UnidadeAtiva(IRequestContext request) => request.Organization.UnitId == Guid.Empty ? null : request.Organization.UnitId;

    /// <summary>The unit of an item: the organization when asked, the active unit when asked, and otherwise what it had.</summary>
    private static Guid? Unidade(IRequestContext request, DadosDoItem dados, Guid? atual) => RegrasDoCalendario.Visibilidade(dados.Visibilidade) switch
    {
        RegrasDoCalendario.VisibilidadeOrganizacao => null,
        RegrasDoCalendario.VisibilidadeUnidade => UnidadeAtiva(request),
        _ => dados.DaOrganizacao switch
        {
            true => null,
            false => UnidadeAtiva(request),
            null => atual,
        },
    };

    /// <summary>What was asked, else a personal item stays personal, else it follows where it lives (the unit's, or the organization's when it has no unit).</summary>
    private static string Visibilidade(DadosDoItem dados, ItemDoCalendario? atual, Guid? unidade) =>
        RegrasDoCalendario.Visibilidade(dados.Visibilidade) ?? (atual?.Visibilidade == RegrasDoCalendario.VisibilidadePessoal ? RegrasDoCalendario.VisibilidadePessoal : unidade is null ? RegrasDoCalendario.VisibilidadeOrganizacao : RegrasDoCalendario.VisibilidadeUnidade);

    /// <summary>Asking for a wider visibility than the item has needs <c>calendario:compartilhar</c>; leaving it as it is, or making it personal, does not.</summary>
    private async Task<bool> PodeCompartilharAsync(IRequestContext request, DadosDoItem dados, ItemDoCalendario? atual, CancellationToken ct) =>
        RegrasDoCalendario.Visibilidade(dados.Visibilidade) is not { } pedida
        || pedida == RegrasDoCalendario.VisibilidadePessoal
        || pedida == atual?.Visibilidade
        || await permissoes.PodeAsync(request, CalendarioPermissions.Compartilhar, ct);

    /// <summary>Only a responsible person answers, and only for themselves; the item must ask for answers.</summary>
    public Task<ResultadoDoCalendario> ConfirmarPresencaAsync(IRequestContext request, Guid id, string? resposta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDoCalendario.Resposta(resposta) is not { } estado)
        {
            return Task.FromResult(ResultadoDoCalendario.Invalido);
        }

        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await AcharVisivelAsync(request, id, ct) is not { } atual)
                {
                    return ResultadoDoCalendario.NaoEncontrado;
                }

                if (!atual.Item.PedeConfirmacao || !atual.Item.Responsaveis.Contains(request.UserId) || !await store.ConfirmarAsync(request.Organization.OrganizationId, id, request.UserId, estado, ct))
                {
                    return ResultadoDoCalendario.Negado;
                }

                var antes = atual.Item.Confirmacoes?.FirstOrDefault(c => c.UsuarioId == request.UserId)?.Estado ?? RegrasDoCalendario.SemResposta;
                await RegistrarAsync(request, CalendarioAuditActions.ConfirmarPresenca, id, new JsonObject { ["usuarioId"] = request.UserId.ToString("D"), ["confirmacao"] = antes }, new JsonObject { ["usuarioId"] = request.UserId.ToString("D"), ["confirmacao"] = estado }, ct);
                return ResultadoDoCalendario.Ok;
            },
            cancellationToken);
    }

    private static ItemDoCalendario? Montar(Guid id, int versao, DadosDoItem dados, DateOnly? data, Guid? unidade, string visibilidade, Guid criadoPor)
    {
        var responsaveis = (dados.Responsaveis ?? []).Distinct().ToList();
        if (data is not { } dia
            || RegrasDoCalendario.Tipo(dados.Tipo) is not { } tipo
            || RegrasDoCalendario.Titulo(dados.Titulo) is not { } titulo
            || !RegrasDoCalendario.Descricao(dados.Descricao, out var descricao)
            || !RegrasDoCalendario.Cor(dados.Cor, out var cor)
            || !RegrasDoCalendario.Horas(tipo, dados.DiaInteiro, dados.HoraInicio, dados.HoraFim)
            || !RegrasDoCalendario.Recorrencia(dados.Recorrencia, dia)
            || !RegrasDoCalendario.Lembrete(dados.LembreteMinutos)
            || (dados.Visibilidade is not null && RegrasDoCalendario.Visibilidade(dados.Visibilidade) is null)
            || responsaveis.Count > RegrasDoCalendario.ResponsaveisMaximo)
        {
            return null;
        }

        return new ItemDoCalendario(id, tipo, titulo, descricao, dia, dados.DiaInteiro, dados.HoraInicio, dados.HoraFim, cor, unidade, dados.Recorrencia, false, responsaveis, versao, dados.LembreteMinutos, visibilidade, criadoPor, dados.PedeConfirmacao ?? false);
    }

    private Task RegistrarAsync(IRequestContext request, string action, Guid id, JsonObject? antes, JsonObject? depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = action, ObjectType = "calendario_item", ObjectId = id.ToString("D"), Before = antes, After = depois }, ct);

    private static JsonObject Escopo(JsonObject retrato, string escopo, DateOnly? ocorrencia)
    {
        retrato["escopo"] = escopo;
        retrato["dataOcorrencia"] = ocorrencia?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return retrato;
    }

    private static JsonObject Retrato(ItemDoCalendario i) => new()
    {
        ["tipo"] = i.Tipo,
        ["titulo"] = i.Titulo,
        ["data"] = i.Data.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["diaInteiro"] = i.DiaInteiro,
        ["horaInicio"] = i.HoraInicio?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        ["horaFim"] = i.HoraFim?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        ["unidadeId"] = i.UnidadeId?.ToString("D"),
        ["frequencia"] = i.Recorrencia?.Frequencia,
        ["intervalo"] = i.Recorrencia?.Intervalo,
        ["terminaEm"] = i.Recorrencia?.TerminaEm?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ["ocorrencias"] = i.Recorrencia?.Ocorrencias,
        ["concluida"] = i.Concluida,
        ["responsaveis"] = new JsonArray([.. i.Responsaveis.Order().Select(r => (JsonNode)r.ToString("D"))]),
        ["versao"] = i.Versao,
        ["lembreteMinutos"] = i.LembreteMinutos,
        ["visibilidade"] = i.Visibilidade,
        ["pedeConfirmacao"] = i.PedeConfirmacao,
    };
}
