import { Chip, EmptyState, Tab, TabList, TabPanel, Tabs } from "@flow4tech/design-system";
import { type ReactNode, useState } from "react";
import { COLUNAS, type PedidoDePreparo } from "./quadro";

type Coluna = (typeof COLUNAS)[number] & { pedidos: PedidoDePreparo[] };

interface Props {
  pracas: { id: string; nome: string; quantos: number }[];
  praca: string;
  aoEscolherPraca: (id: string) => void;
  colunas: Coluna[];
  /** How many are late, and what this person may not do. */
  resumo: ReactNode;
  som: ReactNode;
  desenhar: (pedido: PedidoDePreparo) => ReactNode;
}

/**
 * The queue on the phone, for one hand: a chip per station, a tab per step and the orders of that step, each with its button across the card.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=mobile&tab=more&sub=kds.
 */
export function NoCelular({ pracas, praca, aoEscolherPraca, colunas, resumo, som, desenhar }: Props) {
  const [escolhida, definirEscolhida] = useState<string>(COLUNAS[0].etapa);
  // "Em preparo" leaves the short steps with its last order.
  const aba = colunas.some((c) => c.etapa === escolhida) ? escolhida : COLUNAS[0].etapa;
  return (
    <Tabs className="fp-cel" value={aba} onValueChange={definirEscolhida}>
      {pracas.length > 2 ? (
        // biome-ignore lint/a11y/useSemanticElements: chips of a filter, as on the other lists of the phone, not a form.
        <div className="lista-chips" role="group" aria-label="Praça">
          {pracas.map((p) => (
            <Chip key={p.id} selected={p.id === praca} count={p.quantos} onClick={() => aoEscolherPraca(p.id)}>
              {p.nome}
            </Chip>
          ))}
        </div>
      ) : null}
      <TabList aria-label="Etapa">
        {colunas.map((c) => (
          <Tab key={c.etapa} value={c.etapa}>
            {c.etapa === "pronto" ? "Prontos" : c.titulo} <span className="fp-conta f4-num">{c.pedidos.length}</span>
          </Tab>
        ))}
      </TabList>
      <div className="fp-barra">
        {resumo}
        {som}
      </div>
      {colunas.map((c) => (
        <TabPanel key={c.etapa} value={c.etapa}>
          {c.pedidos.length === 0 ? <EmptyState title={c.vazia} /> : <ul>{c.pedidos.map(desenhar)}</ul>}
        </TabPanel>
      ))}
    </Tabs>
  );
}
