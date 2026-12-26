import { Button, formatBRL, Notice, useFaixa } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import { type Comanda, nomeExibido } from "../comandas/tipos";
import { useResumoDaCozinha } from "../cozinha/resumo";
import { SeloDaCozinha } from "../cozinha/SeloDaCozinha";
import { horaDaReserva, tempoAberto } from "./mapa";
import type { MesaDoMapa } from "./tipos";

interface Props {
  mesa: MesaDoMapa;
  /** The open comandas of the unit the caller may see (the ones on this table are listed). */
  comandas: readonly Comanda[];
  agora: number;
  /** The name on the booking of a reserved table, when the caller may read it. */
  hospede: string | undefined;
  podeTrocar: boolean;
  /** Leaving for a comanda. */
  onSair: () => void;
  onTrocar: (comanda: Comanda) => void;
}

/** What a table holds, the same in the side panel and in the sheet: the guest of a booking, the comandas (open one, move it) and what the caller may not see. */
export function DetalheDaMesa({ mesa, comandas, agora, hospede, podeTrocar, onSair, onTrocar }: Props) {
  const navigate = useNavigate();
  const celular = useFaixa() === "celular";
  const cozinha = useResumoDaCozinha();
  const daMesa = comandas.filter((c) => c.mesaId === mesa.id);
  const escondidas = mesa.comandasAbertas - daMesa.length;

  return (
    <>
      {mesa.status === "reservada" && hospede ? (
        <Notice tone="warning" title={hospede}>
          {avisoDaReserva(mesa)}
        </Notice>
      ) : null}
      {daMesa.length > 0 ? (
        <ul className="mesa-comandas" aria-label="Comandas desta mesa">
          {daMesa.map((comanda) => (
            <li key={comanda.id} className="mesa-comanda">
              <span className="mesa-comanda-quem">
                <span className="mesa-comanda-num f4-num">{comanda.numeroTexto}</span> <b>{nomeExibido(comanda)}</b>
                <small className="f4-num">
                  {[
                    comanda.garcomNome,
                    tempoAberto(comanda.abertaEm, agora, celular),
                    comanda.consumoCentavos === null ? "" : formatBRL(comanda.consumoCentavos),
                  ]
                    .filter(Boolean)
                    .join(" · ")}
                </small>
                <SeloDaCozinha selo={cozinha?.comandas.get(comanda.id)} />
              </span>
              <span className="mesa-acoes">
                <Button
                  variant="secondary"
                  size="sm"
                  aria-label={`Abrir comanda ${comanda.numeroTexto} ${nomeExibido(comanda)}`}
                  onClick={() => {
                    onSair();
                    void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id } });
                  }}
                >
                  Abrir
                </Button>
                {podeTrocar ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Trocar de mesa a comanda ${comanda.numeroTexto}`}
                    onClick={() => onTrocar(comanda)}
                  >
                    Trocar de mesa
                  </Button>
                ) : null}
              </span>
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
    </>
  );
}

/** "Ocupada há 2h31": since the first comanda of the table opened (nothing when unknown or free). */
export function ocupadaDesde(mesa: MesaDoMapa, agora: number, celular: boolean): string {
  const tempo = mesa.abertaDesde === null ? "" : tempoAberto(mesa.abertaDesde, agora, celular);
  if (!tempo) {
    return "";
  }

  return tempo === "agora" ? "Ocupada agora" : `Ocupada há ${tempo}`;
}

/** The sentence of a reserved table: the time and where the guest is received. Said once: inside the booking's banner when the guest is known. */
export function avisoDaReserva(mesa: MesaDoMapa): string {
  const hora = horaDaReserva(mesa);
  return `Mesa com ${hora ? `reserva às ${hora}` : "reserva próxima"}. Quando o cliente chegar, marque Chegou em Reservas.`;
}
