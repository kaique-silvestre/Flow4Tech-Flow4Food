import { act, fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, onTestFinished, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { diaDoCalendario, type Reserva } from "./logica";

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

// The computer (jsdom's own width) draws the table; the phone, which keeps the two groups of cards, asks for its width.
afterEach(() => {
  larguraDaJanela(1024);
  vi.unstubAllGlobals();
});

const TUDO = ["reserva:ver", "reserva:gerenciar", "reserva:chegou", "comanda:abrir", "comanda:ver", "mesa:ver"];
const MINUTO = 60_000;
/** Bookings are written relative to now: the screen compares them with the device clock. */
const daqui = (minutos: number) => new Date(Date.now() + minutos * MINUTO);
const reserva = (extra: Partial<Reserva> = {}): Reserva => {
  const horario = extra.horario ?? daqui(30).toISOString();
  return {
    id: "r1",
    mesaId: "m6",
    nome: "Ana Souza",
    telefone: "31 99645-1180",
    pessoas: 4,
    horario,
    diaOperacional: diaDoCalendario(Date.parse(horario)),
    observacao: "Aniversário",
    estado: "reservada",
    comandaId: null,
    ...extra,
  };
};
const horaDe = (r: Reserva) =>
  new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" }).format(new Date(r.horario));
const mesas = [{ id: "m6", unidadeId: "u1", identificacao: "6", capacidade: 4, ativa: true, status: "livre" }];
const base = (reservas: Reserva[] = [reserva()], permissoes: string[] = TUDO) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /mesas": json(mesas),
  "GET /mesas/mapa": json({ areas: [], semArea: [] }),
  "GET /comandas": json([]),
  "GET /reservas": json(reservas),
});
const recusa = (status: number, codigo: string) => json({ codigo }, { status });
/** The row of the table or the card of the phone. */
const linha = async (nome: string) => (await screen.findByText(nome)).closest("tr, li") as unknown as HTMLElement;

describe("reservations screen: the list", () => {
  it("shows today's bookings with time, name, people, table, phone, note and state in words", async () => {
    larguraDaJanela(390);
    const ana = reserva();
    const beto = reserva({
      id: "r2",
      nome: "Beto",
      mesaId: null,
      telefone: null,
      observacao: null,
      pessoas: 1,
      estado: "cancelada",
    });
    const chamadas = stubRede(base([beto, ana]));
    await renderEm("/gestao/reservas");

    expect(await screen.findByRole("heading", { name: "Reservas" })).toBeVisible();
    const daAna = await linha("Ana Souza");
    expect(within(daAna).getByText(horaDe(ana))).toBeVisible();
    expect(await within(daAna).findByText("4 pessoas · Mesa 6 · 31 99645-1180")).toBeVisible();
    expect(within(daAna).getByText("Aniversário")).toBeVisible();
    expect(within(daAna).getByText("Aguardando")).toBeVisible();
    const doBeto = await linha("Beto");
    expect(within(doBeto).getByText("1 pessoa · Sem mesa")).toBeVisible();
    expect(within(doBeto).getByText("Cancelada")).toBeVisible();
    expect(within(doBeto).queryByRole("button")).toBeNull();
    expect(within(screen.getByRole("list", { name: "Aguardando" })).getByText("Ana Souza")).toBeVisible();
    expect(within(screen.getByRole("list", { name: "Encerradas" })).getByText("Beto")).toBeVisible();
    expect(screen.getByText("1 reserva · 4 pessoas")).toBeVisible();
    expect(screen.getByRole("button", { name: "Hoje" })).toHaveAttribute("aria-pressed", "true");
    // Today is the server's operating day: no date is sent.
    expect(chamadas.filter((c) => c.path === "/reservas")).toHaveLength(1);
  });

  it("reads another day from the address and goes back to today", async () => {
    const dias: (string | null)[] = [];
    stubRede(base());
    const original = globalThis.fetch as unknown as (r: Request) => Promise<Response>;
    vi.stubGlobal("fetch", (r: Request) => {
      const url = new URL(r.url);
      if (url.pathname === "/reservas") {
        dias.push(url.searchParams.get("dia"));
      }

      return original(r);
    });
    const { router } = await renderEm("/gestao/reservas?dia=2026-12-25");

    expect(await screen.findByText("Ana Souza")).toBeVisible();
    expect(screen.getByText(/25\/12\/2026 · sexta$/)).toBeVisible();
    expect(screen.getByLabelText("Outro dia")).toHaveValue("2026-12-25");
    expect(dias).toEqual(["2026-12-25"]);

    await userEvent.click(screen.getByRole("button", { name: "Hoje" }));
    await waitFor(() => expect(dias).toEqual(["2026-12-25", null]));

    fireEvent.change(screen.getByLabelText("Outro dia"), { target: { value: "2026-12-31" } });
    await waitFor(() => expect(router.state.location.search).toEqual({ dia: "2026-12-31" }));
    await waitFor(() => expect(dias).toEqual(["2026-12-25", null, "2026-12-31"]));
  });

  it("shows placeholder rows while loading", async () => {
    stubRede({ ...base(), "GET /reservas": () => new Promise<Response>(() => {}) });
    await renderEm("/gestao/reservas");
    expect(await screen.findByRole("status", { name: "Carregando as reservas" })).toBeVisible();
  });

  it("says there is nothing today and how to book", async () => {
    stubRede(base([]));
    await renderEm("/gestao/reservas");
    expect(await screen.findByRole("heading", { name: "Nenhuma reserva para hoje." })).toBeVisible();
    expect(screen.getByText("Use Nova reserva para marcar a primeira.")).toBeVisible();
    expect(screen.getAllByRole("button", { name: "Nova reserva" })).toHaveLength(1);
  });

  it("says there is nothing on another day, without offering what the caller may not do", async () => {
    stubRede(base([], ["reserva:ver"]));
    await renderEm("/gestao/reservas?dia=2026-12-25");
    expect(await screen.findByText("Nenhuma reserva neste dia.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Nova reserva" })).toBeNull();
  });

  it("offers a retry when the list does not load", async () => {
    let vezes = 0;
    stubRede({
      ...base(),
      "GET /reservas": () => (vezes++ === 0 ? new Response(null, { status: 500 }) : json([reserva()])),
    });
    await renderEm("/gestao/reservas");
    expect(await screen.findByText("Não foi possível carregar as reservas.")).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByText("Ana Souza")).toBeVisible();
  });

  it("warns that the list may be old without a connection", async () => {
    stubRede(base());
    await renderEm("/gestao/reservas");
    await screen.findByText("Ana Souza");
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });
    // The banner of the app is the only one that speaks of the connection.
    expect(await screen.findAllByText("Sem conexão")).toHaveLength(1);
    expect(
      screen.getByText("A lista pode estar desatualizada. Você pode seguir lançando. Nada se perde."),
    ).toBeVisible();
    expect(screen.getByText("Ana Souza")).toBeVisible();
    vi.restoreAllMocks();
  });

  it("says there is no connection, not an endless load, when it starts offline", async () => {
    stubRede({ ...base(), "GET /reservas": () => new Promise<Response>(() => {}) });
    await renderEm("/gestao/reservas");
    await screen.findByRole("status", { name: "Carregando as reservas" });
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });

    expect(await screen.findByText("As reservas aparecem quando a conexão voltar.")).toBeVisible();
    // Nothing is on screen, so nothing is called old.
    expect(screen.queryByText(/pode estar desatualizada/)).toBeNull();
    expect(screen.queryByRole("status", { name: "Carregando as reservas" })).toBeNull();
    expect(screen.getAllByText("Sem conexão")).toHaveLength(1);
    vi.restoreAllMocks();
  });

  it("draws its own menu icon, not the one of Perfis", async () => {
    stubRede(base([], [...TUDO, "perfil:ver"]));
    await renderEm("/gestao/reservas");
    const desenho = (nome: string) => screen.getByRole("link", { name: nome }).querySelector("svg")?.innerHTML;
    await screen.findByRole("link", { name: "Reservas" });

    expect(desenho("Reservas")).not.toBe(desenho("Perfis e permissões"));
  });

  it("has the menu item for who may see reservations", async () => {
    stubRede(base());
    await renderEm("/gestao/reservas");
    expect(await screen.findByRole("link", { name: "Reservas" })).toHaveAttribute("aria-current", "page");
  });

  it("has no menu item without the permission, and the route says no", async () => {
    const chamadas = stubRede(base([], ["comanda:ver"]));
    await renderEm("/gestao/reservas");
    expect(await screen.findByText("Você não tem permissão para ver as reservas.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Reservas" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/reservas")).toBe(false);
  });

  it("answers a bare 403 as no permission", async () => {
    stubRede({ ...base(), "GET /reservas": new Response(null, { status: 403 }) });
    await renderEm("/gestao/reservas");
    expect(await screen.findByText("Você não tem permissão para ver as reservas.")).toBeVisible();
  });

  it("offers only what the caller may do", async () => {
    stubRede(base([reserva()], ["reserva:ver", "reserva:chegou"]));
    await renderEm("/gestao/reservas");
    const daAna = await linha("Ana Souza");
    // Arriving opens a comanda: without comanda:abrir the button is absent.
    expect(within(daAna).queryByRole("button")).toBeNull();
    expect(within(daAna).getByRole("cell", { name: "Com mesa" })).toBeVisible();
  });

  it("links an arrived booking to its comanda", async () => {
    stubRede(base([reserva({ estado: "chegou", comandaId: "c9" })]));
    await renderEm("/gestao/reservas");
    expect(await screen.findByRole("link", { name: "Ver comanda de Ana Souza" })).toHaveAttribute(
      "href",
      "/salao/comanda/c9",
    );
  });
});

describe("reservations screen: the table of the computer", () => {
  const dia = [
    reserva(),
    reserva({ id: "r2", nome: "Beto", mesaId: null, telefone: null, pessoas: 1, estado: "cancelada" }),
    reserva({ id: "r3", nome: "Caio", pessoas: 3, estado: "chegou", comandaId: "c9" }),
  ];
  const indicadores = () => screen.getByRole("region", { name: "Resumo do dia" });

  it("counts the day in the indicators and draws one row per booking, waiting first", async () => {
    stubRede(base(dia));
    await renderEm("/gestao/reservas");

    const tabela = await screen.findByRole("table", { name: "Reservas" });
    const nomes = within(tabela)
      .getAllByRole("row")
      .slice(1)
      .map((l) => l.querySelector("strong")?.textContent);
    expect(nomes[0]).toBe("Ana Souza");
    expect(nomes).toHaveLength(3);
    const daAna = await linha("Ana Souza");
    expect(await within(daAna).findByRole("cell", { name: "Mesa 6" })).toBeVisible();
    expect(within(daAna).getByRole("cell", { name: "31 99645-1180" })).toBeVisible();
    expect(within(daAna).getByRole("button", { name: "Chegou, Ana Souza" })).toHaveAttribute("data-variant", "primary");
    expect(indicadores()).toHaveTextContent("Aguardando1de 3 reservas");
    expect(indicadores()).toHaveTextContent("Pessoas esperadas4");
    expect(indicadores()).toHaveTextContent("Chegaram1");
    expect(indicadores()).toHaveTextContent("1 cancelada, 0 sem comparecer");
    expect(screen.queryByRole("list", { name: "Aguardando" })).toBeNull();
  });

  it("filters by state with the chips and says when a state has nothing", async () => {
    stubRede(base(dia));
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Canceladas 1" }));

    expect(screen.queryByText("Ana Souza")).toBeNull();
    expect(screen.getByText("Beto")).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Não compareceram 0" }));
    expect(screen.getByRole("heading", { name: "Nenhuma reserva com este filtro." })).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Ver todas" }));
    expect(screen.getByText("Ana Souza")).toBeVisible();
    expect(screen.getByRole("button", { name: "Todas 3" })).toHaveAttribute("aria-pressed", "true");
  });

  it("draws the cards in the place of the table when the box is too narrow for it", async () => {
    // jsdom lays nothing out: the box of the screen says it is 486px wide (a 600px window beside the menu rail).
    vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) {
      return new DOMRect(0, 0, this.classList.contains("reservas") ? 486 : 0, 0);
    });
    onTestFinished(() => {
      vi.restoreAllMocks();
    });
    stubRede(base(dia));
    await renderEm("/gestao/reservas");

    const lista = await screen.findByRole("list", { name: "Reservas" });
    expect(within(lista).getAllByRole("listitem")).toHaveLength(3);
    expect(within(lista).getByRole("button", { name: "Chegou, Ana Souza" })).toBeVisible();
    expect(screen.queryByRole("table")).toBeNull();
    // Still the tablet's screen: indicators and filters stay.
    expect(indicadores()).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Canceladas 1" }));
    expect(within(screen.getByRole("list", { name: "Reservas" })).getAllByRole("listitem")).toHaveLength(1);
  });
});

describe("reservations screen: booking", () => {
  const amanha = diaDoCalendario(daqui(24 * 60).getTime());
  const instante = new Date(`${amanha}T20:00`).toISOString();

  async function preencher() {
    await userEvent.click(await screen.findByRole("button", { name: "Nova reserva" }));
    const folha = await screen.findByRole("dialog", { name: "Nova reserva" });
    await userEvent.type(within(folha).getByLabelText("Nome"), "Carla");
    await userEvent.type(within(folha).getByLabelText("Pessoas"), "2");
    fireEvent.change(within(folha).getByLabelText("Data"), { target: { value: amanha } });
    fireEvent.change(within(folha).getByLabelText("Horário"), { target: { value: "20:00" } });
    await userEvent.selectOptions(await within(folha).findByLabelText("Mesa (opcional)"), "m6");
    return folha;
  }

  it("sends the booking, closes the sheet and shows the day it fell on", async () => {
    const criada = reserva({
      id: "r9",
      nome: "Carla",
      pessoas: 2,
      horario: instante,
      observacao: null,
      telefone: null,
    });
    const chamadas = stubRede({
      ...base([]),
      "POST /reservas": jsonDoContrato("post", "/reservas", 201, criada),
    });
    const { router } = await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));

    expect(await screen.findByText(/Reserva de Carla feita para/)).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/reservas")?.body).toEqual({
      nome: "Carla",
      telefone: null,
      pessoas: 2,
      horario: instante,
      mesaId: "m6",
      observacao: null,
    });
    // Today's list does not carry it: the screen goes to its operating day.
    await waitFor(() => expect(router.state.location.search).toEqual({ dia: amanha }));
  });

  it("stays on today when the new booking is in today's list", async () => {
    const criada = reserva({ id: "r9", nome: "Carla", horario: instante });
    let feita = false;
    stubRede({
      ...base([]),
      "GET /reservas": () => json(feita ? [criada] : []),
      "POST /reservas": () => {
        feita = true;
        return json(criada, { status: 201 });
      },
    });
    const { router } = await renderEm("/gestao/reservas");
    await userEvent.click(within(await preencher()).getByRole("button", { name: "Reservar" }));

    expect(await screen.findByRole("table", { name: "Reservas" })).toHaveTextContent("Carla");
    expect(router.state.location.search).toEqual({});
  });

  it("checks the form before sending and sends nothing", async () => {
    const chamadas = stubRede(base([]));
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Nova reserva" }));
    await userEvent.click(screen.getByRole("button", { name: "Reservar" }));

    expect(await screen.findByText("Informe o nome.")).toBeVisible();
    expect(screen.getByLabelText("Nome")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByText("Informe quantas pessoas, de 1 a 999.")).toBeVisible();
    expect(screen.getByText("Escolha o horário.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/reservas")).toBe(false);
  });

  /** What the screen brought to the middle of the view (jsdom does not scroll). */
  function espiarRolagem() {
    const trazidos: Element[] = [];
    Element.prototype.scrollIntoView = function (this: Element, opcoes?: boolean | ScrollIntoViewOptions) {
      if (typeof opcoes === "object" && opcoes.block === "center") {
        trazidos.push(this);
      }
    };
    onTestFinished(() => {
      Reflect.deleteProperty(Element.prototype, "scrollIntoView");
    });
    return trazidos;
  }

  it("takes who asked to book to the first field that is wrong", async () => {
    const trazidos = espiarRolagem();
    stubRede(base([]));
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Nova reserva" }));
    await userEvent.click(screen.getByRole("button", { name: "Reservar" }));
    expect(screen.getByLabelText("Nome")).toHaveFocus();
    expect(trazidos).toContain(screen.getByLabelText("Nome"));

    await userEvent.type(screen.getByLabelText("Nome"), "Carla");
    await userEvent.click(screen.getByRole("button", { name: "Reservar" }));
    expect(screen.getByLabelText("Pessoas")).toHaveFocus();
  });

  it("drops each message as soon as its value is fixed, the time one also when the date changes", async () => {
    stubRede(base([]));
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Nova reserva" }));
    await userEvent.click(screen.getByRole("button", { name: "Reservar" }));
    await userEvent.type(screen.getByLabelText("Nome"), "Carla");
    expect(screen.queryByText("Informe o nome.")).toBeNull();
    expect(screen.getByText("Informe quantas pessoas, de 1 a 999.")).toBeVisible();

    const ontem = diaDoCalendario(daqui(-24 * 60).getTime());
    fireEvent.change(screen.getByLabelText("Data"), { target: { value: ontem } });
    fireEvent.change(screen.getByLabelText("Horário"), { target: { value: "20:00" } });
    await userEvent.click(screen.getByRole("button", { name: "Reservar" }));
    expect(screen.getByText("Escolha um horário que ainda não passou.")).toBeVisible();
    fireEvent.change(screen.getByLabelText("Data"), { target: { value: amanha } });
    expect(screen.queryByText("Escolha um horário que ainda não passou.")).toBeNull();
  });

  it("drops the refusal of the server once the time it spoke about changes", async () => {
    const trazidos = espiarRolagem();
    stubRede({ ...base([]), "POST /reservas": recusa(409, "sobreposta") });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));
    const titulo = await within(folha).findByText("Horário em conflito");
    expect(trazidos.some((e) => e.contains(titulo))).toBe(true);

    await userEvent.type(within(folha).getByLabelText("Nome"), " Dias");
    expect(within(folha).getByText("Horário em conflito")).toBeVisible();
    fireEvent.change(within(folha).getByLabelText("Horário"), { target: { value: "22:30" } });
    expect(within(folha).queryByText("Horário em conflito")).toBeNull();
  });

  it("keeps the warning of the lost connection while the time changes: the booking may have been saved", async () => {
    stubRede({ ...base([]), "POST /reservas": () => Promise.reject(new TypeError("sem rede")) });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));
    await within(folha).findByRole("alert");
    fireEvent.change(within(folha).getByLabelText("Horário"), { target: { value: "22:30" } });

    expect(within(folha).getByRole("alert")).toHaveTextContent("Confira a lista antes de tentar de novo");
  });

  it("keeps the sheet and the fields on a conflict, naming the table and the time", async () => {
    stubRede({ ...base([]), "POST /reservas": recusa(409, "sobreposta") });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));

    expect(await within(folha).findByText("Horário em conflito")).toBeVisible();
    expect(within(folha).getByText(/Mesa 6 já tem reserva a menos de 2 horas das 20:00/)).toBeVisible();
    expect(within(folha).getByLabelText("Nome")).toHaveValue("Carla");
    expect(within(folha).getByLabelText("Horário")).toHaveValue("20:00");
    expect(within(folha).getByRole("button", { name: "Reservar" })).toBeEnabled();
  });

  it("does not close while the booking is being sent, so a refusal is never lost", async () => {
    stubRede({ ...base([]), "POST /reservas": () => new Promise<Response>(() => {}) });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));
    await userEvent.keyboard("{Escape}");

    expect(screen.getByRole("dialog", { name: "Nova reserva" })).toHaveAttribute("aria-busy", "true");
  });

  it("returns the focus to Nova reserva when Escape closes the sheet", async () => {
    stubRede(base([]));
    await renderEm("/gestao/reservas");
    const abrir = await screen.findByRole("button", { name: "Nova reserva" });
    await userEvent.click(abrir);
    await screen.findByRole("dialog", { name: "Nova reserva" });
    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("dialog")).toBeNull();
    await waitFor(() => expect(abrir).toHaveFocus());
  });

  it("says the unit is closed at that time", async () => {
    stubRede({ ...base([]), "POST /reservas": recusa(409, "fora-do-horario") });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));
    expect(await within(folha).findByRole("alert")).toHaveTextContent("fechada nesse horário");
  });

  it("asks to check the list when the connection drops while booking", async () => {
    stubRede({
      ...base([]),
      "POST /reservas": () => Promise.reject(new TypeError("sem rede")),
    });
    await renderEm("/gestao/reservas");
    const folha = await preencher();
    await userEvent.click(within(folha).getByRole("button", { name: "Reservar" }));
    expect(await within(folha).findByRole("alert")).toHaveTextContent("Confira a lista antes de tentar de novo");
  });

  it("has no table field in a unit without tables, and Voltar sends nothing", async () => {
    const chamadas = stubRede({ ...base([]), "GET /mesas": json([]) });
    await renderEm("/gestao/reservas");
    const abrir = await screen.findByRole("button", { name: "Nova reserva" });
    await userEvent.click(abrir);
    expect(screen.queryByLabelText("Mesa (opcional)")).toBeNull();

    await userEvent.click(screen.getByRole("button", { name: "Voltar" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/reservas")).toBe(false);
  });
});

describe("reservations screen: arrival, cancel and no-show", () => {
  const comanda = {
    id: "c9",
    unidadeId: "u1",
    numero: 9,
    numeroTexto: "#9",
    identificacao: "6",
    mesaId: "m6",
    canal: "salao",
    garcomId: "g1",
    pessoas: 4,
    estado: "aberta",
    taxaServicoPercentual: 10,
    taxaServicoRemovida: false,
    versao: 1,
    abertaEm: new Date().toISOString(),
  };

  it("marks the arrival with one tap and opens the comanda, even with the comandas already in memory", async () => {
    let chegou = false;
    const chamadas = stubRede({
      ...base(),
      "GET /comandas": () => json(chegou ? [comanda] : []),
      "POST /reservas/r1/chegou": () => {
        chegou = true;
        return json({ reserva: reserva({ estado: "chegou", comandaId: "c9" }), comandaId: "c9", repetida: false });
      },
      "GET /comandas/c9/conta": () => new Promise<Response>(() => {}),
      "GET /comandas/c9/itens": () => new Promise<Response>(() => {}),
      "GET /cardapio/produtos": json([]),
      "GET /cardapio/categorias": json([]),
      "GET /cardapio/produtos/favoritos": json([]),
      "GET /cardapio/produtos/frequentes": json([]),
      "GET /mesas/m6/ultima-vez": () => new Promise<Response>(() => {}),
    });
    const { router, queryClient } = await renderEm("/gestao/reservas");
    queryClient.setQueryData(["comandas"], []);

    await userEvent.click(await screen.findByRole("button", { name: "Chegou, Ana Souza" }));

    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/comanda/c9"));
    expect(chamadas.filter((c) => c.path === "/reservas/r1/chegou")).toHaveLength(1);
    // The old list in memory would call the new comanda closed.
    const naMemoria = queryClient.getQueryData<{ id: string }[]>(["comandas"]);
    expect(naMemoria === undefined || naMemoria.some((c) => c.id === "c9")).toBe(true);
  });

  it("stays and confirms when the caller may not see comandas", async () => {
    const depois = reserva({ estado: "chegou", comandaId: "c9" });
    let chegou = false;
    stubRede({
      ...base([], ["reserva:ver", "reserva:chegou", "comanda:abrir"]),
      "GET /reservas": () => json([chegou ? depois : reserva()]),
      "POST /reservas/r1/chegou": () => {
        chegou = true;
        return json({ reserva: depois, comandaId: "c9", repetida: false });
      },
    });
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Chegou, Ana Souza" }));

    expect(await screen.findByText("Comanda aberta para Ana Souza.")).toBeVisible();
    expect(await within(await linha("Ana Souza")).findByText("Chegou")).toBeVisible();
  });

  it("asks first when the booking is far ahead", async () => {
    const cedo = reserva({ horario: daqui(300).toISOString() });
    const chamadas = stubRede(base([cedo]));
    await renderEm("/gestao/reservas");
    const botao = await screen.findByRole("button", { name: "Chegou, Ana Souza" });
    await userEvent.click(botao);

    const janela = await screen.findByRole("dialog", { name: "Chegada antes da hora" });
    expect(janela).toHaveTextContent(horaDe(cedo));
    expect(within(janela).getByRole("button", { name: "Abrir comanda agora" })).toHaveAttribute(
      "data-variant",
      "danger",
    );
    await userEvent.click(within(janela).getByRole("button", { name: "Voltar" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(chamadas.some((c) => c.method === "POST" && c.path.endsWith("/chegou"))).toBe(false);
  });

  it.each([
    [409, "fora-do-horario", /fora do horário de funcionamento agora/],
    [409, "mesa-indisponivel", /mesa desta reserva não está mais disponível/],
  ])("keeps the booking waiting and says why on %i %s", async (status, codigo, texto) => {
    stubRede({ ...base(), "POST /reservas/r1/chegou": recusa(status, codigo) });
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Chegou, Ana Souza" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(texto);
    expect(screen.getByRole("button", { name: "Chegou, Ana Souza" })).toBeEnabled();
  });

  it("refreshes the list when another device closed the booking", async () => {
    let tentou = false;
    stubRede({
      ...base(),
      "GET /reservas": () => json([tentou ? reserva({ estado: "cancelada" }) : reserva()]),
      "POST /reservas/r1/chegou": () => {
        tentou = true;
        return recusa(409, "estado-invalido");
      },
    });
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Chegou, Ana Souza" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("encerrada em outro aparelho");
    expect(await screen.findByText("Cancelada")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Chegou, Ana Souza" })).toBeNull();
  });

  it("says the connection is gone and lets the arrival be tried again", async () => {
    const trazidos: Element[] = [];
    Element.prototype.scrollIntoView = function (this: Element) {
      trazidos.push(this);
    };
    onTestFinished(() => {
      Reflect.deleteProperty(Element.prototype, "scrollIntoView");
    });
    stubRede({ ...base(), "POST /reservas/r1/chegou": () => Promise.reject(new TypeError("sem rede")) });
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Chegou, Ana Souza" }));
    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("Sem conexão");
    // A refusal under a row low on the screen is brought into view.
    expect(trazidos.some((e) => e.contains(alerta))).toBe(true);
    expect(screen.getByRole("button", { name: "Chegou, Ana Souza" })).toBeEnabled();
  });

  it.each([
    ["Cancelar reserva de Ana Souza", "Cancelar reserva", "cancelar", "cancelada", "Cancelada"],
    ["Não compareceu, Ana Souza", "Marcar não compareceu", "nao-compareceu", "nao-compareceu", "Não compareceu"],
  ] as const)("confirms before: %s", async (botao, confirmar, rota, estado, palavra) => {
    let feito = false;
    const chamadas = stubRede({
      ...base(),
      "GET /reservas": () => json([feito ? reserva({ estado }) : reserva()]),
      [`POST /reservas/r1/${rota}`]: () => {
        feito = true;
        return json(reserva({ estado }));
      },
    });
    await renderEm("/gestao/reservas");
    const abrir = await screen.findByRole("button", { name: botao });
    await userEvent.click(abrir);
    const janela = await screen.findByRole("dialog");
    expect(janela).toHaveTextContent("Não dá para desfazer");
    expect(within(janela).getByRole("button", { name: confirmar })).toHaveAttribute("data-variant", "danger");
    expect(chamadas.some((c) => c.method === "POST" && c.path.startsWith("/reservas"))).toBe(false);

    await userEvent.click(within(janela).getByRole("button", { name: confirmar }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(await within(await linha("Ana Souza")).findByText(palavra)).toBeVisible();
    expect(chamadas.filter((c) => c.path === `/reservas/r1/${rota}`)).toHaveLength(1);
  });

  it("keeps the confirmation open when cancelling fails", async () => {
    stubRede({ ...base(), "POST /reservas/r1/cancelar": new Response(null, { status: 500 }) });
    await renderEm("/gestao/reservas");
    await userEvent.click(await screen.findByRole("button", { name: "Cancelar reserva de Ana Souza" }));
    const janela = await screen.findByRole("dialog");
    await userEvent.click(within(janela).getByRole("button", { name: "Cancelar reserva" }));

    expect(await within(janela).findByRole("alert")).toHaveTextContent("Tente de novo");
    expect(within(janela).getByRole("button", { name: "Cancelar reserva" })).toBeEnabled();
  });
});
