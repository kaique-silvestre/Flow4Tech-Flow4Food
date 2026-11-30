import type { ReactNode } from "react";
import { useId } from "react";

export interface SectionCardProps {
  title: string;
  description?: ReactNode;
  /** Actions of this section, beside its title. */
  actions?: ReactNode;
  children?: ReactNode;
}

/** One subject of a record or of a page, in a card with its heading. */
export function SectionCard({ title, description, actions, children }: SectionCardProps) {
  const id = useId();
  return (
    <section className="f4-section" aria-labelledby={id}>
      <div className="f4-section-head">
        <div>
          <h3 id={id}>{title}</h3>
          {description ? <p>{description}</p> : null}
        </div>
        {actions}
      </div>
      {children}
    </section>
  );
}

/** Lines of a history or a statement, with a rule between them. */
export function LogList({ label, children }: { label?: string | undefined; children: ReactNode }) {
  return (
    <ul className="f4-log" aria-label={label}>
      {children}
    </ul>
  );
}

export function LogItem({ title, detail, end }: { title: ReactNode; detail?: ReactNode; end?: ReactNode }) {
  return (
    <li>
      <span className="f4-log-text">
        <b>{title}</b>
        {detail ? <small>{detail}</small> : null}
      </span>
      {end}
    </li>
  );
}
