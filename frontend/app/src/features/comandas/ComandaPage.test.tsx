import { formatBRL } from "@flow4tech/design-system";
import { onlineManager } from "@tanstack/react-query";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { enfileirarPagamento, lerFila } from "../fila/fila";
import { buscarProdutos } from "./cardapio";
import {
  adicionar,
  adicionarConfigurado,
  definirQuantidade,
  type ItemDaConta,
  type ItemEmPreparo,
  totalEmPreparo,
  ultimaRodada,
  unidades,
} from "./rodada";
import { uuidv7 } from "./uuid";

/** jsdom starts at 1024, the computer band; phone and tablet tests narrow it. */
function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
  larguraDaJanela(1024);
  Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  // The query library keeps its own global notion of being online (it listens to the same events): a test that went offline must not leave later tests paused.
  onlineManager.setOnline(true);
});

const PERMISSOES_DO_GARCOM = [
  "comanda:abrir",
  "comanda:ver",
  "comanda:lancar-item",
  "comanda:cancelar-item",
  "comanda:desfazer-rodada",
  "mesa:ver",
  "produto:ver",
];
const chopp = {
  id: "p1",
  categoriaId: "cat1",
  codigo: "CHOPP",
  nome: "Chopp 300ml",
  precoCentavos: 1250,
  moeda: "BRL",
  ativo: true,
  versao: 1,
};
const batata = {
  id: "p2",
  categoriaId: "cat2",
  codigo: "BATATA",
  nome: "Porção de batata",
  precoCentavos: 3490,
  moeda: "BRL",
  ativo: true,
  versao: 1,
};
const item = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  rodadaId: "r1",
  posicao: 1,
  produtoId: "p1",
  produtoNome: "Chopp 300ml",
  precoCentavos: 1250,
  quantidade: 2,
  observacao: null,
  estado: "lancado",
  motivoCancelamento: null,
  canceladoPor: null,
  canceladoEm: null,
  ...extra,
});
const comandaJson = {
  id: "c1",
  unidadeId: "u1",
  numero: 7,
  numeroTexto: "#7",
  identificacao: "Ana",
  mesaId: null,
  canal: "salao",
  garcomId: "g1",
  pessoas: null,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 2,
  abertaEm: new Date(Date.now() - 5 * 60_000).toISOString(),
};
const conta = (extra: Record<string, unknown> = {}) => ({
  consumoCentavos: 2500,
  taxaServicoCentavos: 250,
  totalCentavos: 2750,
  pagoCentavos: 0,
  saldoCentavos: 2750,
  taxaServicoRemovida: false,
  taxaServicoPercentual: 10,
  versao: 2,
  estado: "aberta",
  ...extra,
});

function rotas(extra: Record<string, unknown> = {}, itens: unknown[] = [item("i1")]) {
  return {
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: PERMISSOES_DO_GARCOM }),
    "GET /comandas": json([comandaJson]),
    "GET /comandas/c1/conta": json(conta()),
    "GET /comandas/c1/itens": json({ itens, consumoCentavos: 2500 }),
    "GET /cardapio/produtos": json([chopp, batata]),
    "GET /cardapio/categorias": json([
      { id: "cat1", nome: "Bebidas", ativa: true, versao: 1 },
      { id: "cat2", nome: "Porções", ativa: true, versao: 1 },
    ]),
    "GET /cardapio/produtos/frequentes": json([chopp]),
    "GET /cardapio/produtos/favoritos": json([]),
    "GET /cardapio/produtos/:id/grupos-opcao": json([]),
    ...extra,
  } as Record<string, Response | ((c: never) => Response | Promise<Response>)>;
}

async function abrir(extra: Record<string, unknown> = {}, itens?: unknown[]) {
  const chamadas = stubRede(rotas(extra, itens) as never);
  const r = await renderEm("/salao/comanda/c1");
  await screen.findByRole("heading", { level: 2, name: "Ana" });
  return { chamadas, ...r };
}

/** The connection and queue banner of the computer window (the one of the shell is hidden behind it). */
const avisoNaJanela = () =>
  within(
    within(screen.getByRole("dialog", { name: "Comanda aberta", hidden: true })).getByRole("group", {
      name: "Conexão e ações pendentes",
      hidden: true,
    }),
  );

const rodadaOk = (versao = 3) =>
  json(
    {
      id: "x",
      comandaId: "c1",
      enviadaEm: new Date().toISOString(),
      desfeitaEm: null,
      comandaVersao: versao,
      itens: [item("n1", { rodadaId: "x" })],
    },
    { status: 201 },
  );

describe("comanda screen layout", () => {
  it("shows the bill on top and the picker below: breadcrumb, total, badge, rows, search, tabs with Favoritos first, rows with price and +", async () => {
    await abrir();

    const cabecalho = screen.getByRole("heading", { level: 2, name: "Ana" }).closest("header") as HTMLElement;
    expect(cabecalho).toHaveTextContent("#7");
    expect(within(cabecalho).getByText("Aberta", { exact: true })).toBeVisible();
    expect(cabecalho.querySelector("strong")?.textContent).toBe(formatBRL(2500));
    expect(screen.getByRole("group", { name: "Total da conta" }).textContent).toBe(formatBRL(2750));
    expect(screen.getByRole("region", { name: "Comanda aberta" })).toContainElement(cabecalho);
    const conta_ = screen.getByRole("list", { name: "Itens da conta" });
    expect(within(conta_).getByText("Chopp 300ml")).toBeVisible();
    expect(conta_.textContent).toContain(formatBRL(2500));
    expect(screen.getByLabelText("Buscar produto")).toBeVisible();
    const abas = screen.getAllByRole("tab").map((t) => t.textContent);
    expect(abas).toEqual(["Favoritos", "Bebidas", "Porções"]);
    expect(screen.getByRole("tab", { name: "Favoritos" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("button", { name: "Adicionar Chopp 300ml" })).toBeVisible();
    expect(screen.getByText(/Serviço/).textContent).toContain(formatBRL(250));
  });

  it("starts on the first category when there are no frequent items yet", async () => {
    await abrir({ "GET /cardapio/produtos/frequentes": json([]) });

    expect(screen.getByRole("tab", { name: "Bebidas" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("button", { name: "Adicionar Chopp 300ml" })).toBeVisible();
  });

  it("shows a skeleton while loading and an error with retry", async () => {
    let falhar = true;
    stubRede(
      rotas({
        "GET /comandas/c1/conta": () => (falhar ? new Response(null, { status: 500 }) : json(conta())),
      }) as never,
    );
    await renderEm("/salao/comanda/c1");

    expect(await screen.findByText("Não foi possível carregar a comanda.")).toBeVisible();
    falhar = false;
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));

    expect(await screen.findByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
  });

  it("says so when the comanda is not open or not the waiter's", async () => {
    stubRede(rotas({ "GET /comandas": json([]) }) as never);
    await renderEm("/salao/comanda/c1");

    expect(await screen.findByText("Esta comanda não está mais aberta ou não é sua.")).toBeVisible();
  });
});

describe("staging and the round bar", () => {
  it("stages with one tap, raises with the next, and the round bar says what is not sent", async () => {
    await abrir();
    expect(screen.queryByRole("region", { name: "Rodada não enviada" })).toBeNull();

    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    const barra = screen.getByRole("region", { name: "Rodada não enviada" });
    expect(barra).toHaveTextContent("1 item não enviado");
    expect(barra.textContent).toContain(formatBRL(1250));
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));

    expect(barra).toHaveTextContent("2 itens não enviados");
    expect(within(screen.getByRole("region", { name: "Cardápio" })).getByText("2×")).toBeVisible();
    expect(screen.getByRole("group", { name: "Chopp 300ml" })).toHaveTextContent("2");
    expect(screen.getByRole("button", { name: /^Enviar 2 itens/ })).toHaveAttribute("data-variant", "primary");
  });

  it("changes the staged quantity with the stepper and drops the line at zero", async () => {
    await abrir();
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));

    await userEvent.click(screen.getByRole("button", { name: "Aumentar Chopp 300ml" }));
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("2 itens");
    await userEvent.click(screen.getByRole("button", { name: "Diminuir Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: "Diminuir Chopp 300ml" }));

    expect(screen.queryByRole("region", { name: "Rodada não enviada" })).toBeNull();
    expect(screen.queryByRole("group", { name: "Chopp 300ml" })).toBeNull();
  });

  it("searches by name or code, across categories, and says so when nothing matches", async () => {
    await abrir();
    const busca = screen.getByLabelText("Buscar produto");

    await userEvent.type(busca, "batata");
    expect(screen.getByRole("button", { name: "Adicionar Porção de batata" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Adicionar Chopp 300ml" })).toBeNull();
    await userEvent.clear(busca);
    await userEvent.type(busca, "xyz");

    expect(screen.getByText("Nada com “xyz”. Tente o código do produto.")).toBeVisible();
  });
});

describe("sending a round", () => {
  async function prepararEnvio(extra: Record<string, unknown> = {}) {
    const r = await abrir(extra);
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: /^Enviar/ }));
    const folha = await screen.findByRole("dialog", { name: "Enviar rodada" });
    return { ...r, folha };
  }

  it("opens the send sheet with the itemized round, then sends with the client round id and the comanda version", async () => {
    const { chamadas, folha } = await prepararEnvio({ "POST /comandas/c1/rodadas": rodadaOk() });
    expect(folha).toHaveAccessibleDescription("Vai para a cozinha e o bar. Você pode desfazer por 8 segundos.");
    const itens = within(folha).getByRole("list", { name: "Itens da rodada" });
    expect(itens).toHaveTextContent("2×");
    expect(itens.textContent).toContain(formatBRL(2500));

    await userEvent.click(within(folha).getByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByText("Rodada enviada", { exact: false })).toBeVisible();
    const post = chamadas.find((c) => c.path === "/comandas/c1/rodadas" && c.method === "POST")!;
    expect(post.body).toMatchObject({ versao: 2, itens: [{ produtoId: "p1", quantidade: 2, observacao: null }] });
    expect((post.body as { rodadaId: string }).rodadaId).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/,
    );
    expect(screen.queryByRole("region", { name: "Rodada não enviada" })).toBeNull();
    expect(screen.queryByRole("dialog", { name: "Enviar rodada" })).toBeNull();
  });

  it("puts the round in the visible queue when the server fails, and a retry sends the very same round id", async () => {
    let tentativa = 0;
    const { chamadas, folha } = await prepararEnvio({
      "POST /comandas/c1/rodadas": () => {
        // The screen's own attempt and the queue's first attempt both meet the failing server; the third goes through.
        tentativa += 1;
        return tentativa <= 2 ? new Response(null, { status: 500 }) : rodadaOk();
      },
    });

    await userEvent.click(within(folha).getByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByText(/A rodada ficou na fila/)).toBeVisible();
    expect(screen.queryByRole("region", { name: "Rodada não enviada" })).toBeNull();
    // The window covers the banner of the shell: the queue opens inside the window, without closing it.
    const resumo = await screen.findByRole("button", { name: /1 ação pendente/ });
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toContainElement(resumo);
    await userEvent.click(resumo);
    const fila = screen.getByRole("list", { name: "Ações pendentes" });
    expect(fila).toHaveTextContent("Rodada · #7");
    expect(fila).toHaveTextContent("2 itens");
    await userEvent.click(within(fila).getByRole("button", { name: "Tentar agora" }));

    await vi.waitFor(() => expect(screen.queryByRole("button", { name: /1 ação pendente/ })).toBeNull());
    const ids = chamadas
      .filter((c) => c.path === "/comandas/c1/rodadas" && c.method === "POST")
      .map((c) => (c.body as { rodadaId: string }).rodadaId);
    expect(ids).toHaveLength(3);
    expect(new Set(ids).size).toBe(1);
  });

  it("with an earlier action of the same comanda waiting in the queue, a new round goes behind it even with signal", async () => {
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    const { chamadas } = await abrir();
    enfileirarPagamento({
      pagamentoId: "pag-1",
      comandaId: "c1",
      recebidoCentavos: 1000,
      titulo: "Recebimento · Ana",
      detalhe: "Dinheiro",
    });
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: /^Enviar/ }));
    const folha = await screen.findByRole("dialog", { name: "Enviar rodada" });

    await userEvent.click(within(folha).getByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByText(/entrou atrás delas/)).toBeVisible();
    expect(chamadas.filter((c) => c.path === "/comandas/c1/rodadas" && c.method === "POST")).toHaveLength(0);
    expect(lerFila().map((a) => a.tipo)).toEqual(["pagamento", "rodada"]);
  });

  it("puts the round in the queue when the request cannot reach the server at all", async () => {
    const { folha } = await prepararEnvio({
      "POST /comandas/c1/rodadas": () => Promise.reject(new TypeError("network")) as never,
    });

    await userEvent.click(within(folha).getByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByText(/A rodada ficou na fila/)).toBeVisible();
    expect(await avisoNaJanela().findByRole("button", { name: /1 ação pendente/, hidden: true })).toBeInTheDocument();
  });

  it("keeps working offline: the round goes to the queue without calling the server, with the notice that nothing is lost", async () => {
    const { chamadas } = await abrir();
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    await act(async () => {
      window.dispatchEvent(new Event("offline"));
    });
    const antes = chamadas.length;

    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: /^Enviar/ }));
    await userEvent.click(await screen.findByRole("button", { name: "Enviar agora" }));

    await waitFor(() => expect(avisoNaJanela().getByText("Sem conexão")).toBeVisible());
    expect(avisoNaJanela().getByText(/Você pode seguir lançando\. Nada se perde\.$/)).toBeVisible();
    expect(avisoNaJanela().getByRole("button", { name: /1 ação pendente/ })).toBeVisible();
    expect(chamadas.slice(antes).filter((c) => c.method === "POST")).toHaveLength(0);
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  });

  it("tells a stale version without blocking, refreshes the bill and keeps what is staged", async () => {
    let contaVersao = 2;
    const { folha } = await prepararEnvio({
      "GET /comandas/c1/conta": () => json(conta({ versao: contaVersao, totalCentavos: 6000 })),
      "POST /comandas/c1/rodadas": () => {
        contaVersao = 5;
        return json({ codigo: "versao-desatualizada", versaoAtual: 5 }, { status: 409 });
      },
    });

    await userEvent.click(within(folha).getByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByText(/foi alterada em outro aparelho/)).toBeVisible();
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("2 itens");
    expect((await screen.findByRole("group", { name: "Total da conta" })).textContent).toBe(formatBRL(6000));
  });

  it("shows favorites and most sold on top, each once, and the first category after them", async () => {
    await abrir({
      "GET /cardapio/produtos/favoritos": json([batata]),
      "GET /cardapio/produtos/frequentes": json([chopp, batata]),
    });

    expect(await screen.findByRole("heading", { level: 3, name: "Seus favoritos" })).toBeVisible();
    expect(screen.getByRole("heading", { level: 3, name: "Mais vendidos" })).toBeVisible();
    // The favorite is not repeated in the most sold list.
    expect(screen.getAllByRole("button", { name: "Adicionar Porção de batata" })).toHaveLength(1);
    expect(screen.getAllByRole("button", { name: "Adicionar Chopp 300ml" })).toHaveLength(1);
  });

  it("asks the server to search, shows its order (exact code first) and launches an exact code on Enter", async () => {
    const { chamadas } = await abrir({
      "GET /cardapio/produtos/busca": json([batata, chopp]),
    });

    await userEvent.type(screen.getByLabelText("Buscar produto"), "batata");

    await vi.waitFor(() => expect(chamadas.some((c) => c.path === "/cardapio/produtos/busca")).toBe(true), {
      timeout: 4000,
    });
    // The list first shows what was already there and then the server's order: wait for the final list instead of reading the first one that appears.
    await vi.waitFor(
      () =>
        expect(screen.getAllByRole("button", { name: /^Adicionar / }).map((b) => b.getAttribute("aria-label"))).toEqual(
          ["Adicionar Porção de batata", "Adicionar Chopp 300ml"],
        ),
      { timeout: 4000 },
    );

    await userEvent.clear(screen.getByLabelText("Buscar produto"));
    await userEvent.type(screen.getByLabelText("Buscar produto"), "chopp{Enter}");
    // The exact code goes straight into the round and the field is clear for the next code.
    expect(await screen.findByRole("group", { name: "Chopp 300ml" })).toBeVisible();
    expect(screen.getByLabelText("Buscar produto")).toHaveValue("");
  });

  it("quick launch on the computer: '3 chopp' + Enter stages 3 through the same path, Enter on the empty field sends them with no sheet", async () => {
    // Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web (the dialog search, "3 chope" + Enter).
    const { chamadas } = await abrir({ "POST /comandas/c1/rodadas": rodadaOk() });
    const campo = screen.getByLabelText("Buscar produto");
    expect(campo).toHaveFocus();

    await userEvent.type(campo, "3 chopp");
    expect(screen.getByText("Enter adiciona 3× Chopp 300ml. Setas escolhem outro.")).toBeVisible();
    await userEvent.type(campo, "{Enter}");

    expect(await screen.findByRole("group", { name: "Chopp 300ml" })).toBeVisible();
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("3 itens não enviados");
    expect(campo).toHaveValue("");

    await userEvent.type(campo, "{Enter}");

    expect(await screen.findByText("Rodada enviada", { exact: false })).toBeVisible();
    expect(screen.queryByRole("dialog", { name: "Enviar rodada" })).toBeNull();
    expect(chamadas.find((c) => c.path === "/comandas/c1/rodadas" && c.method === "POST")?.body).toMatchObject({
      itens: [{ produtoId: "p1", quantidade: 3 }],
    });
  });

  /** A POST of a round that answers only when the test says so. */
  function envioPreso() {
    let responder: (resposta: Response | Error) => void = () => undefined;
    const rota = () =>
      new Promise<Response>((resolver, recusar) => {
        responder = (r) => (r instanceof Error ? recusar(r) : resolver(r));
      });
    return { rota, responder: (r: Response | Error) => act(async () => responder(r)) };
  }

  it.each([
    ["accepted", () => rodadaOk()],
    ["queued", () => new TypeError("network")],
  ])("keeps what is staged while a round is in flight and then %s", async (_, resposta) => {
    const preso = envioPreso();
    const { chamadas } = await abrir({ "POST /comandas/c1/rodadas": preso.rota });
    const campo = screen.getByLabelText("Buscar produto");
    await userEvent.type(campo, "2 chopp{Enter}");
    await screen.findByRole("group", { name: "Chopp 300ml" });
    await userEvent.type(campo, "{Enter}");
    await vi.waitFor(() => expect(chamadas.some((c) => c.method === "POST" && c.path.endsWith("/rodadas"))).toBe(true));

    await userEvent.type(campo, "batata{Enter}");
    await screen.findByRole("group", { name: "Porção de batata" });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await preso.responder(resposta());

    const preparo = await screen.findByRole("list", { name: "Nova rodada" });
    await vi.waitFor(() => expect(screen.getByRole("group", { name: "Chopp 300ml" })).toHaveTextContent("1"));
    expect(within(preparo).getAllByRole("listitem")).toHaveLength(2);
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("2 itens não enviados");
    const enviada = chamadas.find((c) => c.method === "POST" && c.path.endsWith("/rodadas"))?.body;
    expect(enviada).toMatchObject({ itens: [{ produtoId: "p1", quantidade: 2 }] });
  });

  it("Enter on the empty field with nothing staged sends nothing", async () => {
    const { chamadas } = await abrir();

    await userEvent.type(screen.getByLabelText("Buscar produto"), "{Enter}");

    expect(chamadas.filter((c) => c.path.startsWith("/comandas") && c.method === "POST")).toHaveLength(0);
    expect(screen.queryByRole("dialog", { name: "Enviar rodada" })).toBeNull();
  });

  it("a send by Enter that the server refuses tells why in the send sheet and keeps the round", async () => {
    await abrir({
      "POST /comandas/c1/rodadas": json({ codigo: "produto-inativo", versaoAtual: null }, { status: 409 }),
    });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));

    await userEvent.type(screen.getByLabelText("Buscar produto"), "{Enter}");

    const folha = await screen.findByRole("dialog", { name: "Enviar rodada" });
    expect(folha).toHaveTextContent("Um dos itens não está mais disponível. Volte e retire-o da rodada.");
    await userEvent.click(within(folha).getByRole("button", { name: "Voltar" }));
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("1 item não enviado");
  });

  it("arrows choose among the results and Enter adds the chosen one", async () => {
    await abrir();
    const campo = screen.getByLabelText("Buscar produto");

    // "p" is in both names; the one that starts with it comes first, and stays chosen until an arrow moves.
    await userEvent.type(campo, "p");
    const antes = screen.getByText(/^Enter adiciona 1× /).textContent;
    await userEvent.type(campo, "{ArrowDown}");
    expect(screen.getByText(/^Enter adiciona 1× /).textContent).not.toBe(antes);
    await userEvent.type(campo, "{ArrowUp}");
    expect(screen.getByText(/^Enter adiciona 1× /).textContent).toBe(antes);
    await userEvent.type(campo, "{ArrowUp}{Enter}");

    // Two results: one step up from the first wraps to the last.
    expect(antes).toContain("Porção de batata");
    expect(await screen.findByRole("group", { name: "Chopp 300ml" })).toBeVisible();
    expect(screen.queryByRole("group", { name: "Porção de batata" })).toBeNull();
  });

  it("Descartar drops the staged round and sends nothing", async () => {
    const { chamadas } = await abrir();
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));

    await userEvent.click(screen.getByRole("button", { name: "Descartar" }));

    expect(screen.queryByRole("region", { name: "Rodada não enviada" })).toBeNull();
    expect(screen.getByText("Nada para enviar")).toBeVisible();
    expect(chamadas.some((c) => c.path === "/comandas/c1/rodadas")).toBe(false);
  });

  it("does not quick launch on the phone: '3 chopp' + Enter stages nothing", async () => {
    larguraDaJanela(390);
    await abrir();

    await userEvent.type(screen.getByLabelText("Buscar produto"), "3 chopp{Enter}");

    expect(screen.queryByRole("group", { name: "Chopp 300ml" })).toBeNull();
  });

  it("keeps searching on the loaded menu when the server cannot answer", async () => {
    await abrir({ "GET /cardapio/produtos/busca": () => new Response(null, { status: 500 }) });

    await userEvent.type(screen.getByLabelText("Buscar produto"), "batata");

    expect(await screen.findByRole("button", { name: "Adicionar Porção de batata" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Adicionar Chopp 300ml" })).toBeNull();
  });

  it("switches the search field to the numeric keypad for a short code on the phone; the computer has the keyboard", async () => {
    const computador = await abrir();
    expect(screen.queryByRole("button", { name: "123, teclado numérico para o código" })).toBeNull();
    computador.unmount();

    larguraDaJanela(390);
    await abrir();
    const campo = screen.getByLabelText("Buscar produto");
    expect(campo).toHaveAttribute("inputmode", "search");

    await userEvent.click(screen.getByRole("button", { name: "123, teclado numérico para o código" }));

    expect(campo).toHaveAttribute("inputmode", "numeric");
  });
});

const itemDaRodada = (id: string, rodadaId: string, extra: Record<string, unknown> = {}) =>
  item(id, { rodadaId, ...extra });
const repetida = (ignorados: unknown[] = [], versao = 3) =>
  json(
    {
      rodada: {
        id: "x",
        comandaId: "c1",
        enviadaEm: new Date().toISOString(),
        desfeitaEm: null,
        comandaVersao: versao,
        itens: [item("n1", { rodadaId: "x" })],
      },
      ignorados,
    },
    { status: 201 },
  );

describe("repeat the last round", () => {
  const duasRodadas = [
    itemDaRodada("i1", "r1"),
    itemDaRodada("i2", "r2", { produtoId: "p2", produtoNome: "Porção de batata", precoCentavos: 3490, quantidade: 1 }),
  ];

  async function abrirRepetir(extra: Record<string, unknown> = {}, itens: unknown[] = duasRodadas) {
    const r = await abrir(extra, itens);
    await userEvent.click(screen.getByRole("button", { name: "Repetir última rodada" }));
    const folha = await screen.findByRole("dialog", { name: "Repetir última rodada" });
    return { ...r, folha };
  }

  it("previews the last round in two taps: opening lists what goes with today's prices, confirming sends it and offers the undo", async () => {
    const { chamadas, folha } = await abrirRepetir({ "POST /comandas/c1/rodadas/repetir": repetida() });

    const vai = within(folha).getByRole("list", { name: "Itens que vão na rodada" });
    expect(vai).toHaveTextContent("1×");
    expect(vai).toHaveTextContent("Porção de batata");
    expect(vai).not.toHaveTextContent("Chopp 300ml");
    expect((folha.textContent ?? "").replace(/\s/g, " ")).toContain(formatBRL(3490).replace(/\s/g, " "));

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    const envio = chamadas.find((c) => c.path === "/comandas/c1/rodadas/repetir");
    expect(envio?.body).toMatchObject({ versao: 2 });
    expect(String((envio?.body as { rodadaId?: string } | undefined)?.rodadaId)).toMatch(/^[0-9a-f-]{36}$/);
    expect(await screen.findByText("Rodada enviada")).toBeVisible();
    expect(screen.getByRole("button", { name: "Desfazer" })).toBeVisible();
    expect(screen.queryByRole("dialog", { name: "Repetir última rodada" })).toBeNull();
  });

  it("lists what will not go because the product is gone, and says what the server left out after sending", async () => {
    const { folha } = await abrirRepetir(
      {
        "GET /cardapio/produtos": json([chopp, { ...batata, indisponivel: true }]),
        "POST /comandas/c1/rodadas/repetir": repetida([
          { produtoId: "p1", produtoNome: "Chopp 300ml", quantidade: 2, motivo: "opcao-inativa" },
        ]),
      },
      [
        itemDaRodada("i1", "r1"),
        itemDaRodada("i2", "r1", { produtoId: "p2", produtoNome: "Porção de batata", quantidade: 1 }),
      ],
    );

    const fora = within(folha).getByRole("group", { name: "Itens que não entram" });
    expect(fora).toHaveTextContent("Porção de batata");
    expect(fora).toHaveTextContent("Acabou ou saiu do cardápio");

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(await screen.findByText("Não entraram: 2× Chopp 300ml (um adicional não está disponível).")).toBeVisible();
  });

  it("cannot send when nothing of the last round is available", async () => {
    const { folha } = await abrirRepetir({
      "GET /cardapio/produtos": json([
        { ...chopp, indisponivel: true },
        { ...batata, indisponivel: true },
      ]),
    });

    expect(folha).toHaveTextContent("Nenhum item da última rodada está disponível agora.");
    expect(within(folha).getByRole("button", { name: "Repetir agora" })).toBeDisabled();
  });

  it("keeps the sheet open and says why when the server finds nothing to repeat (409)", async () => {
    const { folha } = await abrirRepetir({
      "POST /comandas/c1/rodadas/repetir": json(
        {
          codigo: "nada-para-repetir",
          versaoAtual: null,
          ignorados: [{ produtoId: "p2", produtoNome: "Porção de batata", quantidade: 1, motivo: "produto-inativo" }],
        },
        { status: 409 },
      ),
    });

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(
      await within(folha).findByText(
        /Nenhum item da última rodada está disponível agora\. Não entraram: 1× Porção de batata/,
      ),
    ).toBeVisible();
    expect(screen.getByRole("dialog", { name: "Repetir última rodada" })).toBeVisible();
  });

  it("refreshes the bill and keeps the sheet when another device changed the comanda (409 conflict)", async () => {
    const { folha, chamadas } = await abrirRepetir({
      "POST /comandas/c1/rodadas/repetir": json(
        { codigo: "versao-desatualizada", versaoAtual: 5, ignorados: [] },
        { status: 409 },
      ),
    });

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(await within(folha).findByText(/foi alterada em outro aparelho/)).toBeVisible();
    await vi.waitFor(() => expect(chamadas.filter((c) => c.path === "/comandas/c1/itens").length).toBeGreaterThan(1));
  });

  it("says so when the caller may not launch (403, no reason given)", async () => {
    const { folha } = await abrirRepetir({ "POST /comandas/c1/rodadas/repetir": new Response(null, { status: 403 }) });

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(await within(folha).findByText("Você não tem permissão para lançar itens.")).toBeVisible();
  });

  it("queues the repeat under the same id when there is no signal, and the queue sends it later", async () => {
    const { folha, chamadas } = await abrirRepetir({ "POST /comandas/c1/rodadas/repetir": repetida() });
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(await screen.findByText(/A repetição ficou na fila/)).toBeVisible();
    const fila = lerFila();
    expect(fila).toHaveLength(1);
    expect(fila[0]).toMatchObject({ tipo: "repeticao", comandaId: "c1", estado: "pendente" });
    expect(chamadas.some((c) => c.path === "/comandas/c1/rodadas/repetir")).toBe(false);
    // With an action of this comanda waiting, a second repeat is not offered (the "last round" must not drift while it waits).
    expect(screen.getByRole("button", { name: "Repetir última rodada" })).toBeDisabled();
    expect(screen.getByText(/Há ações desta comanda na fila/)).toBeVisible();
  });

  it("queues the repeat when the server fails (500) instead of losing it", async () => {
    const { folha } = await abrirRepetir({ "POST /comandas/c1/rodadas/repetir": new Response(null, { status: 503 }) });

    await userEvent.click(within(folha).getByRole("button", { name: "Repetir agora" }));

    expect(await screen.findByText(/A repetição ficou na fila/)).toBeVisible();
    expect(lerFila()[0]).toMatchObject({ tipo: "repeticao" });
  });
});

describe("last time at this table", () => {
  const mesa = { ...comandaJson, mesaId: "m1", identificacao: "6" };
  const ultimaVez = {
    comandaId: "c0",
    numero: 3,
    numeroTexto: "#3",
    fechadaEm: new Date(Date.now() - 2 * 86_400_000).toISOString(),
    itens: [
      item("u1", { rodadaId: "ra", quantidade: 2 }),
      item("u2", {
        rodadaId: "ra",
        produtoId: "p2",
        produtoNome: "Porção de batata",
        precoCentavos: 3490,
        quantidade: 1,
      }),
    ],
  };
  const permissoes = [...PERMISSOES_DO_GARCOM];

  async function abrirNaMesa(extra: Record<string, unknown>) {
    const chamadas = stubRede(rotas({ "GET /comandas": json([mesa]), ...extra }) as never);
    await renderEm("/salao/comanda/c1");
    await screen.findByRole("heading", { level: 2, name: "Mesa 6" });
    return { chamadas };
  }

  it("shows the card with the items and when the bill closed, and Adicionar tudo stages them", async () => {
    await abrirNaMesa({
      "GET /mesas/m1/ultima-vez": json(ultimaVez),
      "GET /sessao/permissoes": json({ permissoes }),
    });

    const cartao = await screen.findByRole("region", { name: "Última vez nesta mesa" });
    expect(cartao).toHaveTextContent("2× Chopp 300ml, 1× Porção de batata");
    expect(cartao).toHaveTextContent("#3 · fechada há 2 dias");

    await userEvent.click(within(cartao).getByRole("button", { name: "Adicionar tudo da última vez nesta mesa" }));

    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("3 itens não enviados");
    expect(screen.queryByRole("region", { name: "Última vez nesta mesa" })).toBeNull();
  });

  it("names what is no longer available instead of dropping it silently", async () => {
    await abrirNaMesa({
      "GET /cardapio/produtos": json([chopp, { ...batata, indisponivel: true }]),
      "GET /mesas/m1/ultima-vez": json(ultimaVez),
    });

    await userEvent.click(await screen.findByRole("button", { name: "Adicionar tudo da última vez nesta mesa" }));

    expect(screen.getByText("Não entraram (acabou ou saiu do cardápio): 1× Porção de batata.")).toBeVisible();
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("2 itens não enviados");
  });

  it("does not appear when the server has no history for the table", async () => {
    const { chamadas } = await abrirNaMesa({
      "GET /mesas/m1/ultima-vez": json({
        comandaId: null,
        numero: null,
        numeroTexto: null,
        fechadaEm: null,
        itens: [],
      }),
    });

    await vi.waitFor(() => expect(chamadas.some((c) => c.path === "/mesas/m1/ultima-vez")).toBe(true));
    expect(screen.queryByRole("region", { name: "Última vez nesta mesa" })).toBeNull();
  });

  it("is not asked for at all on a comanda without a table", async () => {
    const { chamadas } = await abrir();

    expect(chamadas.some((c) => c.path.includes("ultima-vez"))).toBe(false);
    expect(screen.queryByRole("region", { name: "Última vez nesta mesa" })).toBeNull();
  });
});

describe("undo", () => {
  async function enviarUmChopp(extra: Record<string, unknown>) {
    const chamadas = stubRede(rotas({ "POST /comandas/c1/rodadas": rodadaOk(3), ...extra }) as never);
    await renderEm("/salao/comanda/c1");
    await screen.findByRole("heading", { level: 2, name: "Ana" });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: /^Enviar/ }));
    await userEvent.click(await screen.findByRole("button", { name: "Enviar agora" }));
    const toast = (await screen.findByText("Rodada enviada", { exact: false })).closest(
      '[role="status"]',
    ) as HTMLElement;
    return { chamadas, toast };
  }

  it("offers the undo for eight seconds and undoes the round carrying the version the send answered", async () => {
    const { chamadas, toast } = await enviarUmChopp({
      "POST /comandas/c1/rodadas/:id/desfazer": json({
        id: "x",
        comandaId: "c1",
        enviadaEm: new Date().toISOString(),
        desfeitaEm: new Date().toISOString(),
        comandaVersao: 4,
        itens: [],
      }),
    });
    expect(toast).toHaveTextContent("(8 s)");

    await userEvent.click(within(toast).getByRole("button", { name: "Desfazer" }));

    expect(await screen.findByText("Rodada desfeita. Os itens saíram da conta.")).toBeVisible();
    const enviada = chamadas.find((c) => c.path === "/comandas/c1/rodadas" && c.method === "POST")!;
    const desfazer = chamadas.find((c) => c.path.endsWith("/desfazer"))!;
    expect(desfazer.path).toBe(`/comandas/c1/rodadas/${(enviada.body as { rodadaId: string }).rodadaId}/desfazer`);
    expect(desfazer.body).toEqual({ versao: 3 });
    expect(screen.queryByRole("button", { name: "Desfazer" })).toBeNull();
  });

  it("removes the action when the window ends", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    const { toast } = await enviarUmChopp({});
    expect(within(toast).getByRole("button", { name: "Desfazer" })).toBeEnabled();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(8500);
    });

    expect(screen.queryByRole("button", { name: "Desfazer" })).toBeNull();
  });

  it("says the time is over when the server refuses the undo", async () => {
    const { toast } = await enviarUmChopp({
      "POST /comandas/c1/rodadas/:id/desfazer": json({ codigo: "janela-expirada", versaoAtual: null }, { status: 409 }),
    });

    await userEvent.click(within(toast).getByRole("button", { name: "Desfazer" }));

    expect(await screen.findByText("Passou o prazo para desfazer a rodada.")).toBeVisible();
  });

  it("has no undo for a caller without the permission", async () => {
    stubRede(
      rotas({
        "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "comanda:lancar-item", "produto:ver"] }),
        "POST /comandas/c1/rodadas": rodadaOk(3),
      }) as never,
    );
    await renderEm("/salao/comanda/c1");
    await screen.findByRole("heading", { level: 2, name: "Ana" });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: /^Enviar/ }));
    await userEvent.click(await screen.findByRole("button", { name: "Enviar agora" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog", { name: "Enviar rodada" })).toBeNull());
    expect(screen.queryByRole("button", { name: "Desfazer" })).toBeNull();
  });
});

describe("cancelling an item", () => {
  const MOTIVO = "Motivo (obrigatório, fica no registro)";

  /** The default window of these tests is the computer: the cancel is a box under the bill. */
  async function abrirCancelar(extra: Record<string, unknown> = {}) {
    const r = await abrir(extra);
    await userEvent.click(screen.getByRole("button", { name: "Cancelar Chopp 300ml" }));
    return { ...r, caixa: await screen.findByRole("group", { name: "Cancelar item" }) };
  }

  const escolher = (caixa: HTMLElement, motivo: string) =>
    userEvent.selectOptions(within(caixa).getByLabelText(MOTIVO), motivo);

  it("asks for a reason from the standard list and keeps the button off until there is one", async () => {
    const { caixa } = await abrirCancelar();

    expect(caixa).toHaveTextContent("Cancelar 2× Chopp 300ml");
    expect(within(caixa).getByLabelText(MOTIVO)).toHaveFocus();
    expect(
      within(caixa)
        .getAllByRole("option")
        .map((o) => o.textContent),
    ).toEqual(["Selecione um motivo", "Cliente desistiu", "Erro de lançamento", "Item indisponível", "Outro"]);
    expect(within(caixa).getByRole("button", { name: "Confirmar cancelamento" })).toBeDisabled();
    await escolher(caixa, "Item indisponível");
    expect(within(caixa).getByRole("button", { name: "Confirmar cancelamento" })).toBeEnabled();
  });

  it("Escape and Voltar close only the box and give the focus back to the line", async () => {
    const { router } = await abrirCancelar();

    await userEvent.keyboard("{Escape}");

    expect(screen.queryByRole("group", { name: "Cancelar item" })).toBeNull();
    expect(router.state.location.pathname).toBe("/salao/comanda/c1");
    const linha = screen.getByRole("button", { name: "Cancelar Chopp 300ml" });
    await vi.waitFor(() => expect(linha).toHaveFocus());

    await userEvent.click(linha);
    await userEvent.click(
      within(screen.getByRole("group", { name: "Cancelar item" })).getByRole("button", { name: "Voltar" }),
    );

    expect(screen.queryByRole("group", { name: "Cancelar item" })).toBeNull();
    await vi.waitFor(() => expect(linha).toHaveFocus());
  });

  it("on the phone it is a sheet with the reasons stacked", async () => {
    larguraDaJanela(390);
    await abrir();
    await userEvent.click(screen.getByRole("button", { name: "Cancelar Chopp 300ml" }));
    const folha = await screen.findByRole("dialog", { name: "Cancelar 2× Chopp 300ml?" });

    expect(
      within(folha)
        .getAllByRole("radio")
        .map((r) => r.getAttribute("value")),
    ).toEqual(["cliente-desistiu", "erro-de-lancamento", "item-indisponivel", "outro"]);
    expect(within(folha).getByRole("button", { name: "Cancelar item" })).toBeDisabled();
    await userEvent.click(within(folha).getByRole("radio", { name: "Item indisponível" }));
    expect(within(folha).getByRole("button", { name: "Cancelar item" })).toBeEnabled();
    await userEvent.click(within(folha).getByRole("button", { name: "Manter item" }));

    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("sends the code, the version and the free text of Outro, and the item leaves the bill", async () => {
    let cancelado = false;
    const { chamadas, caixa } = await abrirCancelar({
      "GET /comandas/c1/itens": () =>
        json({ itens: cancelado ? [item("i1", { estado: "cancelado" })] : [item("i1")], consumoCentavos: 0 }),
      "POST /comandas/c1/itens/i1/cancelar": () => {
        cancelado = true;
        return json({ item: item("i1", { estado: "cancelado" }), comandaVersao: 3 });
      },
    });
    await escolher(caixa, "Outro");
    expect(within(caixa).getByRole("button", { name: "Confirmar cancelamento" })).toBeDisabled();
    await userEvent.type(within(caixa).getByLabelText("Qual o motivo?"), "cliente trocou de mesa");
    await userEvent.click(within(caixa).getByRole("button", { name: "Confirmar cancelamento" }));

    await vi.waitFor(() => expect(screen.queryByRole("group", { name: "Cancelar item" })).toBeNull());
    expect(chamadas.find((c) => c.path === "/comandas/c1/itens/i1/cancelar")?.body).toEqual({
      versao: 2,
      motivo: "outro",
      texto: "cliente trocou de mesa",
    });
    await vi.waitFor(() => expect(screen.queryByRole("button", { name: "Cancelar Chopp 300ml" })).toBeNull());
  });

  it("with an earlier action of the comanda waiting in the queue, the cancel goes behind it and nothing is sent now", async () => {
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    const { chamadas } = await abrir();
    enfileirarPagamento({
      pagamentoId: "pag-1",
      comandaId: "c1",
      recebidoCentavos: 500,
      titulo: "Recebimento",
      detalhe: "d",
    });
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
    await userEvent.click(screen.getByRole("button", { name: "Cancelar Chopp 300ml" }));
    const caixa = await screen.findByRole("group", { name: "Cancelar item" });
    await escolher(caixa, "Item indisponível");

    await userEvent.click(within(caixa).getByRole("button", { name: "Confirmar cancelamento" }));

    expect(await screen.findByText(/cancelamento entrou atrás delas/)).toBeVisible();
    expect(chamadas.filter((c) => c.path.endsWith("/cancelar"))).toHaveLength(0);
    expect(lerFila().map((a) => a.tipo)).toEqual(["pagamento", "cancelamento"]);
  });

  it("keeps the sheet open and says why when the item was already paid", async () => {
    const { caixa } = await abrirCancelar({
      "POST /comandas/c1/itens/i1/cancelar": json({ codigo: "valor-ja-recebido", versaoAtual: null }, { status: 409 }),
    });
    await escolher(caixa, "Cliente desistiu");

    await userEvent.click(within(caixa).getByRole("button", { name: "Confirmar cancelamento" }));

    expect(await within(caixa).findByText("Este item já foi pago na conta e não pode ser cancelado.")).toBeVisible();
  });

  it("another line's box starts without the last refusal, and no line takes over while a cancel is in flight", async () => {
    const RECUSA = "Este item já foi pago na conta e não pode ser cancelado.";
    const recusado = () => json({ codigo: "valor-ja-recebido", versaoAtual: null }, { status: 409 });
    let responder: (r: Response) => void = () => undefined;
    await abrir(
      {
        "POST /comandas/c1/itens/i1/cancelar": recusado,
        "POST /comandas/c1/itens/i2/cancelar": () =>
          new Promise<Response>((resolver) => {
            responder = resolver;
          }),
      },
      [item("i1"), item("i2", { produtoId: "p2", produtoNome: "Porção de batata" })],
    );
    const linha = (nome: string) => screen.getByRole("button", { name: `Cancelar ${nome}` });
    const caixa = () => screen.getByRole("group", { name: "Cancelar item" });
    await userEvent.click(linha("Chopp 300ml"));
    await escolher(caixa(), "Cliente desistiu");
    await userEvent.click(within(caixa()).getByRole("button", { name: "Confirmar cancelamento" }));
    expect(await within(caixa()).findByText(RECUSA)).toBeVisible();

    await userEvent.click(linha("Porção de batata"));

    expect(caixa()).toHaveTextContent("Cancelar 2× Porção de batata");
    expect(screen.queryByText(RECUSA)).toBeNull();

    await escolher(caixa(), "Cliente desistiu");
    await userEvent.click(within(caixa()).getByRole("button", { name: "Confirmar cancelamento" }));
    await userEvent.click(linha("Chopp 300ml"));

    expect(caixa()).toHaveTextContent("Cancelar 2× Porção de batata");
    responder(recusado());
    expect(await within(caixa()).findByText(RECUSA)).toBeVisible();
    expect(caixa()).toHaveTextContent("Porção de batata");
  });
});

describe("the window of the computer (ADR-022)", () => {
  const escurecido = () => document.querySelector(".f4-scrim") as HTMLElement;
  /** The dialog starts listening for outside presses one tick after it opens. */
  const umInstante = () => new Promise((r) => setTimeout(r, 20));

  it("closes with Escape when the search is empty and nothing is staged", async () => {
    const { router } = await abrir();
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeVisible();

    await userEvent.keyboard("{Escape}");

    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("keeps a typed search and a staged round from Escape and from a press outside; Fechar still closes", async () => {
    const { router } = await abrir();
    const campo = screen.getByLabelText("Buscar produto");

    await userEvent.type(campo, "xyz{Escape}");
    expect(campo).toHaveValue("");
    expect(router.state.location.pathname).toBe("/salao/comanda/c1");
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    campo.focus();
    await userEvent.keyboard("{Escape}");
    await umInstante();
    await userEvent.click(escurecido(), { pointerEventsCheck: 0 });
    await umInstante();
    expect(router.state.location.pathname).toBe("/salao/comanda/c1");
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Fechar" }));

    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
  });

  it("closes with a press outside when nothing is staged", async () => {
    const { router } = await abrir();
    await umInstante();

    await userEvent.click(escurecido(), { pointerEventsCheck: 0 });

    await vi.waitFor(() => expect(router.state.location.pathname).toBe("/salao"));
  });

  it("offers the pre-bill, cancelling and closing in the header; a staged round makes closing and the pre-bill wait", async () => {
    await abrir({
      "GET /sessao/permissoes": json({
        permissoes: [...PERMISSOES_DO_GARCOM, "comanda:fechar", "comanda:receber-pagamento", "comanda:cancelar"],
      }),
    });
    expect(screen.getByRole("button", { name: "Ver pré-conta" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Fechar conta" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Repetir última rodada" })).toBeEnabled();
    await userEvent.click(screen.getByRole("button", { name: "Cancelar comanda" }));
    const caixa = await screen.findByRole("group", { name: "Cancelar comanda" });
    await userEvent.click(within(caixa).getByRole("button", { name: "Voltar" }));

    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));

    expect(screen.queryByRole("button", { name: "Ver pré-conta" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Fechar conta" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Repetir última rodada" })).toBeNull();
    expect(screen.getByRole("button", { name: "Cancelar comanda" })).toBeVisible();
    expect(screen.getByText("1 para enviar")).toBeVisible();
  });

  it("keeps the close sheet on the screen when the live list drops the comanda being closed", async () => {
    let aberta = true;
    stubRede(
      rotas({
        "GET /sessao/permissoes": json({
          permissoes: [...PERMISSOES_DO_GARCOM, "comanda:fechar", "comanda:receber-pagamento", "comanda:reimprimir"],
        }),
        "GET /comandas": () => json(aberta ? [comandaJson] : []),
        "GET /comandas/c1/conta": () => json(conta(aberta ? {} : { estado: "fechada", saldoCentavos: 0 })),
        "GET /caixa/turnos/atual": new Response(null, { status: 404 }),
      }) as never,
    );
    const { queryClient } = await renderEm("/salao/comanda/c1");
    await screen.findByRole("heading", { level: 2, name: "Ana" });
    await userEvent.click(screen.getByRole("button", { name: "Fechar conta" }));
    await screen.findByRole("dialog", { name: /^Fechar/ });

    aberta = false;
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ["comandas"] });
    });
    await act(async () => {
      await new Promise((r) => setTimeout(r, 20));
    });

    expect(screen.getByRole("dialog", { name: /^Fechar/ })).toBeVisible();
    expect(screen.queryByText("Esta comanda não está mais aberta ou não é sua.")).toBeNull();
    expect(screen.queryByRole("heading", { name: /^Recibo/ })).toBeNull();
  });
});

describe("closing asked from a card of the list", () => {
  const comFechamento = {
    "GET /sessao/permissoes": json({
      permissoes: [...PERMISSOES_DO_GARCOM, "comanda:fechar", "comanda:receber-pagamento"],
    }),
    "GET /caixa/turnos/atual": new Response(null, { status: 404 }),
  };

  it("opens the comanda with the closing sheet, once", async () => {
    stubRede(rotas(comFechamento) as never);
    const { router } = await renderEm("/salao");

    await userEvent.click(await screen.findByRole("link", { name: "Fechar conta" }));

    const folha = await screen.findByRole("dialog", { name: /^Fechar/ });
    expect(router.state.location.pathname).toBe("/salao/comanda/c1");
    // The request was consumed: nothing in the address or in the history entry asks again.
    await vi.waitFor(() => expect(router.state.location.state.fecharConta).toBeUndefined());
    expect(router.state.location.search).toEqual({});
    await userEvent.click(within(folha).getByRole("button", { name: "Itens" }));
    await vi.waitFor(() => expect(screen.queryByRole("dialog", { name: /^Fechar/ })).toBeNull());
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeVisible();
  });

  it("offers nothing on the card to who cannot close and receive", async () => {
    stubRede(
      rotas({
        "GET /sessao/permissoes": json({ permissoes: [...PERMISSOES_DO_GARCOM, "comanda:fechar"] }),
      }) as never,
    );
    await renderEm("/salao");

    expect(await screen.findByRole("list", { name: "Comandas abertas" })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Fechar conta" })).toBeNull();
  });
});

describe("the comanda on the phone", () => {
  beforeEach(() => larguraDaJanela(390));

  it("shows the way back, rows with ×N, and the staged round above the bill with the round bar", async () => {
    await abrir();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByRole("link", { name: "Comandas" })).toHaveAttribute("href", "/salao");
    expect(screen.getByRole("tab", { name: "Frequentes" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("button", { name: "Repetir última rodada" })).toBeEnabled();

    await userEvent.click(screen.getByRole("button", { name: "×N: quantidade de Chopp 300ml" }));
    const folha = await screen.findByRole("dialog", { name: "Quantos?" });
    await userEvent.click(within(folha).getByRole("button", { name: "4" }));

    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByRole("list", { name: "Nova rodada" })).toHaveTextContent("4×");
    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("4 itens não enviados");
  });

  it("keeps only Cancelar on a launched line; a tap on its name shows discount and change", async () => {
    await abrir({
      "GET /sessao/permissoes": json({ permissoes: [...PERMISSOES_DO_GARCOM, "comanda:alterar-item"] }),
    });
    const conta_ = screen.getByRole("list", { name: "Itens da conta" });
    expect(within(conta_).getByRole("button", { name: "Cancelar Chopp 300ml" })).toBeVisible();
    expect(within(conta_).queryByRole("button", { name: "Alterar Chopp 300ml" })).toBeNull();
    const nome = within(conta_).getByRole("button", { name: "Ações de Chopp 300ml" });
    expect(nome).toHaveAttribute("aria-expanded", "false");

    await userEvent.click(nome);

    expect(nome).toHaveAttribute("aria-expanded", "true");
    await userEvent.click(within(conta_).getByRole("button", { name: "Alterar Chopp 300ml" }));
    expect(await screen.findByRole("dialog", { name: "Alterar item" })).toBeVisible();
  });

  it("takes a typed quantity in the ×N sheet", async () => {
    await abrir();
    await userEvent.click(screen.getByRole("button", { name: "×N: quantidade de Chopp 300ml" }));
    const folha = await screen.findByRole("dialog", { name: "Quantos?" });
    const adicionar = within(folha).getByRole("button", { name: "Adicionar" });
    expect(adicionar).toBeDisabled();

    await userEvent.type(within(folha).getByLabelText("Outra quantidade"), "2x4");
    await userEvent.click(adicionar);

    expect(screen.getByRole("region", { name: "Rodada não enviada" })).toHaveTextContent("24 itens não enviados");
  });

  it("does not repeat under the banner of the shell what it says about a queued round", async () => {
    await abrir({ "POST /comandas/c1/rodadas": () => new Response(null, { status: 503 }) });
    await userEvent.click(screen.getByRole("button", { name: "Adicionar Chopp 300ml" }));
    await userEvent.click(screen.getByRole("button", { name: "Enviar" }));

    await userEvent.click(await screen.findByRole("button", { name: "Enviar agora" }));

    expect(await screen.findByRole("button", { name: /1 ação pendente/ })).toBeVisible();
    expect(screen.queryByText(/A rodada ficou na fila/)).toBeNull();
  });

  it("says everything went and offers the closing when there is no round to repeat", async () => {
    await abrir(
      {
        "GET /sessao/permissoes": json({
          permissoes: [...PERMISSOES_DO_GARCOM, "comanda:fechar", "comanda:receber-pagamento"],
        }),
      },
      [],
    );

    const barra = screen.getByRole("region", { name: "Ações da comanda" });
    expect(barra).toHaveTextContent("Tudo enviado");
    expect(within(barra).getByRole("button", { name: "Fechar conta" })).toBeVisible();
    expect(screen.getByText("Nenhum item ainda. Escolha abaixo.")).toBeVisible();
  });
});

describe("permissions", () => {
  it("has no picker, no round bar and no repeat for a caller who may not launch", async () => {
    stubRede(rotas({ "GET /sessao/permissoes": json({ permissoes: ["comanda:ver"] }) }) as never);
    await renderEm("/salao/comanda/c1");
    await screen.findByRole("heading", { level: 2, name: "Ana" });

    expect(screen.queryByLabelText("Buscar produto")).toBeNull();
    expect(screen.queryByRole("button", { name: "Repetir última rodada" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Cancelar Chopp 300ml" })).toBeNull();
  });
});

describe("round rules", () => {
  const p = { id: "p1", categoriaId: "c", codigo: "A", nome: "A", precoCentavos: 1000 };
  const q = { id: "p2", categoriaId: "c", codigo: "B", nome: "B", precoCentavos: 500 };

  it("keeps one line per product, sums units and value, and drops a line at zero", () => {
    let r = adicionar([], p);
    r = adicionar(r, p);
    r = adicionar(r, q);

    expect(r.map((i) => [i.produto.id, i.quantidade])).toEqual([
      ["p1", 2],
      ["p2", 1],
    ]);
    expect(unidades(r)).toBe(3);
    expect(totalEmPreparo(r)).toBe(2500);
    expect(definirQuantidade(r, "p1", 0).map((i) => i.produto.id)).toEqual(["p2"]);
    expect(definirQuantidade(r, "p2", 5)[1]?.quantidade).toBe(5);
  });

  it("stops at 999 units and 50 lines", () => {
    let r = adicionarConfigurado([], { produto: p, quantidade: 999, opcoes: [], observacao: null });
    r = adicionar(r, p);
    expect(r[0]?.quantidade).toBe(999);
    const cheio = Array.from({ length: 50 }, (_, i) => adicionar([], { ...p, id: `x${i}` })[0] as ItemEmPreparo);
    expect(adicionar(cheio, q)).toHaveLength(50);
  });

  it("finds the last standing round, ignoring cancelled items", () => {
    const base: ItemDaConta = {
      id: "1",
      rodadaId: "r1",
      produtoId: "p1",
      produtoNome: "A",
      precoCentavos: 1,
      quantidade: 1,
      observacao: null,
      estado: "lancado",
      opcoes: [],
      unitarioCentavos: 1,
    };
    const itens: ItemDaConta[] = [
      base,
      { ...base, id: "2", rodadaId: "r2" },
      { ...base, id: "3", rodadaId: "r2", produtoId: "p2" },
      { ...base, id: "4", rodadaId: "r3", estado: "cancelado" },
    ];

    expect(ultimaRodada(itens)?.map((i) => i.id)).toEqual(["2", "3"]);
    expect(ultimaRodada([])).toBeNull();
  });

  it("searches products by name or code without accents", () => {
    const lista = [{ ...p, nome: "Porção de batata", codigo: "BATATA" }, q];

    expect(buscarProdutos(lista, "porcao").map((x) => x.id)).toEqual(["p1"]);
    // The exact short code comes first, then names that start with the text, then the rest (the order the server answers in).
    expect(buscarProdutos(lista, "b").map((x) => x.id)).toEqual(["p2", "p1"]);
    expect(buscarProdutos(lista, "")).toHaveLength(2);
  });

  it("makes UUID v7 ids that are time-ordered and well formed", () => {
    const a = uuidv7(1_700_000_000_000);
    const b = uuidv7(1_700_000_001_000);

    expect(a).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
    expect(a < b).toBe(true);
    expect(uuidv7(1_700_000_000_000)).not.toBe(a);
    expect(act).toBeDefined();
  });
});
