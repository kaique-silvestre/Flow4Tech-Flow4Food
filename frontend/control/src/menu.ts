import type { IconName } from "@flow4tech/design-system";

/** One screen of the Control Tower: where it lives, what it is called and the platform permissions that open it (any one of them; `02d` section 4, prototype `control-tower.html`). */
export type Caminho =
  | "/visao-geral"
  | "/organizacoes"
  | "/cobranca"
  | "/planos"
  | "/funcionalidades"
  | "/comunicados"
  | "/operacao"
  | "/auditoria"
  | "/administradores"
  | "/configuracoes";

export interface Tela {
  id: string;
  caminho: Caminho;
  titulo: string;
  icone: IconName;
  permissoes: readonly string[];
  grupo: "Plataforma" | "Produto" | "Operação e segurança";
}

export const telas: readonly Tela[] = [
  {
    id: "visao",
    caminho: "/visao-geral",
    titulo: "Visão geral",
    icone: "grid",
    permissoes: ["plataforma:ver"],
    grupo: "Plataforma",
  },
  {
    id: "orgs",
    caminho: "/organizacoes",
    titulo: "Organizações",
    icone: "users",
    permissoes: ["organizacao:ver"],
    grupo: "Plataforma",
  },
  {
    id: "cobranca",
    caminho: "/cobranca",
    titulo: "Cobrança",
    icone: "wallet",
    permissoes: ["cobranca:ver"],
    grupo: "Plataforma",
  },
  {
    id: "planos",
    caminho: "/planos",
    titulo: "Planos",
    icone: "book",
    permissoes: ["cobranca:ver", "plano:gerenciar"],
    grupo: "Plataforma",
  },
  {
    id: "flags",
    caminho: "/funcionalidades",
    titulo: "Funcionalidades",
    icone: "list",
    permissoes: ["plataforma:ver"],
    grupo: "Produto",
  },
  {
    id: "comunicados",
    caminho: "/comunicados",
    titulo: "Comunicados",
    icone: "calendar",
    permissoes: ["plataforma:ver"],
    grupo: "Produto",
  },
  {
    id: "operacao",
    caminho: "/operacao",
    titulo: "Operação",
    icone: "clock",
    permissoes: ["operacao:ver_filas_e_jobs"],
    grupo: "Operação e segurança",
  },
  {
    id: "auditoria",
    caminho: "/auditoria",
    titulo: "Auditoria",
    icone: "search",
    permissoes: ["auditoria_plataforma:ver"],
    grupo: "Operação e segurança",
  },
  {
    id: "admins",
    caminho: "/administradores",
    titulo: "Administradores",
    icone: "menu-perfis",
    permissoes: ["admin_plataforma:gerenciar"],
    grupo: "Operação e segurança",
  },
  {
    id: "config",
    caminho: "/configuracoes",
    titulo: "Configurações",
    icone: "menu-configuracoes",
    permissoes: ["plataforma:ver"],
    grupo: "Operação e segurança",
  },
];

const grupos = ["Plataforma", "Produto", "Operação e segurança"] as const;

export function pode(permissoes: readonly string[], tela: Tela): boolean {
  return tela.permissoes.some((p) => permissoes.includes(p));
}

/** The menu of a profile: only the screens its permissions open, in their groups; a group with no screen left is not drawn. */
export function menuFiltrado(permissoes: readonly string[]): { grupo: Tela["grupo"]; telas: Tela[] }[] {
  return grupos
    .map((grupo) => ({ grupo, telas: telas.filter((t) => t.grupo === grupo && pode(permissoes, t)) }))
    .filter((g) => g.telas.length > 0);
}
