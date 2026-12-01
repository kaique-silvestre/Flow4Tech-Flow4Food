import type { ReactNode } from "react";
import type { ContaDaComanda, ItemDaConta } from "../rodada";
import type { Comanda } from "../tipos";
import type { EstadoDaConta } from "./useEstadoDaConta";

/** Everything the bill of the open comanda needs: handed to the "Conta" tab and to the sheets of the bill. */
export interface ContextoDaConta {
  comanda: Comanda;
  conta: ContaDaComanda;
  /** The launched items (the ones that count in the bill). */
  itens: ItemDaConta[];
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  setAviso: (aviso: string | null) => void;
  pode: (permissao: string) => boolean;
  /** An earlier action of this comanda is still waiting in the queue. */
  filaDaComanda: boolean;
  estado: EstadoDaConta;
}

/** The place of the "Conta" tab of the comanda, around its body (items and menu): it shows the body as it is. The bill is drawn over it, as a window of the comanda's size (`FecharContaSheet`), so it keeps its own dialog, focus and Escape. */
export function AbaConta({ children }: ContextoDaConta & { children: ReactNode }) {
  return <>{children}</>;
}
