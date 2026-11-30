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

/** The place of the "Conta" tab of the comanda, around its body (items and menu): today it shows the body as it is; F4-0189 draws the tab here. */
export function AbaConta({ children }: ContextoDaConta & { children: ReactNode }) {
  return <>{children}</>;
}
