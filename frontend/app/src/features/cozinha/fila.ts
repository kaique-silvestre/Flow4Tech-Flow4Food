import { type QueryClient, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { useFluxo } from "../comandas/fluxo";
import { uuidv7 } from "../comandas/uuid";
import { num } from "../dashboard/logica";
import { enfileirarPreparo, lerFila, ouvirPreparo, preparosNaFila, useFila } from "../fila/fila";
import { api } from "../sessao/sessao";
import { mudarEtapa, recusaEmPalavras } from "./etapa";
import { type Acao, comToques, ficaNaFila, nomeDaComanda, type PedidoDePreparo, type Toque } from "./quadro";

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

/** The queue, live: an event reloads it when the stream is ahead of the screen, and each new connection always does. While the stream is down it is asked for again every few seconds. The touches still waiting to be sent are already on it. */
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
  const { acoes } = useFila();
  useEffect(() => ouvirPreparo((pedido) => mostrar(cliente, pedido)), [cliente]);
  const { data } = consulta;
  return {
    ...consulta,
    data: data && { ...data, pedidos: comToques(data.pedidos, preparosNaFila(acoes), data.etapas === "curta") },
    reconectando,
  };
}

const NOME_DO_PASSO: Record<Acao, string> = {
  comecar: "Começar",
  pronto: "Marcar pronto",
  entregue: "Entregue",
  voltar: "Voltar",
  recusar: "Recusar",
};

/**
 * Moves an order or an item. Null when it worked, otherwise the sentence to show. The id of the touch is kept while its answer is unknown (no connection), so touching again repeats the same act instead of
 * doing it twice. With `guardar` (the phone) a touch that cannot go now waits in the pending-actions queue instead, under that same id.
 */
export function useMudarEtapa(guardar: boolean) {
  const cliente = useQueryClient();
  const semResposta = useRef(new Map<string, string>());
  return async (toque: Toque): Promise<string | null> => {
    const chave = [toque.itemId ?? toque.pedidoId, toque.acao, toque.de].join("|");
    const acaoId = semResposta.current.get(chave) ?? uuidv7();
    const enfileirar = () => {
      const pedido = naTela(cliente)?.pedidos.find((p) => p.id === toque.pedidoId);
      const item = pedido?.itens.find((i) => i.id === toque.itemId);
      semResposta.current.delete(chave);
      enfileirarPreparo({
        acaoId,
        comandaId: pedido?.comandaId ?? "",
        preparo: toque,
        titulo: `${NOME_DO_PASSO[toque.acao]} · ${pedido ? nomeDaComanda(pedido) : "Pedido da cozinha"}`,
        detalhe: item ? `${num(item.quantidade)}× ${item.produtoNome}` : "Pedido inteiro",
      });
      return null;
    };

    // A recusal tells the waiter now and may take the product off the menu: it never waits for the connection, nor does taking it back.
    const recusa = toque.acao === "recusar" || toque.de === "recusado";
    const podeEsperar = guardar && !recusa;

    // Behind what already waits for this order, never ahead of it.
    if (preparosNaFila(lerFila()).some((t) => t.pedidoId === toque.pedidoId)) {
      return recusa
        ? "Há um toque deste pedido esperando a conexão. Tente de novo quando ele for enviado."
        : enfileirar();
    }

    semResposta.current.set(chave, acaoId);
    try {
      const { data, error, response } = await mudarEtapa(acaoId, toque);
      if (response.status >= 500 && podeEsperar) {
        return enfileirar();
      }

      if (response.status < 500) {
        semResposta.current.delete(chave);
      }

      if (data) {
        mostrar(cliente, data);
        return null;
      }

      void cliente.invalidateQueries({ queryKey: CHAVE });
      return response.status === 403 ? SEM_PERMISSAO : recusaEmPalavras(error, toque.acao);
    } catch {
      return podeEsperar ? enfileirar() : "Sem conexão. Toque de novo para repetir.";
    }
  };
}

/** The answer already has the order as it is: shown at once, without waiting for the stream. A delivered order with nothing left to sort out leaves; one taken back returns to its place. */
function mostrar(cliente: QueryClient, pedido: PedidoDePreparo) {
  cliente.setQueryData<FilaDePreparo>(CHAVE, (fila) => {
    if (!fila) {
      return fila;
    }

    const outros = fila.pedidos.filter((p) => p.id !== pedido.id);
    return {
      ...fila,
      pedidos: (ficaNaFila(pedido) ? [...outros, pedido] : outros).sort(
        (a, b) => Date.parse(a.enviadoEm) - Date.parse(b.enviadoEm) || a.id.localeCompare(b.id),
      ),
    };
  });
}
