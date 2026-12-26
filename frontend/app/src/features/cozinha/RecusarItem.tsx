import { BottomSheet, Button, OptionList, Textarea } from "@flow4tech/design-system";
import { useState } from "react";
import { num } from "../dashboard/logica";
import {
  etapaDoItem,
  type ItemDePreparo,
  MOTIVO_DA_RECUSA,
  type MotivoDaRecusa,
  type PedidoDePreparo,
  type Tocar,
} from "./quadro";

const TEXTO_MAXIMO = 200;

/** What a person may refuse: the items of these orders that are still to be made. */
export const paraRecusar = (pedidos: readonly PedidoDePreparo[]) =>
  pedidos.flatMap((p) =>
    p.itens.filter((i) => ["novo", "em-preparo"].includes(i.etapa)).map((item) => ({ pedidoId: p.id, item })),
  );

const nomeDoItem = (i: ItemDePreparo) => `${num(i.quantidade)}× ${i.produtoNome}`;

interface Props {
  /** The comanda, as the board names it. */
  nome: string;
  itens: ReturnType<typeof paraRecusar>;
  /** With "acabou" the product also leaves the menu of the unit. */
  tiraDoCardapio: boolean;
  onFechar: () => void;
  aoTocar: Tocar;
}

/** The kitchen cannot make an item: which one and why. The waiter of the comanda is told. */
export function RecusarItem({ nome, itens, tiraDoCardapio, onFechar, aoTocar }: Props) {
  const [escolhido, definirEscolhido] = useState(itens.length === 1 ? (itens[0]?.item.id ?? null) : null);
  const [motivo, definirMotivo] = useState<MotivoDaRecusa | null>(null);
  const [texto, definirTexto] = useState("");
  const alvo = itens.find((i) => i.item.id === escolhido);
  const de = alvo ? etapaDoItem(alvo.item) : null;
  const limpo = texto.trim();
  const valido = alvo && de && motivo && (motivo !== "outro" || limpo !== "");

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={itens.length === 1 && alvo ? `Recusar ${nomeDoItem(alvo.item)}?` : "Recusar item"}
      description={`${nome}. O garçom recebe um aviso para falar com o cliente.`}
      size="md"
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Voltar
          </Button>
          <Button
            variant="danger"
            disabled={!valido}
            onClick={() => {
              if (alvo && de && motivo) {
                const toque = { pedidoId: alvo.pedidoId, itemId: alvo.item.id };
                aoTocar([{ ...toque, acao: "recusar", de, recusa: { motivo, texto: limpo || null } }], {
                  mensagem: `${alvo.item.produtoNome}: recusado`,
                  toques: [{ ...toque, acao: "voltar", de: "recusado" }],
                });
                onFechar();
              }
            }}
          >
            Recusar item
          </Button>
        </>
      }
    >
      {itens.length > 1 ? (
        <section className="fr-parte">
          <h3>Qual item?</h3>
          <OptionList
            label="Qual item?"
            options={itens.map(({ item }) => ({
              value: item.id,
              label: nomeDoItem(item),
              detail: [...item.opcoes, item.observacao].filter(Boolean).join(" · ") || undefined,
            }))}
            value={escolhido}
            onChange={definirEscolhido}
          />
        </section>
      ) : null}
      <section className="fr-parte">
        <h3>Por quê?</h3>
        <OptionList
          label="Por quê?"
          options={(Object.keys(MOTIVO_DA_RECUSA) as MotivoDaRecusa[]).map((m) => ({
            value: m,
            label: MOTIVO_DA_RECUSA[m],
            detail:
              m === "acabou" && tiraDoCardapio
                ? "O produto sai do cardápio desta unidade até alguém marcar que voltou."
                : undefined,
          }))}
          value={motivo}
          onChange={definirMotivo}
        />
      </section>
      <Textarea
        label={motivo === "outro" ? "Recado para o garçom" : "Recado para o garçom (opcional)"}
        rows={2}
        maxLength={TEXTO_MAXIMO}
        value={texto}
        onChange={(e) => definirTexto(e.target.value)}
      />
    </BottomSheet>
  );
}
