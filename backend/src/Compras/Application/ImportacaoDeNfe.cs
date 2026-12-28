using System.Text.Json.Nodes;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Compras.Application;

/// <summary>What was chosen before for one product code of one supplier. <paramref name="InsumoId"/> null: ignored. <paramref name="Fator"/>: quantity typed per unit of the note.</summary>
public sealed record Casamento(string Codigo, Guid? InsumoId, string? Medida, decimal? Fator);

/// <summary>An imported note that still holds its access key: its purchase was neither cancelled nor reversed.</summary>
public sealed record NotaImportada(Guid CompraId, long NumeroDaCompra, Guid ChaveDoPedido);

public sealed record NotaGuardada(Guid Id, string ChaveDeAcesso, long Numero, Guid CompraId, Guid ChaveDoPedido, Guid UsuarioId, DateTimeOffset Quando);

/// <summary>Port: the imported notes and the remembered matching of the current organization. Runs inside a unit of work.</summary>
public interface INotaStore
{
    /// <summary>Until the unit of work ends, other imports of this access key wait.</summary>
    Task TravarChaveAsync(Guid organizationId, string chaveDeAcesso, CancellationToken cancellationToken);

    Task<NotaImportada?> AtivaAsync(Guid organizationId, string chaveDeAcesso, CancellationToken cancellationToken);

    Task InserirAsync(Guid organizationId, NotaGuardada nota, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, Casamento>> CasamentosAsync(Guid organizationId, Guid fornecedorId, CancellationToken cancellationToken);

    Task LembrarAsync(Guid organizationId, Guid fornecedorId, IReadOnlyList<Casamento> casamentos, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Port: the original files, kept as they arrived. Runs inside a unit of work.</summary>
public interface IArquivosDeNota
{
    Task GuardarAsync(Guid organizationId, Guid notaId, byte[] conteudo, CancellationToken cancellationToken);

    /// <summary>The original files of the active notes imported in [<paramref name="desde"/>, <paramref name="ate"/>) for purchases of the given units, oldest first (the accountant package, F4-0316).</summary>
    Task<IReadOnlyList<NotaComArquivo>> DoPeriodoAsync(Guid organizationId, IReadOnlyList<Guid> unidades, DateTimeOffset desde, DateTimeOffset ate, CancellationToken cancellationToken);
}

/// <summary>An imported note with its file exactly as it arrived.</summary>
public sealed record NotaComArquivo(Guid NotaId, string ChaveDeAcesso, long Numero, Guid UnidadeId, ReadOnlyMemory<byte> Conteudo);

/// <summary>One note line with what the system suggests for it. <paramref name="CasadoPor"/>: lembrado, codigo-de-barras, nome or null.</summary>
public sealed record SugestaoDaNota(ItemDaNota Item, Guid? InsumoId, decimal? Quantidade, string? Medida, string? CasadoPor, bool Ignorado);

public sealed record NotaParaConferir(NotaLida Nota, Fornecedor? Fornecedor, long? JaImportadaNaCompra, IReadOnlyList<SugestaoDaNota> Itens, IReadOnlyList<CompraRegistrada> Pendentes);

/// <summary>The choice for one line of the note. <paramref name="InsumoId"/> null: it does not enter the stock.</summary>
public sealed record EscolhaDaNota(int Linha, Guid? InsumoId, decimal? Quantidade = null, string? Medida = null);

/// <summary>
/// <paramref name="CompraId"/>: the scheduled purchase the note delivers; null: a new purchase of <paramref name="Tipo"/> (vista or prazo). Values always come from the file.
/// </summary>
public sealed record PedidoDeImportacao(Guid Chave, IReadOnlyList<EscolhaDaNota>? Itens, Guid? CompraId = null, string? Tipo = null, DateOnly? VenceEm = null, string? Observacao = null);

public enum RecusaDaImportacao
{
    JaImportada,

    FornecedorNaoCadastrado,

    /// <summary>The scheduled purchase is of another supplier, or the note brings an item it does not have.</summary>
    ItemForaDaCompra,

    /// <summary>The quantity cannot be written in the measure of the purchase line with three decimals.</summary>
    QuantidadeNaoCabe,
}

/// <summary>When <paramref name="Arquivo"/> or <paramref name="Recusa"/> is set, or <paramref name="Compra"/> is null, nothing was written.</summary>
public sealed record RespostaDaImportacao(RecusaDaNota? Arquivo = null, RecusaDaImportacao? Recusa = null, ResultadoDaCompra Resultado = ResultadoDaCompra.Ok, ComprasComNomes? Compra = null);

/// <summary>
/// Import of an NF-e in two steps: read (writes nothing) and confirm. Confirming reads the file again, buys or receives through <see cref="GestaoDeCompras"/>, keeps the note, its file and the
/// choices, and audits, all in ONE unit of work.
/// </summary>
public sealed class ImportacaoDeNfe(
    IUnitOfWork unitOfWork,
    GestaoDeCompras compras,
    IFornecedorStore fornecedores,
    INotaStore notas,
    IArquivosDeNota arquivos,
    CatalogoDeInsumos insumos,
    IAuditLog audit,
    IPermissaoDeCompras permissoes,
    IClock clock)
{
    public async Task<(RecusaDaNota? Recusa, NotaParaConferir? Nota)> LerAsync(IRequestContext request, byte[] arquivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (recusa, nota) = LeitorDeNfe.Ler(arquivo);
        if (nota is null)
        {
            return (recusa, null);
        }

        var org = request.Organization.OrganizationId;
        return (null, await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var fornecedor = await FornecedorAsync(org, nota.Cnpj, ct);
                var lembrados = fornecedor is null ? new Dictionary<string, Casamento>() : await notas.CasamentosAsync(org, fornecedor.Id, ct);
                var catalogo = await insumos.TodosAsync(request, ct);
                var ativa = await notas.AtivaAsync(org, nota.ChaveDeAcesso, ct);
                List<SugestaoDaNota> itens = [.. nota.Itens.Select(i => Sugerir(i, lembrados, catalogo))];
                var daNota = itens.Select(i => i.InsumoId).OfType<Guid>().ToHashSet();

                // The one with most of the items of the note first: it is the one the screen offers.
                IReadOnlyList<CompraRegistrada> pendentes = fornecedor is null
                    ? []
                    : [.. (await compras.ListarAsync(request, null, fornecedor.Id, ct)).Itens
                        .Where(c => c.Situacao is Compra.Aguardando or Compra.Parcial)
                        .OrderByDescending(c => c.Itens.Where(i => i.QuantidadeRecebida < i.QuantidadeNaBase).Select(i => i.InsumoId).Distinct().Count(daNota.Contains))];
                return new NotaParaConferir(nota, fornecedor, ativa?.NumeroDaCompra, itens, pendentes);
            },
            cancellationToken));
    }

    public async Task<RespostaDaImportacao> ImportarAsync(IRequestContext request, byte[] arquivo, PedidoDeImportacao pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        var (recusa, nota) = LeitorDeNfe.Ler(arquivo);
        if (nota is null)
        {
            return new RespostaDaImportacao(Arquivo: recusa);
        }

        // Every line of the note was conferred, once.
        if (pedido.Chave == Guid.Empty
            || pedido.Itens is not { } escolhas
            || escolhas.Any(e => e is null)
            || !escolhas.Select(e => e.Linha).Order().SequenceEqual(nota.Itens.Select(i => i.Linha))
            || escolhas.All(e => e.InsumoId is null)
            || pedido.Tipo is not (null or Compra.AVista or Compra.APrazo))
        {
            return Invalida();
        }

        return await unitOfWork.ExecuteAsync(request, ct => GravarAsync(request, nota, arquivo, pedido, ct), cancellationToken);
    }

    private async Task<RespostaDaImportacao> GravarAsync(IRequestContext request, NotaLida nota, byte[] arquivo, PedidoDeImportacao pedido, CancellationToken ct)
    {
        var org = request.Organization.OrganizationId;
        if (!await permissoes.PodeAsync(request, pedido.CompraId is null ? ComprasPermissions.Criar : ComprasPermissions.Receber, ct))
        {
            return new RespostaDaImportacao(Resultado: ResultadoDaCompra.Negado);
        }

        await notas.TravarChaveAsync(org, nota.ChaveDeAcesso, ct);
        if (await notas.AtivaAsync(org, nota.ChaveDeAcesso, ct) is { } ativa)
        {
            return ativa.ChaveDoPedido == pedido.Chave && await compras.AcharAsync(request, ativa.CompraId, ct) is { } feita
                ? new RespostaDaImportacao(Resultado: ResultadoDaCompra.Repetida, Compra: feita)
                : new RespostaDaImportacao(Recusa: RecusaDaImportacao.JaImportada);
        }

        if (await FornecedorAsync(org, nota.Cnpj, ct) is not { } fornecedor)
        {
            return new RespostaDaImportacao(Recusa: RecusaDaImportacao.FornecedorNaoCadastrado);
        }

        var catalogo = await insumos.TodosAsync(request, ct);
        var linhas = new List<(LinhaPedida Linha, decimal NaBase)>();
        var lembrar = new Dictionary<string, Casamento>(StringComparer.Ordinal);
        foreach (var escolha in pedido.Itens!)
        {
            var item = nota.Itens[escolha.Linha - 1];
            if (escolha.InsumoId is not { } insumoId)
            {
                lembrar[item.Codigo] = new Casamento(item.Codigo, null, null, null);
                continue;
            }

            if (escolha.Quantidade is not { } quantidade || !catalogo.TryGetValue(insumoId, out var insumo) || insumo.NaBase(quantidade, escolha.Medida) is not { } naBase)
            {
                return Invalida();
            }

            var medida = string.IsNullOrWhiteSpace(escolha.Medida) ? null : escolha.Medida.Trim();
            linhas.Add((new LinhaPedida(insumoId, quantidade, medida, item.ValorCentavos), naBase));
            var fator = Math.Round(quantidade / item.Quantidade, 6);
            lembrar[item.Codigo] = new Casamento(item.Codigo, insumoId, medida, fator is > 0 and <= 1_000_000 ? fator : null);
        }

        RespostaDaCompra resposta;
        if (pedido.CompraId is { } compraId)
        {
            if (await compras.AcharAsync(request, compraId, ct) is not { } achada)
            {
                return new RespostaDaImportacao(Resultado: ResultadoDaCompra.NaoEncontrado);
            }

            var (falha, recebidas) = NasLinhasDaCompra(achada.Itens[0], fornecedor.Id, linhas);
            if (falha is not null)
            {
                return new RespostaDaImportacao(Recusa: falha);
            }

            var observacao = string.IsNullOrWhiteSpace(pedido.Observacao) ? $"NF-e {nota.Numero}" : pedido.Observacao;
            resposta = await compras.ReceberAsync(request, compraId, new PedidoDeRecebimento(pedido.Chave, recebidas, observacao), ct);
        }
        else
        {
            resposta = await compras.RegistrarAsync(request, new PedidoDeCompra(fornecedor.Id, [.. linhas.Select(l => l.Linha)], pedido.Chave, pedido.Tipo ?? Compra.AVista, VenceEm: pedido.VenceEm), ct);
        }

        if (resposta.Resultado != ResultadoDaCompra.Ok)
        {
            // Repeated: the key was already used for something without this note.
            return new RespostaDaImportacao(Resultado: resposta.Resultado == ResultadoDaCompra.Repetida ? ResultadoDaCompra.ChaveReutilizada : resposta.Resultado);
        }

        var gravada = resposta.Compra!.Itens[0];
        var guardada = new NotaGuardada(EntityId.New().Value, nota.ChaveDeAcesso, nota.Numero, gravada.Id, pedido.Chave, request.UserId, clock.UtcNow);
        await notas.InserirAsync(org, guardada, ct);
        await arquivos.GuardarAsync(org, guardada.Id, arquivo, ct);
        await notas.LembrarAsync(org, fornecedor.Id, [.. lembrar.Values], guardada.Quando, ct);
        await audit.RecordAsync(
            request,
            new AuditEntry
            {
                Action = ComprasAuditActions.ImportarNfe,
                ObjectType = "compra",
                ObjectId = gravada.Id.ToString("D"),
                After = new JsonObject
                {
                    ["notaId"] = guardada.Id.ToString("D"),
                    ["numeroDaNota"] = nota.Numero,
                    ["acesso"] = nota.ChaveDeAcesso,
                    ["totalDaNotaCentavos"] = nota.TotalCentavos,
                    ["itensIgnorados"] = pedido.Itens.Count(e => e.InsumoId is null),
                },
            },
            ct);
        return new RespostaDaImportacao(Compra: resposta.Compra);
    }

    /// <summary>The note quantities as receipts of the purchase lines, each in the measure its line was bought in.</summary>
    private static (RecusaDaImportacao? Falha, List<LinhaRecebida> Linhas) NasLinhasDaCompra(CompraRegistrada compra, Guid fornecedorId, List<(LinhaPedida Linha, decimal NaBase)> linhas)
    {
        var recebidas = new List<LinhaRecebida>();
        if (compra.FornecedorId != fornecedorId)
        {
            return (RecusaDaImportacao.ItemForaDaCompra, recebidas);
        }

        foreach (var grupo in linhas.GroupBy(l => l.Linha.InsumoId))
        {
            var doInsumo = compra.Itens.Where(i => i.InsumoId == grupo.Key).ToList();
            if (doInsumo.Count == 0)
            {
                return (RecusaDaImportacao.ItemForaDaCompra, recebidas);
            }

            var alvo = doInsumo.FirstOrDefault(i => i.QuantidadeRecebida < i.QuantidadeNaBase) ?? doInsumo[0];
            var naMedida = grupo.Sum(l => l.NaBase) * alvo.Quantidade / alvo.QuantidadeNaBase;
            if (decimal.Round(naMedida, 3) != naMedida)
            {
                return (RecusaDaImportacao.QuantidadeNaoCabe, recebidas);
            }

            recebidas.Add(new LinhaRecebida(alvo.Linha, naMedida, grupo.Sum(l => l.Linha.ValorTotalCentavos)));
        }

        return (null, recebidas);
    }

    private static SugestaoDaNota Sugerir(ItemDaNota item, IReadOnlyDictionary<string, Casamento> lembrados, IReadOnlyDictionary<Guid, InsumoDoCatalogo> catalogo)
    {
        if (lembrados.TryGetValue(item.Codigo, out var lembrado))
        {
            if (lembrado.InsumoId is not { } id)
            {
                return new SugestaoDaNota(item, null, null, null, "lembrado", true);
            }

            if (catalogo.TryGetValue(id, out var escolhido) && escolhido.Ativo)
            {
                return new SugestaoDaNota(item, id, lembrado.Fator is { } f ? Math.Round(item.Quantidade * f, 3) : null, lembrado.Medida, "lembrado", false);
            }
        }

        var ativos = catalogo.Values.Where(i => i.Ativo).ToList();
        var porCodigo = item.CodigoDeBarras is null ? null : ativos.Find(i => i.CodigoDeBarras == item.CodigoDeBarras);
        var insumo = porCodigo ?? ativos.Find(i => string.Equals(i.Nome, item.Descricao, StringComparison.OrdinalIgnoreCase));
        if (insumo is null)
        {
            return new SugestaoDaNota(item, null, null, null, null, false);
        }

        var unidade = item.Unidade.ToUpperInvariant() switch
        {
            "KG" => "kg",
            "G" => "g",
            "L" or "LT" => "L",
            "ML" => "ml",
            "UN" or "UND" => "un",
            _ => item.Unidade,
        };
        var serve = insumo.NaBase(1, unidade) is not null;
        return new SugestaoDaNota(item, insumo.Id, serve ? Math.Round(item.Quantidade, 3) : null, serve ? unidade : null, porCodigo is null ? "nome" : "codigo-de-barras", false);
    }

    private async Task<Fornecedor?> FornecedorAsync(Guid org, string cnpj, CancellationToken ct) =>
        (await fornecedores.ListarAsync(org, ct)).FirstOrDefault(f => f.Cnpj == cnpj);

    private static RespostaDaImportacao Invalida() => new(Resultado: ResultadoDaCompra.Invalido);
}
