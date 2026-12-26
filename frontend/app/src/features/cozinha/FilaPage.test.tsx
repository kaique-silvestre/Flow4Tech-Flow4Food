import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  type Chamada,
  fluxoControlavel,
  json,
  renderEm,
  sessaoJson,
  stubRede,
  TODAS_AS_PERMISSOES,
} from "../../test-utils";
import {
  atrasado,
  avancar,
  colunaDoPedido,
  etapaDoPedido,
  type ItemDePreparo,
  nomeDaComanda,
  type PedidoDePreparo,
  voltar,
} from "./quadro";

beforeEach(() => window.localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

const VER = [...TODAS_AS_PERMISSOES, "cozinha:ver-fila"];
const GARCOM = [...VER, "cozinha:marcar-entregue"];
const COZINHA = [...GARCOM, "cozinha:marcar-preparo", "cozinha:marcar-pronto"];
const haMinutos = (n: number) => new Date(Date.now() - n * 60_000).toISOString();
const item = (id: string, etapa = "novo", extra: Partial<ItemDePreparo> = {}): ItemDePreparo => ({
  id,
  produtoNome: `Prato ${id}`,
  quantidade: 1,
  opcoes: [],
  observacao: null,
  assento: null,
  etapa,
  etapaEm: haMinutos(1),
  alterado: false,
  ciente: null,
  ...extra,
});
const pedido = (id: string, itens: ItemDePreparo[], extra: Partial<PedidoDePreparo> = {}): PedidoDePreparo => ({
  id,
  versao: 1,
  pracaId: "cozinha",
  comandaId: `c${id}`,
  comandaNumero: 12,
  comandaIdentificacao: `Mesa ${id}`,
  mesa: null,
  garcomId: "g1",
  garcomNome: "Marina",
  enviadoEm: haMinutos(5),
  itens,
  ...extra,
});
const PRACAS = [
  { id: "cozinha", nome: "Cozinha", ordem: 1 },
  { id: "bar", nome: "Bar", ordem: 2 },
];
const fila = (pedidos: PedidoDePreparo[], extra: Record<string, unknown> = {}) => ({
  usaFila: true,
  versao: 1,
  tempoAlvoMinutos: 15,
  etapas: "completa",
  agora: new Date().toISOString(),
  pracas: PRACAS,
  pedidos,
  temMais: false,
  ...extra,
});
const rede = (rotas: Record<string, unknown>, permissoes = COZINHA) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /comandas": json([]),
    "GET /sessao/permissoes": json({ permissoes }),
    ...rotas,
  } as never);
const toques = (chamadas: Chamada[]) =>
  chamadas.filter((c) => c.method === "POST" && c.path.startsWith("/cozinha/")).map((c) => [c.path, c.body] as const);
const coluna = (nome: string) => screen.findByRole("region", { name: nome });

describe("the board of the kitchen", () => {
  it("puts each order in the column of its slowest item, says which are late and shows what to prepare", async () => {
    rede({
      "GET /cozinha/fila": json(
        fila([
          pedido(
            "1",
            [
              item("a", "novo", {
                quantidade: 2,
                opcoes: ["Ao ponto"],
                observacao: "Sem cebola",
                assento: 3,
                alterado: true,
              }),
              item("b", "pronto"),
            ],
            {
              enviadoEm: haMinutos(20.5),
            },
          ),
          pedido("2", [item("c", "em-preparo"), item("d", "cancelado", { ciente: false })]),
          pedido("3", [item("e", "pronto")], { pracaId: "bar", enviadoEm: haMinutos(40) }),
        ]),
      ),
    });
    await renderEm("/gestao/cozinha");

    const novos = within(await coluna("Novos"));
    expect(novos.getByRole("heading", { name: "Nº 12 · Mesa 1" })).toBeVisible();
    expect(novos.getByText("20 min")).toBeVisible();
    expect(novos.getByText("Atrasado")).toBeVisible();
    expect(novos.getByText("Ao ponto · Sem cebola")).toBeVisible();
    expect(novos.getByText("Lugar 3")).toBeVisible();
    expect(novos.getByText("Alterado")).toBeVisible();
    expect(novos.getByText("Pronto")).toBeVisible();
    const preparo = within(await coluna("Em preparo"));
    expect(preparo.getByText("Cancelado")).toBeVisible();
    expect(preparo.queryByText("Atrasado")).toBeNull();
    // A ready order waits for the waiter: it is not late for the kitchen.
    const prontos = within(await coluna("Prontos para servir"));
    expect(prontos.getByRole("button", { name: "Entregue: Nº 12 · Mesa 3" })).toBeVisible();
    expect(prontos.queryByText("Atrasado")).toBeNull();
    expect(screen.getByText(/atrasado \(mais de 15 min\)/)).toHaveTextContent("1 atrasado");
  });

  it("counts the time by the server's clock", async () => {
    // This device is one hour behind the server.
    rede({
      "GET /cozinha/fila": json(
        fila([pedido("1", [item("a")], { enviadoEm: haMinutos(-54.5) })], {
          agora: new Date(Date.now() + 60 * 60_000).toISOString(),
        }),
      ),
    });
    await renderEm("/gestao/cozinha");
    expect(await within(await coluna("Novos")).findByText("5 min")).toBeVisible();
  });

  it("starts, finishes and delivers an order, one touch each, and offers the way back of a delivery", async () => {
    const resposta = (etapa: string) => json(pedido("1", [item("a", etapa)]));
    const chamadas = rede({
      "GET /cozinha/fila": json(fila([pedido("1", [item("a")])])),
      "POST /cozinha/pedidos/1/comecar": resposta("em-preparo"),
      "POST /cozinha/pedidos/1/pronto": resposta("pronto"),
      "POST /cozinha/pedidos/1/entregue": resposta("entregue"),
      "POST /cozinha/pedidos/1/voltar": resposta("pronto"),
    });
    await renderEm("/gestao/cozinha");

    await userEvent.click(await screen.findByRole("button", { name: "Começar: Nº 12 · Mesa 1" }));
    await userEvent.click(
      await within(await coluna("Em preparo")).findByRole("button", { name: "Marcar pronto: Nº 12 · Mesa 1" }),
    );
    await userEvent.click(
      await within(await coluna("Prontos para servir")).findByRole("button", { name: "Entregue: Nº 12 · Mesa 1" }),
    );
    expect(await screen.findByText("Nada esperando o garçom")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Desfazer" }));
    expect(
      await within(await coluna("Prontos para servir")).findByRole("heading", { name: "Nº 12 · Mesa 1" }),
    ).toBeVisible();

    expect(toques(chamadas).map(([caminho, corpo]) => [caminho, (corpo as { de: string }).de])).toEqual([
      ["/cozinha/pedidos/1/comecar", "novo"],
      ["/cozinha/pedidos/1/pronto", "em-preparo"],
      ["/cozinha/pedidos/1/entregue", "pronto"],
      ["/cozinha/pedidos/1/voltar", "entregue"],
    ]);
    expect(new Set(toques(chamadas).map(([, corpo]) => (corpo as { acaoId: string }).acaoId)).size).toBe(4);
  });

  it("moves one item alone, and only when the order has others", async () => {
    const chamadas = rede({
      "GET /cozinha/fila": json(fila([pedido("1", [item("a"), item("b")]), pedido("2", [item("c")])])),
      "POST /cozinha/itens/a/comecar": json(pedido("1", [item("a", "em-preparo"), item("b")])),
    });
    await renderEm("/gestao/cozinha");

    await userEvent.click(
      await screen.findByRole("button", { name: /Prato a\s*\. Começar só este item, Nº 12 · Mesa 1/ }),
    );
    expect(await within(await coluna("Novos")).findByText("Em preparo")).toBeVisible();
    expect(screen.getByText(/Prato a: em preparo/)).toBeVisible();
    expect(toques(chamadas)).toEqual([["/cozinha/itens/a/comecar", { acaoId: expect.any(String), de: "novo" }]]);
    expect(screen.queryByRole("button", { name: /Prato c.*só este item/ })).toBeNull();
  });

  it("repeats the same touch after a lost connection, and says in words when a colleague was faster", async () => {
    let vez = 0;
    const chamadas = rede({
      "GET /cozinha/fila": json(fila([pedido("1", [item("a")])])),
      "POST /cozinha/pedidos/1/comecar": () => {
        vez += 1;
        if (vez === 1) {
          throw new TypeError("rede");
        }

        return Response.json({ codigo: "etapa-mudou", etapaAtual: "em-preparo" }, { status: 409 });
      },
    });
    await renderEm("/gestao/cozinha");

    const comecar = await screen.findByRole("button", { name: "Começar: Nº 12 · Mesa 1" });
    await userEvent.click(comecar);
    expect(await screen.findByText("Sem conexão. Toque de novo para repetir.")).toBeVisible();
    await userEvent.click(comecar);
    expect(await screen.findByText(/Outra pessoa já mexeu neste pedido \(agora: em preparo\)/)).toBeVisible();
    await userEvent.click(comecar);
    await waitFor(() => expect(toques(chamadas)).toHaveLength(3));
    const ids = toques(chamadas).map(([, corpo]) => (corpo as { acaoId: string }).acaoId);
    expect(ids[1]).toBe(ids[0]);
    expect(ids[2]).not.toBe(ids[0]);
  });

  it("filters by station with the counts and remembers the choice on this device", async () => {
    rede({
      "GET /cozinha/fila": json(
        fila([
          pedido("1", [item("a")]),
          pedido("2", [item("b")], { pracaId: "bar" }),
          pedido("3", [item("c")], { pracaId: null }),
        ]),
      ),
    });
    const { unmount } = await renderEm("/gestao/cozinha");
    const filtro = within(await screen.findByRole("group", { name: "Praça" }));
    expect(filtro.getByRole("button", { name: "Todas 3" })).toHaveAttribute("aria-pressed", "true");
    await userEvent.click(filtro.getByRole("button", { name: "Bar 1" }));
    expect(screen.queryByRole("heading", { name: /Mesa 1/ })).toBeNull();
    expect(screen.getByRole("heading", { name: /Mesa 2/ })).toBeVisible();
    unmount();

    await renderEm("/gestao/cozinha");
    expect(await screen.findByRole("button", { name: "Bar 1" })).toHaveAttribute("aria-pressed", "true");
  });

  it("reloads when the stream is ahead of the screen, and only then", async () => {
    const fluxo = fluxoControlavel();
    let atual = fila([]);
    const chamadas = rede({
      "GET /cozinha/fila": () => Response.json(atual),
      "GET /cozinha/fluxo": fluxo.resposta,
    });
    await renderEm("/gestao/cozinha");
    await screen.findByText("Nenhum pedido novo");
    const leituras = () => chamadas.filter((c) => c.path === "/cozinha/fila").length;
    const antes = leituras();

    act(() => fluxo.enviar('event: pedido\ndata: {"pedidoId":"1","versao":1,"comandaId":"c1"}\n\n'));
    atual = fila([pedido("1", [item("a")])], { versao: 2 });
    act(() => fluxo.enviar('event: pedido\ndata: {"pedidoId":"1","versao":2,"comandaId":"c1"}\n\n'));
    expect(await screen.findByRole("heading", { name: "Nº 12 · Mesa 1" })).toBeVisible();
    expect(leituras()).toBe(antes + 1);
  });

  it("shows a waiter the queue and the delivery only, and nothing to who may not see it", async () => {
    const corpo = json(
      fila([pedido("1", [item("a"), item("b")]), pedido("2", [item("c", "pronto"), item("d", "pronto")])]),
    );
    rede({ "GET /cozinha/fila": corpo }, GARCOM);
    const { unmount } = await renderEm("/gestao/cozinha");
    expect(await screen.findByText(/Você acompanha a fila/)).toBeVisible();
    expect(screen.queryByRole("button", { name: /Começar|Marcar pronto|Voltar/ })).toBeNull();
    expect(screen.getByRole("button", { name: "Entregue: Nº 12 · Mesa 2" })).toBeEnabled();
    expect(screen.getByRole("link", { name: "Cozinha e bar" })).toHaveAttribute("aria-current", "page");
    unmount();

    rede({}, TODAS_AS_PERMISSOES);
    await renderEm("/gestao/cozinha");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Cozinha e bar" })).toBeNull();
  });

  it("says when the unit does not use the queue, keeps what was left in it, and offers to try again after a failure", async () => {
    rede({ "GET /cozinha/fila": json(fila([], { usaFila: false })) }, [...VER, "cozinha:configurar-pracas"]);
    const vazia = await renderEm("/gestao/cozinha");
    expect(await screen.findByRole("heading", { name: /não usa fila de preparo/ })).toBeVisible();
    expect(screen.getByRole("link", { name: "Abrir Praças e preparo" })).toHaveAttribute(
      "href",
      "/gestao/cozinha-e-bar",
    );
    vazia.unmount();

    rede({ "GET /cozinha/fila": json(fila([pedido("1", [item("a")])], { usaFila: false, temMais: true })) });
    const resto = await renderEm("/gestao/cozinha");
    expect(await screen.findByText(/está desligada nesta unidade/)).toBeVisible();
    expect(screen.getByText(/aqui estão os mais antigos/)).toBeVisible();
    resto.unmount();
  });
});

describe("rules of the board", () => {
  it("knows the step, the column and the next step of an order", () => {
    const de = (...etapas: string[]) =>
      pedido(
        "1",
        etapas.map((e, i) => item(String(i), e)),
      );
    expect(etapaDoPedido(de("pronto", "em-preparo", "cancelado"))).toBe("em-preparo");
    expect(etapaDoPedido(de("cancelado", "recusado"))).toBeNull();
    expect([de("cancelado"), de("entregue", "cancelado"), de("pronto")].map(colunaDoPedido)).toEqual([
      "novo",
      "pronto",
      "pronto",
    ]);
    expect((["novo", "em-preparo", "pronto", "entregue", null] as const).map((e) => avancar(e, false)?.acao)).toEqual([
      "comecar",
      "pronto",
      "entregue",
      undefined,
      undefined,
    ]);
    expect(avancar("novo", true)?.acao).toBe("pronto");
    expect((["novo", "em-preparo", "pronto", "entregue", null] as const).map((e) => voltar(e)?.permissao)).toEqual([
      undefined,
      "cozinha:marcar-preparo",
      "cozinha:marcar-pronto",
      "cozinha:marcar-entregue",
      undefined,
    ]);
  });

  it("is late only past the target, and names the table once", () => {
    const p = pedido("1", [item("a")], { enviadoEm: "2026-12-26T12:00:00Z" });
    const em = (hora: string) => Date.parse(`2026-12-26T${hora}Z`);
    expect(atrasado(p, em("12:15:00"), 15)).toBe(false);
    expect(atrasado(p, em("12:15:01"), 15)).toBe(true);
    expect(nomeDaComanda({ ...p, comandaIdentificacao: "Mesa 4", mesa: "4" })).toBe("Nº 12 · Mesa 4");
    expect(nomeDaComanda({ ...p, comandaIdentificacao: "Ana", mesa: "M4" })).toBe("Nº 12 · Ana · M4");
  });
});
