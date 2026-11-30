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
import { SalaoLayout, SalaoRota } from "./features/comandas/Dividido";
import { EntryShell } from "./features/entrar/EntryShell";
import { buscaDeReservas } from "./features/reservas/dia";
import { aoEncerrarSessao, destinoDaSessao, lerSessao, restaurar } from "./features/sessao/sessao";
import { Shell, salaoTabs } from "./Shell";

/** When a session ends (button, expired, 401 after refresh) nothing the query cache holds (permissions, bills) stays for the next person on the device. */
function RaizDaAplicacao() {
  const queryClient = useQueryClient();
  useEffect(() => aoEncerrarSessao(() => queryClient.clear()), [queryClient]);
  return <Outlet />;
}

/** The state of the session is known before any screen renders (one refresh attempt through the cookie, shared). */
const rootRoute = createRootRoute({
  beforeLoad: async () => {
    await restaurar();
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

/** The tabs of the slice plus Cardápio (who manages products) and Pessoas (who may see profiles): absent, not disabled, for the rest. */
const abas = [
  ...salaoTabs,
  { to: "/salao/cardapio", label: "Cardápio", icone: "book", permissao: "produto:gerenciar" },
  { to: "/salao/pessoas", label: "Pessoas", icone: "users", permissao: "perfil:ver" },
  { to: "/gestao/comandas", label: "Central", icone: "grid", permissao: "comanda:ver", semCelular: true },
  { to: "/gestao/agenda", label: "Agenda", icone: "clock", permissao: "organizacao:configurar", semCelular: true },
  { to: "/gestao/clientes", label: "Clientes", icone: "users", permissao: "cliente:ver", semCelular: true },
  { to: "/gestao/promocoes", label: "Promoções", icone: "dot", permissao: "promocao:ver", semCelular: true },
  { to: "/gestao/reservas", label: "Reservas", icone: "calendar", permissao: "reserva:ver", semCelular: true },
  { to: "/gestao/perfis", label: "Perfis", icone: "check", permissao: "perfil:ver", semCelular: true },
] as const;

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
  component: () => <Shell title="Salão" tabs={abas} />,
});

const salaoLayout = createRoute({ getParentRoute: () => appLayout, id: "lista", component: SalaoLayout });
const salaoRoute = createRoute({ getParentRoute: () => salaoLayout, path: "/salao", component: SalaoRota });
const comandaRoute = createRoute({
  getParentRoute: () => salaoLayout,
  path: "/salao/comanda/$comandaId",
  component: lazyRouteComponent(() => import("./features/comandas/ComandaPage"), "ComandaPage"),
});
const caixaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/caixa",
  component: lazyRouteComponent(() => import("./features/caixa/CaixaPage"), "CaixaPage"),
});
const mesasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/mesas",
  component: lazyRouteComponent(() => import("./features/mesas/MapaDeMesasPage"), "MapaDeMesasPage"),
});

const cardapioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/cardapio",
  component: lazyRouteComponent(() => import("./features/cardapio/CardapioPage"), "CardapioPage"),
});

const importarCardapioRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/cardapio/importar",
  component: lazyRouteComponent(() => import("./features/cardapio/ImportarPage"), "ImportarPage"),
});

const pessoasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/salao/pessoas",
  component: lazyRouteComponent(() => import("./features/usuarios/PessoasPage"), "PessoasPage"),
});

/** The manager's central de comandas: the app's own route (the management lives in the app, /gestao), a separate download like every screen but the list. */
const centralRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/comandas",
  validateSearch: (bruto: Record<string, unknown>) => paraBusca(lerFiltros(bruto)),
  component: lazyRouteComponent(() => import("./features/central/CentralPage"), "CentralPage"),
});

/** The opening agenda of the unit, for who may configure the organization: desk work, the app's own route like the central. */
const agendaRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/agenda",
  component: lazyRouteComponent(() => import("./features/agenda/AgendaPage"), "AgendaPage"),
});

/** The customers of the organization. The tab and the open record are in the address, the record by its id only (never a name or a contact). */
const clientesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/clientes",
  validateSearch: ({ cliente, ltab, ktab }: Record<string, unknown>) => ({
    ...(typeof cliente === "string" ? { cliente } : {}),
    ...(ltab === "fiado" ? { ltab: "fiado" as const } : {}),
    ...(ktab === "fiado" ? { ktab: "fiado" as const } : {}),
  }),
  component: lazyRouteComponent(() => import("./features/clientes/ClientesPage"), "ClientesPage"),
});

/** Promotions and combos of the unit, desk work like the central. */
const promocoesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/promocoes",
  component: lazyRouteComponent(() => import("./features/promocoes/PromocoesPage"), "PromocoesPage"),
});

/** The reservations of the unit by operating day (`?dia=`); the phone reaches it from the table map. */
const reservasRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/reservas",
  validateSearch: buscaDeReservas,
  component: lazyRouteComponent(() => import("./features/reservas/ReservasPage"), "ReservasPage"),
});

/** The profile x permission matrix; the view and the profile open live in the address (prototype `view=matriz`, `perfil=`). */
const perfisRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/gestao/perfis",
  validateSearch: (bruto: Record<string, unknown>): { view?: "matriz"; perfil?: string } => ({
    ...(bruto["view"] === "matriz" ? { view: "matriz" as const } : {}),
    ...(typeof bruto["perfil"] === "string" ? { perfil: bruto["perfil"] } : {}),
  }),
  component: lazyRouteComponent(() => import("./features/usuarios/PerfisPage"), "PerfisPage"),
});

const entryLayout = createRoute({ getParentRoute: () => rootRoute, id: "entry", component: EntryShell });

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
    pessoasRoute,
    centralRoute,
    agendaRoute,
    clientesRoute,
    promocoesRoute,
    reservasRoute,
    perfisRoute,
  ]),
  entryLayout.addChildren([entrarRoute, trocarSenhaRoute, unidadeRoute]),
]);

/** Retrying a screen whose code did not download re-runs the route load (which downloads it again); resetting the boundary alone would show the same error. */
function ErroDaTela({ error, reset }: { error: unknown; reset: () => void }) {
  const router = useRouter();
  return (
    <ErroDeRota
      error={error}
      reset={() => {
        reset();
        void router.invalidate();
      }}
    />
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
}
