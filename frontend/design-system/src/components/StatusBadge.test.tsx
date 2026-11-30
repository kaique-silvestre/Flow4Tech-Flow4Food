import { join } from "node:path";
import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { folha } from "../test-utils";
import { type ComandaStatus, type MesaStatus, StatusBadge } from "./StatusBadge";

describe("StatusBadge", () => {
  it.each<[ComandaStatus, string]>([
    ["aberta", "Aberta"],
    ["aguardando-pagamento", "Aguardando pagamento"],
    ["parada", "Parada"],
    ["fechada", "Fechada"],
  ])("says %s in words, never by color alone", (status, word) => {
    const { container } = render(<StatusBadge status={status} />);

    expect(screen.getByText(word)).toBeVisible();
    expect(container.querySelector(".f4-badge")).toHaveAttribute("data-status", status);
    expect(container.querySelector(".f4-badge-marker")).toHaveAttribute("aria-hidden", "true");
  });

  it.each<[MesaStatus, string]>([
    ["livre", "Livre"],
    ["ocupada", "Ocupada"],
    ["aguardando-conta", "Aguardando conta"],
    ["reservada", "Reservada"],
  ])("says the table status %s in words too", (status, word) => {
    const { container } = render(<StatusBadge status={status} />);

    expect(screen.getByText(word)).toBeVisible();
    expect(container.querySelector(".f4-badge")).toHaveAttribute("data-status", status);
  });

  it("adds the elapsed time after the word", () => {
    render(<StatusBadge status="parada" detail="há 1h 12min" />);

    expect(screen.getByText("Parada há 1h 12min")).toBeVisible();
  });

  it("gives each kind of status its own marker shape in the stylesheet", () => {
    const css = folha(join(import.meta.dirname, "..", "styles.css"));
    const forma = (status: string) =>
      css.match(new RegExp(`data-status="${status}"\\] \\.f4-badge-marker[^{]*\\{([^}]*)\\}`))?.[1];

    // Open and occupied: a dot. Waiting: a square. Stalled: a diamond. Closed and free: a hollow ring. Reserved: a triangle.
    for (const status of ["aberta", "ocupada"]) {
      expect(forma(status)).toMatch(/border-radius: 50%/);
    }
    for (const status of ["aguardando-pagamento", "aguardando-conta"]) {
      expect(forma(status)).toMatch(/border-radius: 1px/);
      expect(forma(status)).not.toMatch(/rotate/);
    }
    expect(forma("parada")).toMatch(/transform: rotate\(45deg\)/);
    expect(forma("reservada")).toMatch(/clip-path: polygon\(50% 0, 100% 100%, 0 100%\)/);
    for (const status of ["fechada", "livre"]) {
      expect(forma(status)).toMatch(/background: transparent;[^}]*box-shadow: inset/s);
    }
    // No pill: the badge has no fill of its own.
    expect(css).not.toMatch(/\.f4-badge\[data-status[^{]*\{[^}]*background: var\(--f4-[a-z]+-soft\)/);
  });

  it("draws an icon instead of the shaped marker when asked, keeping the word and the elapsed time", () => {
    const { container } = render(<StatusBadge status="parada" detail="há 52 min" icon />);

    expect(screen.getByText("Parada há 52 min")).toBeVisible();
    expect(container.querySelector(".f4-badge-marker")).toBeNull();
    expect(container.querySelector("svg.f4-icon")).toHaveAttribute("aria-hidden", "true");
  });
});
