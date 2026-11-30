import type { HTMLAttributes } from "react";

/** The key of a shortcut, drawn beside its action. */
export function Kbd({ className, ...rest }: HTMLAttributes<HTMLElement>) {
  return <kbd {...rest} className={["f4-kbd", className].filter(Boolean).join(" ")} />;
}
