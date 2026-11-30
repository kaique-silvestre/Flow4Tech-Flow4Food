import type { ReactNode } from "react";

export interface EmptyStateProps {
  title: string;
  children?: ReactNode;
  /** The way out ("Nova comanda", "Limpar filtros"). */
  action?: ReactNode;
  /** No card at any width (inside a card, a sheet or a table). */
  plain?: boolean;
}

/** Nothing to show, said with a title, a sentence and one action. */
export function EmptyState({ title, children, action, plain = false }: EmptyStateProps) {
  return (
    <div className="f4-empty" data-plain={plain || undefined}>
      <h2>{title}</h2>
      {children ? <p>{children}</p> : null}
      {action}
    </div>
  );
}
