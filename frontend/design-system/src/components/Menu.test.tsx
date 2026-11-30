import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { Menu, type MenuItem } from "./Menu";

function montar(extra: Partial<MenuItem>[] = []) {
  const abrir = vi.fn();
  const transferir = vi.fn();
  const itens: MenuItem[] = [
    { label: "Abrir detalhe", onSelect: abrir, icon: "pencil" },
    { label: "Juntar", onSelect: () => undefined, disabled: true },
    { label: "Transferir", onSelect: transferir },
    { label: "Cancelar comanda", onSelect: () => undefined, danger: true, separated: true },
    ...extra.map((i) => ({ label: "Extra", onSelect: () => undefined, ...i })),
  ];
  render(
    <>
      <Menu label="Mais ações" items={itens} />
      <button type="button">Fora</button>
    </>,
  );
  return { abrir, transferir, botao: screen.getByRole("button", { name: "Mais ações" }) };
}

const item = (name: string) => screen.getByRole("menuitem", { name });

describe("Menu", () => {
  it("is closed until the button is pressed, then focuses the first action", async () => {
    const { botao } = montar();
    expect(botao).toHaveAttribute("aria-haspopup", "menu");
    expect(botao).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("menu")).toBeNull();

    await userEvent.click(botao);

    expect(screen.getByRole("menu", { name: "Mais ações" })).toBeVisible();
    expect(botao).toHaveAttribute("aria-expanded", "true");
    expect(item("Abrir detalhe")).toHaveFocus();
    expect(item("Cancelar comanda")).toHaveAttribute("data-danger", "true");
    expect(screen.getByRole("menu").querySelector("hr")).not.toBeNull();
    await userEvent.click(botao);
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("moves with the arrows, Home and End, skipping what is disabled and going round", async () => {
    const { botao } = montar();
    await userEvent.click(botao);

    await userEvent.keyboard("{ArrowDown}");
    expect(item("Transferir")).toHaveFocus();
    await userEvent.keyboard("{End}");
    expect(item("Cancelar comanda")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(item("Abrir detalhe")).toHaveFocus();
    await userEvent.keyboard("{ArrowUp}");
    expect(item("Cancelar comanda")).toHaveFocus();
    await userEvent.keyboard("{Home}");
    expect(item("Abrir detalhe")).toHaveFocus();
  });

  it("opens from the keyboard at either end, and gives the focus back on Escape and on Tab", async () => {
    const { botao } = montar();
    botao.focus();

    await userEvent.keyboard("{ArrowUp}");
    expect(item("Cancelar comanda")).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(botao).toHaveFocus();

    await userEvent.keyboard("{ArrowDown}");
    expect(item("Abrir detalhe")).toHaveFocus();
    await userEvent.tab();
    expect(screen.queryByRole("menu")).toBeNull();
    expect(screen.getByRole("button", { name: "Fora" })).toHaveFocus();
  });

  it("runs the action with the focus already back on the button, so a window it opens returns there", async () => {
    const { botao, transferir } = montar();
    transferir.mockImplementation(() => expect(botao).toHaveFocus());
    await userEvent.click(botao);

    await userEvent.click(item("Transferir"));

    expect(transferir).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("closes on a press outside, on scroll and on resize, and stays while the press is inside", async () => {
    const { botao } = montar();
    await userEvent.click(botao);
    fireEvent.pointerDown(screen.getByRole("menu"));
    fireEvent.scroll(screen.getByRole("menu"));
    expect(screen.getByRole("menu")).toBeVisible();

    fireEvent.pointerDown(screen.getByRole("button", { name: "Fora" }));
    expect(screen.queryByRole("menu")).toBeNull();

    await userEvent.click(botao);
    fireEvent.scroll(document);
    expect(screen.queryByRole("menu")).toBeNull();

    await userEvent.click(botao);
    act(() => {
      window.dispatchEvent(new Event("resize"));
    });
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("sits under the button, or above it when there is no room below, never off the screen", async () => {
    const altura = vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(200);
    const largura = vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(180);
    const { botao } = montar();
    const medida = vi.spyOn(botao, "getBoundingClientRect");
    window.innerWidth = 1024;
    window.innerHeight = 768;

    medida.mockReturnValue({ top: 100, bottom: 130, right: 600 } as DOMRect);
    await userEvent.click(botao);
    expect(screen.getByRole("menu")).toHaveStyle({ top: "134px", left: "420px" });
    await userEvent.keyboard("{Escape}");

    medida.mockReturnValue({ top: 700, bottom: 730, right: 40 } as DOMRect);
    await userEvent.click(botao);
    expect(screen.getByRole("menu")).toHaveStyle({ top: "496px", left: "8px" });
    altura.mockRestore();
    largura.mockRestore();
  });

  it("takes the words of the button from the caller", () => {
    render(
      <Menu label="Mais ações" items={[]} variant="secondary">
        Mais
      </Menu>,
    );

    const botao = screen.getByRole("button", { name: "Mais ações" });
    expect(botao).toHaveTextContent("Mais");
    expect(botao).not.toHaveAttribute("data-icon");
  });
});
