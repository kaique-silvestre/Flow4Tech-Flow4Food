import { Button } from "./Button";
import { Select } from "./Select";

export interface PaginationProps {
  /** From 1. */
  page: number;
  pageSize: number;
  total: number;
  onPageChange: (page: number) => void;
  /** With both, the person may choose how many rows a page holds. */
  pageSizes?: readonly number[] | undefined;
  onPageSizeChange?: ((size: number) => void) | undefined;
  /** The accessible name of the page buttons. */
  label?: string;
}

/** The first, the last and the neighbours of the current one; `null` stands for the pages in between. */
function paginasVisiveis(atual: number, ultima: number): (number | null)[] {
  const todas = Array.from({ length: ultima }, (_, i) => i + 1);
  if (ultima <= 7) {
    return todas;
  }

  const perto = todas.filter((p) => p === 1 || p === ultima || Math.abs(p - atual) <= 1);
  return perto.flatMap((p, i) => (i > 0 && p - (perto[i - 1] ?? p) > 1 ? [null, p] : [p]));
}

export function Pagination({
  page,
  pageSize,
  total,
  onPageChange,
  pageSizes,
  onPageSizeChange,
  label = "Páginas",
}: PaginationProps) {
  const ultima = Math.max(1, Math.ceil(total / pageSize));
  const de = total === 0 ? 0 : (page - 1) * pageSize + 1;
  return (
    <div className="f4-pagination">
      <p className="f4-pagination-total f4-num" aria-live="polite">
        Mostrando {de} a {Math.min(page * pageSize, total)} de {total}
      </p>
      {pageSizes && onPageSizeChange ? (
        <Select
          label="Por página"
          size="sm"
          value={pageSize}
          onChange={(e) => onPageSizeChange(Number(e.target.value))}
        >
          {pageSizes.map((n) => (
            <option key={n} value={n}>
              {n}
            </option>
          ))}
        </Select>
      ) : null}
      <nav className="f4-pager" aria-label={label}>
        <Button variant="secondary" size="sm" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>
          Anterior
        </Button>
        {paginasVisiveis(page, ultima).map((p, i) =>
          p === null ? (
            // biome-ignore lint/suspicious/noArrayIndexKey: at most two gaps, told apart only by where they sit.
            <span key={`vao-${i}`} aria-hidden="true">
              …
            </span>
          ) : (
            <Button
              key={p}
              variant="secondary"
              size="sm"
              aria-label={`Página ${p}`}
              aria-current={p === page ? "page" : undefined}
              onClick={() => onPageChange(p)}
            >
              {p}
            </Button>
          ),
        )}
        <Button variant="secondary" size="sm" disabled={page >= ultima} onClick={() => onPageChange(page + 1)}>
          Próxima
        </Button>
      </nav>
    </div>
  );
}
