import { join } from "node:path";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { folha } from "../test-utils";
import { type Column, DataTable, type Sort, Toolbar } from "./DataTable";
import { Menu } from "./Menu";
import { Pagination } from "./Pagination";

interface Linha {
  id: string;
  nome: string;
  total: string;
}

const linhas: Linha[] = [
  { id: "a", nome: "Ana", total: "R$ 25,00" },
  { id: "b", nome: "Bia", total: "R$ 10,00" },
];

function Exemplo({ onRow, onMenu = () => undefined }: { onRow?: (l: Linha) => void; onMenu?: () => void }) {
  const [sort, setSort] = useState<Sort>({ key: "nome", direction: "ascending" });
  const colunas: Column<Linha>[] = [
    { key: "nome", header: "Comanda", cell: (l) => l.nome, sortable: true },
    { key: "total", header: "Total", cell: (l) => l.total, align: "end", sortable: true },
    {
      key: "acoes",
      header: "Ações",
      cell: (l) => <Menu label={`Ações de ${l.nome}`} items={[{ label: "Transferir", onSelect: onMenu }]} />,
    },
  ];
  return (
    <DataTable
      caption="Comandas abertas"
      columns={colunas}
      rows={linhas}
      rowKey={(l) => l.id}
      sort={sort}
      onSort={(key) =>
        setSort((s) => ({ key, direction: s.key === key && s.direction === "ascending" ? "descending" : "ascending" }))
      }
      onRowClick={onRow}
      rowState={(l) => (l.id === "a" ? "selected" : "off")}
      totals={{ nome: "Total", total: "R$ 35,00" }}
      footer={<p>rodapé</p>}
      tall
    />
  );
}

describe("DataTable", () => {
  it("never wraps an end-aligned cell, where the amounts are", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));

    expect(css).toMatch(/\.f4-table \[data-align="end"\] \{\s*text-align: right;\s*white-space: nowrap;/);
  });

  it("is a named table with the totals line and the footer", () => {
    render(<Exemplo />);

    const tabela = screen.getByRole("table", { name: "Comandas abertas" });
    expect(within(tabela).getAllByRole("row")).toHaveLength(4);
    expect(tabela).toHaveTextContent("R$ 35,00");
    expect(tabela).toHaveAttribute("data-tall", "true");
    expect(screen.getByText("rodapé")).toBeVisible();
    expect(screen.getByRole("row", { name: /Ana/ })).toHaveAttribute("data-selected", "true");
    expect(screen.getByRole("row", { name: /Bia/ })).toHaveAttribute("data-off", "true");
  });

  it("says which column sorts, and asks the caller to change it", async () => {
    render(<Exemplo />);
    const coluna = (nome: string) => screen.getByRole("columnheader", { name: nome });
    expect(coluna("Comanda")).toHaveAttribute("aria-sort", "ascending");
    expect(coluna("Total")).not.toHaveAttribute("aria-sort");
    expect(within(coluna("Ações")).queryByRole("button")).toBeNull();

    await userEvent.click(within(coluna("Comanda")).getByRole("button"));
    expect(coluna("Comanda")).toHaveAttribute("aria-sort", "descending");
    await userEvent.click(within(coluna("Total")).getByRole("button"));

    expect(coluna("Total")).toHaveAttribute("aria-sort", "ascending");
    expect(coluna("Comanda")).not.toHaveAttribute("aria-sort");
  });

  it("opens a row by click, Enter or Space, and leaves the controls inside it alone", async () => {
    const abrir = vi.fn();
    const noMenu = vi.fn();
    render(<Exemplo onRow={abrir} onMenu={noMenu} />);
    const linha = screen.getByRole("row", { name: /Bia/ });

    await userEvent.click(within(linha).getByText("Bia"));
    linha.focus();
    await userEvent.keyboard("{Enter}");
    await userEvent.keyboard(" ");
    await userEvent.keyboard("a");
    expect(abrir).toHaveBeenCalledTimes(3);
    expect(abrir).toHaveBeenLastCalledWith(linhas[1]);

    await userEvent.click(screen.getByRole("button", { name: "Ações de Bia" }));
    await userEvent.keyboard("{Enter}");
    expect(noMenu).toHaveBeenCalledTimes(1);
    expect(abrir).toHaveBeenCalledTimes(3);
  });

  it("lets the keyboard scroll a table whose rows do not take the focus", () => {
    const { rerender } = render(<Exemplo />);
    expect(screen.getByRole("region", { name: "Comandas abertas" })).toHaveAttribute("tabindex", "0");
    expect(screen.getByRole("row", { name: /Ana/ })).not.toHaveAttribute("tabindex");

    rerender(<Exemplo onRow={() => undefined} />);
    expect(screen.queryByRole("region")).toBeNull();
  });

  it("draws the empty message across the columns", () => {
    render(
      <DataTable
        caption="Clientes"
        columns={[
          { key: "a", header: "Cliente", cell: () => null, sortable: true },
          { key: "b", header: "Contato", cell: () => null },
        ]}
        rows={[]}
        rowKey={() => ""}
        empty="Nada por aqui."
      />,
    );

    expect(screen.getByRole("cell", { name: "Nada por aqui." })).toHaveAttribute("colspan", "2");
    expect(screen.queryByRole("button")).toBeNull();
  });
});

describe("Toolbar", () => {
  it("keeps what is pushed to the end in its own group", () => {
    const { rerender } = render(<Toolbar end={<span>Ordenar</span>}>Busca</Toolbar>);
    expect(screen.getByText("Ordenar").closest(".f4-toolbar-end")).not.toBeNull();

    rerender(<Toolbar>Busca</Toolbar>);
    expect(document.querySelector(".f4-toolbar-end")).toBeNull();
  });
});

function Paginada({ total }: { total: number }) {
  const [page, setPage] = useState(1);
  const [size, setSize] = useState(10);
  return (
    <Pagination
      page={page}
      pageSize={size}
      total={total}
      onPageChange={setPage}
      pageSizes={[10, 25]}
      onPageSizeChange={(n) => {
        setSize(n);
        setPage(1);
      }}
    />
  );
}
describe("Pagination", () => {
  const numeros = () =>
    within(screen.getByRole("navigation", { name: "Páginas" }))
      .getAllByRole("button", { name: /^Página/ })
      .map((b) => b.textContent);

  it("says what is on the page and moves through it", async () => {
    render(<Paginada total={16} />);
    expect(screen.getByText("Mostrando 1 a 10 de 16")).toBeVisible();
    expect(screen.getByRole("button", { name: "Anterior" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Página 1" })).toHaveAttribute("aria-current", "page");

    await userEvent.click(screen.getByRole("button", { name: "Próxima" }));
    expect(screen.getByText("Mostrando 11 a 16 de 16")).toBeVisible();
    expect(screen.getByRole("button", { name: "Próxima" })).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: "Anterior" }));
    await userEvent.click(screen.getByRole("button", { name: "Página 2" }));
    expect(screen.getByText("Mostrando 11 a 16 de 16")).toBeVisible();

    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Por página" }), "25");
    expect(screen.getByText("Mostrando 1 a 16 de 16")).toBeVisible();
  });

  it("shows the ends and the neighbours of the current page when there are many", async () => {
    render(<Paginada total={200} />);
    expect(numeros()).toEqual(["1", "2", "20"]);

    await userEvent.click(screen.getByRole("button", { name: "Página 2" }));
    await userEvent.click(screen.getByRole("button", { name: "Página 3" }));
    await userEvent.click(screen.getByRole("button", { name: "Página 4" }));

    expect(numeros()).toEqual(["1", "3", "4", "5", "20"]);
    expect(screen.getAllByText("…")).toHaveLength(2);
  });

  it("counts nothing as zero and offers no page size unless asked", () => {
    render(<Pagination page={1} pageSize={10} total={0} onPageChange={() => undefined} label="Clientes" />);

    expect(screen.getByText("Mostrando 0 a 0 de 0")).toBeVisible();
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(screen.getByRole("navigation", { name: "Clientes" })).toBeVisible();
  });
});
