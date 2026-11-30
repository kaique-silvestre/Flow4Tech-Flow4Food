import type { ReactNode } from "react";
import { formatBRL } from "../format";

/** Pairs of name and value, the values aligned to the right. */
export function KeyValue({ items }: { items: readonly { label: string; value: ReactNode }[] }) {
  return (
    <dl className="f4-kv">
      {items.map((i) => (
        <div key={i.label} style={{ display: "contents" }}>
          <dt>{i.label}</dt>
          <dd className="f4-num">{i.value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** An amount with a quiet "R$"; it reads exactly as `formatBRL`. `total` is the big number of a card. */
export function Money({ cents, size }: { cents: number; size?: "total" | undefined }) {
  const texto = formatBRL(cents);
  const corte = texto.indexOf("$") + 1;
  return (
    <span className="f4-amount" data-size={size}>
      <small>{texto.slice(0, corte)}</small>
      {texto.slice(corte)}
    </span>
  );
}
