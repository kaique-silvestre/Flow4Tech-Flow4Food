import { api } from "../sessao/sessao";
import { type Livro, paraLivro } from "./ledger";
import { type Colaborador, type Comissao, mensagemDeErro, paraColaborador, paraComissao } from "./logica";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

export const CHAVE_DOS_COLABORADORES = ["equipe", "colaboradores"] as const;
export const CHAVE_DA_COMISSAO = ["equipe", "comissao"] as const;
export const CHAVE_DAS_COMISSOES = ["equipe", "comissoes"] as const;
export const CHAVE_DAS_UNIDADES = ["equipe", "unidades"] as const;

export async function carregarColaboradores(): Promise<Colaborador[]> {
  const { data, response } = await api.GET("/equipe/colaboradores");
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("colaboradores");
  }

  return data.map(paraColaborador);
}

export async function carregarComissao(): Promise<Comissao> {
  const { data, response } = await api.GET("/equipe/comissao");
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("comissao");
  }

  return paraComissao(data);
}

/** The ledger of the active unit: everyone's entries, or only the caller's own (`proprias`, the route a waiter may use). */
export async function carregarLivro(proprias: boolean): Promise<Livro> {
  const query = { limite: 500 };
  const { data, response } = proprias
    ? await api.GET("/equipe/comissoes/proprias", { params: { query } })
    : await api.GET("/equipe/comissoes", { params: { query } });
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("comissoes");
  }

  return paraLivro(data);
}

/** Unit names are a nicety: without them the rows still list the people. */
export async function carregarUnidades(): Promise<{ id: string; nome: string }[]> {
  const { data } = await api.GET("/unidades");
  return data ?? [];
}

/** The answer of one write; `status` 0 = the request never got an answer. */
export type Envio<T = undefined> =
  | { ok: true; corpo: T | undefined }
  | { ok: false; status: number; codigo: string | undefined; mensagem: string };

export async function enviar<T>(
  chamada: () => Promise<{ response: Response; data?: T | undefined; error?: { codigo: string } | undefined }>,
  palavras: (status: number, codigo: string | undefined) => string = mensagemDeErro,
): Promise<Envio<T>> {
  try {
    const { response, data, error } = await chamada();
    return response.ok
      ? { ok: true, corpo: data }
      : {
          ok: false,
          status: response.status,
          codigo: error?.codigo,
          mensagem: palavras(response.status, error?.codigo),
        };
  } catch {
    return { ok: false, status: 0, codigo: undefined, mensagem: "Sem conexão. Tente de novo." };
  }
}
