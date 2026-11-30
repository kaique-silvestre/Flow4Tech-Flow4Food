import { Button, formatBRL, StatusBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { type Comanda, nomeExibido, tempoDecorrido } from "../tipos";
import { Cliente } from "./Cliente";

interface Props {
  comanda: Comanda;
  totalCentavos: number;
  /** Opens the menu of the comanda; absent when this person has no action on it. */
  onMais: (() => void) | undefined;
}

/** The top of the comanda: where it is, its name, the total, the state and the "Mais" button. */
export function Cabecalho({ comanda, totalCentavos, onMais }: Props) {
  return (
    <header className="comanda-topo">
      <p className="comanda-voltar">
        <Link to="/salao">Comandas</Link> › {comanda.numeroTexto}
      </p>
      <div className="comanda-titulo-linha">
        <h2 id="comanda-titulo" className="app-empty-title">
          {nomeExibido(comanda)}
        </h2>
        <p className="comanda-total f4-num" role="group" aria-label="Total da conta">
          {formatBRL(totalCentavos)}
        </p>
      </div>
      <div className="comanda-status-linha">
        <StatusBadge
          status={comanda.contaPedidaEm ? "aguardando-conta" : "aberta"}
          detail={tempoDecorrido(comanda.abertaEm, Date.now())}
        />
        {onMais ? (
          <Button variant="secondary" onClick={onMais}>
            Mais
          </Button>
        ) : null}
      </div>
      <Cliente comanda={comanda} />
    </header>
  );
}
