import { Button, formatBRL, StatusBadge } from "@flow4tech/design-system";
import { horaCurta } from "../comprovante";
import { type Comanda, tempoDecorrido } from "../tipos";

interface Props {
  comanda: Comanda;
  nome: string;
  consumoCentavos: number;
  ocupado: boolean;
  /** Back to the items: closes the bill, the comanda stays open behind it. */
  onVoltar: () => void;
}

/** The top of the bill on the computer: the header of the comanda window (same classes, comanda.css), with an arrow on the way back. */
export function CabecalhoDaConta({ comanda, nome, consumoCentavos, ocupado, onVoltar }: Props) {
  const ha = tempoDecorrido(comanda.abertaEm, Date.now());
  const as = horaCurta(comanda.abertaEm);
  return (
    <header className="cab cab-janela">
      <div className="cab-titulo">
        <div className="cab-nome-linha">
          <span className="cab-numero f4-num">{comanda.numeroTexto}</span>
          <h3 className="cab-nome">{nome}</h3>
        </div>
        <div className="cab-linha">
          <StatusBadge status={comanda.contaPedidaEm ? "aguardando-conta" : "aberta"} />
          <span className="f4-num">{as ? `Aberta às ${as} · ${ha}` : ha}</span>
          {comanda.garcomNome ? <span>Garçom {comanda.garcomNome}</span> : null}
        </div>
      </div>
      <div className="cab-acoes">
        <Button variant="secondary" size="sm" disabled={ocupado} onClick={onVoltar}>
          <span aria-hidden="true">←</span> Voltar
        </Button>
      </div>
      <p className="cab-total">
        <span>Consumo</span>
        <strong className="f4-num">{formatBRL(consumoCentavos)}</strong>
      </p>
    </header>
  );
}
