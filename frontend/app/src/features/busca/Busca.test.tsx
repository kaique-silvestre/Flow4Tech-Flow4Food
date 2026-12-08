import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

const largura = (px: number) =>
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
beforeEach(() => largura(1440));
afterEach(() => {
  vi.unstubAllGlobals();
  window.localStorage.clear();
  largura(1024);
});

const ana = {
  id: "c7",
  numero: 7,
  numeroTexto: "#7",
  identificacao: "Ana",
  mesaId: null,
  estado: "aberta",
  versao: 1,
  abertaEm: new Date().toISOString(),
  garcomNome: "Rafael",
  consumoCentavos: 100,
};
const rede = (permissoes: string[], comandas: Response = json([ana])) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /comandas": comandas,
    "GET /mesas": json([]),
  });
const abrir = async () => {
  await screen.findByRole("link", { name: "Caixa" });
  await userEvent.keyboard("{Control>}k{/Control}");
  return screen.findByRole("dialog", { name: "Busca" });
};
const opcoes = (janela: HTMLElement) =>
  within(janela)
    .queryAllByRole("option")
    .map((o) => o.querySelector("b")?.textContent);
const dois = ["comanda:ver", "caixa:ver"];

describe("global search (Ctrl+K)", () => {
  it("opens on Ctrl+K with the screens this person may see, and Esc closes it", async () => {
    rede(dois);
    await renderEm("/salao");

    const janela = await abrir();

    expect(within(janela).getByRole("combobox", { name: "Buscar tela ou comanda" })).toHaveFocus();
    expect(opcoes(janela)).toEqual(["Comandas", "Caixa"]);
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("finds an open comanda and Enter opens it", async () => {
    rede(dois);
    const { router } = await renderEm("/salao");
    const janela = await abrir();

    await userEvent.keyboard("ana");
    await within(janela).findByRole("option", { name: /Ana #7/ });
    await userEvent.keyboard("{Enter}");

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/c7"));
  });

  it("says when nothing matches and walks the results with the arrows", async () => {
    rede(dois);
    const { router } = await renderEm("/salao");
    const janela = await abrir();

    await userEvent.keyboard("zzz");
    expect(await within(janela).findByText("Nada encontrado para “zzz”.")).toBeVisible();
    await userEvent.keyboard("{Backspace>3/}{ArrowDown}");
    expect(within(janela).getByRole("option", { name: /Caixa/ })).toHaveAttribute("aria-selected", "true");
    await userEvent.keyboard("{Enter}");

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/caixa"));
  });

  it("neither asks for nor shows comandas to who may not see them", async () => {
    const chamadas = rede(["caixa:ver"]);
    await renderEm("/salao/caixa");
    await screen.findByRole("link", { name: "Caixa" });
    await userEvent.click(screen.getByRole("button", { name: /^Buscar/ }));
    const janela = await screen.findByRole("dialog", { name: "Busca" });

    await userEvent.keyboard("ana");

    expect(opcoes(janela)).toEqual([]);
    expect(chamadas.filter((c) => c.path === "/comandas")).toHaveLength(0);
  });

  it("says when the comandas could not be loaded and offers to try again", async () => {
    rede(dois, json({}, { status: 500 }));
    await renderEm("/salao");
    const janela = await abrir();

    await userEvent.keyboard("ana");

    expect(await within(janela).findByRole("alert")).toHaveTextContent("Não foi possível carregar as comandas.");
    expect(within(janela).getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("has no shortcut and no button on the phone", async () => {
    largura(390);
    rede(dois);
    await renderEm("/salao");
    await screen.findByRole("link", { name: "Caixa" });

    await userEvent.keyboard("{Control>}k{/Control}");

    expect(screen.queryByRole("button", { name: /^Buscar tela/ })).toBeNull();
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});
