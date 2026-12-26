import { Link } from "@tanstack/react-router";
import { usePedidosNaCozinha } from "../cozinha/resumo";

/** "Pedidos na cozinha e bar" (prototype `summaryCards`): how many are being prepared, how many are late and how many wait for the waiter. Opens the queue. */
export function AgoraNaCozinha() {
  const pedidos = usePedidosNaCozinha();
  if (!pedidos) {
    return null;
  }

  const { naoProntos, atrasados, prontos } = pedidos;
  return (
    <section className="mais-agora" aria-labelledby="mais-agora">
      <h2 id="mais-agora">Agora</h2>
      <Link to="/gestao/cozinha" className="mais-cartao">
        <span>Pedidos na cozinha e bar</span> <b className="f4-num">{naoProntos}</b>{" "}
        <span>
          {atrasados > 0 ? (
            <strong>{atrasados === 1 ? "1 atrasado" : `${atrasados} atrasados`}</strong>
          ) : (
            "Nenhum atrasado"
          )}
          {prontos > 0 ? ` · ${prontos === 1 ? "1 pronto esperando" : `${prontos} prontos esperando`}` : ""}
        </span>
      </Link>
    </section>
  );
}
