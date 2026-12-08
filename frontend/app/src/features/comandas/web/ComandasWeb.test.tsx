import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, renderEm, sessaoJson, stubRede } from "../../../test-utils";

/** The comandas screen of the computer and the tablet (prototype #m=web and #m=web&view=table), which took the place of the central de comandas. */
beforeEach(() => larguraDaJanela(1440));
afterEach(() => {
  vi.unstubAllGlobals();
  window.localStorage.clear();
  larguraDaJanela(1024);
});

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

const minutosAtras = (m: number) => new Date(Date.now() - m * 60_000).toISOString();
const comanda = (n: number, extra: Record<string, unknown> = {}) => ({
  id: `c${n}`,
  unidadeId: "u1",
  numero: n,
  numeroTexto: `#${n}`,
  identificacao: `Comanda ${n}`,
  mesaId: null,
  canal: "salao",
  garcomId: "g1",
  pessoas: null,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 1,
  abertaEm: minutosAtras(12),
  garcomNome: "Rafael",
  consumoCentavos: 11700,
  ultimaAtividadeEm: minutosAtras(5),
  ...extra,
});
const permissoes = (...lista: string[]) => json({ permissoes: lista });
const base = {
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": permissoes("comanda:ver", "comanda:abrir"),
  "GET /sessao/contexto": json({ organizacao: "Bar do Zé", unidade: "Unidade Centro", usuario: "Marina" }),
  "GET /mesas": json([]),
};
const central = (comandas: unknown[], total = comandas.length) => json({ comandas, total });
/** The URLs the screen asked the central with (the stub keeps only the path). */
const urlsDaCentral = () =>
  vi
    .mocked(fetch)
    .mock.calls.map(([entrada]) => (entrada as Request).url)
    .filter((url) => new URL(url).pathname === "/comandas/central");
const pedidos = (chamadas: Chamada[], caminho: string) => chamadas.filter((c) => c.path === caminho);
const cartoes = () => screen.findByRole("list", { name: "Comandas abertas" });
const nomes = (lista: HTMLElement) =>
  within(lista)
    .getAllByRole("link")
    .map((a) => a.textContent ?? "");
const indicador = (rotulo: string) => {
  const resumo = screen.getByRole("region", { name: "Resumo" });
  return within(resumo).getByText(rotulo).parentElement as HTMLElement;
};

describe("comandas on the web: header and indicators", () => {
  it("heads the page with the unit, Filtros and Nova comanda, and sums the open comandas", async () => {
    stubRede({
      ...base,
      "GET /comandas": json([
        comanda(1, { consumoCentavos: 300000, abertaEm: minutosAtras(100) }),
        comanda(2, { consumoCentavos: 30600, abertaEm: minutosAtras(20) }),
        comanda(3, { consumoCentavos: 68900, contaPedidaEm: minutosAtras(1), abertaEm: minutosAtras(120) }),
      ]),
    });

    await renderEm("/salao");
    await cartoes();

    expect(screen.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
    expect(await screen.findByText("Unidade Centro", { selector: ".f4-page-header-text p" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Filtros" })).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByRole("button", { name: "Nova comanda" })).toHaveTextContent("Nova comandaN");
    expect(indicador("Abertas")).toHaveTextContent("21 acima de 90 min");
    expect(indicador("Em consumo")).toHaveTextContent(/R\$ 3\.995,00.*3 comandas ativas/);
    expect(indicador("Aguardando pagamento")).toHaveTextContent(/1R\$\s689,00 a receber/);
    expect(indicador("Tempo médio aberta")).toHaveTextContent("1h20Alerta a partir de 1h30");
  });

  it("leaves the money out when the server did not send it, and offers no new comanda to who may not open one", async () => {
    stubRede({
      ...base,
      "GET /sessao/permissoes": permissoes("comanda:ver"),
      "GET /comandas": json([comanda(1, { consumoCentavos: null })]),
    });

    await renderEm("/salao");
    await cartoes();

    expect(screen.queryByText("Em consumo")).toBeNull();
    expect(screen.queryByText(/a receber/)).toBeNull();
    expect(screen.queryByRole("button", { name: "Nova comanda" })).toBeNull();
  });
});

describe("comandas on the web: cards", () => {
  it("draws number, name, total, time open, waiter and the state of who waits to pay; 90 minutes is said as alert", async () => {
    stubRede({
      ...base,
      "GET /comandas": json([
        comanda(7, { identificacao: "Ana", garcomNome: "Marina", consumoCentavos: 123456 }),
        comanda(8, { identificacao: "Balcão 1", abertaEm: minutosAtras(135) }),
        comanda(9, { identificacao: "Beto", contaPedidaEm: minutosAtras(1), abertaEm: minutosAtras(200) }),
      ]),
    });

    await renderEm("/salao");
    const lista = await cartoes();

    const ana = within(lista).getByRole("link", { name: /Ana/ });
    expect(ana).toHaveTextContent(/#7.*Ana.*R\$ 1\.234,56.*12 min aberta.*Marina/);
    expect(ana).not.toHaveTextContent("em alerta");
    expect(within(lista).getByRole("link", { name: /Balcão 1/ })).toHaveTextContent("2h15 aberta, em alerta");
    const beto = within(lista).getByRole("link", { name: /Beto/ });
    expect(beto).toHaveTextContent("Aguardando pagamento");
    // A requested bill is not an alert.
    expect(beto).not.toHaveTextContent("em alerta");
  });

  it("filters by status chip and by search, and clears both from the empty result", async () => {
    stubRede({
      ...base,
      "GET /comandas": json([
        comanda(1),
        comanda(2, { contaPedidaEm: minutosAtras(2) }),
        comanda(3, { abertaEm: minutosAtras(95) }),
      ]),
    });
    await renderEm("/salao");
    await cartoes();
    const chips = within(screen.getByRole("group", { name: "Filtrar comandas" }));

    expect(chips.getAllByRole("button").map((b) => b.textContent)).toEqual([
      "Todas",
      "Abertas",
      "Aguardando",
      "Em alerta",
    ]);
    expect(screen.getByRole("status")).toHaveTextContent("3 de 3 comandas");
    await userEvent.click(chips.getByRole("button", { name: "Abertas" }));
    expect(screen.getByRole("status")).toHaveTextContent("2 de 3 comandas");
    await userEvent.click(chips.getByRole("button", { name: "Aguardando" }));
    expect(nomes(await cartoes())).toEqual([expect.stringContaining("#2")]);
    await userEvent.click(chips.getByRole("button", { name: "Em alerta" }));
    expect(nomes(await cartoes())).toEqual([expect.stringContaining("#3")]);

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar comanda" }), "xyz");
    expect(screen.getByRole("heading", { name: "Nada encontrado" })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));

    expect(within(await cartoes()).getAllByRole("link")).toHaveLength(3);
    expect(chips.getByRole("button", { name: "Todas" })).toHaveAttribute("aria-pressed", "true");
  });

  it("orders the cards, keeps the pinned one on top and remembers both on the device", async () => {
    stubRede({
      ...base,
      "GET /comandas": json([
        comanda(1, { consumoCentavos: 100, abertaEm: minutosAtras(60), ultimaAtividadeEm: minutosAtras(1) }),
        comanda(2, { consumoCentavos: 900, abertaEm: minutosAtras(30), ultimaAtividadeEm: minutosAtras(20) }),
        comanda(3, { consumoCentavos: 500, abertaEm: minutosAtras(90), ultimaAtividadeEm: minutosAtras(40) }),
      ]),
    });
    const primeira = await renderEm("/salao");
    const numeros = async () => nomes(await cartoes()).map((t) => /#\d+/.exec(t)?.[0]);

    expect(await numeros()).toEqual(["#1", "#2", "#3"]);
    const ordem = screen.getByRole("combobox", { name: "Ordenar comandas" });
    await userEvent.selectOptions(ordem, "Maior valor");
    expect(await numeros()).toEqual(["#2", "#3", "#1"]);
    await userEvent.selectOptions(ordem, "Mais antigas");
    expect(await numeros()).toEqual(["#3", "#1", "#2"]);
    const fixar = screen.getByRole("button", { name: "Fixar Comanda 2 #2" });
    await userEvent.click(fixar);
    expect(fixar).toHaveAttribute("aria-pressed", "true");
    expect(await numeros()).toEqual(["#2", "#3", "#1"]);
    primeira.unmount();

    await renderEm("/salao");
    expect(await numeros()).toEqual(["#2", "#3", "#1"]);
    await userEvent.click(screen.getByRole("button", { name: "Fixar Comanda 2 #2" }));
    expect(await numeros()).toEqual(["#3", "#1", "#2"]);
  });

  it("keeps working when the browser refuses to store, and ignores what it cannot read", async () => {
    window.localStorage.setItem("f4t-comandas-fixadas", "{quebrado");
    window.localStorage.setItem("f4t-comandas-tabela", JSON.stringify({ key: "nada", direction: "ascending" }));
    const gravar = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("cheio");
    });
    stubRede({ ...base, "GET /comandas": json([comanda(1)]) });
    await renderEm("/salao");
    await cartoes();

    const fixar = screen.getByRole("button", { name: "Fixar Comanda 1 #1" });
    await userEvent.click(fixar);
    expect(fixar).toHaveAttribute("aria-pressed", "true");
    gravar.mockRestore();
  });

  it("says nothing is open, with the shortcut on the computer only", async () => {
    stubRede({ ...base, "GET /comandas": json([]) });
    const computador = await renderEm("/salao");

    expect(
      await screen.findByRole("heading", { name: "Nenhuma comanda aberta. Toque em Nova comanda." }),
    ).toBeVisible();
    expect(screen.getByText(/e digite o número da mesa ou um nome/)).toHaveTextContent("Tecle N");
    expect(indicador("Abertas")).toHaveTextContent("0Nenhuma em alerta");
    expect(screen.getByRole("status")).toHaveTextContent("0 de 0 comandas");
    expect(screen.getAllByRole("button", { name: "Nova comanda" })).toHaveLength(1);
    computador.unmount();

    larguraDaJanela(820);
    stubRede({ ...base, "GET /comandas": json([]) });
    await renderEm("/salao");
    expect(await screen.findByText("Digite o número da mesa ou um nome.")).toBeVisible();
  });

  it("shows the skeleton, then the error with a retry", async () => {
    let falhar = true;
    stubRede({
      ...base,
      "GET /comandas": () => (falhar ? new Response(null, { status: 500 }) : json([comanda(7)])),
    });
    await renderEm("/salao");

    expect(await screen.findByText("Não foi possível carregar as comandas.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
    falhar = false;
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));

    expect(await cartoes()).toBeVisible();
  });
});

describe("comandas on the web: table", () => {
  const abertas = json([
    comanda(7, { identificacao: "Ana", garcomNome: "Marina", abertaEm: minutosAtras(100) }),
    comanda(8, { identificacao: "Bia", contaPedidaEm: minutosAtras(1), consumoCentavos: 20000 }),
  ]);

  it("shows the table from the address, longest open first, with the state in words", async () => {
    stubRede({ ...base, "GET /comandas": abertas });

    await renderEm("/salao?vista=tabela");

    const tabela = await screen.findByRole("table", { name: "Comandas abertas" });
    expect(
      within(tabela)
        .getAllByRole("columnheader")
        .map((c) => c.textContent?.replace(/[↑↓]/, "")),
    ).toEqual(["Nº", "Status", "Comanda", "Garçom", "Abertura", "Tempo", "Itens", "Total", "Ações"]);
    expect(within(tabela).getByRole("columnheader", { name: /Tempo/ })).toHaveAttribute("aria-sort", "descending");
    const linhas = within(tabela).getAllByRole("row").slice(1);
    expect(linhas[0]).toHaveTextContent(/#7Aberta.*Ana #7.*Marina.*\d{2}:\d{2}1h40, em alerta/);
    expect(linhas[1]).toHaveTextContent(/#8Aguardando pagamento.*Bia/);
    expect(screen.getByRole("button", { name: "Tabela" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.queryByRole("combobox", { name: "Ordenar comandas" })).toBeNull();
  });

  it("sorts by the heading pressed and opens a row by keyboard, keeping the view in the address", async () => {
    stubRede({ ...base, "GET /comandas": abertas });
    const { router } = await renderEm("/salao?vista=tabela");
    const tabela = await screen.findByRole("table");
    const primeira = () => within(tabela).getAllByRole("row")[1] as HTMLElement;

    for (const [coluna, esperado] of [
      ["Total", "#7"],
      ["Total", "#8"],
      ["Comanda", "#7"],
      ["Garçom", "#7"],
      ["Abertura", "#7"],
      ["Status", "#7"],
      ["Nº", "#7"],
      ["Nº", "#8"],
    ] as const) {
      await userEvent.click(within(tabela).getByRole("button", { name: new RegExp(coluna) }));
      expect(primeira()).toHaveTextContent(esperado);
    }

    primeira().focus();
    await userEvent.keyboard("{Enter}");
    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/c8"));
    expect(router.state.location.search).toEqual({ vista: "tabela" });
    // The comanda window is modal on the computer: the table behind it is hidden from the accessibility tree.
    expect(within(tabela).getAllByRole("row", { hidden: true })[1]).toHaveAttribute("data-selected", "true");

    await userEvent.click(await screen.findByRole("button", { name: "Fechar" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
    expect(router.state.location.search).toEqual({ vista: "tabela" });
  });

  it("opens a comanda from the menu of its row", async () => {
    stubRede({ ...base, "GET /comandas": abertas });
    const { router } = await renderEm("/salao?vista=tabela");

    await userEvent.click(await screen.findByRole("button", { name: "Ações da comanda #7" }));
    expect(screen.getAllByRole("menuitem").map((i) => i.textContent)).toEqual(["Abrir detalhe"]);
    await userEvent.click(screen.getByRole("menuitem", { name: "Abrir detalhe" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/c7"));
  });

  it("switches between cards and table, keeping the filters in the address", async () => {
    stubRede({ ...base, "GET /comandas": abertas, "GET /comandas/central": central([comanda(7)]) });
    const { router } = await renderEm("/salao?garcom=g1");
    await cartoes();

    await userEvent.click(screen.getByRole("button", { name: "Tabela" }));

    expect(await screen.findByRole("table")).toBeVisible();
    expect(router.state.location.search).toEqual({ garcom: "g1", vista: "tabela" });
  });
});

describe("comandas on the web: the server filters behind Filtros", () => {
  const duas = json([comanda(7, { garcomId: "g2", garcomNome: "Marina" }), comanda(8)]);
  const abrirFiltros = async () => {
    await userEvent.click(await screen.findByRole("button", { name: /^Filtros/ }));
    return screen.getByRole("dialog", { name: "Filtros" });
  };

  it("sends the old address of the central here, with its filters and view", async () => {
    stubRede({ ...base, "GET /comandas": duas, "GET /comandas/central": central([comanda(12)]) });

    const { router } = await renderEm("/gestao/comandas?garcom=g1&tempo=45&numero=12&vista=tabela");
    await screen.findByRole("table");

    expect(router.state.location.pathname).toBe("/salao");
    const url = new URL(urlsDaCentral()[0] ?? "");
    expect(Object.fromEntries(url.searchParams)).toEqual({ garcomId: "g1", tempoMinimoMinutos: "45", numero: "12" });
    expect(screen.getByRole("button", { name: "Filtros 3 ativos" })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Central" })).toBeNull();
  });

  it("asks the central only while a filter is on", async () => {
    const chamadas = stubRede({ ...base, "GET /comandas": duas });
    await renderEm("/salao");
    await cartoes();

    expect(pedidos(chamadas, "/comandas/central")).toHaveLength(0);
  });

  it("filters by waiter at once, keeps the others choosable, and Esc gives the focus back to the button", async () => {
    stubRede({ ...base, "GET /comandas": duas, "GET /comandas/central": central([comanda(8)]) });
    await renderEm("/salao");
    await cartoes();

    const janela = await abrirFiltros();
    const garcom = within(janela).getByRole("combobox", { name: "Garçom" });
    expect(garcom).toHaveFocus();
    await userEvent.selectOptions(garcom, "Rafael");

    await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent("1 de 2 comandas"));
    expect(within(garcom).getByRole("option", { name: "Marina" })).toBeVisible();
    expect(urlsDaCentral().at(-1)).toContain("garcomId=g1");
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByRole("button", { name: "Filtros 1 ativo" })).toHaveFocus();
  });

  it("applies the minutes and the number on Enter or on leaving the field, and Limpar drops them", async () => {
    stubRede({
      ...base,
      "GET /mesas": json([{ id: "m1", identificacao: "1", status: "livre" }]),
      "GET /sessao/permissoes": permissoes("comanda:ver", "mesa:ver"),
      "GET /comandas": duas,
      "GET /comandas/central": central([comanda(12)]),
    });
    const { router } = await renderEm("/salao");
    await cartoes();
    let janela = await abrirFiltros();

    await userEvent.type(within(janela).getByRole("textbox", { name: "Aberta há (min)" }), "45x");
    await userEvent.type(within(janela).getByRole("textbox", { name: "Número" }), "12{Enter}");
    await waitFor(() => expect(router.state.location.search).toEqual({ tempo: "45", numero: "12" }));

    await userEvent.selectOptions(await within(janela).findByRole("combobox", { name: "Mesa" }), "1");
    await waitFor(() => expect(router.state.location.search).toMatchObject({ mesa: "m1" }));
    await userEvent.click(within(janela).getByRole("button", { name: "Limpar" }));
    await waitFor(() => expect(router.state.location.search).toEqual({}));
    expect(screen.queryByRole("dialog")).toBeNull();

    // Leaving the window (a click outside) applies what was typed and closes it.
    janela = await abrirFiltros();
    await userEvent.type(within(janela).getByRole("textbox", { name: "Número" }), "7");
    await userEvent.click(document.body);
    await waitFor(() => expect(router.state.location.search).toEqual({ numero: "7" }));
    expect(screen.queryByRole("dialog")).toBeNull();

    // The button closes what it opened.
    await abrirFiltros();
    await userEvent.click(screen.getByRole("button", { name: /^Filtros/ }));
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("says the filters found nothing and clears them", async () => {
    stubRede({ ...base, "GET /comandas": duas, "GET /comandas/central": central([]) });
    const { router } = await renderEm("/salao?garcom=g9");

    expect(await screen.findByRole("heading", { name: "Nenhuma comanda aberta com estes filtros." })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));

    await waitFor(() => expect(router.state.location.search).toEqual({}));
    expect(await cartoes()).toBeVisible();
  });

  it("says when the server capped the filtered rows", async () => {
    stubRede({ ...base, "GET /comandas": duas, "GET /comandas/central": central([comanda(8)], 240) });

    await renderEm("/salao?tempo=1");
    await cartoes();

    expect(screen.getByRole("status")).toHaveTextContent("240 comandas abertas, mostrando as 1 mais recentes");
  });

  it("shows the error of a filtered search with a retry", async () => {
    let tentativas = 0;
    stubRede({
      ...base,
      "GET /comandas": duas,
      "GET /comandas/central": () => (tentativas++ === 0 ? new Response(null, { status: 500 }) : central([comanda(7)])),
    });
    await renderEm("/salao?numero=7");

    expect(await screen.findByText("Não foi possível carregar as comandas.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await cartoes()).toBeVisible();
  });

  it("tells a caller without comanda:ver that they may not see it, and asks the server for nothing", async () => {
    const chamadas = stubRede({ ...base, "GET /sessao/permissoes": permissoes("caixa:ver") });

    await renderEm("/gestao/comandas?garcom=g1");

    expect(await screen.findByText("Você não tem permissão para ver as comandas.")).toBeVisible();
    expect(pedidos(chamadas, "/comandas/central")).toHaveLength(0);
    expect(pedidos(chamadas, "/comandas")).toHaveLength(0);
  });
});

describe("comandas on the web: with a comanda open and the new comanda window", () => {
  const mesas = json([
    { id: "m1", identificacao: "1", capacidade: 4, status: "ocupada" },
    { id: "m4", identificacao: "4", capacidade: 6, status: "livre" },
    { id: "m5", identificacao: "5", capacidade: null, status: "reservada" },
  ]);

  it("brings Filtros and Nova comanda to the top of the list while a comanda is open, and keeps it open across views", async () => {
    larguraDaJanela(820);
    stubRede({ ...base, "GET /comandas": json([comanda(7)]) });
    const { router } = await renderEm("/salao/comanda/c7");
    await cartoes();

    const nova = screen.getByRole("button", { name: "Nova comanda" });
    expect(nova.closest(".cw-acoes")).not.toBeNull();
    expect(screen.getByRole("button", { name: "Filtros" }).closest(".cw-acoes")).not.toBeNull();

    await userEvent.click(screen.getByRole("button", { name: "Tabela" }));

    expect(await screen.findByRole("table", { name: "Comandas abertas" })).toBeVisible();
    expect(router.state.location.pathname).toBe("/salao/comanda/c7");
    expect(router.state.location.search).toEqual({ vista: "tabela" });
  });

  it("keeps Filtros and Nova comanda in the page header behind the computer window", async () => {
    stubRede({ ...base, "GET /comandas": json([comanda(7)]) });
    await renderEm("/salao/comanda/c7");

    // Behind a modal window: out of the accessibility tree, still on the page.
    const nova = await screen.findByRole("button", { name: "Nova comanda", hidden: true });
    expect(nova.closest(".f4-page-header")).not.toBeNull();
    expect(document.querySelector(".cw-acoes")).toBeNull();
  });

  it("says what Enter will do and offers the free tables with their seats", async () => {
    stubRede({ ...base, "GET /comandas": json([]), "GET /mesas": mesas });
    await renderEm("/salao");
    await userEvent.click(await screen.findByRole("button", { name: "Nova comanda" }));
    const janela = await screen.findByRole("dialog", { name: "Nova comanda" });
    const campo = within(janela).getByRole("textbox", { name: "Mesa ou nome" });
    const dica = () => document.getElementById(campo.getAttribute("aria-describedby") ?? "")?.textContent;
    const abrir = within(janela).getByRole("button", { name: "OK" });

    expect(abrir).toBeDisabled();
    expect(dica()).toMatch(/^Toque numa mesa livre/);
    for (const [texto, frase] of [
      ["4", "Enter cria Mesa 4 e abre para lançar os itens."],
      ["1", "Mesa 1 já está ocupada. Enter pergunta antes de abrir."],
      ["5", "Mesa 5 está reservada. Enter pergunta antes de abrir."],
      ["9", "Não há mesa com o número 9."],
      ["Dona Maria", "Enter cria Dona Maria e abre para lançar os itens."],
    ] as const) {
      await userEvent.clear(campo);
      await userEvent.type(campo, texto);
      expect(dica()).toBe(frase);
    }

    const livres = within(janela).getByRole("group", { name: "Mesas livres" });
    await userEvent.click(within(livres).getByRole("button", { name: "Mesa 4, 6 lugares" }));
    expect(campo).toHaveValue("");
    expect(dica()).toBe("Mesa 4 escolhida. A seta abre para lançar os itens.");
    expect(abrir).toBeEnabled();
  });

  it("talks of numbers and names when the unit has no tables", async () => {
    stubRede({ ...base, "GET /comandas": json([]) });
    await renderEm("/salao");
    await userEvent.click(await screen.findByRole("button", { name: "Nova comanda" }));
    const janela = await screen.findByRole("dialog", { name: "Nova comanda" });

    expect(within(janela).getByText(/^Digite um nome ou número/)).toBeVisible();
    expect(within(janela).queryByRole("group", { name: "Mesas livres" })).toBeNull();
    await userEvent.type(within(janela).getByRole("textbox", { name: "Número ou nome" }), "7");
    expect(within(janela).getByText("Enter cria Comanda 7 e abre para lançar os itens.")).toBeVisible();
  });
});

describe("comandas on the web: items", () => {
  const comItens = () =>
    json([
      comanda(1, {
        quantidadeDeItens: 5,
        ultimoItem: { nome: "Chopp 300ml", quantidade: 2, lancadoEm: new Date(2026, 11, 8, 21, 14).toISOString() },
      }),
      comanda(2, { quantidadeDeItens: 0, ultimoItem: null }),
      comanda(3),
    ]);

  it("says on the card how many items there are and the last one; nothing when the server did not say", async () => {
    stubRede({ ...base, "GET /comandas": comItens() });

    await renderEm("/salao");
    const lista = await cartoes();
    const cartao = (nome: string) => within(lista).getByRole("link", { name: new RegExp(nome) });

    await waitFor(() => expect(cartao("Comanda 1")).toHaveTextContent("5 itens"));
    expect(cartao("Comanda 1")).toHaveTextContent("Último: 2× Chopp 300ml · 21:14");
    expect(cartao("Comanda 2")).toHaveTextContent("0 itens");
    expect(cartao("Comanda 2")).toHaveTextContent("Sem itens ainda");
    expect(cartao("Comanda 3")).not.toHaveTextContent(/itens|Último/);
  });

  it("has an Itens column in the table that sorts", async () => {
    stubRede({ ...base, "GET /comandas": comItens() });

    await renderEm("/salao?vista=tabela");
    const tabela = await screen.findByRole("table", { name: "Comandas abertas" });
    await within(tabela).findByRole("cell", { name: "5" });
    await userEvent.click(within(tabela).getByRole("button", { name: /^Itens/ }));
    await userEvent.click(within(tabela).getByRole("button", { name: /^Itens/ }));

    expect(within(tabela).getAllByRole("row")[1]).toHaveTextContent("Comanda 1");
  });
});
