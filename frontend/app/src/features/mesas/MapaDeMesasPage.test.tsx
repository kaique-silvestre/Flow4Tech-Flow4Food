import { onlineManager } from "@tanstack/react-query";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

// The phone is the default of these tests: a table opens in a sheet. The side panel of the computer has its own block.
beforeEach(() => larguraDaJanela(390));

afterEach(() => {
  larguraDaJanela(1024);
  vi.unstubAllGlobals();
});

const minutosAtras = (n: number) => new Date(Date.now() - n * 60_000).toISOString();
const mesa = (id: string, identificacao: string, extra: Record<string, unknown> = {}) => ({
  id,
  identificacao,
  capacidade: null,
  areaId: null,
  status: "livre",
  comandasAbertas: 0,
  abertaDesde: null,
  ...extra,
});
const mapa = {
  areas: [
    {
      id: "a1",
      nome: "Salão",
      mesas: [
        mesa("m1", "1", { areaId: "a1", capacidade: 4 }),
        mesa("m2", "2", { areaId: "a1", status: "ocupada", comandasAbertas: 1, abertaDesde: minutosAtras(12) }),
      ],
    },
    {
      id: "a2",
      nome: "Varanda",
      mesas: [
        mesa("m3", "V1", {
          areaId: "a2",
          status: "aguardando-conta",
          comandasAbertas: 2,
          abertaDesde: minutosAtras(70),
        }),
      ],
    },
  ],
  semArea: [mesa("m9", "Balcão")],
};
const comanda = (id: string, numero: number, mesaId: string | null, extra: Record<string, unknown> = {}) => ({
  id,
  unidadeId: "u1",
  numero,
  numeroTexto: `#${numero}`,
  identificacao: mesaId ? "2" : `Comanda ${numero}`,
  mesaId,
  canal: "salao",
  garcomId: "g1",
  pessoas: null,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 3,
  abertaEm: minutosAtras(12),
  ...extra,
});
const base = { "POST /refresh": json(sessaoJson()) };
const permissoes = (...p: string[]) => ({ "GET /sessao/permissoes": json({ permissoes: p }) });
const tudo = ["mesa:ver", "comanda:ver", "comanda:abrir", "comanda:transferir-mesa"];

describe("table map screen", () => {
  it("lists the tables by area with the status in words and the elapsed time", async () => {
    stubRede({ ...base, ...permissoes(...tudo), "GET /mesas/mapa": json(mapa), "GET /comandas": json([]) });

    await renderEm("/salao/mesas");

    expect(await screen.findByRole("heading", { level: 2, name: /Salão/ })).toBeVisible();
    expect(screen.getByRole("heading", { level: 2, name: /Varanda/ })).toBeVisible();
    expect(screen.getByRole("heading", { level: 2, name: /Outras mesas/ })).toBeVisible();
    // Each name starts with what the row shows, in the same order (WCAG 2.5.3, label in name).
    const livre = screen.getByRole("button", { name: "Mesa 1, 4 lugares, livre. Abrir comanda" });
    expect(within(livre).getByText("Livre")).toBeVisible();
    expect(within(livre).getByText("4 lugares")).toBeVisible();
    const ocupada = screen.getByRole("button", { name: "Mesa 2, ocupada, 12 min. Ver comandas" });
    expect(within(ocupada).getByText("Ocupada")).toBeVisible();
    expect(within(ocupada).getByText("12 min")).toBeVisible();
    const conta = screen.getByRole("button", {
      name: "V1, aguardando conta, 2 comandas · 1h 10min. Ver comandas",
    });
    expect(within(conta).getByText("Aguardando conta")).toBeVisible();
    expect(within(conta).getByText("2 comandas · 1h 10min")).toBeVisible();
    expect(screen.getByRole("button", { name: /^Balcão, .*livre\. Abrir comanda$/ })).toBeVisible();
  });

  it("opens a comanda on a free table with one tap and goes to it", async () => {
    const chamadas = stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([]),
      "POST /comandas": json(comanda("novo", 5, "m1"), { status: 201 }),
    });
    const { router } = await renderEm("/salao/mesas");

    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 1, .*livre/ }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/novo"));
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/comandas")?.body).toEqual({
      identificacao: null,
      mesaId: "m1",
      pessoas: null,
    });
  });

  it("makes a free table static, not a disabled button, for who may not open comandas", async () => {
    stubRede({
      ...base,
      ...permissoes("mesa:ver", "comanda:ver"),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([]),
    });

    await renderEm("/salao/mesas");

    expect((await screen.findAllByText("Livre")).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: /^Mesa 1, .*livre/ })).toBeNull();
    expect(screen.queryByRole("button", { name: /Balcão/ })).toBeNull();
    expect(screen.getByRole("button", { name: /^Mesa 2, .*ocupada/ })).toBeVisible();
  });

  it("opens the sheet of an occupied table with its comandas and the move action", async () => {
    stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([comanda("c1", 7, "m2"), comanda("c2", 8, "m9")]),
    });
    await renderEm("/salao/mesas");

    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));

    const folha = await screen.findByRole("dialog", { name: "Mesa 2" });
    expect(within(folha).getByText("Ocupada há 12 min")).toBeVisible();
    expect(within(folha).getByRole("button", { name: "Abrir comanda #7 Mesa 2" })).toBeVisible();
    expect(within(folha).queryByText(/#8/)).toBeNull();
    expect(within(folha).getByRole("button", { name: "Trocar de mesa a comanda #7" })).toBeVisible();
    expect(within(folha).getByRole("button", { name: "Abrir outra comanda" })).toBeVisible();
  });

  it("does not offer the move to who lacks comanda:transferir-mesa", async () => {
    stubRede({
      ...base,
      ...permissoes("mesa:ver", "comanda:ver", "comanda:abrir"),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([comanda("c1", 7, "m2")]),
    });
    await renderEm("/salao/mesas");

    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));

    const folha = await screen.findByRole("dialog", { name: "Mesa 2" });
    expect(within(folha).getByRole("button", { name: "Abrir comanda #7 Mesa 2" })).toBeVisible();
    expect(within(folha).queryByRole("button", { name: /Trocar de mesa/ })).toBeNull();
  });

  it("says the comandas of an occupied table belong to someone else when the caller sees none", async () => {
    stubRede({ ...base, ...permissoes(...tudo), "GET /mesas/mapa": json(mapa), "GET /comandas": json([]) });
    await renderEm("/salao/mesas");

    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));

    expect(await screen.findByText("As comandas desta mesa são de outra pessoa.")).toBeVisible();
  });

  it("moves a comanda to the chosen table sending the version it saw", async () => {
    const chamadas = stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([comanda("c1", 7, "m2")]),
      "POST /comandas/c1/trocar-mesa": json(comanda("c1", 7, "m9", { versao: 4 })),
    });
    await renderEm("/salao/mesas");
    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));
    await userEvent.click(await screen.findByRole("button", { name: "Trocar de mesa a comanda #7" }));

    const folha = await screen.findByRole("dialog", { name: "Trocar de mesa" });
    expect(within(folha).getByText("#7 está em Mesa 2. Escolha a nova mesa.")).toBeVisible();
    expect(within(folha).queryByRole("button", { name: /^Mesa 2/ })).toBeNull();
    expect(within(folha).getByRole("button", { name: "Mover" })).toBeDisabled();
    await userEvent.click(within(folha).getByRole("button", { name: /Balcão/ }));
    await userEvent.click(within(folha).getByRole("button", { name: "Mover para Balcão" }));

    expect(await screen.findByText("#7 mudou para Balcão.")).toBeVisible();
    expect(chamadas.find((c) => c.path === "/comandas/c1/trocar-mesa")?.body).toEqual({ mesaId: "m9", versao: 3 });
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("keeps the chosen table and refreshes the data when the comanda changed on another device", async () => {
    let versao = 3;
    const chamadas = stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": () => json([comanda("c1", 7, "m2", { versao })]),
      "POST /comandas/c1/trocar-mesa": (chamada) => {
        const enviada = (chamada.body as { versao: number }).versao;
        if (enviada !== 4) {
          versao = 4;
          return json({ codigo: "versao-desatualizada", versaoAtual: 4 }, { status: 409 });
        }

        return json(comanda("c1", 7, "m9", { versao: 5 }));
      },
    });
    await renderEm("/salao/mesas");
    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));
    await userEvent.click(await screen.findByRole("button", { name: "Trocar de mesa a comanda #7" }));
    const folha = await screen.findByRole("dialog", { name: "Trocar de mesa" });
    await userEvent.click(within(folha).getByRole("button", { name: /Balcão/ }));

    await userEvent.click(within(folha).getByRole("button", { name: "Mover para Balcão" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent("alterada em outro aparelho");
    expect(within(folha).getByRole("button", { name: "Mover para Balcão" })).toBeEnabled();
    await userEvent.click(within(folha).getByRole("button", { name: "Mover para Balcão" }));
    expect(await screen.findByText("#7 mudou para Balcão.")).toBeVisible();
    expect(
      chamadas.filter((c) => c.path === "/comandas/c1/trocar-mesa").map((c) => (c.body as { versao: number }).versao),
    ).toEqual([3, 4]);
  });

  it("shows loading, empty and error states, and tries again", async () => {
    let falhar = true;
    stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": () => (falhar ? json({}, { status: 500 }) : json({ areas: [], semArea: [] })),
      "GET /comandas": json([]),
    });
    await renderEm("/salao/mesas");

    expect(await screen.findByText("Não foi possível carregar as mesas.")).toBeVisible();
    falhar = false;
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));

    expect(await screen.findByText(/Nenhuma mesa para mostrar/)).toBeVisible();
  });

  it("explains the missing permission", async () => {
    stubRede({ ...base, ...permissoes("comanda:ver") });

    await renderEm("/salao/mesas");

    expect(await screen.findByText("Você não tem permissão para ver as mesas.")).toBeVisible();
  });
});

describe("Mesas tab", () => {
  it("is in the tab bar when the unit has tables to show", async () => {
    stubRede({ ...base, ...permissoes(...tudo), "GET /mesas/mapa": json(mapa), "GET /comandas": json([]) });

    await renderEm("/salao");

    expect(await screen.findByRole("link", { name: "Mesas" })).toBeVisible();
  });

  it("is absent when the unit does not use tables (the map comes back empty)", async () => {
    stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json({ areas: [], semArea: [] }),
      "GET /comandas": json([]),
      "GET /mesas": json([]),
    });

    await renderEm("/salao");

    await screen.findByRole("link", { name: "Comandas" });
    await waitFor(() => expect(screen.queryByRole("link", { name: "Mesas" })).toBeNull());
  });

  it("is absent without mesa:ver, and the map is not even requested", async () => {
    const chamadas = stubRede({ ...base, ...permissoes("comanda:ver"), "GET /comandas": json([]) });

    await renderEm("/salao");

    await screen.findByRole("link", { name: "Comandas" });
    expect(screen.queryByRole("link", { name: "Mesas" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/mesas/mapa")).toBe(false);
  });
});

describe("reserved table on the map", () => {
  const reservadaPara = new Date(2026, 10, 28, 20, 0).toISOString();
  const comReserva = { areas: [], semArea: [mesa("m5", "5", { status: "reservada", reservadaPara })] };
  const rede = (...p: string[]) =>
    stubRede({
      ...base,
      ...permissoes(...p),
      "GET /mesas/mapa": json(comReserva),
      "GET /comandas": json([]),
      "GET /reservas": json([]),
      "POST /comandas": json(comanda("novo", 5, "m5"), { status: 201 }),
    });

  it("says Reservada in words with the time, never Livre, and does not open a comanda on one tap", async () => {
    const chamadas = rede(...tudo, "reserva:ver");
    await renderEm("/salao/mesas");

    const linha = await screen.findByRole("button", { name: "Mesa 5, reservada, 20:00. Ver reserva" });
    expect(within(linha).getByText("Reservada")).toBeVisible();
    expect(within(linha).queryByText("Livre")).toBeNull();
    await userEvent.click(linha);

    const folha = await screen.findByRole("dialog", { name: "Mesa 5" });
    expect(folha).toHaveTextContent("reserva às 20:00");
    expect(folha).toHaveTextContent("marque Chegou em Reservas");
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/comandas")).toBe(false);
  });

  it("goes to the reservations from the sheet", async () => {
    rede(...tudo, "reserva:ver");
    const { router } = await renderEm("/salao/mesas");
    await userEvent.click(await screen.findByRole("button", { name: /Mesa 5, .*reservada/ }));
    await userEvent.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Ver reservas" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/gestao/reservas"));
  });

  it("still lets a comanda be opened without the reservation", async () => {
    const chamadas = rede(...tudo);
    const { router } = await renderEm("/salao/mesas");
    await userEvent.click(await screen.findByRole("button", { name: /Mesa 5, .*reservada/ }));
    const folha = await screen.findByRole("dialog");
    expect(within(folha).queryByRole("button", { name: "Ver reservas" })).toBeNull();
    await userEvent.click(within(folha).getByRole("button", { name: "Abrir comanda sem a reserva" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/novo"));
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/comandas")?.body).toMatchObject({ mesaId: "m5" });
  });

  it("is static for who can neither open comandas nor see reservations", async () => {
    rede("mesa:ver", "comanda:ver");
    await renderEm("/salao/mesas");

    expect(await screen.findByText("Reservada")).toBeVisible();
    expect(screen.queryByRole("button", { name: /Mesa 5/ })).toBeNull();
    expect(screen.queryByRole("link", { name: "Ver reservas" })).toBeNull();
  });

  it("links the map to the reservations for who may see them (the phone has no tab for it)", async () => {
    rede(...tudo, "reserva:ver");
    await renderEm("/salao/mesas");

    expect(await screen.findByRole("link", { name: "Ver reservas" })).toHaveAttribute("href", "/gestao/reservas");
  });
});

describe("table map: cards, filters and what each table holds", () => {
  const rede = () =>
    stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([
        comanda("c1", 7, "m2", { consumoCentavos: 16200, garcomNome: "Rafael", ultimaAtividadeEm: minutosAtras(45) }),
        // One of the two comandas of V1 only: its value would read as the whole table.
        comanda("c2", 8, "m3", { consumoCentavos: 900, ultimaAtividadeEm: minutosAtras(1) }),
      ]),
    });

  it("writes the value of a table only when every comanda of it is seen, and Parada when one is idle", async () => {
    rede();
    await renderEm("/salao/mesas");

    const parada = await screen.findByRole("button", {
      name: /^Mesa 2, ocupada, 12 min · R\$\s162,00, parada\. Ver comandas$/,
    });
    expect(within(parada).getByText("Parada")).toBeVisible();
    expect(
      screen.getByRole("button", { name: "V1, aguardando conta, 2 comandas · 1h 10min. Ver comandas" }),
    ).toBeVisible();
    await userEvent.click(parada);
    const folha = await screen.findByRole("dialog", { name: "Mesa 2" });
    expect(within(folha).getByText(/Rafael · 12 min · R\$\s162,00/)).toBeVisible();
  });

  it("filters by status without removing a table, and by area", async () => {
    rede();
    await renderEm("/salao/mesas");
    const ocupadas = await screen.findByRole("button", { name: "Ocupadas 1" });
    expect(screen.getByRole("button", { name: "Todas 4" })).toHaveAttribute("aria-pressed", "true");

    await userEvent.click(ocupadas);

    expect(screen.getByRole("button", { name: /^Mesa 1, / })).toHaveAttribute("data-fora", "true");
    expect(screen.getByRole("button", { name: /^Mesa 2, / })).not.toHaveAttribute("data-fora");
    expect(screen.getByText("1 de 4 mesas no filtro.")).toBeInTheDocument();

    await userEvent.click(within(screen.getByRole("group", { name: "Área" })).getByRole("button", { name: "Varanda" }));

    expect(screen.queryByRole("button", { name: /^Mesa 1, / })).toBeNull();
    expect(screen.getByRole("heading", { level: 2, name: "Varanda 1 de 1 em uso" })).toBeVisible();
    // The phone has no indicators (prototype #m=mobile).
    expect(screen.queryByRole("region", { name: "Resumo do salão" })).toBeNull();
  });

  it("has the one banner of the app say that the map may be old without a connection", async () => {
    rede();
    await renderEm("/salao/mesas");
    await screen.findByRole("button", { name: /^Mesa 1, / });

    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    onlineManager.setOnline(false);
    window.dispatchEvent(new Event("offline"));

    expect(await screen.findAllByText("Sem conexão")).toHaveLength(1);
    expect(
      screen.getByText("O mapa pode estar desatualizado. Você pode seguir lançando. Nada se perde."),
    ).toBeVisible();
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  });
});

describe("table map on the computer: the side panel", () => {
  beforeEach(() => larguraDaJanela(1440));
  const rede = (extra: Parameters<typeof stubRede>[0] = {}) =>
    stubRede({
      ...base,
      ...permissoes(...tudo),
      "GET /mesas/mapa": json(mapa),
      "GET /comandas": json([comanda("c1", 7, "m2")]),
      ...extra,
    });
  const painel = () => screen.getByRole("complementary", { name: "Detalhe da mesa" });
  const escolher = async () => {
    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ }));
    await userEvent.click(within(painel()).getByRole("button", { name: "Trocar de mesa a comanda #7" }));
  };

  it("shows the indicators and the chosen table beside the map, and Escape gives the focus back", async () => {
    rede();
    await renderEm("/salao/mesas");
    const cartao = await screen.findByRole("button", { name: /^Mesa 2, .*ocupada/ });
    const resumo = screen.getByRole("region", { name: "Resumo do salão" });
    expect(resumo).toHaveTextContent("Livres2de 4 mesas");
    expect(resumo).toHaveTextContent("50% do salão em uso");
    expect(painel()).toHaveTextContent("Escolha uma mesa");

    await userEvent.click(cartao);

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(cartao).toHaveAttribute("aria-pressed", "true");
    expect(within(painel()).getByRole("heading", { level: 2, name: "Mesa 2" })).toHaveFocus();
    expect(painel()).toHaveTextContent("Salão");
    expect(within(painel()).getByRole("button", { name: "Abrir comanda #7 Mesa 2" })).toBeVisible();
    expect(within(painel()).getByRole("button", { name: "Abrir outra comanda" })).toBeVisible();

    await userEvent.keyboard("{Escape}");

    expect(painel()).toHaveTextContent("Escolha uma mesa");
    expect(cartao).toHaveFocus();
    expect(cartao).toHaveAttribute("aria-pressed", "false");
  });

  it("narrows the map to one area with the select", async () => {
    rede();
    await renderEm("/salao/mesas");

    await userEvent.selectOptions(await screen.findByRole("combobox", { name: "Área" }), "Varanda");

    expect(screen.queryByRole("heading", { level: 2, name: /Salão/ })).toBeNull();
    expect(screen.getByRole("heading", { level: 2, name: /Varanda/ })).toBeVisible();
  });

  it("moves a comanda on the map: choose the table, then Mover, and the panel follows", async () => {
    const chamadas = rede({ "POST /comandas/c1/trocar-mesa": json(comanda("c1", 7, "m9", { versao: 4 })) });
    await renderEm("/salao/mesas");
    await escolher();

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByText("Está em Mesa 2. Escolha a nova mesa.")).toBeVisible();
    expect(screen.getByRole("button", { name: /^Mesa 2, .*Mesa atual$/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Mover" })).toBeDisabled();
    const destino = screen.getByRole("button", { name: /^Balcão, .*Escolher para mover$/ });
    await userEvent.click(destino);
    expect(destino).toHaveAttribute("aria-pressed", "true");
    // Choosing does not move: the same second step as the sheet.
    expect(chamadas.some((c) => c.path === "/comandas/c1/trocar-mesa")).toBe(false);

    await userEvent.click(screen.getByRole("button", { name: "Mover para Balcão" }));

    expect(await screen.findByText("#7 mudou para Balcão.")).toBeVisible();
    expect(chamadas.find((c) => c.path === "/comandas/c1/trocar-mesa")?.body).toEqual({ mesaId: "m9", versao: 3 });
    expect(within(painel()).getByRole("heading", { level: 2, name: "Balcão" })).toHaveFocus();
    expect(screen.queryByRole("button", { name: "Mover" })).toBeNull();
  });

  it("keeps the chosen table when the server refuses, and Escape leaves the move", async () => {
    rede({ "POST /comandas/c1/trocar-mesa": json({ codigo: "versao-desatualizada" }, { status: 409 }) });
    await renderEm("/salao/mesas");
    await escolher();
    await userEvent.click(screen.getByRole("button", { name: /^Balcão, / }));
    await userEvent.click(screen.getByRole("button", { name: "Mover para Balcão" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("alterada em outro aparelho");
    expect(screen.getByRole("button", { name: "Mover para Balcão" })).toBeEnabled();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("button", { name: /^Mover/ })).toBeNull();
    expect(screen.getByRole("button", { name: /^Mesa 2, .*Ver comandas$/ })).toBeVisible();
  });

  it("names the guest of a reserved table for who may read the reservations", async () => {
    const reservadaPara = new Date(2026, 10, 28, 20, 0).toISOString();
    rede({
      ...permissoes(...tudo, "reserva:ver"),
      "GET /mesas/mapa": json({ areas: [], semArea: [mesa("m5", "5", { status: "reservada", reservadaPara })] }),
      "GET /reservas": json([
        { id: "r1", mesaId: "m5", nome: "Família Prado", pessoas: 4, horario: reservadaPara, estado: "reservada" },
      ]),
    });
    await renderEm("/salao/mesas");

    await userEvent.click(
      await screen.findByRole("button", { name: "Mesa 5, reservada, 20:00 · Família Prado. Ver reserva" }),
    );

    expect(within(painel()).getByText("Família Prado")).toBeVisible();
    // The sentence is said once, in the banner of the booking.
    expect(
      within(painel()).getByText("Mesa com reserva às 20:00. Quando o cliente chegar, marque Chegou em Reservas."),
    ).toBeVisible();
    expect(within(painel()).getByRole("button", { name: "Ver reservas" })).toBeVisible();
    expect(within(painel()).getByRole("button", { name: "Abrir comanda sem a reserva" })).toBeVisible();
  });
});
