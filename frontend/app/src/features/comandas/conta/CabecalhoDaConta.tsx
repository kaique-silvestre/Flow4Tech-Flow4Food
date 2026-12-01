import { Button, formatBRL, Icon, StatusBadge } from "@flow4tech/design-system";
import type { ReactNode } from "react";
import { BotaoFechar } from "../comanda/Moldura";
import { horaCurta } from "../comprovante";
import { type Comanda, tempoDecorrido } from "../tipos";

/** What the header offers that belongs to the comanda behind the bill. Each action is absent for who cannot take it. */
export interface AcoesDoCabecalho {
  /** The place of the customer of the comanda; `ocupado` holds it while a payment is in flight. */
  cliente: ((ocupado: boolean) => ReactNode) | undefined;
  onRenomear: (() => void) | undefined;
  onHistorico: (() => void) | undefined;
  onCancelar: (() => void) | undefined;
  /** Closes the comanda window, back to the list. */
  onSair: () => void;
}

interface Props {
  comanda: Comanda;
  nome: string;
  consumoCentavos: number;
  ocupado: boolean;
  /** Back to the items: closes the bill, the comanda stays open behind it. */
  onVoltar: () => void;
  onPreConta: (() => void) | undefined;
  acoes: AcoesDoCabecalho | undefined;
}

/**
 * The top of the bill on the computer: the header of the comanda window (same classes, comanda.css), with "Itens" on the way back (prototipos/index.html#m=web&open=3, tab "Conta"). "Fechar" carries
 * no Esc hint: here the key goes back to the items.
 */
export function CabecalhoDaConta({ comanda, nome, consumoCentavos, ocupado, onVoltar, onPreConta, acoes }: Props) {
  const ha = tempoDecorrido(comanda.abertaEm, Date.now());
  const as = horaCurta(comanda.abertaEm);
  return (
    <header className="cab cab-janela">
      <div className="cab-titulo">
        <div className="cab-nome-linha">
          <span className="cab-numero f4-num">{comanda.numeroTexto}</span>
          <h3 className="cab-nome">{nome}</h3>
          {acoes?.onRenomear ? (
            <Button
              variant="ghost"
              size="sm"
              iconOnly
              aria-label="Renomear comanda"
              disabled={ocupado}
              onClick={acoes.onRenomear}
            >
              <Icon name="pencil" size={15} />
            </Button>
          ) : null}
        </div>
        <div className="cab-linha">
          <StatusBadge status={comanda.contaPedidaEm ? "aguardando-conta" : "aberta"} />
          <span className="f4-num">{as ? `Aberta às ${as} · ${ha}` : ha}</span>
          {comanda.garcomNome ? <span>Garçom {comanda.garcomNome}</span> : null}
          {acoes?.cliente?.(ocupado)}
          {acoes?.onHistorico ? (
            <button type="button" className="co-chip" disabled={ocupado} onClick={acoes.onHistorico}>
              <span>Histórico</span>
            </button>
          ) : null}
        </div>
      </div>
      <div className="cab-acoes">
        <Button variant="secondary" size="sm" disabled={ocupado} onClick={onVoltar}>
          <span aria-hidden="true">←</span> Itens
        </Button>
        {onPreConta ? (
          <Button variant="secondary" size="sm" disabled={ocupado} onClick={onPreConta}>
            Pré-conta
          </Button>
        ) : null}
        {acoes?.onCancelar ? (
          <Button variant="secondary" size="sm" disabled={ocupado} onClick={acoes.onCancelar}>
            Cancelar comanda
          </Button>
        ) : null}
      </div>
      <p className="cab-total">
        <span>Consumo</span>
        <strong className="f4-num">{formatBRL(consumoCentavos)}</strong>
      </p>
      {acoes ? <BotaoFechar onClick={acoes.onSair} comEsc={false} disabled={ocupado} /> : null}
    </header>
  );
}
