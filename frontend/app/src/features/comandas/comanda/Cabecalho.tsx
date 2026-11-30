import { Button, type Faixa, formatBRL, Icon, StatusBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import type { ReactNode } from "react";
import { type Comanda, nomeExibido, tempoDecorrido } from "../tipos";
import { BotaoFechar } from "./Moldura";

interface Props {
  faixa: Faixa;
  comanda: Comanda;
  consumoCentavos: number;
  totalCentavos: number;
  /** Units staged and not sent (shown on the computer). */
  paraEnviar: number;
  /** The place of the customer of the comanda. */
  cliente: ReactNode;
  /** Absent when this person cannot, or when a staged round makes it wait. */
  onPreConta: (() => void) | undefined;
  onFechar: (() => void) | undefined;
  onCancelar: (() => void) | undefined;
  /** Opens the menu of the comanda; absent when this person has no action on it. */
  onMais: (() => void) | undefined;
  /** Back to the list. */
  onSair: () => void;
}

function Mais({ onClick }: { onClick: () => void }) {
  return (
    <Button variant="secondary" size="sm" iconOnly className="cab-mais" aria-label="Mais" onClick={onClick}>
      <Icon name="more" size={18} />
    </Button>
  );
}

function Estado({ comanda }: { comanda: Comanda }) {
  return (
    <span className="cab-estado">
      <StatusBadge status={comanda.contaPedidaEm ? "aguardando-conta" : "aberta"} />
    </span>
  );
}

/** The total of the bill, with the service charge: the number the pre-bill and the payment use. */
function TotalComServico({ centavos }: { centavos: number }) {
  return (
    <span className="cab-com-servico">
      Total{" "}
      <span className="f4-num" role="group" aria-label="Total da conta">
        {formatBRL(centavos)}
      </span>
    </span>
  );
}

/**
 * The top of the comanda. Computer: number, name, state, waiter and time on the left; the actions of the bill, what was consumed and "Fechar" on the right. Phone and tablet: the way back,
 * the name, the state and the value. Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&open=3 and #m=mobile&c=12.
 */
export function Cabecalho({
  faixa,
  comanda,
  consumoCentavos,
  totalCentavos,
  paraEnviar,
  cliente,
  onPreConta,
  onFechar,
  onCancelar,
  onMais,
  onSair,
}: Props) {
  const titulo = (
    <h2 id="comanda-titulo" className="cab-nome">
      {nomeExibido(comanda)}
    </h2>
  );
  const ha = tempoDecorrido(comanda.abertaEm, Date.now());

  if (faixa !== "computador") {
    return (
      <header className="cab cab-toque">
        <p className="cab-trilha">
          <Link to="/salao" search={true} className="cab-voltar">
            <Icon name="back" size={24} />
            <span>Comandas</span>
          </Link>
        </p>
        {titulo}
        <div className="cab-linha">
          <Estado comanda={comanda} />
          <span>{ha}</span>
          <span className="f4-num">{comanda.numeroTexto}</span>
          {cliente}
        </div>
        <p className="cab-total">
          <strong className="f4-num">
            <span className="f4-visually-hidden">Consumo </span>
            {formatBRL(consumoCentavos)}
          </strong>
          <TotalComServico centavos={totalCentavos} />
        </p>
        {onMais ? <Mais onClick={onMais} /> : null}
      </header>
    );
  }

  const abertaAs = new Date(comanda.abertaEm);
  return (
    <header className="cab cab-janela">
      <div className="cab-titulo">
        <div className="cab-nome-linha">
          <span className="cab-numero f4-num">{comanda.numeroTexto}</span>
          {titulo}
        </div>
        <div className="cab-linha">
          <Estado comanda={comanda} />
          <span className="f4-num">
            {Number.isNaN(abertaAs.getTime())
              ? ha
              : `Aberta às ${abertaAs.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" })} · ${ha}`}
          </span>
          {comanda.garcomNome ? <span>Garçom {comanda.garcomNome}</span> : null}
          {cliente}
          {paraEnviar > 0 ? <span className="cab-pendente f4-num">{paraEnviar} para enviar</span> : null}
        </div>
      </div>
      <div className="cab-acoes">
        {onPreConta ? (
          <Button variant="secondary" size="sm" onClick={onPreConta}>
            {comanda.contaPedidaEm ? "Ver pré-conta · conta pedida" : "Ver pré-conta"}
          </Button>
        ) : null}
        {onCancelar ? (
          <Button variant="secondary" size="sm" onClick={onCancelar}>
            Cancelar comanda
          </Button>
        ) : null}
        {onFechar ? (
          <Button size="sm" onClick={onFechar}>
            Fechar conta<span aria-hidden="true">→</span>
          </Button>
        ) : null}
        {onMais ? <Mais onClick={onMais} /> : null}
      </div>
      <p className="cab-total">
        <span>Consumo</span>
        <strong className="f4-num">{formatBRL(consumoCentavos)}</strong>
        <TotalComServico centavos={totalCentavos} />
      </p>
      <BotaoFechar onClick={onSair} comEsc />
    </header>
  );
}
