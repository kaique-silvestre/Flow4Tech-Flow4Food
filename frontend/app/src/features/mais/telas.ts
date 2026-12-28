import type { IconName } from "@flow4tech/design-system";

interface TelaDoMais {
  to: string;
  label: string;
  icone: IconName;
  iconeNoCelular: IconName;
  permissao: string;
  /** Other permissions that open the screen too (any one of them, or `permissao`). */
  ouPermissoes?: readonly string[];
  /** A part of the screen in an area born off (F4-0356): any of its permissions opens the screen only while that area is known to be on. */
  ouNaArea?: { permissoes: readonly string[]; funcionalidade: string };
  /** The switchable area of the screen (F4-0283): absent when the platform has it off for this organization or unit. */
  funcionalidade?: string;
  semCelular: true;
}

/** Whether the caller may open a screen: its permission, any of the alternatives it lists, or the one of a part whose area is on (`comCerteza`). */
export function podeAbrir(
  tela: Pick<TelaDoMais, "permissao" | "ouPermissoes" | "ouNaArea">,
  pode: (permissao: string) => boolean,
  comCerteza: (funcionalidade: string) => boolean = () => false,
): boolean {
  return (
    pode(tela.permissao) ||
    (tela.ouPermissoes?.some(pode) ?? false) ||
    (tela.ouNaArea !== undefined && tela.ouNaArea.permissoes.some(pode) && comCerteza(tela.ouNaArea.funcionalidade))
  );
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
    ouNaArea: { permissoes: ["margem:ver"], funcionalidade: "margem" },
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
