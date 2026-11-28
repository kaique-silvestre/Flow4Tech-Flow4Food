import { BottomSheet, Button } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import type { Comanda } from "../comandas/tipos";
import { detalheDaMesa, type MesaDoMapa, nomeDaMesa } from "./tipos";

interface Props {
  /** The occupied table whose comandas are shown. Null closes the sheet. */
  mesa: MesaDoMapa | null;
  /** The open comandas of the unit the caller may see (the sheet keeps the ones on this table). */
  comandas: readonly Comanda[];
  podeAbrir: boolean;
  podeTrocar: boolean;
  podeVerReservas: boolean;
  onClose: () => void;
  onAbrirOutra: (mesa: MesaDoMapa) => void;
  onTrocar: (comanda: Comanda) => void;
}

/**
 * An occupied table: its comandas (tap one to open it, "Trocar de mesa" to move it) and, when allowed, "Abrir outra comanda" on the same table.
 * A reserved table: the booked time, the way to the reservations and, when allowed, a comanda that does not take the booking.
 */
export function FolhaDaMesa({
  mesa,
  comandas,
  podeAbrir,
  podeTrocar,
  podeVerReservas,
  onClose,
  onAbrirOutra,
  onTrocar,
}: Props) {
  const navigate = useNavigate();
  const reservada = mesa?.status === "reservada";
  const daMesa = mesa ? comandas.filter((c) => c.mesaId === mesa.id) : [];
  const escondidas = mesa ? mesa.comandasAbertas - daMesa.length : 0;

  return (
    <BottomSheet
      open={mesa !== null}
      onOpenChange={(aberta) => {
        if (!aberta) {
          onClose();
        }
      }}
      title={mesa ? nomeDaMesa(mesa) : "Mesa"}
      description={
        !mesa
          ? undefined
          : reservada
            ? `Mesa com ${detalheDaMesa(mesa, 0) || "reserva próxima"}. Quando o cliente chegar, marque Chegou em Reservas.`
            : `${mesa.comandasAbertas} ${mesa.comandasAbertas === 1 ? "comanda aberta" : "comandas abertas"} nesta mesa.`
      }
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Fechar
          </Button>
          {podeAbrir && mesa && !reservada ? (
            <Button onClick={() => onAbrirOutra(mesa)}>Abrir outra comanda</Button>
          ) : null}
          {reservada && podeVerReservas ? (
            <Button
              onClick={() => {
                onClose();
                void navigate({ to: "/gestao/reservas" });
              }}
            >
              Ver reservas
            </Button>
          ) : null}
        </>
      }
    >
      {reservada && podeAbrir && mesa ? (
        // In the body, not the footer: three buttons of these words do not fit side by side on a phone.
        <div className="mesa-comandas">
          <Button variant={podeVerReservas ? "secondary" : "primary"} onClick={() => onAbrirOutra(mesa)}>
            Abrir comanda sem a reserva
          </Button>
        </div>
      ) : null}
      {daMesa.length > 0 ? (
        <ul className="mesa-comandas" aria-label="Comandas desta mesa">
          {daMesa.map((comanda) => (
            <li key={comanda.id} className="mesa-comanda">
              <Button
                variant="secondary"
                className="mesa-comanda-ir"
                onClick={() => {
                  onClose();
                  void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id } });
                }}
              >
                {comanda.numeroTexto} · {comanda.identificacao}
              </Button>
              {podeTrocar ? (
                <Button
                  variant="secondary"
                  aria-label={`Trocar de mesa a comanda ${comanda.numeroTexto}`}
                  onClick={() => onTrocar(comanda)}
                >
                  Trocar de mesa
                </Button>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
      {escondidas > 0 ? (
        <p className="mesa-nota">
          {daMesa.length === 0
            ? "As comandas desta mesa são de outra pessoa."
            : `Mais ${escondidas} ${escondidas === 1 ? "comanda é" : "comandas são"} de outra pessoa.`}
        </p>
      ) : null}
    </BottomSheet>
  );
}
