import type { Faixa, IconName } from "@flow4tech/design-system";
import { podeAbrir, telasDoMais } from "../features/mais/telas";

/** The groups of the side menu, in order (prototype). */
export const GRUPOS = ["Operação", "Gestão", "Administração"] as const;

export interface TabItem {
  to: string;
  label: string;
  /** Other words that find it in the global search: what is inside and has no entry of its own. */
  tambem?: string;
  /** The icon of the side menu (16px grid); the label stays (an icon alone is never the only sign). */
  icone: IconName;
  /** The icon of the phone tab bar (24px grid), for the screens that have a tab there. */
  iconeNoCelular?: IconName;
  grupo?: (typeof GRUPOS)[number];
  /** The tab is absent (not disabled) for a caller who lacks it. */
  permissao: string;
  /** Other permissions that open the screen too: it shows when the caller holds `permissao` or any of these. */
  ouPermissoes?: readonly string[];
  /** A part of the screen in an area born off: any of its permissions shows the tab only while that area is known to be on. */
  ouNaArea?: { permissoes: readonly string[]; funcionalidade: string };
  /** The name while the area of `ouNaArea` is off: the screen is then only what it was before that area existed. */
  labelSemArea?: string;
  /** The switchable area of the tab (F4-0283): absent when the platform has it off for this organization or unit. The server refuses the area's routes either way. */
  funcionalidade?: string;
  /** Absent too when the unit has no tables to show (it does not use them, or none is registered). */
  requerMesas?: boolean;
  /** No tab of its own on the phone, where the bottom bar has room for the waiter's tabs and "Mais" only. */
  semCelular?: boolean;
}

const comandas: TabItem = {
  to: "/salao",
  label: "Comandas",
  icone: "menu-comandas",
  iconeNoCelular: "list",
  grupo: "Operação",
  permissao: "comanda:ver",
  funcionalidade: "comandas",
};
const mesas: TabItem = {
  to: "/salao/mesas",
  label: "Mesas",
  icone: "menu-mesas",
  iconeNoCelular: "grid",
  grupo: "Operação",
  permissao: "mesa:ver",
  requerMesas: true,
  funcionalidade: "mesas",
};
const caixa: TabItem = {
  to: "/salao/caixa",
  label: "Caixa",
  icone: "menu-caixa",
  iconeNoCelular: "wallet",
  grupo: "Gestão",
  permissao: "caixa:ver",
  funcionalidade: "caixa",
};

/** The tabs of the first slice, the ones the phone bar holds; each later step shows or hides its tab by the caller's permission. */
export const salaoTabs: readonly TabItem[] = [comandas, mesas, caixa];

/** Every screen of the app, in the order the menu lists them inside each group. */
export const abas: readonly TabItem[] = [
  { ...telasDoMais.dashboard, grupo: "Operação" },
  { ...telasDoMais.aoVivo, grupo: "Operação" },
  comandas,
  mesas,
  { ...telasDoMais.cozinha, grupo: "Operação" },
  { ...telasDoMais.cardapio, grupo: "Operação" },
  { ...telasDoMais.clientes, grupo: "Operação" },
  {
    to: "/gestao/reservas",
    label: "Reservas",
    icone: "menu-reservas",
    grupo: "Operação",
    permissao: "reserva:ver",
    funcionalidade: "reservas",
    semCelular: true,
  },
  { ...telasDoMais.estoque, grupo: "Gestão" },
  { ...telasDoMais.compras, grupo: "Gestão" },
  { ...telasDoMais.financeiro, grupo: "Gestão" },
  caixa,
  { ...telasDoMais.resumoDoDia, grupo: "Gestão" },
  { ...telasDoMais.relatorios, grupo: "Gestão" },
  { ...telasDoMais.importacao, grupo: "Gestão" },
  { ...telasDoMais.promocoes, grupo: "Gestão" },
  { ...telasDoMais.equipe, grupo: "Gestão" },
  { ...telasDoMais.calendario, grupo: "Gestão" },
  { ...telasDoMais.usuarios, grupo: "Administração" },
  {
    to: "/gestao/perfis",
    label: "Perfis e permissões",
    icone: "menu-perfis",
    grupo: "Administração",
    permissao: "perfil:ver",
    semCelular: true,
  },
  {
    to: "/gestao/agenda",
    label: "Configurações",
    tambem: "Horário de funcionamento",
    icone: "menu-configuracoes",
    grupo: "Administração",
    permissao: "organizacao:configurar",
    labelSemArea: "Horário de funcionamento",
    ouNaArea: {
      permissoes: ["ia:configurar-chave", "ia:configurar-limites", "ia:ver-consumo"],
      funcionalidade: "assistente",
    },
    semCelular: true,
  },
  {
    to: "/gestao/cozinha-e-bar",
    label: "Praças e preparo",
    icone: "menu-pracas",
    grupo: "Administração",
    permissao: "cozinha:configurar-pracas",
    funcionalidade: "cozinha",
    ouPermissoes: ["impressora:gerenciar"],
    semCelular: true,
  },
];

/** The tabs this caller may see: the engine's answer (`pode`) decides, a tab they lack is absent, never disabled. Same list on every band: the band only changes where it is drawn. */
export function abasVisiveis(
  tabs: readonly TabItem[],
  pode: (permissao: string) => boolean,
  temMesas: boolean,
  faixa?: Faixa,
  ligada: (funcionalidade: string) => boolean = () => true,
  comCerteza: (funcionalidade: string) => boolean = () => false,
): readonly TabItem[] {
  return tabs
    .filter(
      (tab) =>
        podeAbrir(tab, pode, comCerteza) &&
        (!tab.requerMesas || temMesas) &&
        !(tab.semCelular && faixa === "celular") &&
        (tab.funcionalidade === undefined || ligada(tab.funcionalidade)),
    )
    .map((tab) =>
      tab.labelSemArea && !(tab.ouNaArea && comCerteza(tab.ouNaArea.funcionalidade))
        ? { ...tab, label: tab.labelSemArea }
        : tab,
    );
}

/** Whether the address belongs to the tab: the screen itself and what opens inside it (an open comanda belongs to Comandas). */
export function abaAtiva(destino: string, caminho: string): boolean {
  const dentro = destino === "/salao" ? "/salao/comanda/" : `${destino}/`;
  return caminho === destino || caminho.startsWith(dentro);
}
