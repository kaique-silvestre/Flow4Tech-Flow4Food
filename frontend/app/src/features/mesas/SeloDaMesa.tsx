import { StatusBadge } from "@flow4tech/design-system";
import type { StatusDaMesa } from "../comandas/tipos";

/** The word and marker of a table status; each one, "Reservada" included, has its own shape. */
export function SeloDaMesa({ status }: { status: StatusDaMesa }) {
  return <StatusBadge status={status} />;
}
