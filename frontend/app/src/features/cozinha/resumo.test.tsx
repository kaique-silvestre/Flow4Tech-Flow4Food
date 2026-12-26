import type { components } from "@flow4tech/api-client";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fluxoControlavel, json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

/** F4-0330: the step of the kitchen on the floor (cards, items, table) and its counters (menu, Mais, dashboard), kept current by the stream. */
function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

beforeEach(() => larguraDaJanela(1440));
afterEach(() => {
  vi.unstubAllGlobals();
  window.localStorage.clear();
  larguraDaJanela(1024);
});

type Resumo = components["schemas"]["ResumoDaCozinhaDto"];
const haMinutos = (n: number) => new Date(Date.now() - n * 60_000).toISOString();
const resumo = (extra: Partial<Resumo> = {}) =>
  jsonDoContrato("get", "/cozinha/resumo", 200, {
    usaFila: true,
    versao: 5,
    tempoAlvoMinutos: 15,
    agora: new Date().toISOString(),
    naoProntos: [haMinutos(20), haMinutos(3)],
    prontos: 1,
    comandas: [
      { comandaId: "c1", etapa: "entregue", itens: [{ itemId: "i9", etapa: "entregue" }] },
      { comandaId: "c2", etapa: "novo", itens: [{ itemId: "i8", etapa: "novo" }] },
      { comandaId: "c3", etapa: "pronto", itens: [{ itemId: "i1", etapa: "pronto" }] },
    ],
    ...extra,
  });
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
  abertaEm: haMinutos(12),
  garcomNome: "Rafael",
  consumoCentavos: 11700,
  // The higher the number, the older the last launch.
  ultimaAtividadeEm: haMinutos(n),
  ...extra,
});
const VER = ["comanda:ver", "cozinha:ver-fila"];
const rede = (rotas: Record<string, unknown> = {}, permissoes = VER) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /comandas": json([comanda(1), comanda(2), comanda(3), comanda(4)]),
    "GET /cozinha/resumo": resumo(),
    ...rotas,
  } as never);
const cartoes = async () =>
  within(await screen.findByRole("list", { name: "Comandas abertas" })).getAllByRole("listitem");
const naOrdem = async () => (await cartoes()).map((c) => /Comanda (\d)/.exec(c.textContent ?? "")?.[1]).join("");
const menu = () => screen.getByRole("link", { name: "Cozinha e bar" });

describe("the step of the kitchen on the comandas", () => {
  it("says it on each card, and one not started yet is already being prepared for the floor", async () => {
    rede();
    await renderEm("/salao");

    expect(await screen.findByText("Pronto")).toBeVisible();
    const [um, dois, tres, quatro] = await cartoes();
    expect(um).toHaveTextContent("Cozinha: Entregue");
    expect(dois).toHaveTextContent("Cozinha: Em preparo");
    expect(tres).toHaveTextContent("Cozinha: Pronto");
    expect(quatro).not.toHaveTextContent("Cozinha:");
  });

  it("orders by the kitchen first: ready, being prepared, delivered, and the ones it has nothing of", async () => {
    rede();
    await renderEm("/salao");
    await screen.findByText("Pronto");
    expect(await naOrdem()).toBe("1234");

    await userEvent.selectOptions(screen.getByLabelText("Ordenar comandas"), "Cozinha primeiro");

    expect(await naOrdem()).toBe("3214");
  });

  it("changes badges and counters by the stream, with no reload", async () => {
    const fluxo = fluxoControlavel();
    let resposta = resumo();
    const chamadas = rede({ "GET /cozinha/resumo": () => resposta.clone(), "GET /cozinha/fluxo": fluxo.resposta });
    const lidos = () => chamadas.filter((c) => c.path === "/cozinha/resumo").length;
    await renderEm("/salao");
    await waitFor(() => expect(menu()).toHaveAccessibleDescription("2 pedidos não prontos, 1 atrasado"));
    await waitFor(() => expect(chamadas.some((c) => c.path === "/cozinha/fluxo")).toBe(true));

    // What the screen already shows is not asked for again.
    const antes = lidos();
    await act(async () => fluxo.enviar('event: pedido\ndata: {"pedidoId":"p1","versao":5,"comandaId":"c2"}\n\n'));
    expect(lidos()).toBe(antes);

    resposta = resumo({
      versao: 6,
      naoProntos: [],
      prontos: 2,
      comandas: [{ comandaId: "c2", etapa: "pronto", itens: [] }],
    });
    await act(async () => fluxo.enviar('event: pedido\ndata: {"pedidoId":"p1","versao":6,"comandaId":"c2"}\n\n'));

    await waitFor(async () => expect((await cartoes())[1]).toHaveTextContent("Cozinha: Pronto"));
    expect(menu()).toHaveAccessibleDescription("nenhum pedido a preparar");
  });

  it("shows it on the phone list and on the comandas of a table", async () => {
    larguraDaJanela(390);
    const mesa = {
      id: "m1",
      identificacao: "7",
      capacidade: 4,
      areaId: null,
      status: "ocupada",
      comandasAbertas: 1,
      abertaDesde: haMinutos(12),
    };
    rede(
      {
        "GET /comandas": json([comanda(3, { mesaId: "m1", identificacao: "7" })]),
        "GET /mesas/mapa": json({ areas: [], semArea: [mesa] }),
        "GET /mesas": json([]),
      },
      [...VER, "mesa:ver"],
    );
    const { router } = await renderEm("/salao");
    await waitFor(async () => expect((await cartoes())[0]).toHaveTextContent("Cozinha: Pronto"));

    await act(() => router.navigate({ to: "/salao/mesas" }));
    await userEvent.click(await screen.findByRole("button", { name: /^Mesa 7/ }));

    expect(await screen.findByRole("list", { name: "Comandas desta mesa" })).toHaveTextContent("Cozinha: Pronto");
  });

  it("says the step of each item of an open comanda", async () => {
    const item = (id: string, produtoNome: string) => ({
      id,
      rodadaId: "r1",
      posicao: 1,
      produtoId: "p1",
      produtoNome,
      precoCentavos: 1250,
      quantidade: 2,
      observacao: null,
      estado: "lancado",
      motivoCancelamento: null,
      canceladoPor: null,
      canceladoEm: null,
    });
    rede({
      "GET /comandas/c3": json(comanda(3)),
      "GET /comandas/c3/itens": json({
        itens: [item("i1", "Porção de batata"), item("i2", "Água")],
        consumoCentavos: 5000,
      }),
      "GET /comandas/c3/conta": json({
        consumoCentavos: 5000,
        taxaServicoCentavos: 500,
        totalCentavos: 5500,
        pagoCentavos: 0,
        saldoCentavos: 5500,
        taxaServicoRemovida: false,
        taxaServicoPercentual: 10,
        versao: 1,
        estado: "aberta",
      }),
    });
    await renderEm("/salao/comanda/c3");

    const itens = within(await screen.findByRole("list", { name: "Itens da conta" }));
    await waitFor(() => expect(itens.getAllByRole("listitem")[0]).toHaveTextContent("Cozinha: Pronto"));
    // The water passes by no station.
    expect(itens.getAllByRole("listitem")[1]).not.toHaveTextContent("Cozinha:");
  });
});

describe("the counters of the kitchen", () => {
  it("Mais shows what is being prepared, late and waiting, and opens the queue", async () => {
    larguraDaJanela(390);
    rede();
    await renderEm("/salao/mais");

    const cartao = await screen.findByRole("link", { name: /Pedidos na cozinha e bar/ });
    expect(cartao).toHaveTextContent("Pedidos na cozinha e bar 2 1 atrasado · 1 pronto esperando");
    expect(cartao).toHaveAttribute("href", "/gestao/cozinha");
  });

  it("the dashboard asks for attention to the late orders, by the server's clock", async () => {
    const painel = { hoje: "2026-12-26", widgets: [], pendencias: [], origem: { origem: "novo", motivos: [] } };
    // This device is ten minutes behind the server: both orders are late.
    rede(
      {
        "GET /relatorios/dashboard": json(painel),
        "GET /cozinha/resumo": resumo({ agora: haMinutos(-13) }),
      },
      [...VER, "dashboard:ver"],
    );
    await renderEm("/gestao/dashboard");

    const aviso = (await screen.findByText("pedidos na cozinha ou no bar passaram do tempo-alvo")).closest("li");
    expect(aviso).toHaveTextContent("Urgente2");
    expect(within(aviso as HTMLElement).getByRole("link", { name: "Ver fila" })).toHaveAttribute(
      "href",
      "/gestao/cozinha",
    );
  });
});

describe("where the kitchen is not for this person or this unit", () => {
  it("asks nothing and shows nothing without the permission", async () => {
    const chamadas = rede({}, ["comanda:ver"]);
    await renderEm("/salao");
    await cartoes();

    expect(chamadas.filter((c) => c.path.startsWith("/cozinha/"))).toEqual([]);
    expect(screen.queryByText("Pronto")).toBeNull();
    expect(screen.queryByRole("option", { name: "Cozinha primeiro" })).toBeNull();
  });

  it("shows nothing in a unit without the queue, and a remembered order gives way to the usual one", async () => {
    window.localStorage.setItem("f4t-comandas-ordem", '"cozinha"');
    const chamadas = rede({
      "GET /cozinha/resumo": resumo({ usaFila: false, naoProntos: [], prontos: 0, comandas: [] }),
    });
    const { router } = await renderEm("/salao");
    await cartoes();
    await waitFor(() => expect(chamadas.some((c) => c.path === "/cozinha/resumo")).toBe(true));

    expect(screen.getByLabelText("Ordenar comandas")).toHaveValue("recentes");
    expect(menu()).toHaveAccessibleDescription("");
    expect(chamadas.some((c) => c.path === "/cozinha/fluxo")).toBe(false);
    act(() => larguraDaJanela(390));
    await act(() => router.navigate({ to: "/salao/mais" }));
    expect(screen.queryByText("Pedidos na cozinha e bar")).toBeNull();
  });
});
