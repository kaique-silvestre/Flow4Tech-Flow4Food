import { StatusBadge, ToneBadge } from "@flow4tech/design-system";
import type { StatusDaMesa } from "../comandas/tipos";

/** The word and marker of a table status. "Reservada" takes the neutral tone: a square marker, unlike the ring, circle and triangle of the others. */
export function SeloDaMesa({ status }: { status: StatusDaMesa }) {
  return status === "reservada" ? <ToneBadge tone="neutral">Reservada</ToneBadge> : <StatusBadge status={status} />;
}
