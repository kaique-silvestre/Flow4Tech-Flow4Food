import type { IconName } from "@flow4tech/design-system";

interface TelaDoMais {
  to: string;
  label: string;
  icone: IconName;
  iconeNoCelular: IconName;
  permissao: string;
  /** Other permissions that open the screen too (any one of them, or `permissao`). */
  ouPermissoes?: readonly string[];
  /** The switchable area of the screen (F4-0283): absent when the platform has it off for this organization or unit. */
  funcionalidade?: string;
  semCelular: true;
}

/** Whether the caller may open a screen: its permission, or any of the alternatives it lists. */
export function podeAbrir(
  tela: { permissao: string; ouPermissoes?: readonly string[] },
  pode: (permissao: string) => boolean,
): boolean {
  return pode(tela.permissao) || (tela.ouPermissoes?.some(pode) ?? false);
}

/** The screens the phone reaches through "Mais" (owner decision, F4-0175 section 8 item 7); the side menu of the other bands lists them like any other. */
export const telasDoMais = {
  cozinha: {
    to: "/gestao/cozinha",
    label: "Cozinha e bar",
    icone: "menu-cozinha",
    iconeNoCelular: "menu-cozinha",
    permissao: "cozinha:ver-fila",
    funcionalidade: "cozinha",
    semCelular: true,
  },
  aoVivo: {
    to: "/gestao/ao-vivo",
    label: "Painel ao vivo",
    icone: "menu-ao-vivo",
    iconeNoCelular: "clock",
    permissao: "painel-ao-vivo:ver",
    funcionalidade: "painel-ao-vivo",
    semCelular: true,
  },
  cardapio: {
    to: "/salao/cardapio",
    label: "Cardápio",
    icone: "menu-cardapio",
    iconeNoCelular: "book",
    permissao: "produto:gerenciar",
    funcionalidade: "cardapio",
    semCelular: true,
  },
  estoque: {
    to: "/gestao/estoque",
    label: "Estoque",
    icone: "menu-estoque",
    iconeNoCelular: "menu-estoque",
    permissao: "estoque:ver",
    funcionalidade: "estoque",
    semCelular: true,
  },
  compras: {
    to: "/gestao/compras",
    label: "Compras",
    icone: "menu-compras",
    iconeNoCelular: "menu-compras",
    permissao: "fornecedor:ver",
    funcionalidade: "compras",
    semCelular: true,
  },
  financeiro: {
    to: "/gestao/financeiro",
    label: "Financeiro",
    icone: "menu-financeiro",
    iconeNoCelular: "wallet",
    permissao: "conta-pagar:ver",
    funcionalidade: "financeiro",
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
  dashboard: {
    to: "/gestao/dashboard",
    label: "Dashboard",
    icone: "menu-dashboard",
    iconeNoCelular: "grid",
    permissao: "dashboard:ver",
    funcionalidade: "dashboard",
    semCelular: true,
  },
  clientes: {
    to: "/gestao/clientes",
    label: "Clientes",
    icone: "menu-clientes",
    iconeNoCelular: "users",
    permissao: "cliente:ver",
    funcionalidade: "clientes",
    semCelular: true,
  },
  resumoDoDia: {
    to: "/gestao/resumo-do-dia",
    label: "Resumo do dia",
    icone: "menu-resumo",
    iconeNoCelular: "check",
    permissao: "relatorio:ver-resumo-do-dia",
    funcionalidade: "relatorios",
    semCelular: true,
  },
  relatorios: {
    to: "/gestao/relatorios",
    label: "Relatórios",
    icone: "menu-relatorios",
    iconeNoCelular: "list",
    permissao: "relatorio:ver-vendas",
    funcionalidade: "relatorios",
    semCelular: true,
  },
  importacao: {
    to: "/gestao/importar",
    label: "Importação",
    icone: "menu-importacao",
    iconeNoCelular: "list",
    permissao: "importacao:executar",
    semCelular: true,
  },
  promocoes: {
    to: "/gestao/promocoes",
    label: "Promoções",
    icone: "menu-promocoes",
    iconeNoCelular: "menu-promocoes",
    permissao: "promocao:ver",
    funcionalidade: "promocoes",
    semCelular: true,
  },
  equipe: {
    to: "/gestao/equipe",
    label: "Equipe e comissões",
    icone: "menu-equipe",
    iconeNoCelular: "users",
    /** The screen has three sections, each with its own permission: any of them opens it (Financeiro pays commissions, the waiter sees their own). */
    permissao: "equipe:ver",
    ouPermissoes: ["comissao:ver", "comissao:ver-proprias", "comissao:configurar"],
    funcionalidade: "equipe",
    semCelular: true,
  },
  calendario: {
    to: "/gestao/calendario",
    label: "Calendário",
    icone: "menu-calendario",
    iconeNoCelular: "calendar",
    permissao: "calendario:ver",
    funcionalidade: "calendario",
    semCelular: true,
  },
} as const satisfies Record<string, TelaDoMais>;
