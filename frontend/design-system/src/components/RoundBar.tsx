import type { ReactNode } from "react";
import { formatBRL } from "../format";

export interface RoundBarProps {
  /** Number of units staged and not sent. */
  itens: number;
  /** Total of the staged round, in cents. */
  totalCentavos: number;
  /** The one accent action of the screen, while something is staged ("Enviar"). */
  action: ReactNode;
  /** Nothing staged and a round to repeat: these buttons take the bar, the first one wider ("Repetir rodada", "Fechar conta"). */
  repeat?: ReactNode;
  /** Nothing staged and nothing to repeat: "Tudo enviado" beside this action ("Fechar conta"). */
  done?: ReactNode;
}

/** The signature of the comanda screen: the bar at its foot that keeps "staged" apart from "sent" at a glance. Without `repeat` or `done` it exists only while something is staged. */
export function RoundBar({ itens, totalCentavos, action, repeat, done }: RoundBarProps) {
  if (itens <= 0) {
    if (repeat) {
      return (
        <div className="f4-roundbar" data-state="repeat" role="region" aria-label="Ações da comanda">
          <div className="f4-roundbar-actions">{repeat}</div>
        </div>
      );
    }

    return done ? (
      <div className="f4-roundbar" data-state="sent" role="region" aria-label="Ações da comanda">
        <p className="f4-roundbar-text">
          <strong>Tudo enviado</strong>
        </p>
        <div className="f4-roundbar-action">{done}</div>
      </div>
    ) : null;
  }

  return (
    <div className="f4-roundbar" data-state="staged" role="region" aria-label="Rodada não enviada">
      <p className="f4-roundbar-text">
        <strong className="f4-num">
          {itens} {itens === 1 ? "item não enviado" : "itens não enviados"}
        </strong>
        <span className="f4-roundbar-note f4-num">{formatBRL(totalCentavos)} · Cozinha e bar só recebem ao enviar</span>
      </p>
      <div className="f4-roundbar-action">{action}</div>
    </div>
  );
}
