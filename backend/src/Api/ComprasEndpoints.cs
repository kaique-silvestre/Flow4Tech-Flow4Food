using System.Globalization;
using System.Text.Json.Serialization;
using Flow4Tech.Compras.Application;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;

namespace Flow4Tech.Api;

/// <summary><c>DiasDeEntrega</c>: 0 Sunday to 6 Saturday. <c>HorarioLimite</c>: "HH:mm", the unit's local time; null: the whole day. <c>AntecedenciaDias</c> counts back from the delivery (0: the same day).</summary>
internal sealed record RotinaDoFornecedorDto(List<int> DiasDeEntrega, string? HorarioLimite, int AntecedenciaDias, string? CondicaoDePagamento, bool MostraPrecosNoPedido);

/// <summary>The next deadline, on the calendar of the active unit: order by <c>PedirAte</c> (<c>EmDias</c> days from today, until <c>HorarioLimite</c> when there is one) to receive on <c>EntregaEm</c>.</summary>
internal sealed record ProximoPedidoDto(DateTimeOffset PrazoEm, DateOnly PedirAte, string? HorarioLimite, int EmDias, DateOnly EntregaEm);

/// <summary><c>ProximoPedido</c> is null for an inactive supplier and for one without delivery days.</summary>
internal sealed record FornecedorDto(Guid Id, string Nome, string? Cnpj, string? Contato, string? Telefone, string? Email, bool Ativo, int Versao, List<Guid> InsumoIds, RotinaDoFornecedorDto Rotina, ProximoPedidoDto? ProximoPedido);

internal sealed record RotinaDoFornecedorRequest(List<int>? DiasDeEntrega = null, string? HorarioLimite = null, int? AntecedenciaDias = null, string? CondicaoDePagamento = null, bool MostraPrecosNoPedido = false);

/// <summary><c>Origem</c>: escolhido, unico (nobody chose, only one active supplier brings it), varios (no preferred one) or nenhum. The supplier is null in the last two.</summary>
internal sealed record FornecedorPreferidoDto(string Origem, Guid? FornecedorId, string? Fornecedor);

/// <summary>Null clears the choice.</summary>
internal sealed record PreferirFornecedorRequest([property: JsonRequired] Guid? FornecedorId);

/// <summary><c>Ativo</c> and <c>Versao</c> only matter when changing an existing supplier. Without <c>Rotina</c> a change keeps the stored one.</summary>
internal sealed record SalvarFornecedorRequest(string? Nome, string? Cnpj = null, string? Contato = null, string? Telefone = null, string? Email = null, List<Guid>? InsumoIds = null, bool Ativo = true, int Versao = 0, RotinaDoFornecedorRequest? Rotina = null);

/// <summary><c>Medida</c>: blank for the base unit, kg, L or the name of a package. <c>ValorTotalCentavos</c> is what the whole line cost.</summary>
internal sealed record ItemDaCompraRequest([property: JsonRequired] Guid InsumoId, [property: JsonRequired] decimal Quantidade, [property: JsonRequired] long ValorTotalCentavos, string? Medida = null);

/// <summary>
/// <c>Tipo</c>: vista (default, paid and received now), prazo (received now, paid on <c>VenceEm</c>) or agendada (arrives at <c>PrevistoPara</c>; <c>VenceEm</c> optional). <c>Chave</c> makes a repeat harmless.
/// </summary>
internal sealed record RegistrarCompraRequest([property: JsonRequired] Guid FornecedorId, [property: JsonRequired] Guid Chave, List<ItemDaCompraRequest>? Itens = null, string? Tipo = null, DateTimeOffset? PrevistoPara = null, DateOnly? VenceEm = null);

/// <summary><c>Quantidade</c> in the measure of the line. <c>ValorTotalCentavos</c> is what was charged for it; null: the ordered price.</summary>
internal sealed record ItemRecebidoRequest([property: JsonRequired] int Linha, [property: JsonRequired] decimal Quantidade, long? ValorTotalCentavos = null);

/// <summary>
/// <c>Observacao</c> is required when more than ordered arrived or <c>Encerrar</c> leaves something out. <c>Chave</c> names this receipt. <c>Versao</c>: of the purchase the lines were read from; changed meanwhile: 409.
/// </summary>
internal sealed record ReceberCompraRequest([property: JsonRequired] Guid Chave, List<ItemRecebidoRequest>? Itens = null, string? Observacao = null, bool Encerrar = false, int? Versao = null);

internal sealed record MotivoDaCompraRequest([property: JsonRequired] string Motivo);

/// <summary><c>Medida</c> as in a purchase. <c>ValorTotalCentavos</c> null: worked out from the last price of the item; never bought: no price, to be said when it arrives.</summary>
internal sealed record ItemDoPedidoRequest([property: JsonRequired] Guid InsumoId, [property: JsonRequired] decimal Quantidade, string? Medida = null, long? ValorTotalCentavos = null);

/// <summary>A draft. <c>Chave</c> makes a repeat harmless. <c>Observacao</c>: for the supplier, printed in the order.</summary>
internal sealed record CriarPedidoRequest([property: JsonRequired] Guid FornecedorId, [property: JsonRequired] Guid Chave, List<ItemDoPedidoRequest>? Itens = null, DateTimeOffset? PrevistoPara = null, DateOnly? VenceEm = null, string? Observacao = null);

/// <summary>All the contents, changed from <c>Versao</c>.</summary>
internal sealed record AlterarPedidoRequest([property: JsonRequired] int Versao, List<ItemDoPedidoRequest>? Itens = null, DateTimeOffset? PrevistoPara = null, DateOnly? VenceEm = null, string? Observacao = null);

/// <summary>The version of the order the person was looking at.</summary>
internal sealed record VersaoDoPedidoRequest([property: JsonRequired] int Versao);

/// <summary><c>ValorTotalCentavos</c> is null without <c>compra:ver-precos</c>. <c>SemPreco</c>: a line of an order without a price; receiving it needs the value charged.</summary>
internal sealed record ItemDaCompraDto(int Linha, Guid InsumoId, string Insumo, string UnidadeBase, decimal Quantidade, string? Medida, decimal QuantidadeNaBase, long? ValorTotalCentavos, bool EntrouNoEstoque, decimal QuantidadeRecebidaNaBase, long? ValorRecebidoCentavos, bool SemPreco);

internal sealed record ItemRecebidoDaCompraDto(int Linha, decimal QuantidadeNaBase, long? ValorCentavos);

internal sealed record RecebimentoDaCompraDto(string Quem, DateTimeOffset Quando, string? Observacao, bool Encerrou, List<ItemRecebidoDaCompraDto> Itens);

/// <summary>
/// <c>Situacao</c>: rascunho, aguardando, parcial, recebida, cancelada or estornada. <c>TotalCentavos</c> is what was ordered, <c>RecebidoCentavos</c> what came in.
/// <c>Pedido</c>: rascunho, enviado or confirmado; null: not an order to the supplier. A draft with <c>EnviadoEm</c> changed after it was sent.
/// </summary>
internal sealed record CompraDto(Guid Id, long Numero, Guid FornecedorId, string Fornecedor, string Tipo, string Situacao, string Quem, DateTimeOffset Quando, long? TotalCentavos, List<ItemDaCompraDto> Itens, DateTimeOffset? PrevistoPara, DateOnly? VenceEm, long? RecebidoCentavos, string? MotivoDoFim, List<RecebimentoDaCompraDto> Recebimentos, string? Pedido, int Versao, DateTimeOffset? EnviadoEm, string? Observacao);

/// <summary><c>PrecoCentavos</c> is per <c>Por</c> (un, kg or L).</summary>
internal sealed record PrecoPagoDto(long Numero, Guid FornecedorId, string Fornecedor, Guid InsumoId, string Insumo, DateTimeOffset Quando, decimal QuantidadeNaBase, long ValorCentavos, long PrecoCentavos, string Por);

/// <summary>Prices per <c>Por</c> (un, kg or L). <c>MediaCentavos</c>: the earlier purchases of the same supplier, up to 180 days before the last one.</summary>
internal sealed record AumentoDePrecoDto(Guid InsumoId, string Insumo, Guid FornecedorId, string Fornecedor, long MediaCentavos, long UltimoCentavos, string Por, decimal VariacaoPercentual, long Numero, DateTimeOffset Quando);

/// <summary>What rose more than <c>LimitePercentual</c>, the biggest rise first.</summary>
internal sealed record AumentosDePrecoDto(int LimitePercentual, List<AumentoDePrecoDto> Itens);

/// <summary><c>VariacaoPercentual</c> is null on the first purchase; <c>MelhorPreco</c> only when another supplier charges more.</summary>
internal sealed record FornecedorNoRankingDto(Guid FornecedorId, string Fornecedor, long UltimoCentavos, long MenorCentavos, string Por, decimal? VariacaoPercentual, int Compras, DateTimeOffset Quando, bool MelhorPreco);

/// <summary>Newest first. <c>Proxima</c> goes in <c>antes</c> to read the older ones.</summary>
internal sealed record ListaDeComprasDto(List<CompraDto> Compras, long? Proxima);

/// <summary>An open purchase that brings the item; <c>QuantidadeNaBase</c> is what is still to arrive. <c>Rascunho</c>: the supplier has not received the order yet.</summary>
internal sealed record CompraAChegarDto(Guid CompraId, long Numero, DateTimeOffset? PrevistoPara, decimal QuantidadeNaBase, bool Rascunho);

/// <summary>
/// An item below the minimum. <c>DuraDias</c>: whole days the stock lasts (0: less than one), null without recent consumption. The suggestion is <c>Quantidade</c> of <c>Medida</c> (null: the base unit);
/// it already discounts <c>AChegar</c> and is null when that covers what is missing.
/// </summary>
internal sealed record ItemAPedirDto(Guid InsumoId, string Insumo, string UnidadeBase, decimal Disponivel, decimal Minimo, int? DuraDias, decimal? Quantidade, string? Medida, decimal? QuantidadeNaBase, List<CompraAChegarDto> AChegar);

internal sealed record APedirDoFornecedorDto(Guid FornecedorId, string Fornecedor, ProximoPedidoDto? ProximoPedido, List<ItemAPedirDto> Itens);

/// <summary><c>Fornecedores</c>: the first deadline first. <c>SemFornecedor</c>: items without a preferred supplier. <c>JaPedidos</c>: nothing to do, the open purchases cover them.</summary>
internal sealed record APedirDto(List<APedirDoFornecedorDto> Fornecedores, List<ItemAPedirDto> SemFornecedor, List<ItemAPedirDto> JaPedidos);

internal sealed record ComprasErro(string Codigo);

internal static class ComprasEndpoints
{
    private const long Body = 32 * 1024;

    public static void MapCompras(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/compras/fornecedores", async (RequestContextAccessor request, GestaoDeFornecedores fornecedores, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken) =>
            {
                var (agora, fuso) = await RelogioAsync(request, agenda, clock, cancellationToken);
                return Results.Ok((await fornecedores.ListarAsync(request, cancellationToken)).Select(f => Dto(f, agora, fuso)).ToList());
            })
            .WithName("listFornecedores")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<List<FornecedorDto>>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/compras/fornecedores", async (SalvarFornecedorRequest body, RequestContextAccessor request, GestaoDeFornecedores fornecedores, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken) =>
            {
                var (agora, fuso) = await RelogioAsync(request, agenda, clock, cancellationToken);
                var r = await fornecedores.CriarAsync(request, Dados(body), cancellationToken);
                return r.Resultado == ResultadoDoFornecedor.Ok ? Results.Json(Dto(r.Fornecedor!, agora, fuso), statusCode: StatusCodes.Status201Created) : Erro(r.Resultado);
            })
            .WithName("criarFornecedor")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.GerenciarFornecedores)
            .Produces<FornecedorDto>(StatusCodes.Status201Created)
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapPut("/compras/fornecedores/{id:guid}", async (Guid id, SalvarFornecedorRequest body, RequestContextAccessor request, GestaoDeFornecedores fornecedores, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken) =>
            {
                var (agora, fuso) = await RelogioAsync(request, agenda, clock, cancellationToken);
                var r = await fornecedores.AlterarAsync(request, id, Dados(body), body.Versao, cancellationToken);
                return r.Resultado == ResultadoDoFornecedor.Ok ? Results.Ok(Dto(r.Fornecedor!, agora, fuso)) : Erro(r.Resultado);
            })
            .WithName("alterarFornecedor")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.GerenciarFornecedores)
            .Produces<FornecedorDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapGet("/compras/insumos/{insumoId:guid}/fornecedor-preferido", async (Guid insumoId, RequestContextAccessor request, GestaoDeFornecedores fornecedores, CancellationToken cancellationToken) =>
                await fornecedores.PreferidoAsync(request, insumoId, cancellationToken) is { } preferido ? Results.Ok(Dto(preferido)) : Erro(ResultadoDoFornecedor.NaoEncontrado))
            .WithName("lerFornecedorPreferido")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<FornecedorPreferidoDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound);

        app.MapPut("/compras/insumos/{insumoId:guid}/fornecedor-preferido", async (Guid insumoId, PreferirFornecedorRequest body, RequestContextAccessor request, GestaoDeFornecedores fornecedores, CancellationToken cancellationToken) =>
            {
                var r = await fornecedores.PreferirAsync(request, insumoId, body.FornecedorId, cancellationToken);
                return r.Preferido is { } preferido ? Results.Ok(Dto(preferido)) : Erro(r.Resultado);
            })
            .WithName("escolherFornecedorPreferido")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.GerenciarFornecedores)
            .Produces<FornecedorPreferidoDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapGet("/compras", async (long? antes, Guid? fornecedorId, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var lista = await compras.ListarAsync(request, antes, fornecedorId, cancellationToken);
                var nomes = await NomesAsync(request, contas, unitOfWork, cancellationToken);
                return Results.Ok(new ListaDeComprasDto([.. lista.Itens.Select(c => Dto(c, lista, nomes))], lista.Proxima));
            })
            .WithName("listCompras")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<ListaDeComprasDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/compras", async (RegistrarCompraRequest body, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var itens = body.Itens?.Select(i => i is null ? null! : new LinhaPedida(i.InsumoId, i.Quantidade, i.Medida, i.ValorTotalCentavos)).ToList();
                var r = await compras.RegistrarAsync(request, new PedidoDeCompra(body.FornecedorId, itens, body.Chave, body.Tipo ?? Compra.AVista, body.PrevistoPara?.ToUniversalTime(), body.VenceEm), cancellationToken);
                if (r.Compra is not { } feita)
                {
                    return Erro(r.Resultado);
                }

                var dto = Dto(feita.Itens[0], feita, await NomesAsync(request, contas, unitOfWork, cancellationToken));
                return Results.Json(dto, statusCode: r.Resultado == ResultadoDaCompra.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            })
            .WithName("registrarCompra")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.Criar)
            .Produces<CompraDto>(StatusCodes.Status201Created)
            .Produces<CompraDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        Acao(app, "recebimentos", "receberCompra", ComprasPermissions.Receber, (ReceberCompraRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.ReceberAsync(request, id, new PedidoDeRecebimento(body.Chave, body.Itens?.Select(i => i is null ? null! : new LinhaRecebida(i.Linha, i.Quantidade, i.ValorTotalCentavos)).ToList(), body.Observacao, body.Encerrar, body.Versao), ct));
        Acao(app, "cancelamento", "cancelarCompra", ComprasPermissions.Cancelar, (MotivoDaCompraRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.CancelarAsync(request, id, body.Motivo, ct));
        Acao(app, "estorno", "estornarCompra", ComprasPermissions.Cancelar, (MotivoDaCompraRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.EstornarAsync(request, id, body.Motivo, ct));

        app.MapPost("/compras/pedidos", async (CriarPedidoRequest body, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await compras.CriarPedidoAsync(request, body.FornecedorId, Itens(body.Itens), body.Chave, body.PrevistoPara?.ToUniversalTime(), body.VenceEm, body.Observacao, cancellationToken);
                if (r.Compra is not { } feita)
                {
                    return Erro(r.Resultado);
                }

                var dto = Dto(feita.Itens[0], feita, await NomesAsync(request, contas, unitOfWork, cancellationToken));
                return Results.Json(dto, statusCode: r.Resultado == ResultadoDaCompra.Ok ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            })
            .WithName("criarPedidoDeCompra")
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(ComprasPermissions.CriarPedido)
            .Produces<CompraDto>(StatusCodes.Status201Created)
            .Produces<CompraDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        Acao(app, "pedido", "alterarPedidoDeCompra", ComprasPermissions.CriarPedido, (AlterarPedidoRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.AlterarPedidoAsync(request, id, new AlteracaoDoPedido(body.Versao, Itens(body.Itens), body.PrevistoPara?.ToUniversalTime(), body.VenceEm, body.Observacao), ct), HttpMethods.Put);
        Acao(app, "pedido/envio", "enviarPedidoDeCompra", ComprasPermissions.EnviarPedido, (VersaoDoPedidoRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.EnviarPedidoAsync(request, id, body.Versao, ct), sensitive: true);
        Acao(app, "pedido/confirmacao", "confirmarPedidoDeCompra", ComprasPermissions.EnviarPedido, (VersaoDoPedidoRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.ConfirmarPedidoAsync(request, id, body.Versao, ct), sensitive: true);
        Acao(app, "pedido/descarte", "descartarPedidoDeCompra", ComprasPermissions.CriarPedido, (VersaoDoPedidoRequest body, Guid id, GestaoDeCompras compras, IRequestContext request, CancellationToken ct) =>
            compras.DescartarPedidoAsync(request, id, body.Versao, ct));

        app.MapGet("/compras/{id:guid}/pedido/pdf", async (Guid id, RequestContextAccessor request, GestaoDeCompras compras, ContextoDaSessao contexto, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken) =>
            {
                var r = await compras.ParaOFornecedorAsync(request, id, cancellationToken);
                if (r.Compra is not { } pedido)
                {
                    return Erro(r.Resultado);
                }

                if (await contexto.LerAsync(request, cancellationToken) is not { } casa)
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                var (_, fuso) = await RelogioAsync(request, agenda, clock, cancellationToken);
                return Results.Bytes(PdfDoPedido.Gerar(pedido, casa.Organizacao, casa.Unidade, fuso), "application/pdf", $"pedido-{pedido.Itens[0].Numero}.pdf");
            })
            .WithName("baixarPdfDoPedidoDeCompra")
            .RequireSession()
            .DenyDuringImpersonation()
            .RequirePermission(ComprasPermissions.VerFornecedores)
            .Produces<byte[]>(StatusCodes.Status200OK, "application/pdf")
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

        app.MapGet("/compras/a-pedir", async (RequestContextAccessor request, ListaAPedir lista, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken) =>
            {
                if (await lista.LerAsync(request, cancellationToken) is not { } itens)
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }

                var (agora, fuso) = await RelogioAsync(request, agenda, clock, cancellationToken);
                return Results.Ok(Dto(itens, agora, fuso));
            })
            .WithName("listAPedir")
            .RequireSession()
            .RequirePermission(ComprasPermissions.Criar)
            .Produces<APedirDto>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/compras/precos", async (Guid? insumoId, Guid? fornecedorId, RequestContextAccessor request, GestaoDeCompras compras, CancellationToken cancellationToken) =>
            {
                if (insumoId is null && fornecedorId is null)
                {
                    return Erro(ResultadoDaCompra.Invalido);
                }

                var h = await compras.PrecosAsync(request, insumoId, fornecedorId, cancellationToken);
                return Results.Ok(h.Itens.Select(p => new PrecoPagoDto(p.Numero, p.FornecedorId, h.Fornecedores[p.FornecedorId], p.InsumoId, h.Insumos[p.InsumoId].Nome, p.Quando, p.QuantidadeNaBase, p.ValorCentavos, CustoMedio.Centavos(p.QuantidadeNaBase, p.ValorCentavos, h.Insumos[p.InsumoId].UnidadeBase) ?? 0, CustoMedio.Por(h.Insumos[p.InsumoId].UnidadeBase))).ToList());
            })
            .WithName("listPrecosDeCompra")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerPrecos)
            .Produces<List<PrecoPagoDto>>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/compras/precos/aumentos", async (RequestContextAccessor request, PrecosDeCompra precos, CancellationToken cancellationToken) =>
            {
                var aumentos = await precos.AumentosAsync(request, cancellationToken);
                return TypedResults.Ok(new AumentosDePrecoDto(aumentos.LimitePercentual, [.. aumentos.Itens.Select(p =>
                {
                    var c = p.Comparacao;
                    return new AumentoDePrecoDto(p.Insumo.Id, p.Insumo.Nome, c.Ultima.FornecedorId, p.Fornecedor, Centavos(c.Media!.Value, p), Centavos(c.Ultima.PorBase, p), CustoMedio.Por(p.Insumo.UnidadeBase), Percentual(c.Variacao!.Value), c.Ultima.Numero, c.Ultima.Quando);
                })]));
            })
            .WithName("listAumentosDePrecoDeCompra")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerPrecos)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapGet("/compras/precos/ranking", async (Guid insumoId, RequestContextAccessor request, PrecosDeCompra precos, CancellationToken cancellationToken) =>
            {
                var ranking = await precos.RankingAsync(request, insumoId, cancellationToken);
                var (menor, maior) = ranking.Count == 0 ? (0, 0) : (ranking[0].Comparacao.Ultima.PorBase, ranking[^1].Comparacao.Ultima.PorBase);
                return TypedResults.Ok(ranking.Select(p =>
                {
                    var c = p.Comparacao;
                    return new FornecedorNoRankingDto(c.Ultima.FornecedorId, p.Fornecedor, Centavos(c.Ultima.PorBase, p), Centavos(c.Menor, p), CustoMedio.Por(p.Insumo.UnidadeBase), c.Variacao is { } v ? Percentual(v) : null, c.Compras, c.Ultima.Quando, menor < maior && c.Ultima.PorBase == menor);
                }).ToList());
            })
            .WithName("rankingDeFornecedoresDoInsumo")
            .RequireSession()
            .RequirePermission(ComprasPermissions.VerPrecos)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }

    /// <summary>A price per base unit in cents per un, kg or L, as the average cost is shown.</summary>
    private static long Centavos(decimal porBase, PrecoComparado preco) =>
        (long)Math.Round(porBase * (preco.Insumo.UnidadeBase == "un" ? 1m : 1000m), MidpointRounding.AwayFromZero);

    private static decimal Percentual(decimal variacao) => Math.Round(variacao, 1, MidpointRounding.AwayFromZero);

    private static void Acao<TBody>(IEndpointRouteBuilder app, string caminho, string nome, string permissao, Func<TBody, Guid, GestaoDeCompras, IRequestContext, CancellationToken, Task<RespostaDaCompra>> agir, string? metodo = null, bool sensitive = false)
        where TBody : class =>
        app.MapMethods($"/compras/{{id:guid}}/{caminho}", [metodo ?? HttpMethods.Post], async (Guid id, TBody body, RequestContextAccessor request, GestaoDeCompras compras, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var r = await agir(body, id, compras, request, cancellationToken);
                return r.Compra is { } feita
                    ? Results.Ok(Dto(feita.Itens[0], feita, await NomesAsync(request, contas, unitOfWork, cancellationToken)))
                    : Erro(r.Resultado);
            })
            .WithName(nome)
            .RequireSession()
            .WithBodyLimit(Body)
            .RequirePermission(permissao, sensitive)
            .Produces<CompraDto>()
            .Produces<ComprasErro>(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces<ComprasErro>(StatusCodes.Status404NotFound)
            .Produces<ComprasErro>(StatusCodes.Status409Conflict);

    private static List<LinhaPedida>? Itens(List<ItemDoPedidoRequest>? itens) =>
        itens?.Select(i => i is null ? null! : new LinhaPedida(i.InsumoId, i.Quantidade, i.Medida, i.ValorTotalCentavos)).ToList();

    /// <summary>The names of the people of the organization: the purchases keep only ids.</summary>
    internal static Task<Dictionary<Guid, string>> NomesAsync(RequestContextAccessor request, IContaStore contas, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(request, async ct => (await contas.ListarAsync(request.Organization.OrganizationId, ct)).ToDictionary(c => c.Id, c => c.Nome), cancellationToken);

    private static DadosDoFornecedor Dados(SalvarFornecedorRequest b) => new(b.Nome, b.Cnpj, b.Contato, b.Telefone, b.Email, b.Ativo, b.InsumoIds)
    {
        Rotina = b.Rotina is { } r ? new RotinaInformada(r.DiasDeEntrega, r.HorarioLimite, r.AntecedenciaDias, r.CondicaoDePagamento, r.MostraPrecosNoPedido) : null,
    };

    /// <summary>Now and the time zone of the active unit: a deadline is judged on its wall clock.</summary>
    private static async Task<(DateTimeOffset Agora, TimeZoneInfo Fuso)> RelogioAsync(RequestContextAccessor request, AgendaDaUnidade agenda, IClock clock, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        return (agora, await agenda.FusoAsync(request.Organization.OrganizationId, request.Organization.UnitId, agora, cancellationToken));
    }

    private static FornecedorDto Dto(Fornecedor f, DateTimeOffset agora, TimeZoneInfo fuso) => new(
        f.Id,
        f.Nome,
        f.Cnpj,
        f.Contato,
        f.Telefone,
        f.Email,
        f.Ativo,
        f.Versao,
        [.. f.InsumoIds],
        new RotinaDoFornecedorDto([.. f.Rotina.Dias], Hora(f.Rotina.HorarioLimite), f.Rotina.AntecedenciaDias, f.Rotina.CondicaoDePagamento, f.Rotina.MostraPrecosNoPedido),
        f.Ativo ? Prazo(f, agora, fuso) : null);

    private static ProximoPedidoDto? Prazo(Fornecedor f, DateTimeOffset agora, TimeZoneInfo fuso) =>
        f.Rotina.Proximo(agora, fuso) is { } p ? new ProximoPedidoDto(p.PrazoEm, p.PedirAte, Hora(p.HorarioLimite), p.EmDias, p.EntregaEm) : null;

    internal static APedirDto Dto(IReadOnlyList<ItemAPedir> itens, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var aPedir = itens.Where(i => i.Sugestao is not null).ToLookup(i => i.De.Fornecedor?.Id);
        return new APedirDto(
            [.. aPedir.Where(g => g.Key is not null)
                .Select(g => (De: g.First().De.Fornecedor!, Itens: g))
                .Select(g => new APedirDoFornecedorDto(g.De.Id, g.De.Nome, Prazo(g.De, agora, fuso), [.. g.Itens.Select(Dto)]))
                .OrderBy(g => g.ProximoPedido?.PrazoEm ?? DateTimeOffset.MaxValue)
                .ThenBy(g => g.Fornecedor, StringComparer.CurrentCultureIgnoreCase)],
            [.. aPedir[null].Select(Dto)],
            [.. itens.Where(i => i.Sugestao is null).Select(Dto)]);
    }

    private static ItemAPedirDto Dto(ItemAPedir i) => new(
        i.Aviso.InsumoId,
        i.Aviso.Nome,
        i.Aviso.UnidadeBase,
        i.Aviso.Disponivel,
        i.Aviso.Limite,
        i.DuraDias,
        i.Sugestao?.Quantidade,
        i.Sugestao?.Medida,
        i.Sugestao?.NaBase,
        [.. i.AChegar.Select(c => new CompraAChegarDto(c.CompraId, c.Numero, c.PrevistoPara, c.Falta, c.Rascunho))]);

    private static string? Hora(TimeOnly? hora) => hora?.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static FornecedorPreferidoDto Dto(FornecedorPreferido p) => new(
        p.Origem switch
        {
            OrigemDoPreferido.Escolhido => "escolhido",
            OrigemDoPreferido.Unico => "unico",
            OrigemDoPreferido.Varios => "varios",
            _ => "nenhum",
        },
        p.Fornecedor?.Id,
        p.Fornecedor?.Nome);

    internal static CompraDto Dto(CompraRegistrada c, ComprasComNomes lista, Dictionary<Guid, string> pessoas) => new(
        c.Id,
        c.Numero,
        c.FornecedorId,
        lista.Fornecedores[c.FornecedorId],
        c.Tipo,
        c.Situacao,
        pessoas.GetValueOrDefault(c.UsuarioId, "Sistema"),
        c.CriadaEm,
        lista.VePrecos ? c.TotalCentavos : null,
        [.. c.Itens.Select(i => new ItemDaCompraDto(i.Linha, i.InsumoId, lista.Insumos[i.InsumoId].Nome, lista.Insumos[i.InsumoId].UnidadeBase, i.Quantidade, i.Medida, i.QuantidadeNaBase, lista.VePrecos ? i.ValorTotalCentavos : null, c.Movimentos.Any(m => m.Linha == i.Linha), i.QuantidadeRecebida, lista.VePrecos ? i.ValorRecebidoCentavos : null, c.SemPreco(i)))],
        c.PrevistoPara,
        c.VenceEm,
        lista.VePrecos ? c.RecebidoCentavos : null,
        c.Fim?.Motivo,
        [.. c.Recebimentos.Select(r => new RecebimentoDaCompraDto(pessoas.GetValueOrDefault(r.UsuarioId, "Sistema"), r.Quando, r.Observacao, r.Encerrou, [.. r.Itens.Select(i => new ItemRecebidoDaCompraDto(i.Linha, i.QuantidadeNaBase, lista.VePrecos ? i.ValorCentavos : null))]))],
        c.Pedido,
        c.Versao,
        c.EnviadoEm,
        c.Observacao);

    private static IResult Erro(ResultadoDoFornecedor resultado)
    {
        var (status, codigo) = resultado switch
        {
            ResultadoDoFornecedor.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDoFornecedor.NomeEmUso => (StatusCodes.Status409Conflict, "nome-em-uso"),
            ResultadoDoFornecedor.CnpjEmUso => (StatusCodes.Status409Conflict, "cnpj-em-uso"),
            ResultadoDoFornecedor.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            ResultadoDoFornecedor.Inativo => (StatusCodes.Status409Conflict, "fornecedor-inativo"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new ComprasErro(codigo), statusCode: status);
    }

    internal static IResult Erro(ResultadoDaCompra resultado)
    {
        if (resultado == ResultadoDaCompra.Negado)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var (status, codigo) = resultado switch
        {
            ResultadoDaCompra.NaoEncontrado => (StatusCodes.Status404NotFound, "nao-encontrado"),
            ResultadoDaCompra.FornecedorInativo => (StatusCodes.Status409Conflict, "fornecedor-inativo"),
            ResultadoDaCompra.InsumoInativo => (StatusCodes.Status409Conflict, "insumo-inativo"),
            ResultadoDaCompra.ChaveReutilizada => (StatusCodes.Status409Conflict, "chave-reutilizada"),
            ResultadoDaCompra.SituacaoNaoPermite => (StatusCodes.Status409Conflict, "situacao-nao-permite"),
            ResultadoDaCompra.JaRecebida => (StatusCodes.Status409Conflict, "ja-recebida"),
            ResultadoDaCompra.VersaoDesatualizada => (StatusCodes.Status409Conflict, "versao-desatualizada"),
            ResultadoDaCompra.ValorNaoInformado => (StatusCodes.Status400BadRequest, "valor-nao-informado"),
            _ => (StatusCodes.Status400BadRequest, "invalido"),
        };
        return Results.Json(new ComprasErro(codigo), statusCode: status);
    }
}
