import type { Comanda } from "../tipos";

interface Props {
  comanda: Comanda;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  pode: (permissao: string) => boolean;
}

/** The place of the customer of the comanda in the header: empty until F4-0190 draws it. */
export function Cliente(_props: Props) {
  return null;
}
