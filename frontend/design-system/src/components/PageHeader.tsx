import type { ReactNode } from "react";

export interface PageHeaderProps {
  title: string;
  /** One line under the title (where the person is, what the screen is for). */
  subtitle?: ReactNode;
  /** The buttons of the whole page; the primary one goes last. */
  actions?: ReactNode;
  /** To label the region of the screen with the title. */
  titleId?: string | undefined;
  as?: "h1" | "h2";
  /** Makes the title the place a window gives the focus back to (`data-foco-reserva`) when the button that opened it is gone. */
  focusFallback?: boolean;
}

export function PageHeader({
  title,
  subtitle,
  actions,
  titleId,
  as: Titulo = "h1",
  focusFallback = false,
}: PageHeaderProps) {
  const foco = focusFallback ? { tabIndex: -1, "data-foco-reserva": true } : {};
  return (
    <div className="f4-page-header">
      <div className="f4-page-header-text">
        <Titulo {...foco} id={titleId} className="f4-title">
          {title}
        </Titulo>
        {subtitle ? <p>{subtitle}</p> : null}
      </div>
      {actions ? <div className="f4-page-header-actions">{actions}</div> : null}
    </div>
  );
}
