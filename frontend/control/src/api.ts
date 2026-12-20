// The file of the control front that holds the session and the authenticated call (`chamar`; each feature keeps its own routes). It knows the HTTP contract of the realm control (F4-0275). The generated client replaces the types and the calls here at integration.
import { useSyncExternalStore } from "react";

export interface SessaoControlResponse {
  token: string;
  /** ISO 8601 instant at which the token expires. */
  expiraEm: string;
  deveTrocarSenha: boolean;
}

export interface Administrador {
  id: string;
  nome: string;
  email: string;
  perfil: string;
  permissoes: string[];
  ip: string;
  ambiente: string;
}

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

/** The token lives only in memory; the refresh token is an HttpOnly cookie that JavaScript never sees. */
function pedido(caminho: string, init: RequestInit): Promise<Response> {
  const headers = new Headers(init.headers);
  if (init.method !== undefined && init.method !== "GET") {
    headers.set("X-F4T-Csrf", "1");
  }

  if (init.body !== undefined) {
    headers.set("Content-Type", "application/json");
  }

  if (estado.status === "ativa") {
    headers.set("Authorization", `Bearer ${estado.token}`);
  }

  return fetch(`${window.location.origin}${caminho}`, { ...init, headers, credentials: "same-origin" });
}

/** A request with the bearer token; on a 401 the session is renewed ONCE and the request repeated, and a second 401 ends the session. */
export async function chamar(caminho: string, init: RequestInit = {}): Promise<Response> {
  const resposta = await pedido(caminho, init);
  if (resposta.status !== 401 || PUBLICAS.has(caminho)) {
    return resposta;
  }

  if (!(await renovar())) {
    return resposta;
  }

  const repetida = await pedido(caminho, init);
  if (repetida.status === 401) {
    definir({ status: "anonima" });
  }

  return repetida;
}

/** Every caller shares ONE refresh in flight (two with the same cookie would be read as a reuse and end the session). */
function renovar(): Promise<boolean> {
  renovando ??= (async () => {
    try {
      const resposta = await pedido("/control/renovar", { method: "POST" });
      if (resposta.ok) {
        definir(deResposta((await resposta.json()) as SessaoControlResponse));
        return true;
      }

      if (resposta.status === 401 || resposta.status === 403) {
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
    const resposta = await pedido("/control/login", { method: "POST", body: JSON.stringify({ email, senha }) });
    if (resposta.ok) {
      definir(deResposta((await resposta.json()) as SessaoControlResponse));
      return { tipo: "ok" };
    }

    return { tipo: resposta.status >= 500 ? "erro" : "invalido" };
  } catch {
    return { tipo: "erro" };
  }
}

export async function sair(): Promise<void> {
  try {
    await pedido("/control/sair", { method: "POST" });
  } catch {
    // The server may be unreachable: this page forgets the session anyway.
  }

  definir({ status: "anonima" });
}

export async function trocarSenha(senhaAtual: string, novaSenha: string): Promise<ResultadoDaTroca> {
  try {
    // A 401 here may be the expired token or the wrong current password: renew once, and a second 401 is the password (the session is not ended for it).
    const init = { method: "POST", body: JSON.stringify({ senhaAtual, novaSenha }) };
    let resposta = await pedido("/control/trocar-senha", init);
    if (resposta.status === 401 && (await renovar())) {
      resposta = await pedido("/control/trocar-senha", init);
    }

    if (resposta.ok) {
      if (estado.status === "ativa") {
        definir({ ...estado, deveTrocarSenha: false });
      }

      return { tipo: "ok" };
    }

    if (resposta.status === 401 || resposta.status === 403) {
      return { tipo: "senha-atual" };
    }

    return { tipo: resposta.status === 400 ? "recusada" : "erro" };
  } catch {
    return { tipo: "erro" };
  }
}

export async function lerAdministrador(): Promise<Administrador> {
  const resposta = await chamar("/control/eu");
  if (!resposta.ok) {
    throw new Error(`eu ${resposta.status}`);
  }

  return (await resposta.json()) as Administrador;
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
