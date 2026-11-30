import { Fragment } from "react";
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

/** The first, the last and the neighbours of the current one; `depoisDeVao` marks a page that follows the ones left out. */
function paginasVisiveis(atual: number, ultima: number): { numero: number; depoisDeVao: boolean }[] {
  const todas = Array.from({ length: ultima }, (_, i) => i + 1);
  const perto = ultima <= 7 ? todas : todas.filter((p) => p === 1 || p === ultima || Math.abs(p - atual) <= 1);
  return perto.map((numero, i) => ({ numero, depoisDeVao: numero - (perto[i - 1] ?? 0) > 1 }));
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
        {paginasVisiveis(page, ultima).map(({ numero, depoisDeVao }) => (
          <Fragment key={numero}>
            {depoisDeVao ? <span aria-hidden="true">…</span> : null}
            <Button
              variant="secondary"
              size="sm"
              aria-label={`Página ${numero}`}
              aria-current={numero === page ? "page" : undefined}
              onClick={() => onPageChange(numero)}
            >
              {numero}
            </Button>
          </Fragment>
        ))}
        <Button variant="secondary" size="sm" disabled={page >= ultima} onClick={() => onPageChange(page + 1)}>
          Próxima
        </Button>
      </nav>
    </div>
  );
}
