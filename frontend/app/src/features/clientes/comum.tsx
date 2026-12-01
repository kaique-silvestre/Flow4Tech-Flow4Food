import { Avatar } from "@flow4tech/design-system";
import { iniciais } from "./logica";

/**
 * The square of initials of a customer (prototype `.cd-th`). The square avatar of the design system writes the first two characters of what it is given, so it is given the initials.
 */
export function AvatarDoCliente({ nome, grande = false }: { nome: string; grande?: boolean }) {
  return <Avatar name={iniciais(nome)} size={grande ? "lg" : "md"} square />;
}

/** The mark of a row that opens the record. */
export function Seta() {
  return (
    <span className="cli-seta" aria-hidden="true">
      ›
    </span>
  );
}
