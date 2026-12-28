import { useQueryClient } from "@tanstack/react-query";
import {
  createRootRoute,
  createRoute,
  createRouter,
  lazyRouteComponent,
  Outlet,
  redirect,
  useRouter,
} from "@tanstack/react-router";
import { useEffect } from "react";
import { ErroDeRota } from "./ErroDeRota";
import { lerFiltros, paraBusca } from "./features/central/filtros";
import { VoltarNoCelular } from "./features/comandas/comanda/Estados";
import { SalaoRota } from "./features/comandas/Dividido";
import { buscaDeRelatorios } from "./features/relatorios/logica";
import { buscaDeReservas } from "./features/reservas/dia";
import { aoEncerrarSessao, destinoDaSessao, lerSessao, restaurar } from "./features/sessao/sessao";
import { Shell } from "./Shell";
import { abas } from "./shell/abas";
import { entrarSeHouverCodigo } from "./shell/entradaDaImpersonacao";
import { FaixaDeImpersonacao } from "./shell/Impersonacao";
import { SalaoDoPerfil } from "./shell/SalaoDoPerfil";

/** When a session ends (button, expired, 401 after refresh) nothing the query cache holds (permissions, bills) stays for the next person on the device. */
function RaizDaAplicacao() {
  const queryClient = useQueryClient();
  useEffect(() => aoEncerrarSessao(() => queryClient.clear()), [queryClient]);
  return (
    <>
      <FaixaDeImpersonacao />
      <Outlet />
    </>
  );
}

/** The state of the session is known before any screen renders (one refresh attempt through the cookie, shared). */
const rootRoute = createRootRoute({
  beforeLoad: async () => {
    // An impersonation entrance (the code in the address fragment, F4-0288) replaces whatever the cookie held; without a code this is the plain restore.
    if ((await entrarSeHouverCodigo()) === null) {
      await restaurar();
    }
  },
  component: RaizDaAplicacao,
});

const indexRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/",
  beforeLoad: () => {
    throw redirect({ to: "/salao" });
  },
});

/** The app proper: only for a session that is fully ready (password set, unit chosen). Anything else is sent to the screen it still owes. */
const appLayout = createRoute({
  getParentRoute: () => rootRoute,
  id: "app",
  beforeLoad: () => {
    const destino = destinoDaSessao(lerSessao());
    if (destino !== "/salao") {
      throw redirect({ to: destino });
    }
  },
  component: () => <Shell tabs={abas} />,
});

/** The filters and the view of the comandas screen (`?garcom=…&mesa=…&tempo=45&numero=12&vista=tabela`) live in the address, with or without a comanda open. */
const buscaDoSalao = (bruto: Record<string, unknown>) => paraBusca(lerFiltros(bruto));

const salaoLayout = createRoute({
  getParentRoute: () => appLayout,
  id: "lista",
  validateSearch: buscaDoSalao,
  component: SalaoDoPerfil,
});
const salaoRoute = createRoute({
  getParentRoute: () => salaoLayout,
  path: "/salao",
  staticData: { titulo: "Comandas", grupo: "Operação" },
  component: SalaoRota,
});
const comandaRoute = createRoute({
  getParentRoute: () => salaoLayout,
  path: "/salao/comanda/$comandaId",
  staticData: { titulo: "Comandas", grupo: "Operação", telaCheiaNoCelular: true },
  component: lazyRouteComponent(() => import("./features/comandas/ComandaPage"), "ComandaPage"),
});
const caixaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/caixa",
  staticData: { titulo: "Caixa", grupo: "Gestão" },
  validateSearch: ({ aba }: Record<string, unknown>): { aba?: "turnos" | "aprovacoes" } =>
    aba === "turnos" || aba === "aprovacoes" ? { aba } : {},
  component: lazyRouteComponent(() => import("./features/caixa/CaixaPage"), "CaixaPage"),
});
const mesasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/mesas",
  staticData: { titulo: "Mesas", grupo: "Operação" },
  component: lazyRouteComponent(() => import("./features/mesas/MapaDeMesasPage"), "MapaDeMesasPage"),
});

const cardapioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/cardapio",
  staticData: { titulo: "Cardápio", grupo: "Operação" },
  validateSearch: ({ aba }: Record<string, unknown>): { aba?: "categorias" | "lucro" } =>
    aba === "categorias" || aba === "lucro" ? { aba } : {},
  component: lazyRouteComponent(() => import("./features/cardapio/CardapioPage"), "CardapioPage"),
});

const importarCardapioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/cardapio/importar",
  staticData: {
    titulo: "Importar cardápio",
    grupo: "Operação",
    pai: { titulo: "Cardápio", to: "/salao/cardapio" },
  },
  component: lazyRouteComponent(() => import("./features/cardapio/ImportarPage"), "ImportarPage"),
});

/** Import of the recipes (fichas técnicas) of the products from a spreadsheet. */
const importarFichasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/cardapio/importar-fichas",
  staticData: {
    titulo: "Importar fichas técnicas",
    grupo: "Operação",
    pai: { titulo: "Cardápio", to: "/salao/cardapio" },
  },
  component: lazyRouteComponent(() => import("./features/importacao/ImportarCadastrosPage"), "ImportarFichasPage"),
});

const pessoasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/pessoas",
  staticData: { titulo: "Usuários", grupo: "Administração" },
  component: lazyRouteComponent(() => import("./features/usuarios/PessoasPage"), "PessoasPage"),
});

/** The phone's "Mais": what does not fit its tab bar, and signing out. */
const maisRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/mais",
  staticData: { titulo: "Mais" },
  component: lazyRouteComponent(() => import("./features/mais/MaisPage"), "MaisPage"),
});

/** The chat with the assistant, whole screen on the phone. Not /assistente: that first segment belongs to the API. */
const conversaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/assistente",
  staticData: { titulo: "Assistente", telaCheiaNoCelular: true, semPainel: true },
  validateSearch: ({ conversa }: Record<string, unknown>): { conversa?: string } =>
    typeof conversa === "string" && /^[0-9a-f-]{36}$/i.test(conversa) ? { conversa } : {},
  component: lazyRouteComponent(() => import("./features/assistente/ConversaPage"), "ConversaPage"),
});

/** The old address of the central de comandas, now part of /salao: saved links keep their filters and view. */
const centralRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/comandas",
  validateSearch: buscaDoSalao,
  beforeLoad: ({ search }) => {
    throw redirect({ to: "/salao", search, replace: true });
  },
});

/** The opening agenda of the unit, for who may configure the organization: desk work, the app's own route (/gestao). */
const agendaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/agenda",
  staticData: { titulo: "Horário de funcionamento", grupo: "Administração" },
  component: lazyRouteComponent(() => import("./features/agenda/AgendaPage"), "AgendaPage"),
});

/** The AI key of the house: inside the settings, beside the opening hours. */
const assistenteRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/agenda/assistente",
  staticData: { titulo: "Assistente de IA", grupo: "Administração" },
  component: lazyRouteComponent(() => import("./features/assistente/AssistentePage"), "AssistentePage"),
});

/** What the kitchen and the bar have to prepare, live. */
const cozinhaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/cozinha",
  staticData: { titulo: "Cozinha e bar", grupo: "Operação" },
  component: lazyRouteComponent(() => import("./features/cozinha/FilaPage"), "FilaPage"),
});

/** The stations of the kitchen and the bar, and how the unit works with them. */
const cozinhaEBarRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/cozinha-e-bar",
  staticData: { titulo: "Praças e preparo", grupo: "Administração" },
  component: lazyRouteComponent(() => import("./features/cozinha/CozinhaEBarPage"), "CozinhaEBarPage"),
});

/** The device left open beside a kitchen printer: it prints what the server hands it. */
const estacaoRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/cozinha/estacao",
  staticData: {
    titulo: "Estação de impressão",
    grupo: "Operação",
    pai: { titulo: "Cozinha e bar", to: "/gestao/cozinha" },
  },
  component: lazyRouteComponent(() => import("./features/cozinha/EstacaoPage"), "EstacaoPage"),
});

/** The customers of the organization. The tab and the open record are in the address, the record by its id only (never a name or a contact). */
const clientesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/clientes",
  staticData: { titulo: "Clientes", grupo: "Operação" },
  validateSearch: ({ cliente, ltab, ktab }: Record<string, unknown>) => ({
    ...(typeof cliente === "string" ? { cliente } : {}),
    ...(ltab === "fiado" ? { ltab: "fiado" as const } : {}),
    ...(ktab === "fiado" ? { ktab: "fiado" as const } : {}),
  }),
  component: lazyRouteComponent(() => import("./features/clientes/ClientesPage"), "ClientesPage"),
});

/** Import of customers from a spreadsheet (consent per row, F4-0235). */
const importarClientesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/clientes/importar",
  staticData: { titulo: "Importar clientes", grupo: "Operação", pai: { titulo: "Clientes", to: "/gestao/clientes" } },
  component: lazyRouteComponent(() => import("./features/importacao/ImportarCadastrosPage"), "ImportarClientesPage"),
});

/** Import of open commissions from a spreadsheet. */
const importarComissoesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/equipe/importar-comissoes",
  staticData: {
    titulo: "Importar comissões",
    grupo: "Gestão",
    pai: { titulo: "Equipe e comissões", to: "/gestao/equipe" },
  },
  component: lazyRouteComponent(() => import("./features/importacao/ImportarCadastrosPage"), "ImportarComissoesPage"),
});

/** Import of open bills to pay from a spreadsheet. */
const importarContasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/financeiro/importar",
  staticData: {
    titulo: "Importar contas a pagar",
    grupo: "Gestão",
    pai: { titulo: "Financeiro", to: "/gestao/financeiro" },
  },
  component: lazyRouteComponent(() => import("./features/importacao/ImportarCadastrosPage"), "ImportarContasPage"),
});

/** Import of the summarized sales history of the old system (F4-0254). */
const importarHistoricoRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/relatorios/importar-historico",
  staticData: {
    titulo: "Importar histórico de vendas",
    grupo: "Gestão",
    pai: { titulo: "Relatórios", to: "/gestao/relatorios" },
  },
  component: lazyRouteComponent(() => import("./features/importacao/ImportarCadastrosPage"), "ImportarHistoricoPage"),
});

/** Bulk import hub (suppliers, tables, payment methods, opening balances) and one screen per kind (F4-0313). */
const importarHubRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/importar",
  staticData: { titulo: "Importação", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/importacao/EmMassaRotas"), "ImportacaoHubPage"),
});

const importarEmMassaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/importar/$tipo",
  validateSearch: ({ execucao }: Record<string, unknown>): { execucao?: string } =>
    typeof execucao === "string" ? { execucao } : {},
  staticData: { titulo: "Importar", grupo: "Gestão", pai: { titulo: "Importação", to: "/gestao/importar" } },
  component: lazyRouteComponent(() => import("./features/importacao/EmMassaRotas"), "ImportarEmMassaRota"),
});

/** The stock items of the organization, desk work. */
const estoqueRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/estoque",
  staticData: { titulo: "Estoque", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/estoque/EstoquePage"), "EstoquePage"),
});

/** Import of supplies, suppliers and opening balances from a spreadsheet. */
const importarEstoqueRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/estoque/importar",
  staticData: { titulo: "Importar estoque", grupo: "Gestão", pai: { titulo: "Estoque", to: "/gestao/estoque" } },
  component: lazyRouteComponent(() => import("./features/estoque/ImportarEstoquePage"), "ImportarEstoquePage"),
});

/** Blind stock counts and the approval of their differences; counted on the phone. */
const inventarioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/inventario",
  staticData: { titulo: "Inventário", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/estoque/InventarioPage"), "InventarioPage"),
});

/** Suppliers and purchases, desk work. */
const comprasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/compras",
  staticData: { titulo: "Compras", grupo: "Gestão" },
  validateSearch: ({ aba }: Record<string, unknown>): { aba?: "a-pedir" | "precos" } =>
    aba === "a-pedir" || aba === "precos" ? { aba } : {},
  component: lazyRouteComponent(() => import("./features/compras/ComprasPage"), "ComprasPage"),
});

/** Bills to pay of the unit and the expense categories, desk work. */
const financeiroRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/financeiro",
  staticData: { titulo: "Financeiro", grupo: "Gestão" },
  validateSearch: ({ aba, pacote }: Record<string, unknown>): { aba?: "receber" | "orcamento"; pacote?: string } => ({
    ...(aba === "receber" || aba === "orcamento" ? { aba } : {}),
    ...(typeof pacote === "string" ? { pacote } : {}),
  }),
  component: lazyRouteComponent(() => import("./features/financeiro/FinanceiroPage"), "FinanceiroPage"),
});

/** Promotions and combos of the unit, desk work. */
const promocoesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/promocoes",
  staticData: { titulo: "Promoções", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/promocoes/PromocoesPage"), "PromocoesPage"),
});

/** Collaborators and the commission rule of the unit, desk work. */
const equipeRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/equipe",
  staticData: { titulo: "Equipe e comissões", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/equipe/EquipePage"), "EquipePage"),
});

/** Events and tasks of the unit and the organization, with repetition. The first path segment is the app's own (/gestao). */
const calendarioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/calendario",
  staticData: { titulo: "Calendário", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/agenda/calendario/CalendarioPage"), "CalendarioPage"),
});

/** The reservations of the unit by operating day (`?dia=`); the phone reaches it from the table map. */
const reservasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/reservas",
  staticData: { titulo: "Reservas", grupo: "Operação" },
  validateSearch: buscaDeReservas,
  component: lazyRouteComponent(() => import("./features/reservas/ReservasPage"), "ReservasPage"),
});

/** The profile x permission matrix; the view and the profile open live in the address (prototype `view=matriz`, `perfil=`). */
const perfisRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/perfis",
  staticData: { titulo: "Perfis e permissões", grupo: "Administração" },
  validateSearch: (bruto: Record<string, unknown>): { view?: "matriz"; perfil?: string } => ({
    ...(bruto["view"] === "matriz" ? { view: "matriz" as const } : {}),
    ...(typeof bruto["perfil"] === "string" ? { perfil: bruto["perfil"] } : {}),
  }),
  component: lazyRouteComponent(() => import("./features/usuarios/PerfisPage"), "PerfisPage"),
});

/** The sales of one operating day and the history of its comandas (`?dia=`), desk work. Not /relatorios: that first segment belongs to the API. */
const relatoriosRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/relatorios",
  staticData: { titulo: "Relatórios", grupo: "Gestão" },
  validateSearch: buscaDeRelatorios,
  component: lazyRouteComponent(() => import("./features/relatorios/RelatoriosPage"), "RelatoriosPage"),
});

/** The health of the day and what to do now, desk work. Not /relatorios: that first segment belongs to the API. */
const dashboardRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/dashboard",
  staticData: { titulo: "Dashboard", grupo: "Operação" },
  component: lazyRouteComponent(() => import("./features/dashboard/DashboardPage"), "DashboardPage"),
});

/** How the house is right now, read only; the phone reaches it through "Mais". */
const aoVivoRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/ao-vivo",
  staticData: { titulo: "Painel ao vivo", grupo: "Operação" },
  component: lazyRouteComponent(() => import("./features/ao-vivo/AoVivoPage"), "AoVivoPage"),
});

/** Which widgets each profile sees. */
const dashboardConfigurarRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/dashboard/configurar",
  staticData: {
    titulo: "Configurar dashboard",
    grupo: "Operação",
    pai: { titulo: "Dashboard", to: "/gestao/dashboard" },
  },
  component: lazyRouteComponent(() => import("./features/dashboard/ConfigurarPage"), "ConfigurarPage"),
});

/** The summary the job made when the operating day closed. Not /relatorios: that first segment belongs to the API. */
const resumoDoDiaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/resumo-do-dia",
  staticData: { titulo: "Resumo do dia", grupo: "Gestão" },
  component: lazyRouteComponent(() => import("./features/central/ResumoDoDiaPage"), "ResumoDoDiaPage"),
});

/** Who receives the day summary and what each one gets (the owner). */
const resumoDestinatariosRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/resumo-do-dia/destinatarios",
  staticData: {
    titulo: "Quem recebe o resumo do dia",
    grupo: "Gestão",
    pai: { titulo: "Resumo do dia", to: "/gestao/resumo-do-dia" },
  },
  component: lazyRouteComponent(() => import("./features/central/DestinatariosPage"), "DestinatariosPage"),
});

/** Who receives each kind of notice of the central de avisos, by profile. */
const avisosDestinatariosRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/avisos/destinatarios",
  staticData: { titulo: "Quem recebe cada aviso", grupo: "Gestão" },
  component: lazyRouteComponent(
    () => import("./features/avisos/DestinatariosDeAvisosPage"),
    "DestinatariosDeAvisosPage",
  ),
});

const entryLayout = createRoute({
  getParentRoute: () => rootRoute,
  id: "entry",
  component: lazyRouteComponent(() => import("./features/entrar/EntryShell"), "EntryShell"),
});

function exigir(destino: "/salao/entrar" | "/salao/trocar-senha" | "/salao/unidade") {
  return () => {
    const atual = destinoDaSessao(lerSessao());
    if (atual !== destino) {
      throw redirect({ to: atual });
    }
  };
}

const entrarRoute = createRoute({
  getParentRoute: () => entryLayout,
  path: "/salao/entrar",
  beforeLoad: exigir("/salao/entrar"),
  component: lazyRouteComponent(() => import("./features/entrar/EntrarPage"), "EntrarPage"),
});
const trocarSenhaRoute = createRoute({
  getParentRoute: () => entryLayout,
  path: "/salao/trocar-senha",
  beforeLoad: exigir("/salao/trocar-senha"),
  component: lazyRouteComponent(() => import("./features/conta/TrocarSenhaPage"), "TrocarSenhaPage"),
});
const unidadeRoute = createRoute({
  getParentRoute: () => entryLayout,
  path: "/salao/unidade",
  beforeLoad: exigir("/salao/unidade"),
  component: lazyRouteComponent(() => import("./features/conta/UnidadePage"), "UnidadePage"),
});

const routeTree = rootRoute.addChildren([
  indexRoute,
  appLayout.addChildren([
    salaoLayout.addChildren([salaoRoute, comandaRoute]),
    mesasRoute,
    caixaRoute,
    cardapioRoute,
    importarCardapioRoute,
    importarFichasRoute,
    pessoasRoute,
    maisRoute,
    conversaRoute,
    centralRoute,
    agendaRoute,
    assistenteRoute,
    cozinhaRoute,
    cozinhaEBarRoute,
    estacaoRoute,
    clientesRoute,
    estoqueRoute,
    importarEstoqueRoute,
    importarClientesRoute,
    importarComissoesRoute,
    importarContasRoute,
    importarHistoricoRoute,
    importarHubRoute,
    importarEmMassaRoute,
    inventarioRoute,
    comprasRoute,
    financeiroRoute,
    promocoesRoute,
    equipeRoute,
    calendarioRoute,
    reservasRoute,
    perfisRoute,
    relatoriosRoute,
    dashboardRoute,
    aoVivoRoute,
    dashboardConfigurarRoute,
    resumoDoDiaRoute,
    resumoDestinatariosRoute,
    avisosDestinatariosRoute,
  ]),
  entryLayout.addChildren([entrarRoute, trocarSenhaRoute, unidadeRoute]),
]);

/** Retrying a screen whose code did not download re-runs the route load (which downloads it again); resetting the boundary alone would show the same error. */
function ErroDaTela({ error, reset }: { error: unknown; reset: () => void }) {
  const router = useRouter();
  const comanda = router.state.location.pathname.startsWith("/salao/comanda/");
  return (
    <>
      {comanda ? <VoltarNoCelular /> : null}
      <ErroDeRota
        error={error}
        reset={() => {
          reset();
          void router.invalidate();
        }}
      />
    </>
  );
}

export function createAppRouter(history?: Parameters<typeof createRouter>[0]["history"]) {
  return createRouter({
    routeTree,
    // The screens a person opens on a bad network are downloaded when the link is pressed or about to be (hover, touch): the comanda one is also warmed from the list (ComandasPage).
    defaultPreload: "intent",
    defaultErrorComponent: ErroDaTela,
    ...(history ? { history } : {}),
  });
}

declare module "@tanstack/react-router" {
  interface Register {
    router: ReturnType<typeof createAppRouter>;
  }

  /** What the shell reads from the route on screen: its title and place in the menu, and whether the phone gives it the whole screen. */
  interface StaticDataRouteOption {
    titulo?: string;
    grupo?: string;
    pai?: { titulo: string; to: string };
    telaCheiaNoCelular?: boolean;
    /** Whole screen on the phone, but an ordinary screen (no panel beside a list) on the other bands. */
    semPainel?: boolean;
  }
}
