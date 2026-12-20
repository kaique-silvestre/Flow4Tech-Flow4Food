import { Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { createRootRoute, createRoute, createRouter, Link, Outlet, redirect } from "@tanstack/react-router";
import { lazy, type ReactNode, Suspense, useEffect } from "react";
import { aoEncerrarSessao, lerSessao, restaurar } from "./api";
import { EntrarPage } from "./EntrarPage";
import { type Caminho, telas } from "./menu";
import { NovaSenhaPage } from "./NovaSenhaPage";
import { Shell } from "./Shell";
import { TelaPage } from "./TelaPage";

/** The administrators screen brings the dialog and tabs of the design system: its own chunk, so the entry the sign-in loads stays small (bundle budget). */
const AdministradoresPage = lazy(() =>
  import("./features/administradores/AdministradoresPage").then((m) => ({ default: m.AdministradoresPage })),
);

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

/** One empty route per item of the menu; the path is a literal so links and redirects stay typed. */
const telaRoute = <P extends Caminho>(path: P, Conteudo?: () => ReactNode) =>
  createRoute({
    getParentRoute: () => appLayout,
    path,
    component: () => <TelaPage id={telas.find((t) => t.caminho === path)?.id ?? path}>{Conteudo?.()}</TelaPage>,
  });

const telaRoutes = [
  telaRoute("/visao-geral"),
  telaRoute("/organizacoes"),
  telaRoute("/cobranca"),
  telaRoute("/planos"),
  telaRoute("/funcionalidades"),
  telaRoute("/comunicados"),
  telaRoute("/operacao"),
  telaRoute("/auditoria"),
  telaRoute("/administradores", () => (
    <Suspense fallback={<Skeleton rows={4} label="Carregando" />}>
      <AdministradoresPage />
    </Suspense>
  )),
  telaRoute("/configuracoes"),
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
