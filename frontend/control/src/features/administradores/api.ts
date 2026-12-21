// The calls of the administrators screen (F4-0279). Types come from the generated contract; the session, the CSRF header and the single renewal are the ones of `../../api`.
import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { chamar } from "../../api";

type Esquemas = components["schemas"];
export type Resumo = Esquemas["ControlAdministradorResumo"];
export type Ficha = Esquemas["ControlAdministradorFicha"];
export type Matriz = Esquemas["ControlMatrizDePerfis"];
export type Criado = Esquemas["ControlAdministradorCriadoResponse"];

/** What went wrong, in the words of the server's codes; the screen decides the sentence. */
export type Falha =
  | "senha"
  | "reautenticacao"
  | "super-protegido"
  | "email-em-uso"
  | "ja-desativado"
  | "perfil"
  | "dados"
  | "inexistente"
  | "erro";
export type Resultado<T> = { ok: true; valor: T } | { ok: false; falha: Falha };

export const chaves = {
  lista: ["control", "administradores"] as const,
  ficha: (id: string) => ["control", "administradores", id] as const,
  perfis: ["control", "perfis"] as const,
};

async function lerJson<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new Error(`${caminho} ${resposta.status}`);
  }

  return (await resposta.json()) as T;
}

export const useAdministradores = () =>
  useQuery({ queryKey: chaves.lista, queryFn: () => lerJson<Resumo[]>("/control/api/administradores") });

export const useFicha = (id: string) =>
  useQuery({ queryKey: chaves.ficha(id), queryFn: () => lerJson<Ficha>(`/control/api/administradores/${id}`) });

export const usePerfis = () =>
  useQuery({
    queryKey: chaves.perfis,
    queryFn: () => lerJson<Matriz>("/control/api/perfis"),
    staleTime: Number.POSITIVE_INFINITY,
  });

async function codigoDe(resposta: Response): Promise<string | undefined> {
  try {
    return ((await resposta.json()) as { codigo?: string }).codigo;
  } catch {
    return undefined;
  }
}

const CODIGOS: Readonly<Record<string, Falha>> = {
  "reautenticacao-necessaria": "reautenticacao",
  "super-protegido": "super-protegido",
  "email-em-uso": "email-em-uso",
  "ja-desativado": "ja-desativado",
  "perfil-nao-oferecido": "perfil",
  "dados-invalidos": "dados",
};

async function falhaDe(resposta: Response): Promise<Falha> {
  if (resposta.status === 404) {
    return "inexistente";
  }

  return CODIGOS[(await codigoDe(resposta)) ?? ""] ?? "erro";
}

/** Retypes the password (opens the server's window for THIS session), then runs the change. A wrong password stops before any change. */
async function comSenha<T>(senha: string, acao: () => Promise<Resultado<T>>): Promise<Resultado<T>> {
  try {
    const reautenticou = await chamar("/control/api/reautenticar", { method: "POST", body: JSON.stringify({ senha }) });
    if (!reautenticou.ok) {
      return { ok: false, falha: reautenticou.status === 400 ? "senha" : "erro" };
    }

    return await acao();
  } catch {
    return { ok: false, falha: "erro" };
  }
}

export const criarAdministrador = (senha: string, dados: { nome: string; email: string; perfil: string }) =>
  comSenha<Criado>(senha, async () => {
    const resposta = await chamar("/control/api/administradores", { method: "POST", body: JSON.stringify(dados) });
    return resposta.ok
      ? { ok: true, valor: (await resposta.json()) as Criado }
      : { ok: false, falha: await falhaDe(resposta) };
  });

const semCorpo = (caminho: string, corpo?: object) => async (): Promise<Resultado<null>> => {
  const resposta = await chamar(caminho, { method: "POST", ...(corpo ? { body: JSON.stringify(corpo) } : {}) });
  return resposta.ok ? { ok: true, valor: null } : { ok: false, falha: await falhaDe(resposta) };
};

export const desativarAdministrador = (senha: string, id: string) =>
  comSenha(senha, semCorpo(`/control/api/administradores/${id}/desativar`));

export const mudarPerfilDoAdministrador = (senha: string, id: string, perfil: string) =>
  comSenha(senha, semCorpo(`/control/api/administradores/${id}/perfil`, { perfil }));
