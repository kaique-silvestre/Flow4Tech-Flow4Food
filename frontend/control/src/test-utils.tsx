import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createMemoryHistory, RouterProvider } from "@tanstack/react-router";
import { render } from "@testing-library/react";
import { vi } from "vitest";
import type { Administrador, SessaoControlResponse } from "./api";
import { reiniciarSessaoParaTestes } from "./api";
import { createControlRouter } from "./router";

interface Chamada {
  method: string;
  path: string;
  /** The query string, with its `?` (empty when there is none). */
  search: string;
  headers: Headers;
  body: unknown;
}

type Resposta = Response | ((chamada: Chamada) => Response | Promise<Response>);

/** The simulated API of the realm control: `"POST /control/login"` -> answer. A route with no answer fails the test (nothing leaves the browser by accident). */
export function simularApi(rotas: Record<string, Resposta>) {
  const chamadas: Chamada[] = [];
  const fetchSimulado = vi.fn(async (entrada: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(entrada instanceof Request ? entrada.url : entrada.toString());
    const method = (init?.method ?? "GET").toUpperCase();
    const texto = typeof init?.body === "string" ? init.body : undefined;
    const chamada: Chamada = {
      method,
      path: url.pathname,
      search: url.search,
      headers: new Headers(init?.headers),
      body: texto === undefined ? undefined : JSON.parse(texto),
    };
    chamadas.push(chamada);
    const resposta = rotas[`${method} ${url.pathname}`];
    if (resposta === undefined) {
      throw new Error(`Sem resposta simulada para ${method} ${url.pathname}`);
    }

    return typeof resposta === "function" ? resposta(chamada) : resposta.clone();
  });
  vi.stubGlobal("fetch", fetchSimulado);
  return { chamadas, fetchSimulado };
}

export const json = (corpo: unknown, status = 200) => Response.json(corpo, { status });

export const sessao = (extra: Partial<SessaoControlResponse> = {}): SessaoControlResponse => ({
  token: "token-1",
  expiraEm: new Date(Date.now() + 15 * 60_000).toISOString(),
  deveTrocarSenha: false,
  ...extra,
});

export const perfilSuper: Administrador = {
  id: "a1",
  nome: "Marina Alves",
  email: "marina@flow4tech.com.br",
  perfil: "Super admin",
  permissoes: [
    "plataforma:ver",
    "organizacao:ver",
    "cobranca:ver",
    "plano:gerenciar",
    "operacao:ver_filas_e_jobs",
    "auditoria_plataforma:ver",
    "admin_plataforma:gerenciar",
  ],
  ip: "203.0.113.10",
  ambiente: "producao",
};

export const perfilLeitura: Administrador = {
  ...perfilSuper,
  id: "a2",
  nome: "Rui Costa",
  perfil: "Somente leitura",
  permissoes: ["plataforma:ver", "organizacao:ver", "cobranca:ver", "auditoria_plataforma:ver"],
};

/** The control app at `caminho` (inside the `/control` base), with a cold session and a fresh query cache. */
export function renderizarControl(caminho: string) {
  reiniciarSessaoParaTestes();
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const router = createControlRouter(createMemoryHistory({ initialEntries: [`/control${caminho}`] }));
  const tela = render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
  return { ...tela, router };
}
