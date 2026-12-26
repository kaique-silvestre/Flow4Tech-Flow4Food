import { Button, Tag, ToneBadge } from "@flow4tech/design-system";
import type { ReactNode } from "react";
import { duracao } from "../comandas/lista";
import { num } from "../dashboard/logica";
import {
  type Avanco,
  avancar,
  DEPOIS,
  type Etapa,
  etapaDoItem,
  etapaDoPedido,
  type ItemDePreparo,
  MOTIVO_DA_RECUSA,
  type MotivoDaRecusa,
  minutosDeEspera,
  NOME_DA_ETAPA,
  nomeDaComanda,
  type PedidoDePreparo,
  porPreparar,
  recusado,
  reenviado,
  semCiente,
  type Tocar,
  voltar,
} from "./quadro";
import { paraRecusar } from "./RecusarItem";

export const hora = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });

/** Sends an order to its station again. */
export const REENVIAR = "cozinha:reenviar-pedido";

interface Props {
  pedido: PedidoDePreparo;
  praca: string | undefined;
  /** Now by the server's clock, in ms. */
  agora: number;
  /** The word of a late order; null when it is on time. */
  atraso: ReactNode;
  curta: boolean;
  pode: (permissao: string) => boolean;
  /** The order or item whose touch is on its way. */
  ocupado: string | null;
  aoTocar: Tocar;
  /** Opens the refusal of an item of these orders. */
  aoRecusar: (nome: string, pedidos: PedidoDePreparo[]) => void;
}

/** An order of the kitchen: the comanda, how long it waits, its items and the next step. A touch on an item moves that item alone. */
export function PedidoNoQuadro({ pedido, praca, agora, atraso, curta, pode, ocupado, aoTocar, aoRecusar }: Props) {
  const etapa = etapaDoPedido(pedido);
  const nome = nomeDaComanda(pedido);
  const seguinte = avancar(etapa, curta);
  const anterior = voltar(etapa);
  const vivos = pedido.itens.filter((i) => etapaDoItem(i) !== null).length;
  const minutos = minutosDeEspera(pedido, agora);
  const podeReenviar = porPreparar(pedido) && pode(REENVIAR);

  function tocarItem(item: ItemDePreparo, de: Etapa, acao: Avanco) {
    const toque = { pedidoId: pedido.id, itemId: item.id };
    aoTocar([{ ...toque, acao, de }], {
      mensagem: `${item.produtoNome}: ${NOME_DA_ETAPA[DEPOIS[acao]].toLowerCase()}`,
      toques: [{ ...toque, acao: "voltar", de: DEPOIS[acao] }],
    });
  }

  return (
    <li className="fp-pedido" data-atrasado={atraso ? true : undefined}>
      <header>
        <div>
          <h3>{nome}</h3>
          <small>
            {pedido.garcomNome} · {hora.format(new Date(pedido.enviadoEm))}
          </small>
        </div>
        {praca ? <Tag>{praca}</Tag> : null}
      </header>
      <p className="fp-espera">
        <span className="f4-visually-hidden">Esperando há </span>
        <b className="f4-num">{duracao(minutos)}</b>
        {atraso}
        {reenviado(pedido) ? <ToneBadge tone="warning">Reenvio</ToneBadge> : null}
      </p>
      <ul className="fp-itens">
        {pedido.itens.map((item) => {
          const daVez = etapaDoItem(item);
          const passo = vivos > 1 ? avancar(daVez, curta) : null;
          const conteudo = <Item item={item} etapa={daVez !== etapa ? daVez : null} />;
          return (
            <li key={item.id}>
              {daVez && passo && passo.acao !== "voltar" && pode(passo.permissao) ? (
                <button
                  type="button"
                  className="fp-item"
                  disabled={ocupado !== null}
                  onClick={() => tocarItem(item, daVez, passo.acao as Avanco)}
                >
                  {conteudo}
                  <span className="f4-visually-hidden">{`. ${passo.nome} só este item, ${nome}`}</span>
                </button>
              ) : recusado(item) && pode("cozinha:marcar-pronto") ? (
                <button
                  type="button"
                  className="fp-item"
                  disabled={ocupado !== null}
                  onClick={() => aoTocar([{ pedidoId: pedido.id, itemId: item.id, acao: "voltar", de: "recusado" }])}
                >
                  {conteudo}
                  <span className="f4-visually-hidden">{`. Desfazer a recusa, ${nome}`}</span>
                </button>
              ) : (
                <div className="fp-item">
                  {conteudo}
                  <Ciente pedido={pedido} item={item} ocupado={ocupado} aoTocar={aoTocar} />
                </div>
              )}
            </li>
          );
        })}
      </ul>
      {(seguinte && pode(seguinte.permissao)) || (anterior && pode(anterior.permissao)) || podeReenviar ? (
        <footer>
          {etapa && seguinte && pode(seguinte.permissao) ? (
            <Button
              variant={etapa === "pronto" ? "secondary" : "primary"}
              loading={ocupado === pedido.id}
              disabled={ocupado !== null}
              aria-label={`${seguinte.nome}: ${nome}`}
              onClick={() =>
                aoTocar(
                  [{ pedidoId: pedido.id, acao: seguinte.acao, de: etapa }],
                  // A delivered order leaves the board, and its "Voltar" with it.
                  seguinte.acao === "entregue"
                    ? {
                        mensagem: `${nome}: entregue`,
                        toques: [{ pedidoId: pedido.id, acao: "voltar", de: "entregue" }],
                      }
                    : undefined,
                )
              }
            >
              {seguinte.nome}
            </Button>
          ) : null}
          {etapa && anterior && pode(anterior.permissao) ? (
            <Button
              variant="ghost"
              disabled={ocupado !== null}
              aria-label={`Voltar: ${nome}`}
              onClick={() => aoTocar([{ pedidoId: pedido.id, acao: "voltar", de: etapa }])}
            >
              Voltar
            </Button>
          ) : null}
          {paraRecusar([pedido]).length > 0 && pode("cozinha:marcar-pronto") ? (
            <Button
              variant="ghost"
              disabled={ocupado !== null}
              aria-label={`Recusar item: ${nome}`}
              onClick={() => aoRecusar(nome, [pedido])}
            >
              Recusar
            </Button>
          ) : null}
          {etapa && podeReenviar ? (
            <Button
              variant="ghost"
              disabled={ocupado !== null}
              aria-label={`Reenviar: ${nome}`}
              onClick={() => aoTocar([{ pedidoId: pedido.id, acao: "reenviar", de: etapa }])}
            >
              Reenviar
            </Button>
          ) : null}
        </footer>
      ) : null}
    </li>
  );
}

/** Says the station saw the cancellation: only then the item leaves the queue. Whoever sees the queue may say it. */
export function Ciente({
  pedido,
  item,
  ocupado,
  aoTocar,
}: Pick<Props, "pedido" | "ocupado" | "aoTocar"> & { item: ItemDePreparo }) {
  return semCiente(item) ? (
    <Button
      size="sm"
      variant="secondary"
      loading={ocupado === item.id}
      disabled={ocupado !== null}
      aria-label={`Ciente: ${item.produtoNome} cancelado, ${nomeDaComanda(pedido)}`}
      onClick={() => aoTocar([{ pedidoId: pedido.id, itemId: item.id, acao: "ciente", de: "cancelado" }])}
    >
      Ciente
    </Button>
  ) : null;
}

/** An item in words. `etapa`: its step, when the place it is in does not say it. */
export function Item({ item, etapa }: { item: ItemDePreparo; etapa: Etapa | null }) {
  const fora = etapaDoItem(item) === null;
  const detalhes = [...item.opcoes, ...(item.observacao ? [item.observacao] : [])];
  const motivo = item.motivoDaRecusa ? MOTIVO_DA_RECUSA[item.motivoDaRecusa as MotivoDaRecusa] : null;
  const nome = (
    <>
      <b className="f4-num">{num(item.quantidade)}×</b> {item.produtoNome}
    </>
  );
  return (
    <>
      <span className="fp-item-nome">
        {fora ? <s>{nome}</s> : <span>{nome}</span>}
        {detalhes.length > 0 ? <small>{detalhes.join(" · ")}</small> : null}
        {motivo ? <small>{[motivo, item.textoDaRecusa].filter(Boolean).join(": ")}. Avisamos o garçom.</small> : null}
        {item.assento != null ? <small>Lugar {num(item.assento)}</small> : null}
      </span>
      {fora ? (
        <ToneBadge tone="alert">{item.etapa === "recusado" ? "Recusado" : "Cancelado"}</ToneBadge>
      ) : etapa ? (
        <ToneBadge tone={etapa === "novo" ? "neutral" : etapa === "em-preparo" ? "warning" : "success"}>
          {NOME_DA_ETAPA[etapa]}
        </ToneBadge>
      ) : null}
      {item.alterado && !fora ? <ToneBadge tone="warning">Alterado</ToneBadge> : null}
    </>
  );
}
