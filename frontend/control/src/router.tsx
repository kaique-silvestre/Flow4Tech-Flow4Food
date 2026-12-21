import { Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import {
  createRootRoute,
  createRoute,
  createRouter,
  Link,
  lazyRouteComponent,
  Outlet,
  redirect,
} from "@tanstack/react-router";
import { Suspense, useEffect } from "react";
import { aoEncerrarSessao, lerSessao, restaurar } from "./api";
import { EntrarPage } from "./EntrarPage";
import { NovaSenhaPage } from "./NovaSenhaPage";
import { Shell } from "./Shell";
import { TelaPage } from "./TelaPage";

/** When a session ends nothing the query cache holds (who, permissions) stays for the next person. */
function Raiz() {
  const queryClient = useQueryClient();
  useEffect(() => aoEncerrarSessao(() => queryClient.clear()), [queryClient]);
  return <Outlet />;
}

function NaoEncontrada() {
  return (
    <section className="ct-vazio">
      <h1 className="ct-titulo-cartao">Tela não encontrada</h1>
      <Link to="/visao-geral" className="ct-link-botao">
        Voltar à visão geral
      </Link>
    </section>
  );
}

/** The state of the session is known before any screen renders (one refresh attempt through the cookie, shared). */
const rootRoute = createRootRoute({
  beforeLoad: async () => {
    await restaurar();
  },
  component: Raiz,
  notFoundComponent: NaoEncontrada,
});

const indexRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/",
  beforeLoad: () => {
    throw redirect({ to: "/visao-geral" });
  },
});

const entrarRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/entrar",
  beforeLoad: () => {
    const sessao = lerSessao();
    if (sessao.status === "ativa") {
      throw redirect({ to: sessao.deveTrocarSenha ? "/nova-senha" : "/visao-geral" });
    }
  },
  component: EntrarPage,
});

const novaSenhaRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/nova-senha",
  beforeLoad: () => {
    const sessao = lerSessao();
    if (sessao.status !== "ativa") {
      throw redirect({ to: "/entrar" });
    }

    if (!sessao.deveTrocarSenha) {
      throw redirect({ to: "/visao-geral" });
    }
  },
  component: NovaSenhaPage,
});

/** The Control Tower proper: only for a session with the password already changed. */
const appLayout = createRoute({
  getParentRoute: () => rootRoute,
  id: "app",
  beforeLoad: () => {
    const sessao = lerSessao();
    if (sessao.status !== "ativa") {
      throw redirect({ to: "/entrar" });
    }

    if (sessao.deveTrocarSenha) {
      throw redirect({ to: "/nova-senha" });
    }
  },
  component: Shell,
});

/** The screen of the settings is its own chunk: the tabs, the sheet and the forms load only for who opens it (the entry stays under its budget). */
const ConfiguracoesPage = lazyRouteComponent(
  () => import("./features/configuracoes/ConfiguracoesPage"),
  "ConfiguracoesPage",
);

/** The administrators screen is its own chunk too. */
const AdministradoresPage = lazyRouteComponent(
  () => import("./features/administradores/AdministradoresPage"),
  "AdministradoresPage",
);

/** The organizations screens are their own chunks too. */
const OrganizacoesPage = lazyRouteComponent(
  () => import("./features/organizacoes/OrganizacoesPage"),
  "OrganizacoesPage",
);
const OrganizacaoPage = lazyRouteComponent(() => import("./features/organizacoes/OrganizacaoPage"), "OrganizacaoPage");

/** The plan catalog is its own chunk too (F4-0285). */
const PlanosPage = lazyRouteComponent(() => import("./features/planos/PlanosPage"), "PlanosPage");
const CobrancaPage = lazyRouteComponent(() => import("./features/cobranca/CobrancaPage"), "CobrancaPage");

/** The audit screen is its own chunk too. */
const FuncionalidadesPage = lazyRouteComponent(
  () => import("./features/funcionalidades/FuncionalidadesPage"),
  "FuncionalidadesPage",
);
const ComunicadosPage = lazyRouteComponent(() => import("./features/comunicados/ComunicadosPage"), "ComunicadosPage");
const VisaoGeralPage = lazyRouteComponent(() => import("./features/visao-geral/VisaoGeralPage"), "VisaoGeralPage");
const OperacaoPage = lazyRouteComponent(() => import("./features/operacao/OperacaoPage"), "OperacaoPage");
const AuditoriaPage = lazyRouteComponent(() => import("./features/auditoria/AuditoriaPage"), "AuditoriaPage");

/** The organizations (F4-0277): the list and, in a page of its own, the card of one. Both ask the permission of the screen. */
const organizacoesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/organizacoes",
  component: () => (
    <TelaPage id="orgs">
      <Suspense fallback={<Skeleton rows={4} label="Carregando as organizações" />}>
        <OrganizacoesPage />
      </Suspense>
    </TelaPage>
  ),
});

const organizacaoRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/organizacoes/$id",
  component: function Organizacao() {
    const { id } = organizacaoRoute.useParams();
    return (
      <TelaPage id="orgs">
        <Suspense fallback={<Skeleton rows={4} label="Carregando a organização" />}>
          <OrganizacaoPage id={id} />
        </Suspense>
      </TelaPage>
    );
  },
});

const telaRoutes = [
  organizacoesRoute,
  organizacaoRoute,
  createRoute({
    getParentRoute: () => appLayout,
    path: "/visao-geral",
    component: () => (
      <TelaPage id="visao">
        <Suspense fallback={<Skeleton rows={4} label="Carregando a visão geral" />}>
          <VisaoGeralPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/cobranca",
    component: () => (
      <TelaPage id="cobranca">
        <Suspense fallback={<Skeleton rows={4} label="Carregando a cobrança" />}>
          <CobrancaPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/planos",
    component: () => (
      <TelaPage id="planos">
        <Suspense fallback={<Skeleton rows={4} label="Carregando os planos" />}>
          <PlanosPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/funcionalidades",
    component: () => (
      <TelaPage id="flags">
        <Suspense fallback={<Skeleton rows={4} label="Carregando as funcionalidades" />}>
          <FuncionalidadesPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/comunicados",
    component: () => (
      <TelaPage id="comunicados">
        <Suspense fallback={<Skeleton rows={4} label="Carregando os comunicados" />}>
          <ComunicadosPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/operacao",
    component: () => (
      <TelaPage id="operacao">
        <Suspense fallback={<Skeleton rows={4} label="Carregando a operação" />}>
          <OperacaoPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/auditoria",
    component: () => (
      <TelaPage id="auditoria">
        <Suspense fallback={<Skeleton rows={4} label="Carregando a auditoria" />}>
          <AuditoriaPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/administradores",
    component: () => (
      <TelaPage id="admins">
        <Suspense fallback={<Skeleton rows={4} label="Carregando os administradores" />}>
          <AdministradoresPage />
        </Suspense>
      </TelaPage>
    ),
  }),
  createRoute({
    getParentRoute: () => appLayout,
    path: "/configuracoes",
    component: () => (
      <TelaPage id="config">
        <Suspense fallback={<Skeleton rows={4} label="Carregando as configurações" />}>
          <ConfiguracoesPage />
        </Suspense>
      </TelaPage>
    ),
  }),
];

const routeTree = rootRoute.addChildren([indexRoute, entrarRoute, novaSenhaRoute, appLayout.addChildren(telaRoutes)]);

export function createControlRouter(history?: Parameters<typeof createRouter>[0]["history"]) {
  return createRouter({ routeTree, basepath: "/control", ...(history ? { history } : {}) });
}

declare module "@tanstack/react-router" {
  interface Register {
    router: ReturnType<typeof createControlRouter>;
  }
}
