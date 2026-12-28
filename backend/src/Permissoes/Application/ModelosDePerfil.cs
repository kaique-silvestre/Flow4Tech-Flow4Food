using Flow4Tech.Permissoes.Domain;

namespace Flow4Tech.Permissoes.Application;

/// <summary>
/// A ready-made profile an owner can create in one tap: a key (stable, for the client), the display name and the permissions it carries. <paramref name="Limites"/> are the default limits of
/// some of those permissions (a permission of <paramref name="Permissoes"/> without one is unlimited); the owner edits them later like any rule.
/// </summary>
public sealed record ModeloDePerfil(string Chave, string Nome, IReadOnlyList<string> Permissoes, IReadOnlyList<RegraDeAcesso> Limites);

/// <summary>
/// The model profiles (waiter, cashier, manager, stock keeper, finance; the owner is the factory profile). They are DATA: a list of names and permissions that <see cref="GestaoDePerfis.CriarModelosAsync"/> turns into
/// ordinary custom profiles; nothing reads a profile name afterwards. Permissions of later tickets of the phase are added to these lists as they land (a permission the catalog
/// does not know yet is skipped on creation, so adding it here early is harmless).
/// </summary>
public static class ModelosDePerfil
{
    // Stock keeper (F4-0197, 02d column E): the stock items, with cost. Later stock tickets add their permissions here.
    private static readonly string[] Estoquista = ["estoque:ver", "estoque:ver-custo", "insumo:criar", "insumo:editar", "insumo:desativar", "estoque:entrada-manual", "estoque:registrar-perda", "estoque:consumo-interno", "estoque:alerta-configurar", "estoque:alerta-receber", "estoque:inventario-contar", "estoque:transferir", "cardapio:marcar-indisponivel", "cardapio:ficha-ver", "fornecedor:ver", "fornecedor:gerenciar", "compra:criar", "compra:receber", "compra:ver-precos", "compra:importar-nfe", "pedido-compra:criar", "pedido-compra:enviar", "ia:usar"];

    // Finance (F4-0232, decision of the agent, owner has not confirmed): payables, categories, suppliers' prices, sales and cash reports, the dashboard and commission payout. No salão operation.
    private static readonly string[] Financeiro =
    [
        "conta-pagar:ver", "conta-pagar:criar", "conta-pagar:editar", "conta-pagar:pagar", "conta-pagar:estornar", "conta-pagar:cancelar", "financeiro:categoria-gerenciar", "financeiro:ver",
        "conta-financeira:ver", "conta-financeira:gerenciar", "conta-financeira:lancar", "conta-financeira:transferir",
        "conta-receber:ver", "conta-receber:baixar", "conta-receber:criar",
        "orcamento:ver", "orcamento:gerenciar",
        "fornecedor:ver", "compra:ver-precos", "caixa:ver", "caixa:ver-todos", "pagamento:ver",
        "comissao:ver", "comissao:pagar",
        "relatorio:ver-vendas", "relatorio:ver-caixa", "relatorio:ver-perdas", "relatorio:exportar", "exportacao:executar", "relatorio:ver-resumo-do-dia", "dashboard:ver", "margem:ver", "margem:simular",
        "calendario:ver", "calendario:concluir-tarefa", "evento:ver-resultado",
        "ia:usar",
    ];

    private static readonly string[] Garcom =
    [
        "comanda:abrir", "comanda:ver", "comanda:lancar-item", "comanda:cancelar-item", "comanda:desfazer-rodada", "comanda:transferir-mesa", "comanda:alterar-item", "comanda:renomear", "comanda:alterar-dados", "comanda:transferir-item", "comanda:dividir", "mesa:ver", "produto:ver", "cliente:ver", "cliente:cadastrar", "cliente:vincular",
        "reserva:ver", "reserva:gerenciar", "reserva:chegou",
        "calendario:ver", "calendario:concluir-tarefa",
        "comissao:ver-proprias",
        "cozinha:ver-fila", "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "cardapio:marcar-indisponivel",
    ];

    // Kitchen and bar (F4-0325, column K of the matrix 02d): the queue, the stock it touches and its own calendar and commissions. No comanda, no price, no cash.
    private static readonly string[] Cozinha =
    [
        "cozinha:ver-fila", "cozinha:marcar-preparo", "cozinha:marcar-pronto", "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "cardapio:marcar-indisponivel", "produto:ver", "mesa:ver",
        "estoque:ver", "estoque:registrar-perda", "estoque:consumo-interno", "estoque:inventario-contar", "estoque:alerta-receber",
        "calendario:ver", "calendario:concluir-tarefa",
        "comissao:ver-proprias",
    ];

    private static readonly string[] Caixa =
    [
        "comanda:ver", "comanda:ver-comandas-de-outros", "comanda:receber-pagamento", "comanda:fechar", "comanda:remover-taxa-servico", "comanda:dividir", "comanda:reimprimir",
        "pagamento:registrar", "pagamento:ver", "pagamento:dividir", "pagamento:registrar-gorjeta", "caixa:ver", "caixa:abrir", "caixa:fechar", "caixa:suprimento", "caixa:sangria", "caixa:fechar-cego", "produto:ver", "mesa:ver", "cliente:ver", "cliente:cadastrar", "cliente:editar", "cliente:ver-dados-pessoais", "cliente:vincular", "reserva:ver",
        "fiado:ver", "fiado:vender", "fiado:receber", "voucher:ver",
        "calendario:ver", "calendario:concluir-tarefa",
        "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "cardapio:marcar-indisponivel",
        "ia:usar",
    ];

    // Store credit and vouchers (F4-0149, assumption to be confirmed by the owner): the cashier and the manager sell on credit, settle debts and see both; only the manager sets a customer's limit and issues
    // vouchers. Plain allows, no default limit (the limit of the debt is per customer).

    // Customers (F4-0147, decision of the agent, owner has not confirmed): the waiter registers, searches and links but sees personal data masked; the cashier also edits and sees the data (it will charge on credit);
    // only the manager (and the owner) anonymizes. The permissions are plain allows, no limit.
    // The manager does everything of the salão except managing profiles and permissions (an owner-only decision until the owner says otherwise).
    private static readonly string[] Gerente =
    [
        "comanda:abrir", "comanda:ver", "comanda:ver-comandas-de-outros", "comanda:lancar-item", "comanda:cancelar-item", "comanda:desfazer-rodada",
        "comanda:receber-pagamento", "comanda:fechar", "comanda:remover-taxa-servico", "comanda:transferir-mesa", "comanda:alterar-item", "comanda:renomear", "comanda:alterar-dados",
        "comanda:trocar-garcom", "comanda:cancelar", "comanda:ver-historico", "comanda:transferir-item", "comanda:juntar", "comanda:dividir", "pagamento:registrar", "pagamento:ver",
        "pagamento:dividir", "pagamento:registrar-gorjeta", "pagamento:estornar", "metodo-pagamento:gerenciar", "caixa:ver", "caixa:ver-todos", "caixa:abrir", "caixa:fechar", "caixa:suprimento", "caixa:sangria", "caixa:fechar-cego", "caixa:aprovar-diferenca", "mesa:ver", "mesa:gerenciar", "produto:ver", "produto:gerenciar",
        "comanda:desconto", "comanda:cortesia", "comanda:brinde", "comanda:reimprimir", "cardapio:importar", "cardapio:marcar-indisponivel",
        "promocao:ver", "promocao:gerenciar",
        "cliente:ver", "cliente:cadastrar", "cliente:editar", "cliente:ver-dados-pessoais", "cliente:anonimizar", "cliente:vincular", "cliente:importar",
        "reserva:ver", "reserva:gerenciar", "reserva:chegou",
        "cozinha:configurar-pracas", "cozinha:ver-fila", "cozinha:marcar-preparo", "cozinha:marcar-pronto", "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "impressora:gerenciar",
        "fiado:ver", "fiado:vender", "fiado:receber", "fiado:definir-limite", "voucher:ver", "voucher:emitir",
        "estoque:ver", "estoque:ver-custo", "insumo:criar", "insumo:editar", "insumo:desativar", "estoque:entrada-manual", "estoque:estornar-movimento", "estoque:registrar-perda", "estoque:consumo-interno", "estoque:consumo-interno-estornar", "estoque:alerta-configurar", "estoque:alerta-receber", "estoque:inventario-contar", "estoque:inventario-aprovar", "estoque:ajustar", "estoque:transferir", "estoque:importar",
        "cardapio:ficha-ver", "cardapio:ficha-editar", "cardapio:ficha-importar", "cardapio:custo-ver", "margem:ver", "margem:configurar-alvo", "margem:simular",
        "fornecedor:ver", "fornecedor:gerenciar", "compra:criar", "compra:receber", "compra:ver-precos", "compra:importar-nfe", "pedido-compra:criar", "pedido-compra:enviar", "compra:cancelar",
        "equipe:ver", "equipe:gerenciar", "comissao:ver", "comissao:ver-proprias", "comissao:ajustar", "comissao:pagar",
        "relatorio:ver-vendas", "relatorio:ver-caixa", "relatorio:ver-perdas", "relatorio:exportar", "exportacao:executar", "relatorio:ver-resumo-do-dia", "relatorio:ver-cozinha", "dashboard:ver", "painel-ao-vivo:ver",
        "conta-pagar:ver", "conta-pagar:criar", "conta-pagar:editar", "conta-pagar:pagar", "conta-pagar:estornar", "conta-pagar:cancelar", "financeiro:categoria-gerenciar", "financeiro:ver", "financeiro:ver-dre",
        "conta-financeira:ver", "conta-financeira:lancar", "conta-financeira:transferir",
        "conta-receber:ver",
        "orcamento:ver",
        "calendario:ver", "calendario:gerenciar", "calendario:concluir-tarefa", "calendario:ver-de-outros", "calendario:compartilhar", "calendario:exportar-ical", "calendario:ver-recebiveis", "calendario:ver-promocoes", "calendario:ver-caixa", "calendario:configurar-camadas", "calendario:configurar-notificacoes", "evento:ver-resultado", "evento:editar-financeiro",
        "ia:usar",
    ];

    // Default limits (numbers a restaurant is expected to edit; the owner is the factory profile, uncapped; no daily cap by default).
    // Cashier (F4-0065): moves up to R$ 500,00 in and R$ 1.000,00 out per movement and closes blind when the unit asks for it. It does not approve a difference: the model that closes is not the one
    // that approves (separation of duties).
    private static readonly RegraDeAcesso[] LimitesDoCaixa =
    [
        new(RuleEffect.Allow, "caixa:suprimento", MaxValueCents: 50_000),
        new(RuleEffect.Allow, "caixa:sangria", MaxValueCents: 100_000),
    ];

    // Manager. Discount (F4-0118): up to 20% and R$ 150,00 per discount; courtesy and gift are always measured at 100%, so they carry only a value cap, R$ 80,00 of table value. Cash register
    // (F4-0065): moves up to R$ 5.000,00 per movement and approves a total difference up to R$ 200,00; refunds a payment up to R$ 500,00 per refund (F4-0145); above that only the owner decides. Stock (F4-0206): adjusts up to R$ 500,00 per approved count.
    private static readonly RegraDeAcesso[] LimitesDoGerente =
    [
        new(RuleEffect.Allow, "comanda:desconto", MaxPercent: 20m, MaxValueCents: 15_000),
        new(RuleEffect.Allow, "comanda:cortesia", MaxValueCents: 8_000),
        new(RuleEffect.Allow, "comanda:brinde", MaxValueCents: 8_000),
        new(RuleEffect.Allow, "pagamento:estornar", MaxValueCents: 50_000),
        new(RuleEffect.Allow, "caixa:suprimento", MaxValueCents: 500_000),
        new(RuleEffect.Allow, "caixa:sangria", MaxValueCents: 500_000),
        new(RuleEffect.Allow, "caixa:aprovar-diferenca", MaxValueCents: 20_000),
        new(RuleEffect.Allow, "estoque:ajustar", MaxValueCents: 50_000),
        new(RuleEffect.Allow, "conta-pagar:pagar", MaxValueCents: 100_000),
        new(RuleEffect.Allow, "conta-financeira:transferir", MaxValueCents: 500_000),
        new(RuleEffect.Allow, "comissao:ajustar", MaxValueCents: 20_000),
    ];

    public static IReadOnlyList<ModeloDePerfil> Todos { get; } =
    [
        new("garcom", "Garçom", Garcom, []),
        new("caixa", "Caixa", Caixa, LimitesDoCaixa),
        new("gerente", "Gerente", Gerente, LimitesDoGerente),
        new("estoquista", "Estoquista", Estoquista, []),
        new("financeiro", "Financeiro", Financeiro, []),
        new("cozinha", "Cozinha e bar", Cozinha, []),
    ];

    /// <summary>The rules a model becomes: its limited rule where it has one, a plain allow otherwise. Permissions the catalog does not know are the caller's to skip.</summary>
    public static IEnumerable<RegraDeAcesso> Regras(ModeloDePerfil modelo)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        return modelo.Permissoes.Select(p => modelo.Limites.FirstOrDefault(l => l.Permission == p) ?? new RegraDeAcesso(RuleEffect.Allow, p));
    }
}
