import type { components } from "@flow4tech/api-client";
import { num } from "../dashboard/logica";

export type PedidoDePreparo = components["schemas"]["PedidoDePreparoDto"];
export type ItemDePreparo = components["schemas"]["ItemDePreparoDto"];
export type Etapa = "novo" | "em-preparo" | "pronto" | "entregue";
export type Acao = "comecar" | "pronto" | "entregue" | "voltar" | "recusar" | "ciente" | "reenviar";
/** The actions that take an item one step forward. */
export type Avanco = "comecar" | "pronto" | "entregue";
export type MotivoDaRecusa = "acabou" | "problema" | "outro";

export const MOTIVO_DA_RECUSA: Record<MotivoDaRecusa, string> = {
  acabou: "Acabou",
  problema: "Problema no preparo",
  outro: "Outro motivo",
};

/** What a person touched: a whole order, or one item of it. `de` is the step on the screen at that moment. */
export interface Toque {
  pedidoId: string;
  itemId?: string;
  acao: Acao;
  de: Etapa | "recusado" | "cancelado";
  /** Only, and always, when refusing an item. */
  recusa?: { motivo: MotivoDaRecusa; texto: string | null };
}

/** Sends the touches in order; with `desfazer`, a message offers the way back for a few seconds. */
export type Tocar = (toques: Toque[], desfazer?: { mensagem: string; toques: Toque[] }) => void;

export const DEPOIS: Record<Avanco, Etapa> = {
  comecar: "em-preparo",
  pronto: "pronto",
  entregue: "entregue",
};

const CAMINHO: readonly Etapa[] = ["novo", "em-preparo", "pronto", "entregue"];

export const NOME_DA_ETAPA: Record<Etapa, string> = {
  novo: "Novo",
  "em-preparo": "Em preparo",
  pronto: "Pronto",
  entregue: "Entregue",
};

export const COLUNAS = [
  { etapa: "novo", titulo: "Novos", vazia: "Nenhum pedido novo" },
  { etapa: "em-preparo", titulo: "Em preparo", vazia: "Nada em preparo" },
  { etapa: "pronto", titulo: "Prontos para servir", vazia: "Nada esperando o garçom" },
] as const;

/** The step of an item, or null when it left the way (cancelled or refused). */
export const etapaDoItem = (item: ItemDePreparo): Etapa | null => CAMINHO.find((e) => e === item.etapa) ?? null;

/** The kitchen refused it and the waiter has not sorted it out yet. */
export const recusado = (item: ItemDePreparo) => item.etapa === "recusado";

/** Cancelled after it was sent, and nobody at the station said they saw it. */
export const semCiente = (item: ItemDePreparo) => item.etapa === "cancelado" && item.ciente === false;

/** The step of the order: the one of its item that is furthest behind, as the server counts it. Null when nothing is left to prepare. */
export function etapaDoPedido(pedido: PedidoDePreparo): Etapa | null {
  const etapas = pedido.itens.map(etapaDoItem);
  return CAMINHO.find((e) => etapas.includes(e)) ?? null;
}

/** Whether the order still has something to do on the queue: a step to give, a cancellation nobody saw, or a refusal the waiter did not sort out. */
export const ficaNaFila = (pedido: PedidoDePreparo) =>
  etapaDoPedido(pedido) !== "entregue" || pedido.itens.some((i) => recusado(i) || semCiente(i));

/** The queue as it will be when the touches still waiting for a connection arrive, in order. Like the server, a touch only moves what is at the step it was given from. */
export function comToques(
  pedidos: readonly PedidoDePreparo[],
  toques: readonly Toque[],
  curta: boolean,
): PedidoDePreparo[] {
  const antes: Record<Etapa, Etapa> = {
    novo: "novo",
    "em-preparo": "novo",
    pronto: curta ? "novo" : "em-preparo",
    entregue: "pronto",
  };
  const mover = (pedido: PedidoDePreparo, { acao, de, itemId }: Toque): PedidoDePreparo => {
    if (acao === "ciente" || de === "cancelado") {
      return { ...pedido, itens: pedido.itens.map((i) => (i.id === itemId ? { ...i, ciente: true } : i)) };
    }

    // Refusing, and taking it back, never waits; an order sent again stays at its step.
    return acao === "recusar" ||
      acao === "reenviar" ||
      de === "recusado" ||
      (itemId === undefined && etapaDoPedido(pedido) !== de)
      ? pedido
      : {
          ...pedido,
          itens: pedido.itens.map((i) =>
            i.etapa === de && (itemId === undefined || i.id === itemId)
              ? { ...i, etapa: acao === "voltar" ? antes[de] : DEPOIS[acao] }
              : i,
          ),
        };
  };
  return pedidos
    .map((p) => toques.filter((t) => t.pedidoId === p.id).reduce(mover, p))
    .filter((p, i) => p === pedidos[i] || ficaNaFila(p));
}

/** Where the order is drawn. One that only waits for somebody to see a cancellation, or for the waiter to sort out a refusal, stays where it would be seen first. */
export function colunaDoPedido(pedido: PedidoDePreparo): (typeof COLUNAS)[number]["etapa"] {
  const etapa = etapaDoPedido(pedido);
  return etapa === null ? "novo" : etapa === "entregue" ? "pronto" : etapa;
}

export interface Passo {
  acao: Avanco | "voltar";
  /** The word of the button. */
  nome: string;
  permissao: string;
}

/** One step forward from `etapa`; null after the last. With the short steps an item goes from new to ready. */
export function avancar(etapa: Etapa | null, curta: boolean): Passo | null {
  switch (etapa) {
    case "novo":
      return curta
        ? { acao: "pronto", nome: "Marcar pronto", permissao: "cozinha:marcar-pronto" }
        : { acao: "comecar", nome: "Começar", permissao: "cozinha:marcar-preparo" };
    case "em-preparo":
      return { acao: "pronto", nome: "Marcar pronto", permissao: "cozinha:marcar-pronto" };
    case "pronto":
      return { acao: "entregue", nome: "Entregue", permissao: "cozinha:marcar-entregue" };
    default:
      return null;
  }
}

/** One step back asks for the permission of the step it undoes. */
export function voltar(etapa: Etapa | "recusado" | null): Passo | null {
  const permissao = {
    "em-preparo": "cozinha:marcar-preparo",
    pronto: "cozinha:marcar-pronto",
    entregue: "cozinha:marcar-entregue",
    recusado: "cozinha:marcar-pronto",
  }[etapa as string];
  return permissao ? { acao: "voltar", nome: "Voltar", permissao } : null;
}

/** There is still something of it to prepare: only then it can be sent again, and only then it matters that it was. */
export const porPreparar = (pedido: PedidoDePreparo) => ["novo", "em-preparo"].includes(etapaDoPedido(pedido) ?? "");

/** Sent again and still to prepare. */
export const reenviado = (pedido: PedidoDePreparo) => pedido.reenviadoEm != null && porPreparar(pedido);

/** The order of the queue, as the server gives it: what was sent again first, then the oldest. */
export const antesNaFila = (a: PedidoDePreparo, b: PedidoDePreparo) =>
  Number(a.reenviadoEm == null) - Number(b.reenviadoEm == null) ||
  Date.parse(a.enviadoEm) - Date.parse(b.enviadoEm) ||
  a.id.localeCompare(b.id);

/** Minutes since the order was sent, by the server's clock (`agora` already carries the measured difference). */
export const minutosDeEspera = (pedido: PedidoDePreparo, agora: number) =>
  Math.max(0, Math.floor((agora - Date.parse(pedido.enviadoEm)) / 60_000));

/** Past the target time and still not ready. */
export function atrasado(pedido: PedidoDePreparo, agora: number, tempoAlvo: number): boolean {
  const etapa = etapaDoPedido(pedido);
  return (etapa === "novo" || etapa === "em-preparo") && (agora - Date.parse(pedido.enviadoEm)) / 60_000 > tempoAlvo;
}

/** "Nº 12 · Mesa 4": the number, then the table, and the name only when it says something else. */
export function nomeDaComanda(
  pedido: Pick<PedidoDePreparo, "comandaNumero" | "comandaIdentificacao" | "mesa">,
): string {
  const nome = pedido.comandaIdentificacao;
  const mesa = pedido.mesa && !nome.includes(pedido.mesa) ? [pedido.mesa] : [];
  return [`Nº ${num(pedido.comandaNumero)}`, nome, ...mesa].join(" · ");
}

/** The orders of one comanda, with the ones still to prepare. */
export interface ComandaNaFila {
  id: string;
  nome: string;
  garcomNome: string;
  pedidos: PedidoDePreparo[];
  /** Since when it waits: its oldest unfinished order, or its oldest one when everything is ready. */
  desde: string;
  etapa: Etapa | null;
}

const terminado = (p: PedidoDePreparo) => ["pronto", "entregue", null].includes(etapaDoPedido(p));

/** The queue by comanda: what was sent again first, then the oldest. Its step is the one of the item furthest behind. */
export function porComanda(pedidos: readonly PedidoDePreparo[]): ComandaNaFila[] {
  const grupos = new Map<string, PedidoDePreparo[]>();
  for (const p of pedidos) {
    grupos.set(p.comandaId, [...(grupos.get(p.comandaId) ?? []), p]);
  }

  return [...grupos.values()]
    .map((lista) => {
      const [primeiro] = lista as [PedidoDePreparo];
      const etapas = lista.map(etapaDoPedido);
      return {
        id: primeiro.comandaId,
        nome: nomeDaComanda(primeiro),
        garcomNome: primeiro.garcomNome,
        pedidos: lista,
        desde: (lista.find((p) => !terminado(p)) ?? primeiro).enviadoEm,
        etapa: CAMINHO.find((e) => etapas.includes(e)) ?? null,
      };
    })
    .sort(
      (a, b) =>
        Number(b.pedidos.some(reenviado)) - Number(a.pedidos.some(reenviado)) ||
        Date.parse(a.desde) - Date.parse(b.desde),
    );
}

/** One touch for the whole comanda: start it while nothing began, then everything ready (passing by "em preparo" what had not begun), then delivered. Null when there is nothing left to do. */
export function avancarComanda(
  comanda: ComandaNaFila,
  curta: boolean,
): { nome: string; permissoes: string[]; toques: Toque[]; desfazer: Toque[] | null } | null {
  const abertos = comanda.pedidos.filter((p) => !terminado(p));
  const parados = abertos.every((p) => p.itens.every((i) => [null, "novo"].includes(etapaDoItem(i))));
  const mover = (p: PedidoDePreparo, acao: Acao, de: Etapa): Toque => ({ pedidoId: p.id, acao, de });
  if (abertos.length === 0) {
    const prontos = comanda.pedidos.filter((p) => etapaDoPedido(p) === "pronto");
    return prontos.length === 0
      ? null
      : {
          nome: "Entregue",
          permissoes: ["cozinha:marcar-entregue"],
          toques: prontos.map((p) => mover(p, "entregue", "pronto")),
          desfazer: prontos.map((p) => mover(p, "voltar", "entregue")),
        };
  }

  if (parados && !curta) {
    return {
      nome: "Começar",
      permissoes: ["cozinha:marcar-preparo"],
      toques: abertos.map((p) => mover(p, "comecar", "novo")),
      desfazer: abertos.map((p) => mover(p, "voltar", "em-preparo")),
    };
  }

  const novos = abertos.filter((p) => etapaDoPedido(p) === "novo");
  return {
    nome: "Tudo pronto",
    permissoes: ["cozinha:marcar-pronto", ...(novos.length > 0 && !curta ? ["cozinha:marcar-preparo"] : [])],
    toques: abertos.flatMap((p) => {
      const etapa = etapaDoPedido(p) as Etapa;
      return curta || etapa !== "novo"
        ? [mover(p, "pronto", etapa)]
        : [mover(p, "comecar", "novo"), mover(p, "pronto", "em-preparo")];
    }),
    // What had begun and what had not are mixed now: the way back is "Voltar", order by order.
    desfazer: null,
  };
}
