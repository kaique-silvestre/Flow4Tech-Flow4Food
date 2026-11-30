import type { ReactNode } from "react";

export interface StatCardProps {
  label: string;
  value: ReactNode;
  /** One line under the number. */
  note?: ReactNode;
  /** The number in the warning or alert color; the label or the note must say why. */
  tone?: "warning" | "alert" | undefined;
  /** The value has just changed: the card lights up and fades. */
  highlight?: boolean;
}

/** One number of a page: label, value, note. */
export function StatCard({ label, value, note, tone, highlight = false }: StatCardProps) {
  return (
    <div className="f4-stat" data-tone={tone} data-highlight={highlight || undefined}>
      <p className="f4-stat-label">{label}</p>
      <p className="f4-stat-value f4-num">{value}</p>
      {note ? <p className="f4-stat-note">{note}</p> : null}
    </div>
  );
}

export function StatGrid({ label, children }: { label: string; children: ReactNode }) {
  return (
    <section className="f4-statgrid" aria-label={label}>
      {children}
    </section>
  );
}
