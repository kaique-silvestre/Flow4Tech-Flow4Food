import { useQueryClient } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { type CategoriaGestao, type ProdutoGestao, paraCategoriaGestao, paraProdutoGestao } from "./logica";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

export const SEM_PERMISSAO = "Você não tem permissão para isso.";

/** The answer of one change: done, or the sentence to show (never a reason for a refusal by right). */
export type Resultado = { ok: true; id: string } | Falha;
type Falha = { ok: false; mensagem: string; status: number; codigo: string };

/** One write. A refusal comes back with the server's status and code (0 = it never got there) and the general sentence for it. */
export async function enviar<T>(
  pedido: () => Promise<{ data?: T; error?: unknown; response: Response }>,
): Promise<{ ok: true; data: T } | Falha> {
  try {
    const { data, error, response } = await pedido();
    if (data) {
      return { ok: true, data };
    }

    const mensagem = response.status === 403 ? SEM_PERMISSAO : "Não foi possível salvar. Tente de novo.";
    const codigo = (error as { codigo?: string } | undefined)?.codigo ?? "";
    return { ok: false, status: response.status, codigo, mensagem };
  } catch {
    return { ok: false, status: 0, codigo: "", mensagem: "Sem conexão. Tente de novo." };
  }
}

export interface DadosDaGestao {
  produtos: ProdutoGestao[];
  categorias: CategoriaGestao[];
}

/** Every key the management screen caches lives under this prefix, apart from the waiter's picker (["cardapio","produtos"], ...), which has other shapes. */
export const CHAVE_DA_GESTAO = ["cardapio", "gestao"] as const;

export async function carregarGestao(): Promise<DadosDaGestao> {
  const [produtos, categorias] = await Promise.all([
    api.GET("/cardapio/produtos/gestao"),
    api.GET("/cardapio/categorias"),
  ]);
  if (produtos.response.status === 403) {
    throw new Recusado();
  }

  if (!produtos.data || !categorias.data) {
    throw new Error("cardapio");
  }

  return { produtos: produtos.data.map(paraProdutoGestao), categorias: categorias.data.map(paraCategoriaGestao) };
}

/** After a write: put the server's answer on the screen and make the waiter's grid (the other keys under "cardapio") refetch. */
export function useAtualizarCardapio() {
  const cliente = useQueryClient();
  return async (mudar?: (dados: DadosDaGestao) => DadosDaGestao) => {
    if (mudar) {
      cliente.setQueryData<DadosDaGestao>(CHAVE_DA_GESTAO, (atual) => atual && mudar(atual));
    }

    await cliente.invalidateQueries({ queryKey: ["cardapio"], predicate: (q) => q.queryKey[1] !== "gestao" });
  };
}

/** Replaces the row with the same id, or adds it. */
export function comItem<T extends { id: string }>(lista: readonly T[], item: T): T[] {
  return lista.some((i) => i.id === item.id) ? lista.map((i) => (i.id === item.id ? item : i)) : [...lista, item];
}
