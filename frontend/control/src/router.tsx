import { useQueryClient } from "@tanstack/react-query";
import { createRootRoute, createRoute, createRouter, Link, Outlet, redirect } from "@tanstack/react-router";
import { useEffect } from "react";
import { aoEncerrarSessao, lerSessao, restaurar } from "./api";
import { EntrarPage } from "./EntrarPage";
import { OrganizacaoPage } from "./features/organizacoes/OrganizacaoPage";
import { OrganizacoesPage } from "./features/organizacoes/OrganizacoesPage";
import { type Caminho, telas } from "./menu";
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

/** One empty route per item of the menu; the path is a literal so links and redirects stay typed. */
const telaRoute = <P extends Caminho>(path: P) =>
  createRoute({
    getParentRoute: () => appLayout,
    path,
    component: () => <TelaPage id={telas.find((t) => t.caminho === path)?.id ?? path} />,
  });

/** The organizations (F4-0277): the list and, in a page of its own, the card of one. Both ask the permission of the screen. */
const organizacoesRoute = createRoute({
  getParentRoute: () => appLayout,
  path: "/organizacoes",
  component: () => (
    <TelaPage id="orgs">
      <OrganizacoesPage />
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
        <OrganizacaoPage id={id} />
      </TelaPage>
    );
  },
});

const telaRoutes = [
  organizacoesRoute,
  organizacaoRoute,
  telaRoute("/visao-geral"),
  telaRoute("/cobranca"),
  telaRoute("/planos"),
  telaRoute("/funcionalidades"),
  telaRoute("/comunicados"),
  telaRoute("/operacao"),
  telaRoute("/auditoria"),
  telaRoute("/administradores"),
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
