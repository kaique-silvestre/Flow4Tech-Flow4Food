import { BottomSheet, Button, useFaixa } from "@flow4tech/design-system";
import type { Comanda } from "../comandas/tipos";
import { avisoDaReserva, DetalheDaMesa, ocupadaDesde } from "./DetalheDaMesa";
import { lugaresDaMesa } from "./mapa";
import { SeloDaMesa } from "./SeloDaMesa";
import { type MesaDoMapa, nomeDaMesa } from "./tipos";

interface Props {
  /** The table whose comandas are shown. Null closes the sheet. */
  mesa: MesaDoMapa | null;
  /** The open comandas of the unit the caller may see (the sheet keeps the ones on this table). */
  comandas: readonly Comanda[];
  agora: number;
  hospede: string | undefined;
  podeAbrir: boolean;
  podeTrocar: boolean;
  podeVerReservas: boolean;
  onClose: () => void;
  onAbrirOutra: (mesa: MesaDoMapa) => void;
  onTrocar: (comanda: Comanda) => void;
  onVerReservas: () => void;
}

/** The seats and since when ("4 lugares · ocupada há 12 min"); how many comandas when neither is known. */
function descricaoDaMesa(mesa: MesaDoMapa, agora: number, celular: boolean): string {
  const lugares = lugaresDaMesa(mesa);
  const desde = ocupadaDesde(mesa, agora, celular);
  if (lugares && desde) {
    return `${lugares} · ${desde.charAt(0).toLowerCase()}${desde.slice(1)}`;
  }

  return (
    desde ||
    lugares ||
    `${mesa.comandasAbertas} ${mesa.comandasAbertas === 1 ? "comanda aberta" : "comandas abertas"} nesta mesa.`
  );
}

/**
 * A table on the phone and the tablet (prototype `mesaSheet`): its comandas (open one, "Trocar de mesa" to move it) and, when allowed, another comanda on the same table.
 * A reserved table: the booked time, the way to the reservations and, when allowed, a comanda that does not take the booking.
 */
export function FolhaDaMesa({
  mesa,
  comandas,
  agora,
  hospede,
  podeAbrir,
  podeTrocar,
  podeVerReservas,
  onClose,
  onAbrirOutra,
  onTrocar,
  onVerReservas,
}: Props) {
  const celular = useFaixa() === "celular";
  const reservada = mesa?.status === "reservada";
  const nome = mesa ? nomeDaMesa(mesa) : "Mesa";

  return (
    <BottomSheet
      open={mesa !== null}
      onOpenChange={(aberta) => {
        if (!aberta) {
          onClose();
        }
      }}
      title={nome}
      trail={["Mesas", nome]}
      headerEnd={mesa ? <SeloDaMesa status={mesa.status} /> : undefined}
      description={
        !mesa
          ? undefined
          : !reservada
            ? descricaoDaMesa(mesa, agora, celular)
            : // With the guest known, the sentence is in the banner of the body.
              hospede
              ? lugaresDaMesa(mesa) || undefined
              : avisoDaReserva(mesa)
      }
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Fechar
          </Button>
          {podeAbrir && mesa && !reservada ? (
            <Button onClick={() => onAbrirOutra(mesa)}>
              {mesa.status === "livre" ? "Abrir comanda" : "Abrir outra comanda"}
            </Button>
          ) : null}
          {reservada && podeVerReservas ? <Button onClick={onVerReservas}>Ver reservas</Button> : null}
        </>
      }
    >
      {mesa ? (
        <div className="mesa-corpo mesa-folha">
          <DetalheDaMesa
            mesa={mesa}
            comandas={comandas}
            agora={agora}
            hospede={hospede}
            podeTrocar={podeTrocar}
            onSair={onClose}
            onTrocar={onTrocar}
          />
          {reservada && podeAbrir ? (
            // In the body, not the footer: three buttons of these words do not fit side by side on a phone.
            <Button variant={podeVerReservas ? "secondary" : "primary"} onClick={() => onAbrirOutra(mesa)}>
              Abrir comanda sem a reserva
            </Button>
          ) : null}
        </div>
      ) : null}
    </BottomSheet>
  );
}
