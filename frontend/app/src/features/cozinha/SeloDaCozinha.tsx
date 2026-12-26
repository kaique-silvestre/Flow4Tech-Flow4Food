import type { Selo } from "./resumo";
import "./selo.css";

const PALAVRA: Record<Selo, string> = {
  "em-preparo": "Em preparo",
  pronto: "Pronto",
  entregue: "Entregue",
  recusado: "Recusado",
};

/** The step of the kitchen on the floor (prototype `.kt`): the word, and a marker that fills up as the dish advances, never a color alone. */
export function SeloDaCozinha({ selo }: { selo: Selo | undefined }) {
  return selo ? (
    <span className="f4-badge selo-cozinha" data-selo={selo}>
      <span className="f4-badge-marker" aria-hidden="true" />
      <span>
        <span className="f4-visually-hidden">Cozinha: </span>
        {PALAVRA[selo]}
      </span>
    </span>
  ) : null;
}
