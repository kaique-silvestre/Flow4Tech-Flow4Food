import { resolve } from "node:path";
import { CORTE_COMPUTADOR_PLENO } from "@flow4tech/design-system";
import { folha } from "@flow4tech/design-system/test-utils";
import { act, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { enfileirarRodada, lerFila } from "./features/fila/fila";
import { api } from "./features/sessao/sessao";
import { abaAtiva, abas, abasVisiveis, salaoTabs, type TabItem } from "./shell/abas";
import { dataDoTopo } from "./shell/Topo";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "./test-utils";

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

// The phone is the design size: every older test below runs on it; the bands have their own describes.
beforeEach(() => {
  larguraDaJanela(390);
  window.localStorage.removeItem("f4t-menu");
});

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

const pronta = {
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /caixa/turnos/atual/resumo": new Response(null, { status: 404 }),
};

const duasUnidades = json([
  { id: "0197e2e0-0000-7000-8000-0000000000a1", nome: "Unidade Centro" },
  { id: "0197e2e0-0000-7000-8000-0000000000a2", nome: "Unidade Praia" },
]);

const titulo = (nome: string) => screen.findByRole("heading", { level: 1, name: nome });

describe("salão shell (signed in)", () => {
  it("sends the root to /salao and renders the title of the screen and the tabs, Mais last", async () => {
    stubRede(pronta);

    const { router } = await renderEm("/");

    expect(await titulo("Comandas")).toBeVisible();
    expect(router.state.location.pathname).toBe("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });
    await vi.waitFor(() =>
      expect(
        within(nav)
          .getAllByRole("link")
          .map((l) => l.textContent),
      ).toEqual(["Comandas", "Caixa", "Mais"]),
    );
    expect(screen.getByRole("link", { name: "Comandas" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "Caixa" })).not.toHaveAttribute("aria-current");
    expect(screen.getByRole("link", { name: "Mais" })).not.toHaveAttribute("aria-current");
  });

  it("names the company, the unit and the person of the session under the title", async () => {
    stubRede(pronta);

    await renderEm("/salao");

    const contexto = await screen.findByText(/Bar do Zé/);
    await vi.waitFor(() =>
      expect(contexto).toHaveTextContent("Bar do Zé · Unidade Centro · Sem caixa aberto · Marina"),
    );
    expect(within(contexto).getByText("Marina")).toBeVisible();
    expect(screen.queryByRole("button", { name: /trocar unidade/ })).toBeNull();
  });

  it("leaves the context line out when the server does not answer it", async () => {
    stubRede({ ...pronta, "GET /sessao/contexto": new Response(null, { status: 500 }) });

    await renderEm("/salao");
    await titulo("Comandas");

    expect(screen.queryByText(/Bar do Zé/)).toBeNull();
  });

  it("writes one title per screen, with the one the screen declares in place of the route's", async () => {
    stubRede(pronta);

    await renderEm("/salao/caixa");

    // The sentence only the screen writes: from then on the title is the one it declares, with its subtitle.
    expect(await screen.findByText(/^Recebimentos do turno, sangria e fechamento\./)).toBeVisible();
    expect(await titulo("Caixa")).toBeVisible();
    expect(screen.getAllByRole("heading", { level: 1 })).toHaveLength(1);
  });

  it("switches the theme from the header, remembers it and offers the way back", async () => {
    window.localStorage.removeItem("f4t-tema");
    document.documentElement.dataset["theme"] = "light";
    stubRede(pronta);
    await renderEm("/salao");

    await userEvent.click(await screen.findByRole("button", { name: "Mudar para o tema escuro" }));

    expect(document.documentElement.dataset["theme"]).toBe("dark");
    expect(window.localStorage.getItem("f4t-tema")).toBe("escuro");
    await userEvent.click(screen.getByRole("button", { name: "Mudar para o tema claro" }));
    expect(document.documentElement.dataset["theme"]).toBe("light");
    delete document.documentElement.dataset["theme"];
    window.localStorage.removeItem("f4t-tema");
  });

  it("draws an icon above each tab label and keeps the label", async () => {
    stubRede(pronta);
    await renderEm("/salao");

    const comandas = await screen.findByRole("link", { name: "Comandas" });

    expect(comandas.querySelector("svg")).toHaveAttribute("aria-hidden", "true");
    expect(within(comandas).getByText("Comandas")).toBeVisible();
  });

  it("switches sections through the tab bar", async () => {
    stubRede(pronta);
    const { router } = await renderEm("/salao");

    await userEvent.click(await screen.findByRole("link", { name: "Caixa" }));

    expect(router.state.location.pathname).toBe("/salao/caixa");
    expect(await screen.findByText("Caixa fechado. Abra o caixa para receber.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Caixa" })).toHaveAttribute("aria-current", "page");
  });

  it("reaches the screens without a tab, and signing out, through Mais", async () => {
    stubRede({ ...pronta, "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "produto:gerenciar"] }) });
    const { router } = await renderEm("/salao");

    await userEvent.click(await screen.findByRole("link", { name: "Mais" }));

    expect(await titulo("Mais")).toBeVisible();
    expect(router.state.location.pathname).toBe("/salao/mais");
    expect(await screen.findByRole("link", { name: "Cardápio" })).toHaveAttribute("href", "/salao/cardapio");
    expect(screen.queryByRole("link", { name: "Usuários" })).toBeNull();
    expect(screen.getByRole("button", { name: "Sair" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Mais" })).toHaveAttribute("aria-current", "page");
  });

  it("gives an open comanda the whole screen, with the way back while it loads or fails", async () => {
    stubRede(pronta);

    await renderEm("/salao/comanda/c1");

    expect(await screen.findByRole("link", { name: "Voltar às comandas" })).toHaveAttribute("href", "/salao");
    expect(screen.queryByRole("navigation", { name: "Seções do salão" })).toBeNull();
    expect(screen.getAllByRole("heading", { level: 1 })).toEqual([
      screen.getByRole("heading", { level: 1, name: "Comanda" }),
    ]);
    expect(screen.queryByRole("button", { name: /tema/ })).toBeNull();
  });

  it.each([
    ["loading", () => new Promise<Response>(() => undefined), "status", "Carregando a comanda"],
    ["a failed read", () => new Response(null, { status: 500 }), "alert", ""],
  ] as const)("titles an open comanda with one h1 while it shows %s", async (_estado, resposta, papel, nome) => {
    stubRede({ ...pronta, "GET /comandas/c1/conta": resposta, "GET /comandas/c1/itens": resposta });

    await renderEm("/salao/comanda/c1");

    expect(await screen.findByRole(papel, nome ? { name: nome } : {})).toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 1 }).map((h) => h.textContent)).toEqual(["Comanda"]);
  });

  it("orders the phone header as it is read: title, unit line, theme, then the subtitle and buttons of the screen", async () => {
    stubRede({
      ...pronta,
      "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "reserva:ver", "reserva:gerenciar"] }),
      "GET /unidades": duasUnidades,
      "GET /reservas": json([]),
      "GET /mesas": json([]),
    });
    await renderEm("/gestao/reservas");

    const nova = await screen.findByRole("button", { name: "Nova reserva" });
    const partes = [
      screen.getByRole("heading", { level: 1, name: "Reservas" }),
      await screen.findByRole("button", { name: /trocar unidade/ }),
      screen.getByRole("button", { name: /tema/ }),
      nova,
    ];

    expect(nova.closest(".app-topo")).not.toBeNull();
    for (const [antes, depois] of partes.slice(1).map((parte, i) => [partes[i] as HTMLElement, parte] as const)) {
      expect(antes.compareDocumentPosition(depois)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
    }
  });

  it("keeps the tab links reachable with the keyboard", async () => {
    stubRede(pronta);
    await renderEm("/salao");
    await titulo("Comandas");

    await userEvent.tab();
    expect(screen.getByRole("button", { name: "Mudar para o tema escuro" })).toHaveFocus();
    await userEvent.tab();
    expect(await screen.findByRole("searchbox", { name: "Buscar comanda" })).toHaveFocus();
    for (const filtro of within(screen.getByRole("group", { name: "Filtrar comandas" })).getAllByRole("button")) {
      await userEvent.tab();
      expect(filtro).toHaveFocus();
    }
    await userEvent.tab();
    expect(await screen.findByRole("button", { name: "Nova comanda" })).toHaveFocus();
    await userEvent.tab();
    expect(await screen.findByRole("link", { name: "Comandas" })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole("link", { name: "Caixa" })).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByRole("link", { name: "Mais" })).toHaveFocus();
  });
});

describe("changing the unit from the frame", () => {
  const trocavel = {
    ...pronta,
    "GET /unidades": duasUnidades,
    "POST /sessao/unidade-ativa": json({ unidadeAtivaId: "0197e2e0-0000-7000-8000-0000000000a2" }),
  };
  const abrir = async () => {
    await userEvent.click(await screen.findByRole("button", { name: /trocar unidade/ }));
    return screen.findByRole("dialog", { name: "Trocar de unidade" });
  };

  it("asks the server, goes to the list and reads everything again for the new unit", async () => {
    const chamadas = stubRede(trocavel);
    const { router, queryClient } = await renderEm("/salao/caixa");
    const folha = await abrir();
    expect(within(folha).getByRole("radio", { name: "Unidade Centro" })).toBeChecked();
    expect(within(folha).getByRole("button", { name: "Trocar" })).toBeDisabled();
    await userEvent.click(within(folha).getByRole("radio", { name: "Unidade Praia" }));
    queryClient.setQueryData(["da-unidade-anterior"], "centro");

    await userEvent.click(within(folha).getByRole("button", { name: "Trocar" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(router.state.location.pathname).toBe("/salao");
    expect(queryClient.getQueryData(["da-unidade-anterior"])).toBeUndefined();
    const troca = chamadas.findIndex((c) => c.path === "/sessao/unidade-ativa");
    expect(chamadas[troca]?.body).toEqual({ unidadeDestinoId: "0197e2e0-0000-7000-8000-0000000000a2" });
    await vi.waitFor(() => expect(chamadas.slice(troca).some((c) => c.path === "/comandas")).toBe(true));
  });

  it("refuses while an action waits to be sent, and sends nothing", async () => {
    const chamadas = stubRede(trocavel);
    await renderEm("/salao");
    await titulo("Comandas");
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    enfileirarRodada({
      rodadaId: "r-1",
      comandaId: "c1",
      itens: [{ produtoId: "p1", quantidade: 1, observacao: null }],
      titulo: "Rodada · #7",
      detalhe: "1 item",
    });
    const folha = await abrir();
    await userEvent.click(within(folha).getByRole("radio", { name: "Unidade Praia" }));

    await userEvent.click(within(folha).getByRole("button", { name: "Trocar" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent("Há ações pendentes de envio.");
    expect(chamadas.some((c) => c.path === "/sessao/unidade-ativa")).toBe(false);
    expect(lerFila()).toHaveLength(1);
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  });

  it("keeps the window open with the server's refusal", async () => {
    stubRede({ ...trocavel, "POST /sessao/unidade-ativa": new Response(null, { status: 403 }) });
    await renderEm("/salao");
    const folha = await abrir();
    await userEvent.click(within(folha).getByRole("radio", { name: "Unidade Praia" }));

    await userEvent.click(within(folha).getByRole("button", { name: "Trocar" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent("Não foi possível entrar nesta unidade.");
  });
});

describe("abasVisiveis (the permission filter of the navigation)", () => {
  const todas = [
    ...salaoTabs,
    { to: "/salao/cardapio", label: "Cardápio", icone: "book", permissao: "produto:gerenciar" },
  ] as const;

  it("keeps only the tabs the caller may use, in order", () => {
    const pode = (p: string) => p === "comanda:ver" || p === "produto:gerenciar";

    expect(abasVisiveis(todas, pode, true).map((t) => t.label)).toEqual(["Comandas", "Cardápio"]);
  });

  it("drops the tables tab when the unit has no tables, even with the permission", () => {
    const tudo = () => true;

    expect(abasVisiveis(todas, tudo, false).map((t) => t.label)).toEqual(["Comandas", "Caixa", "Cardápio"]);
    expect(abasVisiveis(todas, tudo, true).map((t) => t.label)).toEqual(["Comandas", "Mesas", "Caixa", "Cardápio"]);
  });

  it("hides a desk tab on the phone only", () => {
    const central: TabItem[] = [
      { to: "/gestao/comandas", label: "Central", icone: "panel", permissao: "comanda:ver", semCelular: true },
    ];
    const tudo = () => true;

    expect(abasVisiveis(central, tudo, true, "celular")).toEqual([]);
    expect(abasVisiveis(central, tudo, true, "tablet").map((t) => t.label)).toEqual(["Central"]);
    expect(abasVisiveis(central, tudo, true, "computador").map((t) => t.label)).toEqual(["Central"]);
    expect(abasVisiveis(central, () => false, true, "computador")).toEqual([]);
  });

  it("shows nothing while nothing is known", () => {
    expect(abasVisiveis(todas, () => false, true)).toEqual([]);
  });

  it("drops the tab of an area the platform has switched off, and keeps the ones with no switchable area", () => {
    const tabs: TabItem[] = [
      {
        to: "/gestao/estoque",
        label: "Estoque",
        icone: "menu-estoque",
        permissao: "estoque:ver",
        funcionalidade: "estoque",
      },
      {
        to: "/gestao/compras",
        label: "Compras",
        icone: "menu-compras",
        permissao: "fornecedor:ver",
        funcionalidade: "compras",
      },
      { to: "/salao/pessoas", label: "Usuários", icone: "menu-usuarios", permissao: "perfil:ver" },
    ];
    const tudo = () => true;

    expect(abasVisiveis(tabs, tudo, true, "computador", (f) => f !== "estoque").map((t) => t.label)).toEqual([
      "Compras",
      "Usuários",
    ]);
    expect(abasVisiveis(tabs, tudo, true, "computador").map((t) => t.label)).toEqual([
      "Estoque",
      "Compras",
      "Usuários",
    ]);
  });
});

describe("abaAtiva (which menu entry the address belongs to)", () => {
  it("keeps Comandas current on an open comanda, and only there", () => {
    expect(abaAtiva("/salao", "/salao")).toBe(true);
    expect(abaAtiva("/salao", "/salao/comanda/c1")).toBe(true);
    expect(abaAtiva("/salao", "/salao/caixa")).toBe(false);
  });

  it("keeps a screen current on what opens inside it", () => {
    expect(abaAtiva("/salao/cardapio", "/salao/cardapio/importar")).toBe(true);
    expect(abaAtiva("/salao/caixa", "/salao/cardapio")).toBe(false);
  });
});

describe("dataDoTopo", () => {
  it("writes the day as the top bar shows it", () => {
    expect(dataDoTopo(new Date(2026, 10, 30, 12).getTime())).toBe("Segunda, 30 nov");
    expect(dataDoTopo(new Date(2026, 10, 28, 12).getTime())).toBe("Sábado, 28 nov");
  });
});

describe("the navigation follows the band of the window", () => {
  const aberto = {
    ...pronta,
    "GET /caixa/turnos/atual/resumo": jsonDoContrato("get", "/caixa/turnos/atual/resumo", 200, {
      turno: {
        id: "0197e2e0-0000-7000-8000-0000000000b1",
        unidadeId: "0197e2e0-0000-7000-8000-0000000000a1",
        operadorId: "0197e2e0-0000-7000-8000-0000000000c1",
        abertoEm: "2026-11-15T22:42:00Z",
        fundoCentavos: 10000,
        fechadoEm: null,
        contadoCentavos: null,
        esperadoCentavos: null,
        diferencaCentavos: null,
        diferencaTexto: null,
        recebidoDinheiroCentavos: 0,
        esperadoOculto: false,
        situacao: "aberto",
      },
      cego: false,
      suprimentosCentavos: 0,
      sangriasCentavos: 0,
      esperadoCentavos: null,
      porMetodo: [],
    }),
  };

  it("phone: bottom tab bar, no side menu", async () => {
    larguraDaJanela(390);
    stubRede(pronta);
    await renderEm("/salao");

    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });

    expect(nav).toHaveAttribute("data-menu", "inferior");
    expect(screen.queryByRole("complementary")).toBeNull();
    expect(screen.queryByRole("button", { name: /menu/ })).toBeNull();
  });

  it("tablet: a 72 px rail whose links keep their names", async () => {
    larguraDaJanela(820);
    stubRede(pronta);
    await renderEm("/salao");

    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });

    expect(nav).toHaveAttribute("data-menu", "trilho");
    expect(await within(nav).findByRole("link", { name: "Caixa" })).not.toHaveAttribute("title");
    expect(within(nav).getByRole("link", { name: "Caixa" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Expandir menu" })).toHaveAttribute("aria-expanded", "false");
  });

  it("rail: the name of the screen shows beside its icon under the mouse or the keyboard, and only then", async () => {
    larguraDaJanela(820);
    stubRede(pronta);
    await renderEm("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });
    const caixa = await within(nav).findByRole("link", { name: "Caixa" });
    const dica = () => document.querySelector(".app-dica");
    expect(dica()).toBeNull();

    await userEvent.hover(caixa);
    expect(dica()).toHaveTextContent("Caixa");
    await userEvent.keyboard("{Escape}");
    expect(dica()).toBeNull();

    await userEvent.hover(within(nav).getByRole("link", { name: "Comandas" }));
    expect(dica()).toHaveTextContent("Comandas");
    await userEvent.unhover(within(nav).getByRole("link", { name: "Comandas" }));
    expect(dica()).toBeNull();
  });

  it("full menu: the name is already written, nothing shows on hover", async () => {
    larguraDaJanela(1440);
    stubRede(pronta);
    await renderEm("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });

    await userEvent.hover(await within(nav).findByRole("link", { name: "Caixa" }));

    expect(document.querySelector(".app-dica")).toBeNull();
  });

  it("no two screens of the menu share an icon", () => {
    const icones = abas.map((aba) => aba.icone);

    expect(new Set(icones).size).toBe(icones.length);
  });

  it("tablet rail: each icon-only link keeps its name", async () => {
    larguraDaJanela(820);
    stubRede(pronta);
    await renderEm("/salao");

    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });

    for (const nome of ["Comandas", "Caixa"]) {
      expect(await within(nav).findByRole("link", { name: nome })).toHaveTextContent(nome);
    }
  });

  it("computer: the full menu, collapsible to the rail, and the choice is remembered", async () => {
    larguraDaJanela(1440);
    stubRede(pronta);
    await renderEm("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });
    expect(nav).toHaveAttribute("data-menu", "completo");

    await userEvent.click(screen.getByRole("button", { name: "Recolher menu" }));

    expect(nav).toHaveAttribute("data-menu", "trilho");
    expect(window.localStorage.getItem("f4t-menu")).toBe("trilho");
    await userEvent.click(screen.getByRole("button", { name: "Expandir menu" }));
    expect(nav).toHaveAttribute("data-menu", "completo");
    expect(window.localStorage.getItem("f4t-menu")).toBe("completo");
  });

  it("a saved choice beats the band: the tablet can have the full menu", async () => {
    window.localStorage.setItem("f4t-menu", "completo");
    larguraDaJanela(820);
    stubRede(pronta);
    await renderEm("/salao");

    expect(await screen.findByRole("navigation", { name: "Seções do salão" })).toHaveAttribute("data-menu", "completo");
  });

  it("tablet: an open comanda is marked on the frame, which gives its panel the height of the window", async () => {
    larguraDaJanela(820);
    stubRede(pronta);
    const { router } = await renderEm("/salao");
    await titulo("Comandas");
    expect(document.querySelector(".app-shell")).not.toHaveAttribute("data-tela");

    await act(() => router.navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: "c1" } }));

    expect(document.querySelector(".app-shell")).toHaveAttribute("data-tela", "painel");
    // The title leaves the layout, never the page.
    expect(await titulo("Comandas")).toBeInTheDocument();
  });

  it("moves to the other navigation when the window is resized", async () => {
    larguraDaJanela(390);
    stubRede(pronta);
    await renderEm("/salao");
    await screen.findByRole("navigation", { name: "Seções do salão" });

    act(() => {
      larguraDaJanela(1440);
      window.dispatchEvent(new Event("resize"));
    });

    expect(await screen.findByRole("button", { name: "Recolher menu" })).toBeVisible();
    expect(screen.getByRole("navigation", { name: "Seções do salão" })).toHaveAttribute("data-menu", "completo");
  });

  it("computer: groups the menu, with the organization above it and the person and the way out below", async () => {
    larguraDaJanela(1440);
    stubRede({
      ...pronta,
      "POST /logout": new Response(null, { status: 204 }),
      "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "caixa:ver", "perfil:ver"] }),
    });
    const { router } = await renderEm("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });
    const menu = screen.getByRole("complementary");

    expect(await within(menu).findByText("Bar do Zé")).toBeVisible();
    expect(within(menu).getByText("Unidade Centro")).toBeVisible();
    const grupo = (nome: string) =>
      within(within(nav).getByRole("list", { name: nome }))
        .getAllByRole("link")
        .map((l) => l.querySelector(".app-tab-rotulo")?.textContent);
    await vi.waitFor(() => expect(grupo("Operação")).toEqual(["Comandas"]));
    expect(grupo("Gestão")).toEqual(["Caixa"]);
    expect(grupo("Administração")).toEqual(["Usuários", "Perfis e permissões"]);
    expect(within(nav).queryByRole("link", { name: "Mais" })).toBeNull();

    // In the bar that never scrolls away, not at the foot of the menu.
    expect(within(menu).queryByRole("button", { name: "Marina: sua conta" })).toBeNull();
    await userEvent.click(within(screen.getByRole("banner")).getByRole("button", { name: "Marina: sua conta" }));
    await userEvent.click(screen.getByRole("menuitem", { name: "Sair" }));

    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao/entrar"));
  });

  it("computer: an area the platform switched off leaves the menu, and an announcement shows once until the person marks it read", async () => {
    larguraDaJanela(1440);
    let lido = false;
    const chamadas = stubRede({
      ...pronta,
      "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "caixa:ver", "perfil:ver"] }),
      "GET /funcionalidades": json({ ligadas: ["comandas"] }),
      "GET /comunicados": () =>
        json(
          lido
            ? []
            : [
                {
                  id: "c1",
                  titulo: "Manutenção de sábado",
                  corpo: "Fora do ar das 2h às 3h.",
                  tipo: "manutencao",
                  publicadoEm: "2026-12-20T10:00:00Z",
                  expiraEm: "2026-12-30T10:00:00Z",
                },
              ],
        ),
      "POST /comunicados/c1/lido": () => {
        lido = true;
        return new Response(null, { status: 204 });
      },
    });
    await renderEm("/salao");
    const nav = await screen.findByRole("navigation", { name: "Seções do salão" });
    await vi.waitFor(() => expect(within(nav).queryByRole("link", { name: /Caixa/ })).toBeNull());
    expect(within(nav).getByRole("link", { name: /Comandas/ })).toBeVisible();
    expect(await screen.findByText("Manutenção de sábado")).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Entendi" }));

    await vi.waitFor(() => expect(screen.queryByText("Manutenção de sábado")).toBeNull());
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/comunicados/c1/lido")).toBe(true);
  });

  describe("subscription (F4-0286)", () => {
    const estado = (extra: Record<string, unknown>) =>
      json({
        estado: "ativa",
        acesso: "total",
        modo: null,
        motivo: null,
        testeFim: null,
        diasRestantesDoTeste: null,
        periodoPagoAte: null,
        emTolerancia: false,
        fimDaTolerancia: null,
        leituraAte: null,
        texto: null,
        contato: { email: "suporte@flow4tech.com.br", telefone: "" },
        ...extra,
      });

    it("warns that the trial is ending", async () => {
      larguraDaJanela(1440);
      stubRede({ ...pronta, "GET /assinatura/estado": estado({ estado: "em_teste", diasRestantesDoTeste: 3 }) });
      await renderEm("/salao");
      expect(await screen.findByText("Seu teste termina em 3 dias")).toBeVisible();
    });

    it("warns about the late payment inside the tolerance and keeps the screen", async () => {
      larguraDaJanela(1440);
      stubRede({
        ...pronta,
        "GET /assinatura/estado": estado({ emTolerancia: true, fimDaTolerancia: "2026-12-30T12:00:00Z" }),
      });
      await renderEm("/salao");
      expect(await screen.findByText("Pagamento em atraso")).toBeVisible();
      expect(screen.getByRole("main")).toBeVisible();
    });

    it("says read-only when the organization is suspended for reading, and keeps the screen", async () => {
      larguraDaJanela(1440);
      stubRede({
        ...pronta,
        "GET /assinatura/estado": estado({ estado: "suspensa", acesso: "leitura", modo: "leitura" }),
      });
      await renderEm("/salao");
      expect(await screen.findByText("Somente leitura")).toBeVisible();
      expect(screen.getByText(/não alterar nada/)).toBeVisible();
    });

    it("replaces the content with the informative screen when there is no access, and shows the reason only when suspended", async () => {
      larguraDaJanela(1440);
      stubRede({
        ...pronta,
        "GET /assinatura/estado": estado({
          estado: "suspensa",
          acesso: "nenhum",
          modo: "nenhum",
          motivo: "Cobrança em aberto",
        }),
      });
      await renderEm("/salao");
      expect(await screen.findByText("Acesso suspenso")).toBeVisible();
      expect(screen.getByText(/Motivo: Cobrança em aberto/)).toBeVisible();
      expect(screen.getByText(/suporte@flow4tech.com.br/)).toBeVisible();
    });

    it("shows a neutral screen for a blocked organization, with no reason", async () => {
      larguraDaJanela(1440);
      stubRede({
        ...pronta,
        "GET /assinatura/estado": estado({
          estado: "bloqueada",
          acesso: "nenhum",
          motivo: null,
          texto: "Fale com a Flow4Tech.",
        }),
      });
      await renderEm("/salao");
      expect(await screen.findByText("Acesso indisponível no momento")).toBeVisible();
      expect(screen.queryByText(/Motivo:/)).toBeNull();
    });
  });

  it("computer: counts the open comandas beside Comandas and says how many are stalled", async () => {
    larguraDaJanela(1440);
    const comanda = (id: string, ultimaAtividadeEm: string) => ({
      id,
      numero: 1,
      numeroTexto: "#1",
      identificacao: id,
      abertaEm: ultimaAtividadeEm,
      versao: 1,
      estado: "aberta",
      garcomId: "conta-1",
      ultimaAtividadeEm,
    });
    stubRede({
      ...pronta,
      "GET /comandas": json([
        comanda("a", new Date().toISOString()),
        comanda("b", new Date(Date.now() - 90 * 60_000).toISOString()),
      ]),
    });
    await renderEm("/salao");

    const link = await screen.findByRole("link", { name: "Comandas" });

    await vi.waitFor(() => expect(link).toHaveAccessibleDescription("2 comandas abertas, 1 parada"));
    expect(within(link).getByText("2")).toHaveAttribute("aria-hidden", "true");
  });

  it("computer: says where the screen sits, with a link to the screen it belongs to", async () => {
    larguraDaJanela(1440);
    stubRede({
      ...pronta,
      "GET /sessao/permissoes": json({ permissoes: ["produto:gerenciar", "cardapio:importar"] }),
    });
    await renderEm("/salao/cardapio/importar");

    const migalhas = await screen.findByRole("navigation", { name: "Você está em" });

    expect(within(migalhas).getByText("Operação")).toBeVisible();
    expect(within(migalhas).getByRole("link", { name: "Cardápio" })).toHaveAttribute("href", "/salao/cardapio");
    expect(within(migalhas).getByText("Importar cardápio")).toHaveAttribute("aria-current", "page");
  });

  it("hides the tabs the session may not use on every band", async () => {
    for (const largura of [390, 820, 1440]) {
      larguraDaJanela(largura);
      stubRede({ ...pronta, "GET /sessao/permissoes": json({ permissoes: ["comanda:ver"] }) });
      const { unmount } = await renderEm("/salao");
      const nav = await screen.findByRole("navigation", { name: "Seções do salão" });

      expect(await within(nav).findByRole("link", { name: "Comandas" })).toBeVisible();
      expect(within(nav).queryByRole("link", { name: "Caixa" })).toBeNull();
      unmount();
    }
  });

  it("every band names company, unit, cash register and person, and keeps the theme switch", async () => {
    for (const largura of [390, 820, 1440]) {
      larguraDaJanela(largura);
      stubRede(aberto);
      const { unmount, container } = await renderEm("/salao");

      await vi.waitFor(() => {
        expect(container).toHaveTextContent("Bar do Zé");
        expect(container).toHaveTextContent("Unidade Centro");
        expect(container).toHaveTextContent(/Caixa aberto desde \d{2}:\d{2}/);
        expect(container).toHaveTextContent("Marina");
      });
      expect(screen.getByRole("button", { name: "Mudar para o tema escuro" })).toBeVisible();
      unmount();
    }
  });

  it("leaves the cash register out when the caller has no say on it", async () => {
    stubRede({ ...pronta, "GET /sessao/permissoes": json({ permissoes: ["comanda:ver"] }) });
    await renderEm("/salao");

    const contexto = await screen.findByText(/Bar do Zé/);

    expect(contexto).toHaveTextContent("Bar do Zé · Unidade Centro · Marina");
  });
});

/** Whatever a mounted screen re-requests after the clear holds no data of the account that left. */
const semDados = (qc: { getQueryCache: () => { getAll: () => { state: { data: unknown } }[] } }) =>
  qc
    .getQueryCache()
    .getAll()
    .every((q) => q.state.data === undefined);

describe("nothing of one account stays for the next on the same phone", () => {
  const fila = () =>
    enfileirarRodada({
      rodadaId: "r-1",
      comandaId: "c1",
      itens: [{ produtoId: "p1", quantidade: 1, observacao: null }],
      titulo: "Rodada · #7",
      detalhe: "1 item",
    });

  it("the Sair button empties the queue, its storage and the query cache", async () => {
    stubRede({ ...pronta, "POST /logout": new Response(null, { status: 204 }) });
    const { queryClient } = await renderEm("/salao/mais");
    await titulo("Mais");
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    fila();
    expect(lerFila()).toHaveLength(1);
    expect(queryClient.getQueryCache().getAll().length).toBeGreaterThan(0);

    await userEvent.click(screen.getByRole("button", { name: "Sair" }));

    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(window.localStorage.getItem("f4.fila.v1")).toBeNull();
    expect(semDados(queryClient)).toBe(true);
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  });

  it("an expired session (401, refresh refused) empties the queue and the cache and lands on sign-in", async () => {
    let refrescos = 0;
    stubRede({
      ...pronta,
      "POST /refresh": () => {
        refrescos += 1;
        return refrescos === 1 ? json(sessaoJson()) : new Response(null, { status: 401 });
      },
      "GET /cardapio/produtos": new Response(null, { status: 401 }),
    });
    const { queryClient, router } = await renderEm("/salao");
    await titulo("Comandas");
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    fila();

    await api.GET("/cardapio/produtos");

    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(semDados(queryClient)).toBe(true);
    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao/entrar"));
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  });

  it("tells on the sign-in screen how many queued actions were discarded, and only once", async () => {
    stubRede({ ...pronta, "POST /logout": new Response(null, { status: 204 }), "POST /login": json(sessaoJson()) });
    const { router } = await renderEm("/salao/mais");
    await titulo("Mais");
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    fila();
    enfileirarRodada({
      rodadaId: "r-2",
      comandaId: "c1",
      itens: [{ produtoId: "p1", quantidade: 1, observacao: null }],
      titulo: "Rodada · #8",
      detalhe: "1 item",
    });

    await userEvent.click(screen.getByRole("button", { name: "Sair" }));

    expect(await screen.findByText("2 ações não enviadas foram descartadas.")).toBeVisible();
    await userEvent.type(screen.getByLabelText("Usuário ou e-mail"), "dono@bar.test");
    await userEvent.type(screen.getByLabelText("Senha"), "x");
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
    await userEvent.click(screen.getByRole("button", { name: "Entrar" }));
    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
    await userEvent.click(await screen.findByRole("link", { name: "Mais" }));
    await userEvent.click(await screen.findByRole("button", { name: "Sair" }));
    await screen.findByRole("heading", { level: 1, name: "Entrar" });
    expect(screen.queryByText(/descartadas/)).toBeNull();
  });
});

describe("the stylesheet and the band constants agree", () => {
  const css = folha(resolve(__dirname, "app.css"));

  it("widens the full menu at the constant of the design system", () => {
    expect(css).toContain(`@media (min-width: ${CORTE_COMPUTADOR_PLENO}px)`);
  });
});
