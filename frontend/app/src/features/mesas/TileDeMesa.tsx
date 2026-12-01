import { ESTADO_FALADO } from "./mapa";
import { SeloDaMesa } from "./SeloDaMesa";
import { type MesaDoMapa, nomeDaMesa } from "./tipos";

interface Props {
  mesa: MesaDoMapa;
  lugares: string;
  info: string;
  parada: boolean;
  celular: boolean;
  /** Outside the status filter: the card stays, quieter. */
  fora?: boolean | undefined;
  /** A table the comanda being moved may go to. */
  destino?: boolean | undefined;
  /** What a tap does; absent draws a card nobody can press. */
  acao?:
    | {
        texto: string;
        onClick: () => void;
        /** Only for a card that stays chosen (the side panel, the destination of a move). */
        escolhida?: boolean | undefined;
        desligada?: boolean | undefined;
      }
    | undefined;
}

export const idDoCartao = (mesaId: string) => `mesa-${mesaId}`;

/** One table of the map (prototype `.sal-m`, `.mm-m`): number, seats, state in words, time and value, "Parada". */
export function TileDeMesa({ mesa, lugares, info, parada, celular, fora, destino, acao }: Props) {
  const nome = nomeDaMesa(mesa);
  // The big number drops the word "Mesa" of a bare number; a name the house chose stays whole.
  const numero = /^\d+$/.test(mesa.identificacao.trim()) ? mesa.identificacao.trim() : nome;
  // The spaces keep the visible words apart for who reads the text of the card.
  const conteudo = (
    <>
      <span className="mesa-tile-num f4-num">{numero}</span>{" "}
      {lugares ? <span className="mesa-tile-sub">{lugares}</span> : null}{" "}
      <SeloDaMesa status={mesa.status} icone={celular} />{" "}
      {info ? <span className="mesa-tile-sub f4-num">{info}</span> : null}{" "}
      {parada ? <span className="mesa-tile-marca">Parada</span> : null}
    </>
  );
  const dados = {
    id: idDoCartao(mesa.id),
    className: "mesa-tile",
    "data-status": mesa.status,
    "data-fora": fora || undefined,
    "data-destino": destino || undefined,
  };
  if (!acao) {
    return <div {...dados}>{conteudo}</div>;
  }

  // The name read aloud says what the card shows, in the same order, then what the tap does (WCAG 2.5.3).
  const dito = [nome, lugares, ESTADO_FALADO[mesa.status], info, parada ? "parada" : ""].filter(Boolean).join(", ");
  return (
    <button
      {...dados}
      type="button"
      aria-label={`${dito}. ${acao.texto}`}
      aria-pressed={acao.escolhida}
      disabled={acao.desligada}
      onClick={acao.onClick}
    >
      {conteudo}
    </button>
  );
}
