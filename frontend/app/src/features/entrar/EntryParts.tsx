import { Button } from "@flow4tech/design-system";

/** The identity block at the top of every entry card (prototype `.en__lh`): the product mark, the title of the screen (the page's `h1`) and the product name. */
export function EntryHeader({ title }: { title: string }) {
  return (
    <div className="entry-head">
      <span className="entry-mark" aria-hidden="true">
        F4
      </span>
      <div>
        <h1>{title}</h1>
        <p>Flow4Tech Salão</p>
      </div>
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
