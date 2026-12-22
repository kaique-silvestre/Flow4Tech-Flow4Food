import type { components } from "@flow4tech/api-client";
import { createApiClient } from "@flow4tech/api-client";
import { useSyncExternalStore } from "react";

type SessaoResponse = components["schemas"]["SessaoResponse"];

/** An administrator of the platform inside the account of a person (F4-0288): what the fixed strip shows. Names only; the server enforces the mode and the end. */
type Impersonacao = NonNullable<SessaoResponse["impersonacao"]>;

export type EstadoDaSessao =
  | { status: "desconhecida" }
  | { status: "anonima" }
  | {
      status: "ativa";
      accessToken: string;
      /** When the access token expires (ms since epoch); it is renewed before. */
      expiraEm: number;
      deveTrocarSenha: boolean;
      requerSelecaoDeUnidade: boolean;
      unidadeAtivaId: string | null;
      /**
       * Set only after a reload without signal (ADR-015, ADR-010): the refresh could not be asked, the session was not refused, and the device remembers who was signed in (the remembered marker,
       * never a token). There is no access token (`accessToken` is empty), so nothing goes to the server until the refresh works again; the app shows what the device holds and the queue waits.
       */
      offline?: boolean;
      /** The account, kept only while `offline` (the token that names it is not there). */
      contaId?: string;
      /** Null for a person signed in with their own password. */
      impersonacao: Impersonacao | null;
    };

const CSRF = { "X-F4T-Csrf": "1" } as const;

let estado: EstadoDaSessao = { status: "desconhecida" };
const ouvintes = new Set<() => void>();
/** What the device remembers of a session between reloads: who and where, never a token (ADR-010: the access token lives only in memory, the refresh only in the HttpOnly cookie). */
const CHAVE_MARCA = "f4.sessao.v1";
/** How long a remembered session may be used without the server confirming it. */
const VALIDADE_DA_MARCA_MS = 8 * 60 * 60 * 1000;
const ESPERA_DA_VOLTA_MS = 5000;
let renovando: Promise<boolean> | null = null;
let restaurando: Promise<void> | null = null;

const aoEncerrar = new Set<() => void>();
const aoAtivar = new Set<() => void>();

/**
 * Runs `limpeza` whenever a session that was active ends (sign-out button, refresh refused, 401 after a refresh): what belongs to the account (offline queue, query cache) must not reach the
 * next person on the same phone. Returns the unsubscribe.
 */
export function aoEncerrarSessao(limpeza: () => void): () => void {
  aoEncerrar.add(limpeza);
  return () => aoEncerrar.delete(limpeza);
}

/** Runs `acao` each time a session becomes active (sign-in, refresh): the queue drops entries of other accounts. */
export function aoAtivarSessao(acao: () => void): () => void {
  aoAtivar.add(acao);
  return () => aoAtivar.delete(acao);
}

let descartadas = 0;

/** Records how many queued actions were dropped when the session ended (shown once on the sign-in screen). */
export function registrarDescarte(quantas: number) {
  descartadas = quantas;
  for (const ouvinte of ouvintes) {
    ouvinte();
  }
}

/** The sign-in screen has told the person; the notice does not come back. */
export function limparAvisoDeDescarte() {
  if (descartadas !== 0) {
    descartadas = 0;
    for (const ouvinte of ouvintes) {
      ouvinte();
    }
  }
}

export function useDescartadas(): number {
  return useSyncExternalStore(
    (ouvinte) => {
      ouvintes.add(ouvinte);
      return () => ouvintes.delete(ouvinte);
    },
    () => descartadas,
  );
}

function lerMarca(): { contaId: string; unidadeAtivaId: string | null; em: number } | null {
  try {
    const m = JSON.parse(window.localStorage.getItem(CHAVE_MARCA) ?? "null") as unknown;
    if (typeof m !== "object" || m === null) {
      return null;
    }

    const { contaId, unidadeAtivaId, em } = m as Record<string, unknown>;
    if (typeof contaId !== "string" || contaId === "" || typeof em !== "number") {
      return null;
    }

    if (Date.now() - em > VALIDADE_DA_MARCA_MS || em > Date.now() + 60_000) {
      return null;
    }

    return { contaId, unidadeAtivaId: typeof unidadeAtivaId === "string" ? unidadeAtivaId : null, em };
  } catch {
    return null;
  }
}

function guardarMarca(e: EstadoDaSessao) {
  try {
    if (e.status !== "ativa") {
      window.localStorage.removeItem(CHAVE_MARCA);
      return;
    }

    if (e.offline) {
      return;
    }

    // An impersonation (F4-0288) is never remembered: a reload without signal must not bring it back as the person's own session, without the strip.
    const contaId = contaDoToken(e.accessToken);
    if (contaId === null || e.deveTrocarSenha || e.requerSelecaoDeUnidade || e.impersonacao !== null) {
      window.localStorage.removeItem(CHAVE_MARCA);
      return;
    }

    window.localStorage.setItem(
      CHAVE_MARCA,
      JSON.stringify({ contaId, unidadeAtivaId: e.unidadeAtivaId, em: Date.now() }),
    );
  } catch {
    // Private mode: a reload without signal then goes to the sign-in screen, as before.
  }
}

function definir(novo: EstadoDaSessao) {
  const anterior = estado.status;
  estado = novo;
  guardarMarca(novo);
  if (novo.status === "ativa") {
    for (const acao of aoAtivar) {
      acao();
    }
  } else if (novo.status === "anonima" && anterior === "ativa") {
    for (const limpeza of aoEncerrar) {
      limpeza();
    }
  }

  for (const ouvinte of ouvintes) {
    ouvinte();
  }
}

function deResposta(r: SessaoResponse): EstadoDaSessao {
  return {
    status: "ativa",
    accessToken: r.accessToken,
    expiraEm: Date.now() + Number(r.expiraEmSegundos) * 1000,
    deveTrocarSenha: r.deveTrocarSenha,
    requerSelecaoDeUnidade: r.requerSelecaoDeUnidade,
    unidadeAtivaId: r.unidadeAtivaId ?? null,
    impersonacao: r.impersonacao ?? null,
  };
}

/**
 * The fetch the generated client uses. Adds the bearer token, the CSRF header the cookie routes need, and on a 401 renews the session ONCE (through the single `renovar`) and repeats the request.
 * The access token lives only in memory; the refresh token never reaches JavaScript (HttpOnly cookie).
 */
async function fetchDaSessao(request: Request): Promise<Response> {
  const caminho = new URL(request.url).pathname;
  const publica = caminho === "/login" || caminho === "/refresh" || caminho === "/logout";
  const repetivel = publica ? null : request.clone();
  const enviada = comCabecalhos(request);
  const resposta = await fetch(enviada);
  if (resposta.status !== 401 || publica || repetivel === null) {
    return resposta;
  }

  if (!(await renovar())) {
    return resposta;
  }

  const repetida = await fetch(comCabecalhos(repetivel));
  if (repetida.status === 401) {
    // Refreshed and still refused: the session is gone; nothing of this account stays on the device.
    definir({ status: "anonima" });
  }

  return repetida;
}

function comCabecalhos(request: Request): Request {
  const headers = new Headers(request.headers);
  if (request.method !== "GET" && request.method !== "HEAD") {
    headers.set("X-F4T-Csrf", CSRF["X-F4T-Csrf"]);
  }

  if (estado.status === "ativa" && estado.accessToken !== "") {
    headers.set("Authorization", `Bearer ${estado.accessToken}`);
  }

  return new Request(request, { headers });
}

/** Same origin as the page: the API paths are proxied (dev, preview) or routed (production) there, so the browser never leaves its origin (cookies, CSRF guard). */
export const api = createApiClient({ baseUrl: window.location.origin, fetch: fetchDaSessao });

/**
 * Renews the session through the refresh cookie. Every caller shares ONE request in flight (two simultaneous refreshes with the same cookie would be read by the server as a reuse and end the
 * session), so this is the single place the session is refreshed from.
 */
export function renovar(): Promise<boolean> {
  renovando ??= (async () => {
    try {
      const { data, response } = await api.POST("/refresh", { headers: CSRF });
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

/** On the first load (or a reload) the cookie may still hold a session: ask once. Resolves when the state is known. */
export function restaurar(): Promise<void> {
  restaurando ??= (async () => {
    if (estado.status !== "desconhecida") {
      return;
    }

    await renovar();
    if (estado.status === "desconhecida") {
      // The refresh was not refused (that would have ended the session): there was no way to ask (no signal, server down). A remembered session keeps the person in the app, read-only until it renews.
      const marca = lerMarca();
      if (marca === null) {
        definir({ status: "anonima" });
        return;
      }

      definir({
        status: "ativa",
        accessToken: "",
        expiraEm: 0,
        deveTrocarSenha: false,
        requerSelecaoDeUnidade: false,
        unidadeAtivaId: marca.unidadeAtivaId,
        offline: true,
        contaId: marca.contaId,
        impersonacao: null,
      });
      voltarQuandoPuder();
    }
  })();
  return restaurando;
}

/** A session restored without signal asks for the real one again when the signal returns (and every few seconds meanwhile). */
function voltarQuandoPuder() {
  const tentar = () => {
    if (estado.status !== "ativa" || !estado.offline) {
      window.removeEventListener("online", tentar);
      window.clearInterval(relogio);
      return;
    }

    void renovar();
  };

  const relogio = window.setInterval(tentar, ESPERA_DA_VOLTA_MS);
  window.addEventListener("online", tentar);
}

export type ResultadoDeEntrada =
  | { tipo: "ok" }
  | { tipo: "invalido" }
  | { tipo: "bloqueado"; esperaSegundos: number }
  | { tipo: "captcha" }
  | { tipo: "erro" };

export type Credenciais = { senha: string } & ({ email: string } | { organizacaoDoLogin: string; usuario: string });

export async function entrar(credenciais: Credenciais): Promise<ResultadoDeEntrada> {
  try {
    const body = {
      organizacaoDoLogin: "organizacaoDoLogin" in credenciais ? credenciais.organizacaoDoLogin : null,
      usuario: "usuario" in credenciais ? credenciais.usuario : null,
      email: "email" in credenciais ? credenciais.email : null,
      senha: credenciais.senha,
    };
    const { data, response } = await api.POST("/login", { body, headers: CSRF });
    if (data) {
      definir(deResposta(data));
      return { tipo: "ok" };
    }

    if (response.status === 401) {
      return { tipo: "invalido" };
    }

    if (response.status === 429) {
      const espera = Number.parseInt(response.headers.get("Retry-After") ?? "", 10);
      return { tipo: "bloqueado", esperaSegundos: Number.isFinite(espera) && espera > 0 ? espera : 30 };
    }

    if (response.status === 428) {
      return { tipo: "captcha" };
    }

    return { tipo: response.status === 400 ? "invalido" : "erro" };
  } catch {
    return { tipo: "erro" };
  }
}

export type ResultadoDaImpersonacao = "ok" | "invalida" | "desligada" | "erro";

/** Exchanges the one-time code of the Control Tower for the impersonation session (F4-0288). The code is in the body of a POST, never in a URL the server sees. */
export async function entrarComCodigo(codigo: string): Promise<ResultadoDaImpersonacao> {
  try {
    const { data, response } = await api.POST("/impersonacao/entrar", { body: { codigo }, headers: CSRF });
    if (data) {
      definir(deResposta(data));
      return "ok";
    }

    return response.status === 409 ? "desligada" : response.status === 401 ? "invalida" : "erro";
  } catch {
    return "erro";
  }
}

/** Ends the impersonation (the strip's button): the server revokes the session and the device forgets everything of the person. */
export async function encerrarImpersonacao(): Promise<void> {
  try {
    await api.POST("/impersonacao/encerrar", { headers: CSRF });
  } catch {
    // Unreachable server: the device forgets the session anyway; the server clock ends it.
  }

  definir({ status: "anonima" });
}

export async function sair(): Promise<void> {
  try {
    await api.POST("/logout", { headers: CSRF });
  } catch {
    // The server may be unreachable: the device forgets the session anyway.
  }

  definir({ status: "anonima" });
}

/** The session returned by a password change replaces the current one. */
export function aceitarSessao(r: SessaoResponse) {
  definir(deResposta(r));
}

export function definirUnidadeAtiva(unidadeId: string) {
  if (estado.status === "ativa" && !estado.offline) {
    definir({ ...estado, unidadeAtivaId: unidadeId, requerSelecaoDeUnidade: false });
  }
}

/** The account of the session, read from the access token (the `sub` claim). Only used to keep one person's queued actions from being sent by another; the server decides everything else. */
export function contaDaSessao(): string | null {
  if (estado.status !== "ativa") {
    return null;
  }

  return estado.offline ? (estado.contaId ?? null) : contaDoToken(estado.accessToken);
}

function contaDoToken(accessToken: string): string | null {
  try {
    const corpo = accessToken.split(".")[1];
    if (!corpo) {
      return null;
    }

    const json = atob(corpo.replace(/-/g, "+").replace(/_/g, "/"));
    const sub = (JSON.parse(json) as { sub?: unknown }).sub;
    return typeof sub === "string" ? sub : null;
  } catch {
    return null;
  }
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

/** Where the person must be: the screen that matches the session, and nothing else is reachable until it is done. */
export function destinoDaSessao(
  e: EstadoDaSessao,
): "/salao/entrar" | "/salao/trocar-senha" | "/salao/unidade" | "/salao" {
  if (e.status !== "ativa") {
    return "/salao/entrar";
  }

  if (e.deveTrocarSenha) {
    return "/salao/trocar-senha";
  }

  return e.requerSelecaoDeUnidade ? "/salao/unidade" : "/salao";
}

/** Test seam: forget everything (a fresh device), or with `reload` only what a page reload loses (the remembered marker stays in the storage). */
export function reiniciarSessaoParaTestes(reload = false) {
  if (!reload) {
    try {
      window.localStorage.removeItem(CHAVE_MARCA);
    } catch {
      // Nothing to forget.
    }
  }

  estado = { status: "desconhecida" };
  descartadas = 0;
  renovando = null;
  restaurando = null;
  for (const ouvinte of ouvintes) {
    ouvinte();
  }
}
