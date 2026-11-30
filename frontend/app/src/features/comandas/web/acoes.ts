import type { MenuItem } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import type { Comanda } from "../tipos";

declare module "@tanstack/react-router" {
  interface HistoryState {
    /** Asks the comanda screen to open the closing sheet ("Fechar conta" of a card); it is no part of the address. */
    fecharConta?: boolean;
  }
}

/** Opens a comanda from the screen of the web, keeping the filters and the view in the address. */
export function useAbrirComanda() {
  const navigate = useNavigate();
  return (comanda: Comanda) =>
    void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id }, search: true });
}

/** The menu of a comanda in a card or in a table row. */
export function useAcoesDaComanda(onEstornar: ((comanda: Comanda) => void) | undefined) {
  const abrir = useAbrirComanda();
  return (comanda: Comanda): MenuItem[] => [
    { label: "Abrir detalhe", onSelect: () => abrir(comanda) },
    ...(onEstornar ? [{ label: "Estornar pagamento", onSelect: () => onEstornar(comanda) }] : []),
  ];
}
