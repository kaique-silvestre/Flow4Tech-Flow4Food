using Flow4Tech.Comandas.Application;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Domain;
using Flow4Tech.Kernel;

namespace Flow4Tech.Api;

/// <summary>A printer of the active unit. <c>Largura</c>: 58 or 80 (mm). <c>PracaIds</c> empty: every station. <c>Conectada</c>: a printing station is listening for it now.</summary>
internal sealed record ImpressoraDto(Guid Id, string Nome, int Largura, bool Ativa, List<Guid> PracaIds, bool Conectada, DateTimeOffset? UltimaImpressaoEm);

/// <summary>The printers of the active unit and the stations they can be given.</summary>
internal sealed record ImpressorasDto(List<ImpressoraDto> Impressoras, List<PracaDaFilaDto> Pracas);

internal sealed record SalvarImpressoraRequest(string? Nome, int Largura, List<Guid>? PracaIds, bool Ativa);

/// <summary>A paper nobody confirmed, of an order still being prepared.</summary>
internal sealed record FalhaDeImpressaoDto(Guid TrabalhoId, Guid PedidoId, string ImpressoraNome, string? PracaNome, int ComandaNumero, string ComandaIdentificacao, string? Mesa, DateTimeOffset Desde);

/// <summary>Printing in the active unit. <c>Modo</c>: automatica, manual or nao. <c>Impressoras</c>: the ones in use. <c>PracasSemImpressora</c>: stations whose orders no printer takes.</summary>
internal sealed record ImpressaoDaCozinhaDto(string Modo, List<ImpressoraDto> Impressoras, List<FalhaDeImpressaoDto> Falhas, List<string> PracasSemImpressora);

/// <summary><c>Id</c> with <c>Tentativa</c> names one printing: the same paper asked for again comes with the next number.</summary>
internal sealed record TrabalhoNaEstacaoDto(Guid Id, int Tentativa);

/// <summary>SSE event <c>resync</c> of the printing station, sent on every connection: what it has to print, oldest first, also what it took and never confirmed.</summary>
internal sealed record ResyncDaEstacaoDto(List<TrabalhoNaEstacaoDto> Trabalhos);

/// <summary><c>EstacaoId</c> is made by the device that prints, once, and kept there.</summary>
internal sealed record RetirarTrabalhoRequest(Guid EstacaoId);

internal sealed record ConfirmarTrabalhoRequest(Guid EstacaoId, int Tentativa);

/// <summary>A line of paper; a large one is drawn twice as wide.</summary>
internal sealed record LinhaDoPapelDto(string Texto, bool Grande);

/// <summary>The paper to print: <c>Largura</c> in mm, <c>Colunas</c> per normal line.</summary>
internal sealed record PapelDto(Guid Id, int Tentativa, int Largura, int Colunas, List<LinhaDoPapelDto> Linhas);

internal static class CozinhaImpressaoEndpoints
{
    private const long Body = 4096;

    public static void MapImpressaoDaCozinha(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        MapImpressoras(app);
        MapEstacao(app);

        app.MapGet("/cozinha/impressao", async (RequestContextAccessor request, ImpressaoDePreparo impressao, IClock relogio, CancellationToken cancellationToken) =>
            {
                var s = await impressao.SituacaoAsync(request, cancellationToken);
                var agora = relogio.UtcNow;
                return Results.Ok(new ImpressaoDaCozinhaDto(s.Modo, [.. s.Impressoras.Select(i => Dto(i, agora))], [.. s.Falhas.Select(Dto)], [.. s.PracasSemImpressora]));
            })
            .WithName("getImpressaoDaCozinha")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<ImpressaoDaCozinhaDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/cozinha/pedidos/{pedidoId:guid}/imprimir", async (Guid pedidoId, RequestContextAccessor request, ImpressaoDePreparo impressao, CancellationToken cancellationToken) =>
                await impressao.ImprimirAsync(request, pedidoId, cancellationToken) is var r && r == ResultadoDeImpressao.Ok ? Results.NoContent() : Erro(r))
            .WithName("imprimirPedidoDePreparo")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);
    }

    private static void MapImpressoras(IEndpointRouteBuilder app)
    {
        app.MapGet("/cozinha/impressoras", async (RequestContextAccessor request, GestaoDeImpressoras impressoras, IClock relogio, CancellationToken cancellationToken) =>
            {
                var r = await impressoras.ListarAsync(request, cancellationToken);
                var agora = relogio.UtcNow;
                return Results.Ok(new ImpressorasDto([.. r.Impressoras.Select(i => Dto(i, agora))], [.. r.Pracas.Select(p => new PracaDaFilaDto(p.Id, p.Nome, p.Ordem))]));
            })
            .WithName("listImpressoras")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.GerenciarImpressoras)
            .Produces<ImpressorasDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/cozinha/impressoras", (SalvarImpressoraRequest body, RequestContextAccessor request, GestaoDeImpressoras impressoras, IClock relogio, CancellationToken cancellationToken) =>
                SalvarAsync(null, body, request, impressoras, relogio, cancellationToken))
            .WithName("criarImpressora")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.GerenciarImpressoras)
            .Produces<ImpressoraDto>(StatusCodes.Status201Created)
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);

        app.MapPut("/cozinha/impressoras/{impressoraId:guid}", (Guid impressoraId, SalvarImpressoraRequest body, RequestContextAccessor request, GestaoDeImpressoras impressoras, IClock relogio, CancellationToken cancellationToken) =>
                SalvarAsync(impressoraId, body, request, impressoras, relogio, cancellationToken))
            .WithName("alterarImpressora")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.GerenciarImpressoras)
            .Produces<ImpressoraDto>()
            .Produces<CozinhaErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);
    }

    private static void MapEstacao(IEndpointRouteBuilder app)
    {
        // SSE: "resync" when it opens, then "trabalho" for each paper that comes up. The stream only announces; the paper is handed out by the route below, to one station.
        app.MapGet("/cozinha/estacao/fluxo", async (Guid impressoraId, Guid estacaoId, HttpContext http, RequestContextAccessor request, ImpressaoDePreparo impressao, FluxoOptions options, ISessionSource sessions, IPermissaoDaCozinha permissoes, IClock relogio, CancellationToken cancellationToken) =>
            {
                if (await impressao.EscutarAsync(request, impressoraId, estacaoId, presente: true, cancellationToken) is null)
                {
                    return Erro(ResultadoDeImpressao.NaoEncontrado);
                }

                var anunciados = new HashSet<TrabalhoNaEstacao>();
                var presencaEm = relogio.UtcNow;
                var emUso = true;
                async Task<IReadOnlyList<TrabalhoNaEstacao>> NovosAsync(CancellationToken ct)
                {
                    var agora = relogio.UtcNow;
                    var presente = agora - presencaEm >= ImpressaoDePreparo.Presenca;
                    presencaEm = presente ? agora : presencaEm;
                    var lidos = await impressao.EscutarAsync(request, impressoraId, estacaoId, presente, ct);
                    emUso = lidos is not null;
                    var novos = (lidos ?? []).Where(t => !anunciados.Contains(t)).ToList();
                    anunciados = [.. lidos ?? []];
                    return novos;
                }

                return await Sse.TransmitirAsync(
                    http,
                    request,
                    options,
                    sessions,
                    async ct => emUso && await permissoes.PodeAsync(request, CozinhaPermissions.VerFila, ct),
                    async ct => Sse.Evento("resync", new ResyncDaEstacaoDto([.. (await NovosAsync(ct)).Select(Dto)])),
                    async ct => string.Concat((await NovosAsync(ct)).Select(t => Sse.Evento("trabalho", Dto(t)))),
                    cancellationToken);
            })
            .WithName("streamEstacaoDeImpressao")
            .RequireSession()
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<string>(StatusCodes.Status200OK, Sse.ContentType)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound);

        app.MapPost("/cozinha/estacao/trabalhos/{trabalhoId:guid}/retirar", async (Guid trabalhoId, RetirarTrabalhoRequest body, RequestContextAccessor request, ImpressaoDePreparo impressao, CancellationToken cancellationToken) =>
            {
                var (resultado, trabalho) = await impressao.RetirarAsync(request, trabalhoId, body.EstacaoId, cancellationToken);
                return trabalho is { } t
                    ? Results.Ok(new PapelDto(t.Id, t.Tentativa, t.Largura, RegrasDeImpressao.Colunas(t.Largura), [.. RegrasDeImpressao.Ler(t.Conteudo, t.Tentativa).Select(l => new LinhaDoPapelDto(l.Texto, l.Grande))]))
                    : Erro(resultado);
            })
            .WithName("retirarTrabalhoDeImpressao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces<PapelDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);

        app.MapPost("/cozinha/estacao/trabalhos/{trabalhoId:guid}/confirmar", async (Guid trabalhoId, ConfirmarTrabalhoRequest body, RequestContextAccessor request, ImpressaoDePreparo impressao, CancellationToken cancellationToken) =>
                await impressao.ConfirmarAsync(request, trabalhoId, body.EstacaoId, body.Tentativa, cancellationToken) is var r && r == ResultadoDeImpressao.Ok ? Results.NoContent() : Erro(r))
            .WithName("confirmarTrabalhoDeImpressao")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(CozinhaPermissions.VerFila)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<CozinhaErro>(StatusCodes.Status404NotFound)
            .Produces<CozinhaErro>(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> SalvarAsync(Guid? impressoraId, SalvarImpressoraRequest body, RequestContextAccessor request, GestaoDeImpressoras impressoras, IClock relogio, CancellationToken cancellationToken)
    {
        var r = await impressoras.SalvarAsync(request, impressoraId, new DadosDaImpressora(body.Nome, body.Largura, body.PracaIds, body.Ativa), cancellationToken);
        return r.Resultado switch
        {
            ResultadoDeImpressora.Ok => Results.Json(Dto(r.Impressora!, relogio.UtcNow), statusCode: impressoraId is null ? StatusCodes.Status201Created : StatusCodes.Status200OK),
            ResultadoDeImpressora.Invalido => Results.Json(new CozinhaErro("invalido"), statusCode: StatusCodes.Status400BadRequest),
            ResultadoDeImpressora.NaoEncontrada => Results.Json(new CozinhaErro("nao-encontrada"), statusCode: StatusCodes.Status404NotFound),
            _ => Results.Json(new CozinhaErro("em-uso"), statusCode: StatusCodes.Status409Conflict),
        };
    }

    private static ImpressoraDto Dto(ImpressoraDaUnidade i, DateTimeOffset agora) => new(
        i.Impressora.Id,
        i.Impressora.Nome,
        i.Impressora.Largura,
        i.Impressora.Ativa,
        [.. i.Impressora.Pracas],
        i.EstacaoVistaEm is { } vista && agora - vista <= ImpressaoDePreparo.Conectada,
        i.UltimaImpressaoEm);

    private static FalhaDeImpressaoDto Dto(FalhaDeImpressao f) => new(f.Papel.TrabalhoId, f.Papel.PedidoId, f.ImpressoraNome, f.PracaNome, f.Comanda.Numero, f.Comanda.Identificacao, f.Comanda.MesaIdentificacao, f.Papel.EnfileiradoEm);

    private static TrabalhoNaEstacaoDto Dto(TrabalhoNaEstacao t) => new(t.Id, t.Tentativa);

    private static IResult Erro(ResultadoDeImpressao r) => r switch
    {
        ResultadoDeImpressao.NaoEncontrado => Results.Json(new CozinhaErro("nao-encontrada"), statusCode: StatusCodes.Status404NotFound),
        ResultadoDeImpressao.Desligada => Results.Json(new CozinhaErro("impressao-desligada"), statusCode: StatusCodes.Status409Conflict),
        ResultadoDeImpressao.SemImpressora => Results.Json(new CozinhaErro("sem-impressora"), statusCode: StatusCodes.Status409Conflict),
        ResultadoDeImpressao.JaImpresso => Results.Json(new CozinhaErro("ja-impresso"), statusCode: StatusCodes.Status409Conflict),
        _ => Results.Json(new CozinhaErro("de-outra-estacao"), statusCode: StatusCodes.Status409Conflict),
    };
}
