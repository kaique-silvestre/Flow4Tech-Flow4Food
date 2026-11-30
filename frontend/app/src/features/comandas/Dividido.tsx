import { useFaixa } from "@flow4tech/design-system";
import { Outlet } from "@tanstack/react-router";
import { ComandasPage } from "./ComandasPage";

/**
 * Parent of /salao and /salao/comanda/:id. Tablet and computer (ADR-019, ADR-022): the list takes the page and the open comanda comes over it, as a 420 px panel on the tablet and as a window
 * on the computer (the comanda screen draws its own frame); the list is mounted once, so its search and filter survive opening a comanda. Phone: the child alone.
 * Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&open=3.
 */
export function SalaoLayout() {
  return useFaixa() !== "celular" ? (
    <div className="dividido">
      <ComandasPage />
      <Outlet />
    </div>
  ) : (
    <Outlet />
  );
}

/** The route of /salao: the list on the phone; on the tablet and computer the list is the layout's and nothing sits over it. */
export function SalaoRota() {
  return useFaixa() !== "celular" ? null : <ComandasPage />;
}
