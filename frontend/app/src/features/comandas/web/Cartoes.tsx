import { formatBRL, Icon, Menu, StatusBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useId } from "react";
import type { Selo } from "../../cozinha/resumo";
import { SeloDaCozinha } from "../../cozinha/SeloDaCozinha";
import { minutosAberta } from "../lista";
import { type Comanda, nomeExibido } from "../tipos";
import { useAcoesDaComanda } from "./acoes";
import type { ItensPorComanda } from "./itens";
import { duracaoNaWeb, emAlerta, hora } from "./regras";

interface Props {
  comandas: readonly Comanda[];
  agora: number;
  itens: ItensPorComanda;
  /** The step of each comanda in the kitchen; empty where there is none to show. */
  selos: ReadonlyMap<string, Selo>;
  fixadas: ReadonlySet<string>;
  onFixar: (id: string) => void;
  /** Opens the refund window of a comanda; absent for who cannot see payments. */
  onEstornar: ((comanda: Comanda) => void) | undefined;
  /** This person may close a bill and receive it: each card offers "Fechar conta". */
  podeFechar: boolean;
}

/**
 * One card per comanda (prototype `.cm`): number and name, total, time open (in the alert color and said in words after 90 minutes), waiter, item count and last item. The whole card opens the comanda; pinning it,
 * "Fechar conta" (opens the comanda with its closing sheet) and, for who may see payments, its menu sit over it.
 */
export function Cartoes({ comandas, agora, itens, selos, fixadas, onFixar, onEstornar, podeFechar }: Props) {
  const acoesDe = useAcoesDaComanda(onEstornar);
  const id = useId();
  return (
    <ul className="cw-grade" aria-label="Comandas abertas">
      {comandas.map((comanda) => {
        const alerta = emAlerta(comanda, agora);
        const aguardando = comanda.contaPedidaEm !== null;
        const minutos = minutosAberta(comanda, agora);
        const nome = nomeExibido(comanda);
        const fixada = fixadas.has(comanda.id);
        const lancados = itens.get(comanda.id);
        return (
          <li key={comanda.id} className="cw-cartao" data-alerta={alerta || undefined}>
            <Link to="/salao/comanda/$comandaId" params={{ comandaId: comanda.id }} search className="cw-cartao-link">
              <span className="cw-cartao-topo">
                <span id={`${id}-${comanda.id}`}>
                  <span className="cw-num f4-num">{comanda.numeroTexto}</span> <span className="cw-nome">{nome}</span>
                </span>
                <SeloDaCozinha selo={selos.get(comanda.id)} />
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
                {comanda.garcomNome ? <span>{comanda.garcomNome}</span> : null}{" "}
                {lancados ? (
                  <span>
                    {lancados.quantidade} {lancados.quantidade === 1 ? "item" : "itens"}
                  </span>
                ) : null}
              </span>
              {lancados ? (
                <span className="cw-ultimo f4-num">
                  {lancados.ultimo
                    ? `Último: ${lancados.ultimo.quantidade}× ${lancados.ultimo.nome} · ${hora(lancados.ultimo.lancadoEm)}`
                    : "Sem itens ainda"}
                </span>
              ) : null}
              {aguardando || onEstornar || podeFechar ? (
                <span className="cw-pe" data-menu={onEstornar ? true : undefined} data-fechar={podeFechar || undefined}>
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
            {onEstornar || podeFechar ? (
              <div className="cw-cartao-acoes">
                {podeFechar ? (
                  <Link
                    to="/salao/comanda/$comandaId"
                    params={{ comandaId: comanda.id }}
                    search
                    state={{ fecharConta: true }}
                    className="f4-btn cw-fechar"
                    data-variant="ghost"
                    data-size="sm"
                    aria-describedby={`${id}-${comanda.id}`}
                  >
                    Fechar conta
                  </Link>
                ) : null}
                {onEstornar ? (
                  <Menu label={`Ações da comanda ${comanda.numeroTexto}`} items={acoesDe(comanda)} />
                ) : null}
              </div>
            ) : null}
          </li>
        );
      })}
    </ul>
  );
}
