// The ONE file of the control front that talks to the realm control (F4-0275), on the generated contract of `@flow4tech/api-client`.
import type { components } from "@flow4tech/api-client";
import { createApiClient } from "@flow4tech/api-client";
import { useSyncExternalStore } from "react";

type SessaoControlResponse = components["schemas"]["ControlSessaoResponse"];
export type Administrador = components["schemas"]["ControlEuResponse"];

export type EstadoDaSessao =
  | { status: "desconhecida" }
  | { status: "anonima" }
  | { status: "ativa"; token: string; expiraEm: number; deveTrocarSenha: boolean };

export type ResultadoDeEntrada = { tipo: "ok" } | { tipo: "invalido" } | { tipo: "erro" };
export type ResultadoDaTroca = { tipo: "ok" } | { tipo: "senha-atual" } | { tipo: "recusada" } | { tipo: "erro" };

const PUBLICAS = new Set(["/control/login", "/control/renovar", "/control/sair"]);

let estado: EstadoDaSessao = { status: "desconhecida" };
const ouvintes = new Set<() => void>();
const aoEncerrar = new Set<() => void>();
let renovando: Promise<boolean> | null = null;
let restaurando: Promise<void> | null = null;

/** Runs `limpeza` when a session that was active ends: nothing of the administrator stays in the page for the next person. Returns the unsubscribe. */
export function aoEncerrarSessao(limpeza: () => void): () => void {
  aoEncerrar.add(limpeza);
  return () => aoEncerrar.delete(limpeza);
}

function definir(novo: EstadoDaSessao) {
  const anterior = estado.status;
  estado = novo;
  if (novo.status === "anonima" && anterior === "ativa") {
    for (const limpeza of aoEncerrar) {
      limpeza();
    }
  }

  for (const ouvinte of ouvintes) {
    ouvinte();
  }
}

function deResposta(r: SessaoControlResponse): EstadoDaSessao {
  return { status: "ativa", token: r.token, expiraEm: Date.parse(r.expiraEm), deveTrocarSenha: r.deveTrocarSenha };
}

export function lerSessao(): EstadoDaSessao {
  return estado;
}

export function useSessao(): EstadoDaSessao {
  return useSyncExternalStore(
    (ouvinte) => {
      ouvintes.add(ouvinte);
      return () => ouvintes.delete(ouvinte);
    },
    () => estado,
  );
}

const CSRF = { "X-F4T-Csrf": "1" } as const;

/**
 * The fetch the generated client uses. Adds the bearer token and sends the cookie (`__Host-f4t_control_refresh`, HttpOnly: JavaScript never sees it).
 * On a 401 of a protected route the session is renewed ONCE and the request repeated; a second 401 ends the session.
 */
async function fetchDaSessao(request: Request): Promise<Response> {
  const caminho = new URL(request.url).pathname;
  const publica = PUBLICAS.has(caminho);
  const repetivel = publica ? null : request.clone();
  const resposta = await fetch(comCabecalhos(request));
  if (resposta.status !== 401 || repetivel === null) {
    return resposta;
  }

  if (!(await renovar())) {
    return resposta;
  }

  const repetida = await fetch(comCabecalhos(repetivel));
  if (repetida.status === 401 && caminho !== "/control/trocar-senha") {
    definir({ status: "anonima" });
  }

  return repetida;
}

function comCabecalhos(request: Request): Request {
  const headers = new Headers(request.headers);
  if (estado.status === "ativa") {
    headers.set("Authorization", `Bearer ${estado.token}`);
  }

  return new Request(request, { headers, credentials: "include" });
}

const api = createApiClient({ baseUrl: window.location.origin, fetch: fetchDaSessao });

/** A request to a route of the realm control through the SAME session fetch as the generated client (bearer, one renewal on 401): no second path of fetch. */
export function chamar(caminho: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  if (init.method !== undefined && init.method !== "GET") {
    headers.set("X-F4T-Csrf", "1");
  }

  if (init.body !== undefined) {
    headers.set("Content-Type", "application/json");
  }

  return fetchDaSessao(new Request(`${window.location.origin}${caminho}`, { ...init, headers }));
}

/** Every caller shares ONE refresh in flight (two with the same cookie would be read as a reuse and end the session). */
function renovar(): Promise<boolean> {
  renovando ??= (async () => {
    try {
      const { data, response } = await api.POST("/control/renovar", { headers: CSRF });
      if (data) {
        definir(deResposta(data));
        return true;
      }

      if (response.status === 401 || response.status === 403) {
        definir({ status: "anonima" });
      }

      return false;
    } catch {
      return false;
    } finally {
      renovando = null;
    }
  })();
  return renovando;
}

/** On the first load the cookie may still hold a session: ask once. Resolves when the state is known. */
export function restaurar(): Promise<void> {
  restaurando ??= (async () => {
    if (estado.status !== "desconhecida") {
      return;
    }

    await renovar();
    if (estado.status === "desconhecida") {
      definir({ status: "anonima" });
    }
  })();
  return restaurando;
}

/** A refused sign-in is always the same answer, whatever the cause (wrong password, unknown e-mail, blocked address, too many attempts). */
export async function entrar(email: string, senha: string): Promise<ResultadoDeEntrada> {
  try {
    const { data, response } = await api.POST("/control/login", { body: { email, senha }, headers: CSRF });
    if (data) {
      definir(deResposta(data));
      return { tipo: "ok" };
    }

    return { tipo: response.status >= 500 ? "erro" : "invalido" };
  } catch {
    return { tipo: "erro" };
  }
}

export async function sair(): Promise<void> {
  try {
    await api.POST("/control/sair", { headers: CSRF });
  } catch {
    // The server may be unreachable: this page forgets the session anyway.
  }

  definir({ status: "anonima" });
}

/** The session this returns replaces the current one (the server ended the others). */
export async function trocarSenha(senhaAtual: string, novaSenha: string): Promise<ResultadoDaTroca> {
  try {
    const { data, response } = await api.POST("/control/trocar-senha", {
      body: { senhaAtual, novaSenha },
      headers: CSRF,
    });
    if (data) {
      definir(deResposta(data));
      return { tipo: "ok" };
    }

    if (response.status === 401 || response.status === 403) {
      return { tipo: "senha-atual" };
    }

    return { tipo: response.status === 400 ? "recusada" : "erro" };
  } catch {
    return { tipo: "erro" };
  }
}

/** A session still on the temporary credential gets 403 here: the person is owed the password change, not a "no permission" screen. */
export async function lerAdministrador(): Promise<Administrador> {
  const { data, response } = await api.GET("/control/eu");
  if (data) {
    return data;
  }

  if (response.status === 403 && estado.status === "ativa") {
    definir({ ...estado, deveTrocarSenha: true });
  }

  throw new Error(`eu ${response.status}`);
}

/** Test seam: a fresh page. */
export function reiniciarSessaoParaTestes() {
  estado = { status: "desconhecida" };
  renovando = null;
  restaurando = null;
  for (const ouvinte of ouvintes) {
    ouvinte();
  }
}
