import { Button, formatBRL } from "@flow4tech/design-system";
import { useEffect, useRef } from "react";
import type { Comanda } from "../comandas/tipos";
import { avisoDaReserva, DetalheDaMesa, ocupadaDesde } from "./DetalheDaMesa";
import { consumoDaMesa, lugaresDaMesa } from "./mapa";
import { SeloDaMesa } from "./SeloDaMesa";
import { type MesaDoMapa, nomeDaMesa } from "./tipos";

interface Props {
  /** The chosen table; null shows how to choose one. */
  mesa: MesaDoMapa | null;
  area: string;
  comandas: readonly Comanda[];
  agora: number;
  hospede: string | undefined;
  podeAbrir: boolean;
  podeTrocar: boolean;
  podeVerReservas: boolean;
  /** A comanda of this table is being moved: the focus is with the banner of the map. */
  movendo: boolean;
  onSair: () => void;
  onAbrirOutra: (mesa: MesaDoMapa) => void;
  onTrocar: (comanda: Comanda) => void;
  onVerReservas: () => void;
}

/** The side panel of the computer (prototype `.sal-d`): the chosen table beside the map, nothing covered. */
export function PainelDaMesa({
  mesa,
  area,
  comandas,
  agora,
  hospede,
  podeAbrir,
  podeTrocar,
  podeVerReservas,
  movendo,
  onSair,
  onAbrirOutra,
  onTrocar,
  onVerReservas,
}: Props) {
  const titulo = useRef<HTMLHeadingElement>(null);
  const id = mesa?.id;
  // The keyboard goes where the choice is shown; Escape (on the page) brings it back to the card.
  useEffect(() => {
    if (id !== undefined && !movendo) {
      titulo.current?.focus({ preventScroll: true });
    }
  }, [id, movendo]);

  if (!mesa) {
    return (
      <aside className="mesas-painel" aria-label="Detalhe da mesa">
        <p className="mesas-painel-vazio">Escolha uma mesa para ver as comandas, abrir ou trocar de mesa.</p>
      </aside>
    );
  }

  const reservada = mesa.status === "reservada";
  const desde = reservada ? "" : ocupadaDesde(mesa, agora, false);
  const consumo = reservada ? null : consumoDaMesa(mesa, comandas);

  return (
    <aside className="mesas-painel" aria-label="Detalhe da mesa">
      <div className="mesas-painel-topo">
        <div>
          <h2 ref={titulo} tabIndex={-1}>
            {nomeDaMesa(mesa)}
          </h2>
          <p>{[area, lugaresDaMesa(mesa)].filter(Boolean).join(" · ")}</p>
        </div>
        <SeloDaMesa status={mesa.status} />
      </div>
      <div className="mesa-corpo">
        {desde ? (
          <p className="mesa-nota f4-num">
            {desde}
            {consumo === null ? null : (
              <>
                {" · consumo "}
                <b>{formatBRL(consumo)}</b>
              </>
            )}
          </p>
        ) : null}
        <DetalheDaMesa
          mesa={mesa}
          comandas={comandas}
          agora={agora}
          hospede={hospede}
          podeTrocar={podeTrocar}
          onSair={onSair}
          onTrocar={onTrocar}
        />
        {reservada && !hospede ? <p className="mesa-nota">{avisoDaReserva(mesa)}</p> : null}
        <div className="mesa-acoes">
          {reservada && podeVerReservas ? <Button onClick={onVerReservas}>Ver reservas</Button> : null}
          {podeAbrir ? (
            <Button
              variant={reservada && !podeVerReservas ? "primary" : "secondary"}
              onClick={() => onAbrirOutra(mesa)}
            >
              {reservada
                ? "Abrir comanda sem a reserva"
                : mesa.status === "livre"
                  ? "Abrir comanda"
                  : "Abrir outra comanda"}
            </Button>
          ) : null}
        </div>
      </div>
    </aside>
  );
}
