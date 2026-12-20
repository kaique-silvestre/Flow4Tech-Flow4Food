namespace Flow4Tech.Legado;

/// <summary>What is read from the old database for ONE tenant, as it is (no rule applied). Passwords and tokens are never read.</summary>
internal sealed record DadosDoAntigo(
    long Tenant,
    IReadOnlyList<CategoriaAntiga> Categorias,
    IReadOnlyList<InsumoAntigo> Insumos,
    IReadOnlyList<ProdutoAntigo> Produtos,
    IReadOnlyList<FichaAntiga> Fichas,
    IReadOnlyList<FornecedorAntigo> Fornecedores,
    IReadOnlyList<MetodoAntigo> Metodos,
    IReadOnlyList<GarcomAntigo> Garcons,
    IReadOnlyList<UsuarioAntigo> Usuarios,
    IReadOnlyList<ComandaAntiga> Comandas,
    IReadOnlyList<ItemAntigo> Itens,
    IReadOnlyList<PagamentoAntigo> Pagamentos,
    IReadOnlyList<ComissaoAntiga> Comissoes,
    IReadOnlyList<CompraAntiga> Compras,
    IReadOnlyList<ItemDeCompraAntigo> ItensDeCompra,
    IReadOnlyList<ContaAntiga> Contas,
    int CaixasAbertos);

internal sealed record CategoriaAntiga(long Id, string? Nome, long? PaiId, bool Ativo);

/// <summary>A supply of the old system, with the balance after its newest movement (for the consistency warning).</summary>
/// <param name="SaldoDoUltimoMovimento">The balance after the newest stock movement, or null when the item has none.</param>
internal sealed record InsumoAntigo(long Id, string? Nome, long? CategoriaId, string? Unidade, decimal? CustoMedio, decimal Estoque, bool Ativo, string? Ean, decimal? SaldoDoUltimoMovimento, decimal Reservado);

internal sealed record ProdutoAntigo(long Id, string? Nome, long? CategoriaId, decimal? Preco, bool Ativo);

internal sealed record FichaAntiga(long Id, long ProdutoId, long InsumoId, decimal Quantidade);

internal sealed record FornecedorAntigo(long Id, string? Nome, string? Telefone, string? Email, string? Cnpj, bool Ativo);

internal sealed record MetodoAntigo(long Id, string? Nome, string? Tipo, bool Padrao, bool Ativo);

internal sealed record GarcomAntigo(long Id, string? Nome, bool Ativo);

internal sealed record UsuarioAntigo(long Id, string? Nome, string? Usuario, string? Email, bool Ativo, bool Dono, string? Perfil);

internal sealed record ComandaAntiga(long Id, string Status, decimal? Total, DateTime? Fechamento, long GarcomId, decimal? DescontoPercentual, decimal? DescontoValor);

internal sealed record ItemAntigo(long ComandaId, long ProdutoId, decimal Quantidade, decimal PrecoUnitario, bool Cortesia, bool Cancelado, bool Estornado);

internal sealed record PagamentoAntigo(long ComandaId, long MetodoId, decimal Valor);

internal sealed record ComissaoAntiga(long Id, long GarcomId, long ComandaId, decimal Valor, bool Pago, DateTime Criada, string ComandaStatus, DateTime? ComandaFechamento);

internal sealed record CompraAntiga(long Id, long? FornecedorId, DateOnly Data, string? Nota, decimal Total, string Status, string Tipo, DateOnly? PrevistaRecebimento, DateOnly? RealRecebimento);

internal sealed record ItemDeCompraAntigo(long CompraId, long InsumoId, decimal Quantidade, decimal CustoUnitario, decimal CustoTotal);

internal sealed record ContaAntiga(long Id, long? CompraId, long? FornecedorId, decimal Valor, DateOnly Vencimento, string Status, string? Observacao);
