import { Button } from "@flow4tech/design-system";
import type { ReactNode } from "react";

/** The product mark (the glyph of the app icon) and its name, above every entry form. */
export function EntryBrand() {
  return (
    <div className="entry-brand">
      <svg className="entry-mark" viewBox="0 0 512 512" aria-hidden="true">
        <rect width="512" height="512" rx="112" />
        <path d="M148 152h216v52H206v52h132v52H206v100h-58z" />
      </svg>
      <span>Flow4Tech Salão</span>
    </div>
  );
}

/** The top of every entry form: the title of the screen (the page's `h1`) and one line saying what to do in it. */
export function EntryHeader({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="entry-head">
      <h1>{title}</h1>
      {children ? <p>{children}</p> : null}
    </div>
  );
}

/** The way out of an entry card: a quiet underlined link, never a second wide button. */
export function SairDaEntrada({ onClick }: { onClick: () => void }) {
  return (
    <div className="entry-links">
      <Button variant="ghost" size="sm" onClick={onClick}>
        Sair
      </Button>
    </div>
  );
}
