import { Button, type Faixa, formatBRL, Icon, StatusBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { type ReactNode, useEffect, useState } from "react";
import { type Comanda, nomeExibido, tempoDecorrido } from "../tipos";
import { BotaoFechar } from "./Moldura";
import { useCaixaNaTela } from "./useCaixaNaTela";

/** The change of the name, in the title itself (prototype `.ren-in`). */
interface Renomeacao {
  aberta: boolean;
  onAbrir: () => void;
  onFechar: () => void;
  onSalvar: (identificacao: string) => void;
}

interface Props {
  faixa: Faixa;
  comanda: Comanda;
  consumoCentavos: number;
  totalCentavos: number;
  /** Units staged and not sent (shown on the computer). */
  paraEnviar: number;
  /** The place of the customer of the comanda. */
  cliente: ReactNode;
  /** Absent when this person cannot rename. */
  renomear: Renomeacao | undefined;
  /** "Histórico" beside the state, on the computer; absent when this person cannot read it. */
  historico: { aberto: boolean; alternar: () => void } | undefined;
  /** Absent when this person cannot, or when a staged round makes it wait. */
  onPreConta: (() => void) | undefined;
  onFechar: (() => void) | undefined;
  onCancelar: (() => void) | undefined;
  /** "Mais" and its list; absent when this person has no action on the comanda. */
  menu: ReactNode;
  /** Back to the list. */
  onSair: () => void;
}

/** The name as a field with "Salvar" and "Cancelar": 1 to 40 characters, spaces collapsed, and only a name that changed. */
function Renomear({ atual, onSalvar, onFechar }: { atual: string } & Pick<Renomeacao, "onSalvar" | "onFechar">) {
  const [nome, setNome] = useState(atual);
  useEffect(() => {
    setNome(atual);
  }, [atual]);
  const formulario = useCaixaNaTela<HTMLFormElement>(onFechar, "input");
  useEffect(() => {
    formulario.current?.querySelector("input")?.select();
  }, [formulario]);

  const limpo = nome.trim().replace(/\s+/g, " ");
  const valido = limpo.length >= 1 && limpo.length <= 40 && limpo !== atual;
  return (
    <form
      ref={formulario}
      className="co-renomear"
      aria-label="Renomear comanda"
      onSubmit={(evento) => {
        evento.preventDefault();
        if (valido) {
          onSalvar(limpo);
        }
      }}
    >
      <input
        className="f4-input"
        aria-label="Nome da comanda"
        value={nome}
        maxLength={40}
        autoComplete="off"
        onChange={(e) => setNome(e.target.value)}
      />
      <Button type="submit" size="sm" disabled={!valido}>
        Salvar
      </Button>
      <Button variant="secondary" size="sm" onClick={onFechar}>
        Cancelar
      </Button>
    </form>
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
  renomear,
  historico,
  onPreConta,
  onFechar,
  onCancelar,
  menu,
  onSair,
}: Props) {
  const campo = renomear?.aberta ? (
    <Renomear atual={comanda.identificacao} onSalvar={renomear.onSalvar} onFechar={renomear.onFechar} />
  ) : null;
  // The heading keeps naming the comanda (and its section) while the name is a field.
  const titulo = (escondido: boolean) => (
    <h2 id="comanda-titulo" className={escondido ? "f4-visually-hidden" : "cab-nome"}>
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
        {titulo(false)}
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
        {menu}
        {campo}
      </header>
    );
  }

  const abertaAs = new Date(comanda.abertaEm);
  return (
    <header className="cab cab-janela">
      <div className="cab-titulo">
        <div className="cab-nome-linha">
          <span className="cab-numero f4-num">{comanda.numeroTexto}</span>
          {titulo(campo !== null)}
          {campo}
          {renomear ? (
            // It stays on the page while the field is open, so the focus can come back to it.
            <Button
              variant="ghost"
              size="sm"
              iconOnly
              data-acao="renomear"
              hidden={campo !== null}
              aria-label="Renomear comanda"
              onClick={renomear.onAbrir}
            >
              <Icon name="pencil" size={15} />
            </Button>
          ) : null}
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
          {historico ? (
            <button
              type="button"
              className="co-chip"
              data-acao="historico"
              aria-pressed={historico.aberto}
              onClick={historico.alternar}
            >
              <span>Histórico</span>
            </button>
          ) : null}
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
          <Button variant="secondary" size="sm" data-acao="cancelar" onClick={onCancelar}>
            Cancelar comanda
          </Button>
        ) : null}
        {onFechar ? (
          <Button size="sm" onClick={onFechar}>
            Fechar conta<span aria-hidden="true">→</span>
          </Button>
        ) : null}
        {menu}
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
