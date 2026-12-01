import { Button, formatBRL, ToneBadge } from "@flow4tech/design-system";
import type { ContaDaComanda, ItemDaConta } from "../rodada";

/** A payment already received, as the bill lists it. */
interface Recebido {
  id: string;
  metodoNome: string;
  aplicadoCentavos: number | string;
  trocoCentavos: number | string;
  gorjetaCentavos: number | string;
}

interface Props {
  /** The computer draws the items, the dotted lines and the list of what was received; phone and tablet draw the totals. */
  computador: boolean;
  conta: ContaDaComanda;
  itens: readonly ItemDaConta[];
  /** Null when the payments cannot be listed (or do not add up to what the bill says): only their sum is shown. */
  recebidos: readonly Recebido[] | null;
  enviando: boolean;
  /** Each action is absent for who cannot take it. */
  onRemoverTaxa: (() => void) | undefined;
  onDesconto: (() => void) | undefined;
  onEstorno: (() => void) | undefined;
}

const ehDeCortesia = (i: ItemDaConta) => i.tipo === "cortesia" || i.tipo === "brinde";

function Selo({ item }: { item: ItemDaConta }) {
  return (
    <span className="conta-tipo">
      <ToneBadge tone="warning">{item.tipo === "brinde" ? "Brinde" : "Cortesia"}</ToneBadge>
    </span>
  );
}

/** The bill as a receipt (prototype `.cup`): what was consumed, the discount, the service charge, the total and what came in. The numbers are the server's. */
export function Cupom({ computador, conta, itens, recebidos, enviando, onRemoverTaxa, onDesconto, onEstorno }: Props) {
  const percentual = conta.taxaServicoPercentual ?? 0;
  const desconto = conta.descontoCentavos ?? 0;
  const traco = computador ? "rc-traco" : undefined;
  return (
    <div className="rc-cupom">
      {computador ? <h4 className="rc-sobre">A conta</h4> : null}
      <div role="group" aria-label="Conta">
        {computador ? (
          <ul className="rc-itens" aria-label="Consumido">
            {itens.map((i) => (
              <li key={i.id}>
                <span className="rc-qtd f4-num">{i.quantidade}×</span>
                <span className="rc-traco">
                  {i.produtoNome}
                  {ehDeCortesia(i) ? <Selo item={i} /> : null}
                </span>
                <span className="rc-quanto f4-num">
                  {formatBRL(ehDeCortesia(i) ? 0 : i.unitarioCentavos * i.quantidade)}
                </span>
              </li>
            ))}
          </ul>
        ) : null}
        <dl className="rc-soma">
          <div>
            <dt className={traco}>Consumo</dt>
            <dd className="f4-num">{formatBRL(conta.consumoCentavos)}</dd>
          </div>
          {computador
            ? null
            : itens.filter(ehDeCortesia).map((i) => (
                <div key={i.id}>
                  <dt>
                    <Selo item={i} />
                    {i.quantidade}× {i.produtoNome}
                  </dt>
                  <dd className="f4-num">{formatBRL(0)}</dd>
                </div>
              ))}
          {desconto > 0 || onDesconto ? (
            <div>
              <dt className={traco}>Desconto</dt>
              <dd className="f4-num">
                {desconto > 0 ? (
                  `−${formatBRL(desconto)}`
                ) : (
                  <button type="button" className="f4-row-action" disabled={enviando} onClick={onDesconto}>
                    + adicionar
                  </button>
                )}
              </dd>
            </div>
          ) : null}
          <div>
            <dt className={traco}>
              {conta.taxaServicoRemovida ? "Serviço removido" : percentual > 0 ? `Serviço (${percentual}%)` : "Serviço"}
              {onRemoverTaxa ? (
                <Button variant="secondary" size="sm" onClick={onRemoverTaxa} disabled={enviando}>
                  Remover serviço
                </Button>
              ) : null}
            </dt>
            <dd className="f4-num">{formatBRL(conta.taxaServicoCentavos)}</dd>
          </div>
          <div className="rc-total">
            <dt>Total</dt>
            <dd className="f4-num">{formatBRL(conta.totalCentavos)}</dd>
          </div>
          {conta.pagoCentavos > 0 && recebidos === null ? (
            <div>
              <dt className={traco}>Já recebido</dt>
              <dd className="f4-num">{formatBRL(conta.pagoCentavos)}</dd>
            </div>
          ) : null}
        </dl>
      </div>
      {recebidos ? (
        <>
          <h4 className="rc-sobre">Já recebido</h4>
          <ul className="rc-recebidos" aria-label="Pagamentos recebidos">
            {recebidos.map((p) => {
              const valor = formatBRL(Number(p.aplicadoCentavos));
              return (
                <li key={p.id}>
                  <span className="rc-ok" aria-hidden="true">
                    ✓
                  </span>
                  <span className="rc-meio">
                    <b>{p.metodoNome}</b>
                    {Number(p.gorjetaCentavos) > 0 ? ` · gorjeta ${formatBRL(Number(p.gorjetaCentavos))}` : ""}
                    {Number(p.trocoCentavos) > 0 ? ` · troco ${formatBRL(Number(p.trocoCentavos))}` : ""}
                  </span>
                  <span className="rc-quanto f4-num">{valor}</span>
                  {onEstorno ? (
                    <button
                      type="button"
                      className="f4-row-action"
                      aria-label={`estornar ${p.metodoNome} ${valor}`}
                      onClick={onEstorno}
                    >
                      estornar
                    </button>
                  ) : null}
                </li>
              );
            })}
          </ul>
        </>
      ) : null}
    </div>
  );
}
