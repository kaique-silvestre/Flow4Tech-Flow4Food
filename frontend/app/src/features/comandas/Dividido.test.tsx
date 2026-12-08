import { resolve } from "node:path";
import { CORTE_TABLET } from "@flow4tech/design-system";
import { folha } from "@flow4tech/design-system/test-utils";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

/** Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&open=3 (the comanda over the list: a 420 px panel on the tablet, a window on the computer, ADR-022); #m=mobile stays one column. */
function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

beforeEach(() => larguraDaJanela(820));
afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

const comanda = (n: number, nome: string) => ({
  id: `c${n}`,
  unidadeId: "u1",
  numero: n,
  numeroTexto: `#${n}`,
  identificacao: nome,
  mesaId: null,
  canal: "salao",
  garcomId: "conta-1",
  pessoas: null,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 2,
  abertaEm: new Date(Date.now() - 5 * 60_000).toISOString(),
  garcomNome: "Marina",
  consumoCentavos: 2500,
  ultimaAtividadeEm: new Date(Date.now() - 60_000).toISOString(),
});
const conta = {
  consumoCentavos: 2500,
  taxaServicoCentavos: 250,
  totalCentavos: 2750,
  pagoCentavos: 0,
  saldoCentavos: 2750,
  taxaServicoRemovida: false,
  taxaServicoPercentual: 10,
  versao: 2,
  estado: "aberta",
};
const rede = () =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /comandas": json([comanda(7, "Ana"), comanda(8, "Bia")]),
    "GET /mesas": json([]),
    "GET /comandas/:id/conta": json(conta),
    "GET /comandas/:id/itens": json({ itens: [], consumoCentavos: 0 }),
    "GET /cardapio/categorias": json([]),
    "GET /cardapio/produtos": json([]),
    "GET /cardapio/produtos/frequentes": json([]),
    "GET /cardapio/produtos/favoritos": json([]),
  });

describe("salão on the tablet band", () => {
  it("shows the list and the open comanda over it, the open one marked current, the detail in the panel region", async () => {
    rede();

    await renderEm("/salao/comanda/c7");

    const lista = await screen.findByRole("list", { name: "Comandas abertas" });
    const painel = await screen.findByRole("region", { name: "Comanda aberta" });
    expect(within(lista).getByRole("link", { name: /Ana/ })).toHaveAttribute("aria-current", "page");
    expect(await within(painel).findByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
  });

  it("opens another comanda in the panel from the list, keeping the list on screen", async () => {
    rede();
    const { router } = await renderEm("/salao/comanda/c7");
    await screen.findByRole("heading", { level: 2, name: "Ana" });

    await userEvent.click(
      within(screen.getByRole("list", { name: "Comandas abertas" })).getByRole("link", { name: /Bia/ }),
    );

    expect(await screen.findByRole("heading", { level: 2, name: "Bia" })).toBeVisible();
    expect(router.state.location.pathname).toBe("/salao/comanda/c8");
    expect(screen.getByRole("list", { name: "Comandas abertas" })).toBeVisible();
  });

  it("starts the other comanda clean: what was staged for one never reaches another", async () => {
    stubRede({
      "POST /refresh": json(sessaoJson()),
      "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "comanda:lancar-item", "produto:ver"] }),
      "GET /comandas": json([comanda(7, "Ana"), comanda(8, "Bia")]),
      "GET /comandas/:id/conta": json(conta),
      "GET /comandas/:id/itens": json({ itens: [], consumoCentavos: 0 }),
      "GET /cardapio/categorias": json([{ id: "cat1", nome: "Bebidas", ativa: true, versao: 1 }]),
      "GET /cardapio/produtos": json([
        { id: "p1", categoriaId: "cat1", codigo: "12", nome: "Chope", precoCentavos: 1400, ativo: true, versao: 1 },
      ]),
      "GET /cardapio/produtos/frequentes": json([]),
      "GET /cardapio/produtos/favoritos": json([]),
      "GET /cardapio/produtos/:id/grupos-opcao": json([]),
    });
    await renderEm("/salao/comanda/c7");
    await userEvent.click(await screen.findByRole("button", { name: "Adicionar Chope" }));
    expect(await screen.findByRole("list", { name: "Nova rodada" })).toBeVisible();

    await userEvent.click(
      within(screen.getByRole("list", { name: "Comandas abertas" })).getByRole("link", { name: /Bia/ }),
    );

    expect(await screen.findByRole("heading", { level: 2, name: "Bia" })).toBeVisible();
    expect(await screen.findByRole("button", { name: "Adicionar Chope" })).toBeVisible();
    expect(screen.queryByRole("list", { name: "Nova rodada" })).toBeNull();
  });

  it("has no panel while no comanda is open", async () => {
    rede();

    await renderEm("/salao");

    expect(await screen.findByRole("list", { name: "Comandas abertas" })).toBeVisible();
    expect(screen.queryByRole("region", { name: "Comanda aberta" })).toBeNull();
  });

  it("starts at the tablet cut and not before", async () => {
    rede();
    larguraDaJanela(CORTE_TABLET - 1);

    await renderEm("/salao/comanda/c7");

    expect(await screen.findByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
    expect(screen.queryByRole("list", { name: "Comandas abertas" })).toBeNull();
    expect(screen.queryByRole("region", { name: "Comanda aberta" })).toBeNull();
  });

  it("leaves the phone list as one column with no panel", async () => {
    rede();
    larguraDaJanela(390);

    await renderEm("/salao");

    expect(await screen.findByRole("list", { name: "Comandas abertas" })).toBeVisible();
    expect(screen.queryByRole("region", { name: "Comanda aberta" })).toBeNull();
  });
});

describe("the stylesheet and the band constant agree", () => {
  it("turns the bottom sheet into a centered window from the tablet cut (ADR-022)", () => {
    const sistema = folha(resolve(__dirname, "../../../../design-system/src/styles.css"));

    expect(sistema).toMatch(
      new RegExp(`@media \\(min-width: ${CORTE_TABLET}px\\)\\s*\\{\\s*\\.f4-sheet\\s*\\{[^}]*margin: auto`),
    );
  });
});

/** Computer band (>= 1000): the window over the list, plus the keyboard. Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web. */
describe("salão on the computer band", () => {
  beforeEach(() => larguraDaJanela(1440));

  it("opens the comanda in a window over the list from the computer cut", async () => {
    rede();

    await renderEm("/salao/comanda/c7");

    const janela = await screen.findByRole("dialog", { name: "Comanda aberta" });
    expect(await within(janela).findByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
    // The list stays mounted behind the window (hidden from the accessibility tree while it is open).
    expect(screen.getByRole("list", { name: "Comandas abertas", hidden: true })).toBeInTheDocument();
  });

  it("Esc closes the window; then Ctrl+K opens the global search and N opens the new-comanda sheet; a letter typed in a field stays text", async () => {
    rede();
    const { router } = await renderEm("/salao/comanda/c7");
    await screen.findByRole("heading", { level: 2, name: "Ana" });

    // The window owns the keyboard while it is open.
    await userEvent.keyboard("n");
    expect(screen.queryByRole("dialog", { name: "Nova comanda" })).toBeNull();
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

    await userEvent.keyboard("{Control>}k{/Control}");
    const termo = await screen.findByRole("combobox", { name: "Buscar tela ou comanda" });
    await userEvent.keyboard("n");
    expect(termo).toHaveValue("n");
    await userEvent.keyboard("{Escape}");
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

    await userEvent.keyboard("n");
    expect(await screen.findByRole("dialog", { name: "Nova comanda" })).toBeVisible();
  });

  it("[ folds the side menu to the rail and back", async () => {
    rede();
    await renderEm("/salao");
    await screen.findByRole("list", { name: "Comandas abertas" });
    const casca = document.querySelector(".app-shell");

    await userEvent.keyboard("[[");
    expect(casca).toHaveAttribute("data-menu", "trilho");
    await userEvent.keyboard("[[");
    expect(casca).toHaveAttribute("data-menu", "completo");
  });

  it("has no shortcut on the phone and on the tablet", async () => {
    for (const largura of [390, 820]) {
      rede();
      larguraDaJanela(largura);
      window.localStorage.clear();
      const { router, unmount } = await renderEm("/salao/comanda/c7");
      await screen.findByRole("heading", { level: 2, name: "Ana" });
      const antes = document.querySelector(".app-shell")?.getAttribute("data-menu");

      await userEvent.keyboard("n");
      await userEvent.keyboard("[[");
      await userEvent.keyboard("{Escape}");

      expect(screen.queryByRole("dialog")).toBeNull();
      expect(router.state.location.pathname).toBe("/salao/comanda/c7");
      expect(document.querySelector(".app-shell")?.getAttribute("data-menu")).toBe(antes);
      unmount();
    }
  });
});
