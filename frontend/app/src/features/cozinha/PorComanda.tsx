import { BottomSheet, Button, SectionCard, Tag, ToneBadge, useFaixa } from "@flow4tech/design-system";
import { useState } from "react";
import { duracao } from "../comandas/lista";
import { num } from "../dashboard/logica";
import { Ciente, hora, Item, REENVIAR } from "./PedidoNoQuadro";
import {
  atrasado,
  avancar,
  avancarComanda,
  type ComandaNaFila,
  DEPOIS,
  etapaDoItem,
  etapaDoPedido,
  type ItemDePreparo,
  NOME_DA_ETAPA,
  type PedidoDePreparo,
  porComanda,
  porPreparar,
  recusado,
  reenviado,
  type Tocar,
  voltar,
} from "./quadro";
import { paraRecusar } from "./RecusarItem";

interface Props {
  pedidos: PedidoDePreparo[];
  /** The names of the stations. */
  nomes: ReadonlyMap<string, string>;
  agora: number;
  alvo: number;
  curta: boolean;
  pode: (permissao: string) => boolean;
  ocupado: string | null;
  aoTocar: Tocar;
  /** Opens the refusal of an item of these orders. */
  aoRecusar: (nome: string, pedidos: PedidoDePreparo[]) => void;
}

/**
 * The queue by comanda: a row each, whose button moves the whole comanda, and its items on the side to move one by one (a window where there is no room for a side).
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/cozinha-opcoes.html, option A.
 */
export function PorComanda({ pedidos, ...resto }: Props) {
  const [aberta, definirAberta] = useState<string | null>(null);
  const lado = useFaixa() === "computador";
  const comandas = porComanda(pedidos);
  const prontas = comandas.filter((c) => c.etapa === "pronto" || c.etapa === "entregue");
  const porFazer = comandas.filter((c) => !prontas.includes(c));
  const escolhida = comandas.find((c) => c.id === aberta);
  const lista = (nome: string, quais: ComandaNaFila[]) => (
    <ul className="fc-lista" aria-label={nome}>
      {quais.map((c) => (
        <Linha
          key={c.id}
          comanda={c}
          aberta={c.id === aberta}
          aoAbrir={() => definirAberta(c.id === aberta ? null : c.id)}
          {...resto}
        />
      ))}
    </ul>
  );

  return (
    <div className="fc">
      <div className="fc-filas">
        {porFazer.length > 0 ? lista("Comandas a preparar", porFazer) : <p className="fp-vazia">Nada na fila</p>}
        {prontas.length > 0 ? (
          <>
            <h2>
              Prontas, esperando o garçom <span className="fp-conta f4-num">{prontas.length}</span>
            </h2>
            {lista("Prontas, esperando o garçom", prontas)}
          </>
        ) : null}
      </div>
      {lado ? (
        <SectionCard title={escolhida?.nome ?? "Itens da comanda"} description={escolhida?.garcomNome}>
          {escolhida ? (
            <ItensDaComanda comanda={escolhida} {...resto} />
          ) : (
            <p className="fp-vazia">
              Toque numa comanda para ver os itens e marcar um por um. Para a comanda inteira, use o botão da linha.
            </p>
          )}
        </SectionCard>
      ) : (
        <BottomSheet
          open={escolhida !== undefined}
          onOpenChange={(continua) => !continua && definirAberta(null)}
          title={escolhida?.nome ?? ""}
          description={escolhida?.garcomNome}
          size="md"
          closeButton
        >
          {escolhida ? <ItensDaComanda comanda={escolhida} {...resto} /> : null}
        </BottomSheet>
      )}
    </div>
  );
}

type DaComanda = Omit<Props, "pedidos"> & { comanda: ComandaNaFila };

function Linha({
  comanda,
  aberta,
  aoAbrir,
  agora,
  alvo,
  ...resto
}: DaComanda & { aberta: boolean; aoAbrir: () => void }) {
  const atraso = comanda.pedidos.some((p) => atrasado(p, agora, alvo));
  const itens = comanda.pedidos.flatMap((p) => p.itens);
  return (
    <li className="fc-linha" data-atrasado={atraso || undefined} data-aberta={aberta || undefined}>
      <span className="fc-tempo">
        <b className="f4-num">{duracao(Math.max(0, Math.floor((agora - Date.parse(comanda.desde)) / 60_000)))}</b>
        {atraso ? <ToneBadge tone="alert">Atrasado</ToneBadge> : null}
        {comanda.pedidos.some(reenviado) ? <ToneBadge tone="warning">Reenvio</ToneBadge> : null}
      </span>
      <span className="fc-nome">
        {/* The whole row opens it: the button covers the row, under the buttons of the end. */}
        <button type="button" aria-expanded={aberta} onClick={aoAbrir}>
          {comanda.nome}
        </button>
        <small>
          {comanda.garcomNome} · {hora.format(new Date(comanda.desde))}
        </small>
      </span>
      <span className="fc-resumo">
        {itens.map((i) => (
          <Resumo key={i.id} item={i} />
        ))}
      </span>
      <Acoes comanda={comanda} pequeno {...resto} />
    </li>
  );
}

function Resumo({ item }: { item: ItemDePreparo }) {
  const etapa = etapaDoItem(item);
  const texto = `${num(item.quantidade)}× ${item.produtoNome}`;
  return (
    <span>
      {etapa === null ? <s>{texto}</s> : texto}
      {etapa === "pronto" ? (
        <small> (pronto)</small>
      ) : etapa === null ? (
        <small>{recusado(item) ? " (recusado)" : " (cancelado)"}</small>
      ) : null}
      {item.observacao ? <small> {item.observacao}</small> : null}
    </span>
  );
}

/** The buttons of the whole comanda. */
function Acoes({
  comanda,
  curta,
  pode,
  ocupado,
  aoTocar,
  aoRecusar,
  pequeno = false,
}: Pick<DaComanda, "comanda" | "curta" | "pode" | "ocupado" | "aoTocar" | "aoRecusar"> & { pequeno?: boolean }) {
  const passo = avancarComanda(comanda, curta);
  // The row only takes back what is ready; the items, where a comanda is worked on, also what was begun by mistake.
  const { etapa } = comanda;
  const atras = etapa === "pronto" || !pequeno ? voltar(etapa) : null;
  const tamanho = pequeno ? "sm" : "md";
  return (
    <span className="fc-acoes">
      {passo?.permissoes.every(pode) ? (
        <Button
          size={tamanho}
          variant={passo.nome === "Entregue" ? "secondary" : "primary"}
          loading={comanda.pedidos.some((p) => p.id === ocupado)}
          disabled={ocupado !== null}
          aria-label={`${passo.nome}: ${comanda.nome}`}
          onClick={() =>
            aoTocar(
              passo.toques,
              passo.desfazer
                ? {
                    mensagem: `${comanda.nome}: ${passo.nome === "Entregue" ? "entregue" : "em preparo"}`,
                    toques: passo.desfazer,
                  }
                : undefined,
            )
          }
        >
          {passo.nome}
        </Button>
      ) : null}
      {etapa && atras && pode(atras.permissao) ? (
        <Button
          size={tamanho}
          variant="ghost"
          disabled={ocupado !== null}
          aria-label={`Voltar: ${comanda.nome}`}
          onClick={() =>
            aoTocar(
              comanda.pedidos
                .filter((p) => etapaDoPedido(p) === etapa)
                .map((p) => ({ pedidoId: p.id, acao: atras.acao, de: etapa })),
            )
          }
        >
          Voltar
        </Button>
      ) : null}
      {!pequeno && paraRecusar(comanda.pedidos).length > 0 && pode("cozinha:marcar-pronto") ? (
        <Button
          variant="ghost"
          disabled={ocupado !== null}
          aria-label={`Recusar item: ${comanda.nome}`}
          onClick={() => aoRecusar(comanda.nome, comanda.pedidos)}
        >
          Recusar item
        </Button>
      ) : null}
      {!pequeno && comanda.pedidos.some(porPreparar) && pode(REENVIAR) ? (
        <Button
          variant="ghost"
          disabled={ocupado !== null}
          aria-label={`Reenviar: ${comanda.nome}`}
          onClick={() =>
            aoTocar(
              comanda.pedidos.filter(porPreparar).map((p) => ({
                pedidoId: p.id,
                acao: "reenviar",
                de: etapaDoPedido(p) ?? "novo",
              })),
            )
          }
        >
          Reenviar
        </Button>
      ) : null}
    </span>
  );
}

/** The items by station: a touch moves one alone, and one already ready goes back. */
function ItensDaComanda({ comanda, nomes, curta, pode, ocupado, aoTocar, aoRecusar }: DaComanda) {
  return (
    <div className="fc-itens">
      {comanda.pedidos.map((p) => (
        <section key={p.id} aria-label={`Pedido das ${hora.format(new Date(p.enviadoEm))}`}>
          <p>
            {p.pracaId && nomes.has(p.pracaId) ? <Tag>{nomes.get(p.pracaId)}</Tag> : null}
            <small>Enviado às {hora.format(new Date(p.enviadoEm))}</small>
          </p>
          <ul className="fp-itens">
            {p.itens.map((item) => {
              const etapa = etapaDoItem(item);
              const de = recusado(item) ? "recusado" : etapa;
              const passo = de === "pronto" || de === "recusado" ? voltar(de) : avancar(de, curta);
              const conteudo = <Item item={item} etapa={etapa} />;
              const toque = { pedidoId: p.id, itemId: item.id };
              return (
                <li key={item.id}>
                  {de && passo && pode(passo.permissao) ? (
                    <button
                      type="button"
                      className="fp-item"
                      disabled={ocupado !== null}
                      onClick={() =>
                        aoTocar(
                          [{ ...toque, acao: passo.acao, de }],
                          passo.acao === "voltar"
                            ? undefined
                            : {
                                mensagem: `${item.produtoNome}: ${NOME_DA_ETAPA[DEPOIS[passo.acao]].toLowerCase()}`,
                                toques: [{ ...toque, acao: "voltar", de: DEPOIS[passo.acao] }],
                              },
                        )
                      }
                    >
                      {conteudo}
                      <span className="f4-visually-hidden">{`. ${passo.nome}`}</span>
                    </button>
                  ) : (
                    <div className="fp-item">
                      {conteudo}
                      <Ciente pedido={p} item={item} ocupado={ocupado} aoTocar={aoTocar} />
                    </div>
                  )}
                </li>
              );
            })}
          </ul>
        </section>
      ))}
      <Acoes comanda={comanda} curta={curta} pode={pode} ocupado={ocupado} aoTocar={aoTocar} aoRecusar={aoRecusar} />
    </div>
  );
}
