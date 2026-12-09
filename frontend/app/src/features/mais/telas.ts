/** The screens the phone reaches through "Mais" (owner decision, F4-0175 section 8 item 7); the side menu of the other bands lists them like any other. */
export const telasDoMais = {
  cardapio: {
    to: "/salao/cardapio",
    label: "Cardápio",
    icone: "menu-cardapio",
    iconeNoCelular: "book",
    permissao: "produto:gerenciar",
    semCelular: true,
  },
  estoque: {
    to: "/gestao/estoque",
    label: "Estoque",
    icone: "menu-estoque",
    iconeNoCelular: "menu-estoque",
    permissao: "estoque:ver",
    semCelular: true,
  },
  compras: {
    to: "/gestao/compras",
    label: "Compras",
    icone: "menu-compras",
    iconeNoCelular: "menu-compras",
    permissao: "fornecedor:ver",
    semCelular: true,
  },
  financeiro: {
    to: "/gestao/financeiro",
    label: "Financeiro",
    icone: "menu-caixa",
    iconeNoCelular: "wallet",
    permissao: "conta-pagar:ver",
    semCelular: true,
  },
  usuarios: {
    to: "/salao/pessoas",
    label: "Usuários",
    icone: "menu-usuarios",
    iconeNoCelular: "users",
    permissao: "perfil:ver",
    semCelular: true,
  },
} as const;
