import type { KeyboardEvent, MouseEvent, ReactNode } from "react";

export interface Column<Row> {
  key: string;
  header: ReactNode;
  cell: (row: Row) => ReactNode;
  align?: "end" | "center";
  /** The heading is a button that asks the caller to sort by this column. */
  sortable?: boolean;
  className?: string;
}

export interface Sort {
  key: string;
  direction: "ascending" | "descending";
}

export interface DataTableProps<Row> {
  /** The accessible name of the table (not drawn). */
  caption: string;
  columns: readonly Column<Row>[];
  rows: readonly Row[];
  rowKey: (row: Row) => string;
  /** The column the caller sorted by; the table only says it (`aria-sort`), the caller orders the rows. */
  sort?: Sort | undefined;
  onSort?: ((key: string) => void) | undefined;
  /** The whole row opens: by click, Enter or Space. A control inside the row keeps its own action. */
  onRowClick?: ((row: Row) => void) | undefined;
  rowState?: ((row: Row) => "selected" | "off" | undefined) | undefined;
  /** 60px rows, for a name with a second line. */
  tall?: boolean;
  /** Drawn in the body when there is no row. */
  empty?: ReactNode;
  /** A totals line, by column key. */
  totals?: Partial<Record<string, ReactNode>> | undefined;
  /** At the foot of the card (the pagination). */
  footer?: ReactNode;
}

const CONTROLES = "a, button, input, select, textarea, label, summary";

/** A table inside a card: headings that sort, rows that open. */
export function DataTable<Row>({
  caption,
  columns,
  rows,
  rowKey,
  sort,
  onSort,
  onRowClick,
  rowState,
  tall = false,
  empty,
  totals,
  footer,
}: DataTableProps<Row>) {
  const abrir = (row: Row) =>
    onRowClick
      ? {
          tabIndex: 0,
          onClick: (evento: MouseEvent) => {
            if (!(evento.target as Element).closest(CONTROLES)) {
              onRowClick(row);
            }
          },
          onKeyDown: (evento: KeyboardEvent) => {
            if (evento.target === evento.currentTarget && (evento.key === "Enter" || evento.key === " ")) {
              evento.preventDefault();
              onRowClick(row);
            }
          },
        }
      : {};
  return (
    <div className="f4-table-card">
      {/* Rows that cannot take the focus leave the scroller to do it, or a keyboard could not reach the columns off screen. */}
      <div className="f4-table-scroll" {...(onRowClick ? {} : { role: "region", "aria-label": caption, tabIndex: 0 })}>
        <table className="f4-table" data-tall={tall || undefined}>
          <caption className="f4-visually-hidden">{caption}</caption>
          <thead>
            <tr>
              {columns.map((c) => {
                const ordenada = sort?.key === c.key ? sort.direction : undefined;
                return (
                  <th key={c.key} scope="col" className={c.className} data-align={c.align} aria-sort={ordenada}>
                    {c.sortable && onSort ? (
                      <button type="button" className="f4-th-sort" onClick={() => onSort(c.key)}>
                        {c.header}
                        <span className="f4-th-arrow" aria-hidden="true">
                          {ordenada === "ascending" ? "↑" : ordenada === "descending" ? "↓" : ""}
                        </span>
                      </button>
                    ) : (
                      c.header
                    )}
                  </th>
                );
              })}
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 && empty ? (
              <tr>
                <td className="f4-table-empty" colSpan={columns.length}>
                  {empty}
                </td>
              </tr>
            ) : (
              rows.map((row) => {
                const estado = rowState?.(row);
                return (
                  <tr
                    key={rowKey(row)}
                    data-selected={estado === "selected" || undefined}
                    data-off={estado === "off" || undefined}
                    {...abrir(row)}
                  >
                    {columns.map((c) => (
                      <td key={c.key} className={c.className} data-align={c.align}>
                        {c.cell(row)}
                      </td>
                    ))}
                  </tr>
                );
              })
            )}
          </tbody>
          {totals ? (
            <tfoot>
              <tr>
                {columns.map((c) => (
                  <td key={c.key} className={c.className} data-align={c.align}>
                    {totals[c.key]}
                  </td>
                ))}
              </tr>
            </tfoot>
          ) : null}
        </table>
      </div>
      {footer}
    </div>
  );
}

/** The one line of search, chips and selects above a list; `end` is pushed to the right. */
export function Toolbar({ children, end }: { children: ReactNode; end?: ReactNode }) {
  return (
    <div className="f4-toolbar">
      {children}
      {end ? <div className="f4-toolbar-end">{end}</div> : null}
    </div>
  );
}
