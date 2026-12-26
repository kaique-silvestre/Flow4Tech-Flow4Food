import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { Icon, type IconName } from "./Icon";

const names: IconName[] = [
  "search",
  "list",
  "grid",
  "wallet",
  "book",
  "users",
  "plus",
  "sun",
  "moon",
  "warn",
  "clock",
  "calendar",
  "dot",
  "check",
  "logout",
  "chevron",
  "chevron-down",
  "back",
  "undo",
  "x",
  "off",
  "more",
  "kebab",
  "filter",
  "panel",
  "pencil",
  "pin",
  "menu-comandas",
  "menu-mesas",
  "menu-cardapio",
  "menu-clientes",
  "menu-reservas",
  "menu-caixa",
  "menu-promocoes",
  "menu-usuarios",
  "menu-perfis",
  "menu-configuracoes",
  "menu-estoque",
  "menu-compras",
  "menu-dashboard",
  "menu-ao-vivo",
  "menu-calendario",
  "menu-financeiro",
  "menu-resumo",
  "menu-relatorios",
  "menu-importacao",
  "menu-equipe",
  "menu-pracas",
];

describe("Icon", () => {
  it.each(names)("draws %s as a decorative svg", (name) => {
    const { container } = render(<Icon name={name} />);
    const svg = container.querySelector("svg");

    expect(svg).toHaveAttribute("aria-hidden", "true");
    expect(svg?.querySelectorAll("path").length).toBeGreaterThan(0);
  });

  it("draws the web set on its 16px grid with the thinner stroke, and the dots filled", () => {
    const { container, rerender } = render(<Icon name="menu-mesas" size={16} />);
    expect(container.querySelector("svg")).toHaveAttribute("viewBox", "0 0 16 16");
    expect(container.querySelector("svg")).toHaveAttribute("stroke-width", "1.5");

    rerender(<Icon name="kebab" />);
    expect(container.querySelector("svg")).toHaveAttribute("fill", "currentColor");
    expect(container.querySelector("svg")).toHaveAttribute("stroke", "none");

    rerender(<Icon name="back" />);
    expect(container.querySelector("svg")).toHaveAttribute("viewBox", "0 0 24 24");
  });

  it("takes its size from the caller and its color from the text", () => {
    const { container } = render(<Icon name="plus" size={32} />);

    expect(container.querySelector("svg")).toHaveAttribute("width", "32");
    expect(container.querySelector("svg")).toHaveAttribute("stroke", "currentColor");
  });
});
