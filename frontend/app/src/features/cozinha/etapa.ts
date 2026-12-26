import { api } from "../sessao/sessao";
import { type Acao, DEPOIS, type Etapa, NOME_DA_ETAPA, type Toque } from "./quadro";

/** Where an action leaves what it moves; undefined for the ones that move nothing forward. */
export const destino = (acao: Acao): Etapa | undefined => (DEPOIS as Partial<Record<Acao, Etapa>>)[acao];

/** Gives the step of a touch on the server. Repeating it under the same `acaoId` answers what already happened. */
export function mudarEtapa(acaoId: string, { acao, de, itemId, pedidoId, recusa }: Toque) {
  const body = { acaoId, de };
  if (acao === "ciente") {
    return api.POST("/cozinha/itens/{itemId}/ciente", { params: { path: { itemId: itemId ?? "" } } });
  }

  if (acao === "reenviar") {
    return api.POST("/cozinha/pedidos/{pedidoId}/reenviar", { params: { path: { pedidoId } }, body: { acaoId } });
  }

  if (acao === "recusar") {
    return api.POST("/cozinha/itens/{itemId}/recusar", {
      params: { path: { itemId: itemId ?? "" } },
      body: { ...body, motivo: recusa?.motivo ?? null, texto: recusa?.texto ?? null },
    });
  }

  return itemId
    ? api.POST(`/cozinha/itens/{itemId}/${acao}`, { params: { path: { itemId } }, body })
    : api.POST(`/cozinha/pedidos/{pedidoId}/${acao}`, { params: { path: { pedidoId } }, body });
}

/** Why the server refused a step, for the person who touched. */
export function recusaEmPalavras(
  erro: { codigo?: string; etapaAtual?: string | null } | undefined,
  acao: Acao,
): string {
  if (erro?.codigo === "etapa-mudou") {
    const agora = NOME_DA_ETAPA[erro.etapaAtual as Etapa];
    return `Outra pessoa já mexeu neste pedido${agora ? ` (agora: ${agora.toLowerCase()})` : ""}. A fila foi atualizada.`;
  }

  if (erro?.codigo === "nao-permitida") {
    return acao === "voltar"
      ? "Já passou do prazo para voltar esta entrega."
      : "Este passo não existe mais. A fila foi atualizada.";
  }

  return erro?.codigo === "nao-encontrado"
    ? "Este pedido saiu da fila."
    : "Não foi possível mudar a etapa. Tente de novo em instantes.";
}
