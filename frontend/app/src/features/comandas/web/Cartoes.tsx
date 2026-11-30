import { formatBRL, Icon, Menu, StatusBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { minutosAberta } from "../lista";
import { type Comanda, nomeExibido } from "../tipos";
import { useAcoesDaComanda } from "./acoes";
import { duracaoNaWeb, emAlerta } from "./regras";

interface Props {
  comandas: readonly Comanda[];
  agora: number;
  fixadas: ReadonlySet<string>;
  onFixar: (id: string) => void;
  /** Opens the refund window of a comanda; absent for who cannot see payments. */
  onEstornar: ((comanda: Comanda) => void) | undefined;
}

/**
 * One card per comanda (prototype `.cm`): number and name, total, time open (in the alert color and said in words after 90 minutes) and waiter. The whole card opens the comanda; pinning it and,
 * for who may see payments, its menu sit over it.
 */
export function Cartoes({ comandas, agora, fixadas, onFixar, onEstornar }: Props) {
  const acoesDe = useAcoesDaComanda(onEstornar);
  return (
    <ul className="cw-grade" aria-label="Comandas abertas">
      {comandas.map((comanda) => {
        const alerta = emAlerta(comanda, agora);
        const aguardando = comanda.contaPedidaEm !== null;
        const minutos = minutosAberta(comanda, agora);
        const nome = nomeExibido(comanda);
        const fixada = fixadas.has(comanda.id);
        return (
          <li key={comanda.id} className="cw-cartao" data-alerta={alerta || undefined}>
            <Link to="/salao/comanda/$comandaId" params={{ comandaId: comanda.id }} search className="cw-cartao-link">
              <span className="cw-cartao-topo">
                <span className="cw-num f4-num">{comanda.numeroTexto}</span> <span className="cw-nome">{nome}</span>
              </span>
              {comanda.consumoCentavos === null ? null : (
                <span className="cw-valor f4-num">
                  <small>R$ </small>
                  {formatBRL(comanda.consumoCentavos).replace(/^R\$\s*/, "")}
                </span>
              )}
              <span className="cw-meta f4-num">
                <span data-alerta={alerta || undefined}>
                  {minutos < 1 ? "aberta agora" : `${duracaoNaWeb(minutos)} aberta`}
                  {alerta ? <span className="f4-visually-hidden">, em alerta</span> : null}
                </span>{" "}
                {comanda.garcomNome ? <span>{comanda.garcomNome}</span> : null}
              </span>
              {aguardando || onEstornar ? (
                <span className="cw-pe" data-menu={onEstornar ? true : undefined}>
                  {aguardando ? <StatusBadge status="aguardando-pagamento" /> : null}
                </span>
              ) : null}
            </Link>
            <button
              type="button"
              className="cw-fixar"
              aria-pressed={fixada}
              aria-label={`Fixar ${nome} ${comanda.numeroTexto}`}
              title={fixada ? "Desafixar" : "Fixar no topo"}
              onClick={() => onFixar(comanda.id)}
            >
              <Icon name="pin" size={14} />
            </button>
            {onEstornar ? (
              <div className="cw-cartao-menu">
                <Menu label={`Ações da comanda ${comanda.numeroTexto}`} items={acoesDe(comanda)} />
              </div>
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}
