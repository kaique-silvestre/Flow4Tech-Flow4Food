import type { ReactNode } from "react";
import { Icon, type IconName } from "./Icon";

export interface NoticeProps {
  tone: "info" | "warning" | "error";
  title?: string | undefined;
  children: ReactNode;
  /** One action ("Tentar novamente"); a `Button` in it is drawn small. With `onClick`, a word that says what the press does ("Ver"), never a control. */
  action?: ReactNode;
  icon?: IconName | undefined;
  /** The whole banner is one button (the offline queue). */
  onClick?: (() => void) | undefined;
  /** With `onClick`: whether what it opens is open. */
  expanded?: boolean | undefined;
}

/** A banner for a state of the screen (blocked, offline, failed load). An error is announced at once (alert); the rest politely (status). The word carries the meaning, not only the color. */
export function Notice({ tone, title, children, action, icon, onClick, expanded }: NoticeProps) {
  const role = tone === "error" ? "alert" : "status";
  const conteudo = (Caixa: "div" | "span", Linha: "p" | "span") => (
    <>
      {icon ? <Icon name={icon} /> : null}
      <Caixa className="f4-notice-body">
        {title ? <Linha className="f4-notice-title">{title}</Linha> : null}
        <Linha className="f4-notice-text">{children}</Linha>
      </Caixa>
      {action ? <Caixa className="f4-notice-action">{action}</Caixa> : null}
    </>
  );
  return onClick ? (
    <div role={role}>
      <button type="button" className="f4-notice" data-tone={tone} aria-expanded={expanded} onClick={onClick}>
        {conteudo("span", "span")}
      </button>
    </div>
  ) : (
    <div className="f4-notice" data-tone={tone} role={role}>
      {conteudo("div", "p")}
    </div>
  );
}

export interface SkeletonProps {
  rows?: number;
  label?: string;
  /** `card` draws a grid of cards with their four bars. */
  variant?: "row" | "card";
}

/** Placeholders in the shape of what is coming while a list loads (never a centered spinner). */
export function Skeleton({ rows = 3, label = "Carregando", variant = "row" }: SkeletonProps) {
  return (
    <div
      role="status"
      aria-label={label}
      aria-busy="true"
      className={variant === "card" ? "f4-skeleton-grid" : undefined}
    >
      {Array.from({ length: rows }, (_, i) =>
        variant === "card" ? (
          // biome-ignore lint/suspicious/noArrayIndexKey: a fixed-length list of identical placeholders, it never reorders.
          <div key={i} className="f4-skeleton-card" aria-hidden="true">
            <span className="f4-skeleton" />
            <span className="f4-skeleton" />
            <span className="f4-skeleton" />
            <span className="f4-skeleton" />
          </div>
        ) : (
          // biome-ignore lint/suspicious/noArrayIndexKey: a fixed-length list of identical placeholders, it never reorders.
          <div key={i} className="f4-skeleton" aria-hidden="true" />
        ),
      )}
    </div>
  );
}
