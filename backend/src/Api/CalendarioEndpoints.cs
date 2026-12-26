using System.Globalization;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Domain;

namespace Flow4Tech.Api;

/// <summary>
/// One thing on the calendar on one day. <c>Tipo</c> is evento or tarefa; hours are <c>HH:mm</c> of the unit's wall clock (null both = all day). <c>DataOriginal</c> is the date the series produced
/// (what an edit or a delete of this occurrence must send); <c>Data</c> is where it shows (they differ when it was moved). <c>Atrasada</c>: an open task whose day or end time has passed.
/// </summary>
internal sealed record OcorrenciaDto(
    Guid ItemId,
    string Tipo,
    string Titulo,
    string? Descricao,
    DateOnly Data,
    bool DiaInteiro,
    string? HoraInicio,
    string? HoraFim,
    string? Cor,
    Guid? UnidadeId,
    List<Guid> Responsaveis,
    bool Recorrente,
    DateOnly DataOriginal,
    bool Editada,
    bool Concluida,
    bool Atrasada,
    int? LembreteMinutos,
    string Visibilidade,
    Guid CriadoPor,
    bool PedeConfirmacao,
    List<ConfirmacaoDto> Confirmacoes);

/// <summary>The answer of one responsible person to an invitation: aceito, recusado or sem-resposta.</summary>
internal sealed record ConfirmacaoDto(Guid UsuarioId, string Estado);

/// <summary><c>Frequencia</c>: diaria, semanal, mensal or anual. The series ends on <c>TerminaEm</c> or after <c>Ocorrencias</c> (never both).</summary>
internal sealed record RecorrenciaDto(string Frequencia, int Intervalo = 1, DateOnly? TerminaEm = null, int? Ocorrencias = null);

/// <summary>The definition of an event or task (the series, for a repeating one). <c>Versao</c> goes back on every edit.</summary>
internal sealed record ItemDoCalendarioDto(
    Guid Id,
    string Tipo,
    string Titulo,
    string? Descricao,
    DateOnly Data,
    bool DiaInteiro,
    string? HoraInicio,
    string? HoraFim,
    string? Cor,
    Guid? UnidadeId,
    RecorrenciaDto? Recorrencia,
    bool Concluida,
    List<Guid> Responsaveis,
    int Versao,
    bool DaOrganizacao,
    int? LembreteMinutos,
    string Visibilidade,
    Guid CriadoPor,
    bool PedeConfirmacao,
    List<ConfirmacaoDto> Confirmacoes);

/// <summary>
/// A thing the system shows on the calendar, read only: it is NOT an item of the calendar and no calendar route changes it (<c>Reagendavel</c> is always false). <c>Camada</c>: pagamentos, entregas, recebiveis, promocoes, caixa, assinatura or avisos.
/// <c>Origem</c> (conta-pagar or compra) and <c>OrigemId</c> name where to go to change it. <c>Situacao</c> is the origin's word; money only on pagamentos.
/// </summary>
internal sealed record ItemDoSistemaDto(string Camada, string Origem, Guid OrigemId, string Titulo, DateOnly Data, string? HoraInicio, string Situacao, long? ValorCentavos, long? PagoCentavos, bool Reagendavel);

/// <summary>A reminder handed to the caller; it never comes twice. <c>Minutos</c> is the lead the item asked for.</summary>
internal sealed record LembreteDto(Guid ItemId, string Tipo, string Titulo, DateOnly Data, DateOnly DataOriginal, bool DiaInteiro, string? HoraInicio, int Minutos);

/// <summary>All day: no hours. Otherwise <c>HoraInicio</c> is required and <c>HoraFim</c> comes after it. <c>Cor</c> is <c>#RRGGBB</c>. <c>Visibilidade</c> is pessoal, unidade or organizacao (omitted = keep; wider than before needs <c>calendario:compartilhar</c>; it wins over <c>DaOrganizacao</c>); <c>PedeConfirmacao</c> asks the responsible people to answer. <c>DaOrganizacao</c> true = the whole organization, false = the session's active unit (the unit never comes from the client), omitted = keep what it had (the active unit on creation).</summary>
internal sealed record SalvarItemDoCalendarioRequest(
    string? Tipo,
    string? Titulo,
    string? Descricao = null,
    DateOnly? Data = null,
    bool DiaInteiro = false,
    string? HoraInicio = null,
    string? HoraFim = null,
    string? Cor = null,
    bool? DaOrganizacao = null,
    RecorrenciaDto? Recorrencia = null,
    List<Guid>? Responsaveis = null,
    int? LembreteMinutos = null,
    string? Visibilidade = null,
    bool? PedeConfirmacao = null);

/// <summary>The caller's own answer to an invitation: aceito, recusado or sem-resposta.</summary>
internal sealed record ConfirmarPresencaRequest(string? Resposta);

/// <summary><c>Escopo</c>: todas (default), esta or esta-e-seguintes; the last two need <c>DataOcorrencia</c> (the <c>DataOriginal</c> of the occurrence). <c>Versao</c> is the item's current one.</summary>
internal sealed record AlterarItemDoCalendarioRequest(SalvarItemDoCalendarioRequest? Item, string? Escopo = null, DateOnly? DataOcorrencia = null, int Versao = 0);

/// <summary><c>Data</c> is the <c>DataOriginal</c> of the occurrence (required for a repeating task). <c>Concluida</c> false unmarks it.</summary>
internal sealed record ConcluirTarefaRequest(DateOnly? Data = null, bool Concluida = true);

internal sealed record CalendarioErro(string Codigo);

/// <summary>A layer of the calendar and whether the organization shows it (on unless turned off).</summary>
internal sealed record CamadaConfiguradaDto(string Camada, bool Mostrar);

/// <summary>A kind of notice and whether it shows on the calendar as a marker (off until marked). <c>Area</c> groups the kinds on the screen.</summary>
internal sealed record AvisoConfiguradoDto(string Tipo, string Area, bool Mostrar);

internal sealed record ConfiguracaoDoCalendarioDto(List<CamadaConfiguradaDto> Camadas, List<AvisoConfiguradoDto> Avisos);

internal sealed record DefinirMostrarRequest(bool Mostrar);

/// <summary>Whether the caller has a live iCal address (the address itself is never shown again).</summary>
internal sealed record AssinaturaIcalDto(bool Existe, DateTimeOffset? CriadaEm);

/// <summary>A new iCal address: <c>Caminho</c> goes after the app's own host and is shown ONCE (only its hash is kept); the old address stops working.</summary>
internal sealed record NovaAssinaturaIcalDto(Guid Id, string Caminho, DateTimeOffset CriadaEm);

internal static class CalendarioEndpoints
{
    private const long Body = 8192;

    public static void MapCalendario(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        MapAssinaturaIcal(app);

        app.MapGet("/calendario", async (DateOnly de, DateOnly ate, bool? soUnidadeAtiva, Guid? responsavelId, string? tipo, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                var consulta = await calendario.ConsultarAsync(request, de, ate, soUnidadeAtiva ?? false, responsavelId, tipo, cancellationToken);
                return consulta is null ? Erro("janela-invalida", StatusCodes.Status400BadRequest) : Results.Ok(consulta.Ocorrencias.Select(Dto).ToList());
            })
            .WithName("listCalendario")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces<List<OcorrenciaDto>>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Camadas: a comma list of pagamentos, entregas, recebiveis, promocoes, caixa, assinatura, avisos (blank = all). A layer the caller may not see is simply absent (never a 403 for the whole answer).
        app.MapGet("/calendario/sistema", async (DateOnly de, DateOnly ate, string? camadas, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                var lista = string.IsNullOrWhiteSpace(camadas) ? null : camadas.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var consulta = await calendario.ConsultarSistemaAsync(request, de, ate, lista, request.Session.Assinatura, cancellationToken);
                return consulta is null ? Erro("janela-invalida", StatusCodes.Status400BadRequest) : Results.Ok(consulta.Itens.Select(Dto).ToList());
            })
            .WithName("listCalendarioDoSistema")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces<List<ItemDoSistemaDto>>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/calendario/configuracao", async (RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
                Results.Ok(Dto(await calendario.ConfiguracaoAsync(request, cancellationToken))))
            .WithName("obterConfiguracaoDoCalendario")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces<ConfiguracaoDoCalendarioDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/calendario/configuracao/camadas/{camada}", async (string camada, DefinirMostrarRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
                await calendario.DefinirCamadaAsync(request, camada, body.Mostrar, cancellationToken) is { } c ? Results.Ok(Dto(c)) : Erro("camada-invalida", StatusCodes.Status400BadRequest))
            .WithName("definirCamadaDoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.ConfigurarCamadas)
            .Produces<ConfiguracaoDoCalendarioDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/calendario/configuracao/avisos/{tipo}", async (string tipo, DefinirMostrarRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
                await calendario.DefinirAvisoAsync(request, tipo, body.Mostrar, cancellationToken) is { } c ? Results.Ok(Dto(c)) : Erro("aviso-invalido", StatusCodes.Status400BadRequest))
            .WithName("definirAvisoNoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.ConfigurarNotificacoes)
            .Produces<ConfiguracaoDoCalendarioDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        // Hands over (and records) the reminders due now for the caller's own items: asking again returns only what is new.
        app.MapPost("/calendario/lembretes/receber", async (RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
                Results.Ok((await calendario.ReceberLembretesAsync(request, cancellationToken)).Select(l => new LembreteDto(l.ItemId, l.Tipo, l.Titulo, l.Data, l.DataOriginal, l.DiaInteiro, Texto(l.HoraInicio), l.Minutos)).ToList()))
            .WithName("receberLembretesDoCalendario")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces<List<LembreteDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/calendario/itens/{id:guid}", async (Guid id, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
                await calendario.ObterAsync(request, id, cancellationToken) is { } item ? Results.Ok(Dto(item)) : Erro("nao-encontrado", StatusCodes.Status404NotFound))
            .WithName("getItemDoCalendario")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces<ItemDoCalendarioDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound);

        app.MapPost("/calendario/itens", async (SalvarItemDoCalendarioRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                var r = Dados(body) is { } dados ? await calendario.CriarAsync(request, dados, cancellationToken) : new RespostaDoItem(ResultadoDoCalendario.Invalido);
                return r.Resultado == ResultadoDoCalendario.Ok ? Results.Json(Dto(r.Item!), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarItemDoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.Gerenciar)
            .Produces<ItemDoCalendarioDto>(StatusCodes.Status201Created)
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPut("/calendario/itens/{id:guid}", async (Guid id, AlterarItemDoCalendarioRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                if (Escopo(body.Escopo) is not { } escopo || body.Item is null || Dados(body.Item) is not { } dados)
                {
                    return Erro(ResultadoDoCalendario.Invalido);
                }

                var r = await calendario.AlterarAsync(request, id, dados, escopo, body.DataOcorrencia, body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoCalendario.Ok ? Results.Ok(Dto(r.Item!)) : Erro(r.Resultado);
            })
            .WithName("alterarItemDoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.Gerenciar)
            .Produces<ItemDoCalendarioDto>()
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);

        // Only the responsible person answers, and only for themselves.
        app.MapPost("/calendario/itens/{id:guid}/confirmar", async (Guid id, ConfirmarPresencaRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                var r = await calendario.ConfirmarPresencaAsync(request, id, body.Resposta, cancellationToken);
                return r == ResultadoDoCalendario.Ok ? Results.NoContent() : Erro(r);
            })
            .WithName("confirmarPresencaNoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.Ver)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound);

        app.MapDelete("/calendario/itens/{id:guid}", async (Guid id, string? escopo, DateOnly? dataOcorrencia, int? versao, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                if (Escopo(escopo) is not { } e)
                {
                    return Erro(ResultadoDoCalendario.Invalido);
                }

                var r = await calendario.ExcluirAsync(request, id, e, dataOcorrencia, versao, cancellationToken);
                return r == ResultadoDoCalendario.Ok ? Results.NoContent() : Erro(r);
            })
            .WithName("excluirItemDoCalendario")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.Gerenciar)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);

        app.MapPost("/calendario/itens/{id:guid}/concluir", async (Guid id, ConcluirTarefaRequest body, RequestContextAccessor request, GestaoDoCalendario calendario, CancellationToken cancellationToken) =>
            {
                var r = await calendario.ConcluirAsync(request, id, body.Data, body.Concluida, cancellationToken);
                return r == ResultadoDoCalendario.Ok ? Results.NoContent() : Erro(r);
            })
            .WithName("concluirTarefaDoCalendario")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CalendarioPermissions.ConcluirTarefa)
            .Produces(StatusCodes.Status204NoContent)
            .Produces<CalendarioErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound)
            .Produces<CalendarioErro>(StatusCodes.Status409Conflict);
    }

    private static void MapAssinaturaIcal(IEndpointRouteBuilder app)
    {
        app.MapGet("/calendario/ical", async (RequestContextAccessor request, AssinaturaIcal ical, CancellationToken cancellationToken) =>
            {
                var viva = await ical.ConsultarAsync(request, cancellationToken);
                return Results.Ok(new AssinaturaIcalDto(viva is not null, viva?.CriadaEm));
            })
            .WithName("obterAssinaturaIcal")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.ExportarIcal)
            .Produces<AssinaturaIcalDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/calendario/ical", async (RequestContextAccessor request, AssinaturaIcal ical, CancellationToken cancellationToken) =>
            {
                var nova = await ical.GerarAsync(request, cancellationToken);
                return Results.Json(new NovaAssinaturaIcalDto(nova.Id, "/calendario/ical/" + nova.Token, nova.CriadaEm), statusCode: StatusCodes.Status201Created);
            })
            .WithName("gerarAssinaturaIcal")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.ExportarIcal)
            .Produces<NovaAssinaturaIcalDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapDelete("/calendario/ical", async (RequestContextAccessor request, AssinaturaIcal ical, CancellationToken cancellationToken) =>
                await ical.RevogarAsync(request, cancellationToken) ? Results.NoContent() : Erro("nao-encontrado", StatusCodes.Status404NotFound))
            .WithName("revogarAssinaturaIcal")
            .RequireSession()
            .RequirePermission(CalendarioPermissions.ExportarIcal)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CalendarioErro>(StatusCodes.Status404NotFound);

        // PUBLIC (RoutePermissions.PublicWithoutSession): the token in the address is the credential and carries no organization. Every refusal (wrong, revoked, deactivated, suspended, no longer allowed) is the same empty 404.
        app.MapGet("/calendario/ical/{token}", async (string token, AssinaturaIcal ical, HttpContext http, CancellationToken cancellationToken) =>
            {
                var feed = await ical.FeedAsync(token, cancellationToken);
                http.Response.Headers.CacheControl = "no-store";
                return feed switch
                {
                    { LimiteExcedido: true } => Results.StatusCode(StatusCodes.Status429TooManyRequests),
                    { Texto: { } texto } => Results.Text(texto, "text/calendar", System.Text.Encoding.UTF8),
                    _ => Results.NotFound(),
                };
            })
            .WithName("obterFeedIcal")
            .RequirePermission(CalendarioPermissions.ExportarIcal)
            .Produces<string>(StatusCodes.Status200OK, "text/calendar")
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);
    }

    private static EscopoDaSerie? Escopo(string? escopo) => escopo?.Trim() switch
    {
        null or "" => EscopoDaSerie.Todas,
        var e when string.Equals(e, "todas", StringComparison.OrdinalIgnoreCase) => EscopoDaSerie.Todas,
        var e when string.Equals(e, "esta", StringComparison.OrdinalIgnoreCase) => EscopoDaSerie.Esta,
        var e when string.Equals(e, "esta-e-seguintes", StringComparison.OrdinalIgnoreCase) => EscopoDaSerie.EstaESeguintes,
        _ => null,
    };

    private static bool Hora(string? texto, out TimeOnly? hora)
    {
        hora = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (!TimeOnly.TryParseExact(texto.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        hora = parsed;
        return true;
    }

    /// <summary>Null when an hour is not <c>HH:mm</c>; the rest of the validation is the domain's.</summary>
    private static DadosDoItem? Dados(SalvarItemDoCalendarioRequest b) =>
        Hora(b.HoraInicio, out var inicio) && Hora(b.HoraFim, out var fim)
            ? new DadosDoItem(b.Tipo, b.Titulo, b.Descricao, b.Data, b.DiaInteiro, inicio, fim, b.Cor, b.DaOrganizacao, b.Recorrencia is { } r ? new Recorrencia(r.Frequencia, r.Intervalo, r.TerminaEm, r.Ocorrencias) : null, b.Responsaveis, b.LembreteMinutos, b.Visibilidade, b.PedeConfirmacao)
            : null;

    private static string? Texto(TimeOnly? hora) => hora?.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static OcorrenciaDto Dto(OcorrenciaDoCalendario o) =>
        new(o.ItemId, o.Tipo, o.Titulo, o.Descricao, o.Data, o.DiaInteiro, Texto(o.HoraInicio), Texto(o.HoraFim), o.Cor, o.UnidadeId, [.. o.Responsaveis], o.Recorrente, o.DataOriginal, o.Editada, o.Concluida, o.Atrasada, o.LembreteMinutos, o.Visibilidade, o.CriadoPor, o.PedeConfirmacao, Confirmacoes(o.Confirmacoes));

    private static List<ConfirmacaoDto> Confirmacoes(IReadOnlyList<ConfirmacaoDoResponsavel>? lista) => [.. (lista ?? []).Select(c => new ConfirmacaoDto(c.UsuarioId, c.Estado))];

    private static ConfiguracaoDoCalendarioDto Dto(ConfiguracaoDoCalendario c) =>
        new([.. c.Camadas.Select(k => new CamadaConfiguradaDto(k.Chave, k.Mostrar))], [.. c.Avisos.Select(a => new AvisoConfiguradoDto(a.Chave, a.Area, a.Mostrar))]);

    private static ItemDoSistemaDto Dto(ItemDoSistema i) =>
        new(i.Camada, i.Origem, i.OrigemId, i.Titulo, i.Data, Texto(i.HoraInicio), i.Situacao, i.ValorCentavos, i.PagoCentavos, false);

    private static ItemDoCalendarioDto Dto(ItemDoCalendario i) =>
        new(i.Id, i.Tipo, i.Titulo, i.Descricao, i.Data, i.DiaInteiro, Texto(i.HoraInicio), Texto(i.HoraFim), i.Cor, i.UnidadeId, i.Recorrencia is { } r ? new RecorrenciaDto(r.Frequencia, r.Intervalo, r.TerminaEm, r.Ocorrencias) : null, i.Concluida, [.. i.Responsaveis], i.Versao, i.UnidadeId is null, i.LembreteMinutos, i.Visibilidade, i.CriadoPor, i.PedeConfirmacao, Confirmacoes(i.Confirmacoes));

    private static IResult Erro(string codigo, int status) => Results.Json(new CalendarioErro(codigo), statusCode: status);

    private static IResult Erro(ResultadoDoCalendario resultado) => resultado switch
    {
        ResultadoDoCalendario.NaoEncontrado => Erro("nao-encontrado", StatusCodes.Status404NotFound),
        ResultadoDoCalendario.VersaoDesatualizada => Erro("versao-desatualizada", StatusCodes.Status409Conflict),
        ResultadoDoCalendario.Negado => Results.StatusCode(StatusCodes.Status403Forbidden),
        _ => Erro("invalido", StatusCodes.Status400BadRequest),
    };
}
