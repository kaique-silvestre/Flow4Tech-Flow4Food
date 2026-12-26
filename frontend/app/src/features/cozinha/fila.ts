import { type QueryClient, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRef } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { useFluxo } from "../comandas/fluxo";
import { uuidv7 } from "../comandas/uuid";
import { num } from "../dashboard/logica";
import { api } from "../sessao/sessao";
import { type Acao, type Etapa, etapaDoPedido, NOME_DA_ETAPA, type PedidoDePreparo, type Toque } from "./quadro";

export const VER_FILA = "cozinha:ver-fila";
const CHAVE = ["cozinha", "fila"] as const;

/** The queue of the active unit. `desvio`: how far the server's clock is ahead of this one, in ms, measured when the answer came. */
async function lerFilaDePreparo() {
  const { data } = await api.GET("/cozinha/fila");
  if (!data) {
    throw new Error("fila-de-preparo");
  }

  return { ...data, desvio: Date.parse(data.agora) - Date.now() };
}

type FilaDePreparo = Awaited<ReturnType<typeof lerFilaDePreparo>>;

const naTela = (cliente: QueryClient) => cliente.getQueryData<FilaDePreparo>(CHAVE);

/** The queue, live: an event reloads it when the stream is ahead of the screen, and each new connection always does. While the stream is down it is asked for again every few seconds. */
export function useFilaDePreparo(ativo: boolean) {
  const cliente = useQueryClient();
  const reconectando = useFluxo(
    ativo,
    (opcoes) => api.GET("/cozinha/fluxo", opcoes),
    ({ nome, dados }) => {
      if (nome === "resync" || num(dados.versao) > num(naTela(cliente)?.versao)) {
        void cliente.invalidateQueries({ queryKey: CHAVE });
      }
    },
  );
  const consulta = useQuery({
    queryKey: CHAVE,
    enabled: ativo,
    refetchInterval: reconectando ? 15_000 : false,
    queryFn: lerFilaDePreparo,
  });
  return { ...consulta, reconectando };
}

const emPalavras = (codigo: string | undefined, etapa: string | null | undefined, acao: Acao) => {
  if (codigo === "etapa-mudou") {
    const agora = NOME_DA_ETAPA[etapa as Etapa];
    return `Outra pessoa já mexeu neste pedido${agora ? ` (agora: ${agora.toLowerCase()})` : ""}. A fila foi atualizada.`;
  }

  if (codigo === "nao-permitida") {
    return acao === "voltar"
      ? "Já passou do prazo para voltar esta entrega."
      : "Este passo não existe mais. A fila foi atualizada.";
  }

  return codigo === "nao-encontrado"
    ? "Este pedido saiu da fila."
    : "Não foi possível mudar a etapa. Tente de novo em instantes.";
};

/**
 * Moves an order or an item. Null when it worked, otherwise the sentence to show. The id of the touch is kept while its answer is unknown (no connection), so touching again repeats the same act instead of doing it twice.
 */
export function useMudarEtapa() {
  const cliente = useQueryClient();
  const semResposta = useRef(new Map<string, string>());
  return async (toque: Toque): Promise<string | null> => {
    const chave = [toque.itemId ?? toque.pedidoId, toque.acao, toque.de].join("|");
    const acaoId = semResposta.current.get(chave) ?? uuidv7();
    semResposta.current.set(chave, acaoId);
    const body = { acaoId, de: toque.de };
    const { acao, itemId, pedidoId, recusa } = toque;
    try {
      const { data, error, response } = await (acao === "recusar"
        ? api.POST("/cozinha/itens/{itemId}/recusar", {
            params: { path: { itemId: itemId ?? "" } },
            body: { ...body, motivo: recusa?.motivo ?? null, texto: recusa?.texto ?? null },
          })
        : itemId
          ? api.POST(`/cozinha/itens/{itemId}/${acao}`, { params: { path: { itemId } }, body })
          : api.POST(`/cozinha/pedidos/{pedidoId}/${acao}`, { params: { path: { pedidoId } }, body }));
      if (response.status < 500) {
        semResposta.current.delete(chave);
      }

      if (data) {
        guardar(cliente, data);
        return null;
      }

      void cliente.invalidateQueries({ queryKey: CHAVE });
      return response.status === 403 ? SEM_PERMISSAO : emPalavras(error?.codigo, error?.etapaAtual, acao);
    } catch {
      return "Sem conexão. Toque de novo para repetir.";
    }
  };
}

/** The answer already has the order as it is: shown at once, without waiting for the stream. A delivered order with nothing left to sort out leaves; one taken back returns to its place. */
function guardar(cliente: QueryClient, pedido: PedidoDePreparo) {
  cliente.setQueryData<FilaDePreparo>(CHAVE, (fila) => {
    if (!fila) {
      return fila;
    }

    const outros = fila.pedidos.filter((p) => p.id !== pedido.id);
    const fica =
      etapaDoPedido(pedido) !== "entregue" ||
      pedido.itens.some((i) => i.etapa === "recusado" || (i.etapa === "cancelado" && i.ciente === false));
    return {
      ...fila,
      pedidos: (fica ? [...outros, pedido] : outros).sort(
        (a, b) => Date.parse(a.enviadoEm) - Date.parse(b.enviadoEm) || a.id.localeCompare(b.id),
      ),
    };
  });
}
