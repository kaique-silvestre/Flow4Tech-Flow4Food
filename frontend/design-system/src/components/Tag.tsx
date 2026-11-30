import type { ReactNode } from "react";

/** A short word about a record ("Dono", "Você"). Not a status: a status has a marker (`ToneBadge`). */
export function Tag({ tone, children }: { tone?: "accent" | "warning" | undefined; children: ReactNode }) {
  return (
    <span className="f4-tag" data-tone={tone}>
      {children}
    </span>
  );
}
