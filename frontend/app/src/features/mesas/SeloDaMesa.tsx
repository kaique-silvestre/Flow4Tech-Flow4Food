import { StatusBadge } from "@flow4tech/design-system";
import type { StatusDaMesa } from "../comandas/tipos";

/** The word and marker of a table status; each one, "Reservada" included, has its own shape. `icone` is the phone's drawing (dot or clock). */
export function SeloDaMesa({ status, icone = false }: { status: StatusDaMesa; icone?: boolean }) {
  return <StatusBadge status={status} icon={icone} />;
}
