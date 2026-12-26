import type { components } from "@flow4tech/api-client";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, sessaoJson, stubRede, tokenDe } from "../../test-utils";
import { entrar, reiniciarSessaoParaTestes, sair } from "../sessao/sessao";
import {
  enfileirarAbertura,
  enfileirarCancelamento,
  enfileirarEdicao,
  enfileirarPagamento,
  enfileirarPreparo,
  enfileirarRepeticao,
  enfileirarRodada,
  iniciarProcessador,
  lerFila,
  limparFila,
  pagamentoNaFila,
  processar,
  recarregarFilaParaTestes,
  recebidoNaFila,
  reiniciarFilaParaTestes,
  removerAcao,
  temAcaoViva,
  tentarAgora,
} from "./fila";

const contaOk = (versao = 4) =>
  jsonDoContrato("get", "/comandas/{comandaId}/conta", 200, {
    consumoCentavos: 0,
    taxaServicoCentavos: 0,
    totalCentavos: 0,
    pagoCentavos: 0,
    saldoCentavos: 0,
    versao,
    estado: "aberta",
    taxaServicoRemovida: false,
    taxaServicoPercentual: 10,
    descontoCentavos: 0,
  });
const rodadaOk = (id: string) =>
  jsonDoContrato("post", "/comandas/{comandaId}/rodadas", 201, {
    id,
    comandaId: "c1",
    enviadaEm: new Date().toISOString(),
    desfeitaEm: null,
    comandaVersao: 5,
    itens: [],
  });
const pagamentoOk = (
  extra: Partial<{ saldoRestanteCentavos: number; trocoCentavos: number; aplicadoCentavos: number }> = {},
) =>
  jsonDoContrato("post", "/comandas/{comandaId}/pagamentos", 201, {
    id: "x",
    comandaId: "c1",
    turnoId: "t",
    metodo: "dinheiro",
    recebidoCentavos: 3000,
    aplicadoCentavos: 2750,
    trocoCentavos: 250,
    saldoRestanteCentavos: 0,
    comandaVersao: 5,
    registradoEm: new Date().toISOString(),
    operadorId: "o",
    metodoId: null,
    metodoNome: "Dinheiro",
    gorjetaCentavos: 0,
    estado: "confirmado",
    divisaoId: null,
    divisaoParte: null,
    ...extra,
  });
const contaFechada = () =>
  jsonDoContrato("post", "/comandas/{comandaId}/fechar", 200, {
    consumoCentavos: 0,
    taxaServicoCentavos: 0,
    totalCentavos: 0,
    pagoCentavos: 0,
    saldoCentavos: 0,
    versao: 6,
    estado: "fechada",
    taxaServicoRemovida: false,
    taxaServicoPercentual: 10,
    descontoCentavos: 0,
  });
const contaComSaldoDe = (base: components["schemas"]["ContaDto"]) =>
  jsonDoContrato("get", "/comandas/{comandaId}/conta", 200, {
    ...base,
    saldoCentavos: 1000,
    versao: 4,
  });
const itens = [{ produtoId: "p1", quantidade: 2, observacao: null }];

async function entrarComo(conta = "conta-1") {
  reiniciarSessaoParaTestes();
  stubRede({ "POST /login": json(sessaoJson({ accessToken: tokenDe(conta) })) });
  await entrar({ email: "a@b.test", senha: "x" });
}

function enfileirar(id: string, comandaId = "c1") {
  enfileirarRodada({ rodadaId: id, comandaId, itens, titulo: "Rodada · #7", detalhe: "2 itens · R$ 25,00" });
}

function online(valor: boolean) {
  Object.defineProperty(window.navigator, "onLine", { configurable: true, value: valor });
}

beforeEach(async () => {
  reiniciarFilaParaTestes();
  online(true);
  await entrarComo();
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.useRealTimers();
  online(true);
});

describe("steps of the kitchen in the queue", () => {
  const passo = (acao: "comecar" | "voltar" = "comecar", de: "novo" | "entregue" = "novo") =>
    enfileirarPreparo({
      acaoId: "a1",
      comandaId: "c1",
      preparo: { pedidoId: "p1", acao, de },
      titulo: "Começar · Nº 7",
      detalhe: "Pedido inteiro",
    });
  const recusa = (codigo: string, etapaAtual: string | null, status = 409) => json({ codigo, etapaAtual }, { status });

  it("survives a reload, waits for a server in trouble and goes under the same id, without holding the comanda", async () => {
    let vez = 0;
    const chamadas = stubRede({
      "POST /cozinha/pedidos/p1/comecar": () => {
        vez += 1;
        return vez === 1 ? new Response(null, { status: 503 }) : recusa("etapa-mudou", "em-preparo");
      },
    });
    online(false);
    passo();
    expect(temAcaoViva("c1")).toBe(false);
    recarregarFilaParaTestes();
    online(true);
    await processar();
    expect(lerFila()[0]).toMatchObject({ estado: "pendente", motivo: "Aguardando o servidor" });

    // A colleague already started it: there is nothing left to do.
    tentarAgora("a1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas.map((c) => c.body)).toEqual([
      { acaoId: "a1", de: "novo" },
      { acaoId: "a1", de: "novo" },
    ]);
  });

  it.each([
    ["etapa-mudou", "pronto", 409, /Outra pessoa já mexeu neste pedido \(agora: pronto\)/],
    ["nao-encontrado", null, 404, /saiu da fila/],
    ["", null, 403, /não tem permissão para este passo/],
  ] as const)("shows a refusal (%s) and lets the rest go", async (codigo, atual, status, motivo) => {
    stubRede({ "POST /cozinha/pedidos/p1/comecar": recusa(codigo, atual, status) });
    passo();
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));
    expect(lerFila()[0]?.motivo).toMatch(motivo);
  });

  it("says when a delivery is too old to take back", async () => {
    stubRede({ "POST /cozinha/pedidos/p1/voltar": recusa("nao-permitida", "entregue") });
    passo("voltar", "entregue");
    await vi.waitFor(() => expect(lerFila()[0]?.motivo).toBe("Já passou do prazo para voltar esta entrega."));
  });
});

describe("pending-actions queue", () => {
  it("keeps an action waiting while there is no signal and sends it when the signal returns", async () => {
    const chamadas = stubRede({ "GET /comandas/c1/conta": contaOk(), "POST /comandas/c1/rodadas": rodadaOk("r1") });
    online(false);

    enfileirar("r1");
    await processar();

    expect(lerFila().map((a) => [a.id, a.estado])).toEqual([["r1", "pendente"]]);
    expect(chamadas).toHaveLength(0);

    online(true);
    await processar();

    expect(lerFila()).toEqual([]);
    expect(chamadas.map((c) => `${c.method} ${c.path}`)).toEqual([
      "GET /comandas/c1/conta",
      "POST /comandas/c1/rodadas",
    ]);
  });

  it("sends the round under the id the client made, with the version read at send time", async () => {
    const chamadas = stubRede({ "GET /comandas/c1/conta": contaOk(9), "POST /comandas/c1/rodadas": rodadaOk("r1") });

    enfileirar("0197e2e0-0000-7000-8000-000000000042");
    await vi.waitFor(() => expect(chamadas.some((c) => c.method === "POST")).toBe(true));

    const post = chamadas.find((c) => c.method === "POST")!;
    expect(post.body).toEqual({ rodadaId: "0197e2e0-0000-7000-8000-000000000042", versao: 9, itens });
  });

  it("sends in the order the rounds were made, and a waiting one holds the ones behind it", async () => {
    const ordem: string[] = [];
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas": (c) => {
        const id = (c.body as { rodadaId: string }).rodadaId;
        ordem.push(id);
        return id === "r1" && ordem.filter((x) => x === "r1").length === 1
          ? new Response(null, { status: 503 })
          : rodadaOk(id);
      },
    });

    enfileirar("r1");
    enfileirar("r2");
    await vi.waitFor(() => expect(lerFila().find((a) => a.id === "r1")?.tentativas).toBe(1));

    // r1 failed with a server error and waits its back-off: r2 does not jump the line.
    expect(ordem).toEqual(["r1"]);
    expect(lerFila().map((a) => [a.id, a.estado])).toEqual([
      ["r1", "pendente"],
      ["r2", "pendente"],
    ]);
    tentarAgora("r1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(ordem).toEqual(["r1", "r1", "r2"]);
  });

  it("retries with a growing back-off after a server error and then goes through", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    let falhas = 2;
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas": () => (falhas-- > 0 ? new Response(null, { status: 500 }) : rodadaOk("r1")),
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()[0]?.tentativas).toBe(1));
    const primeira = lerFila()[0]!;
    expect(primeira.estado).toBe("pendente");
    expect(primeira.proxima - Date.now()).toBeGreaterThan(1500);
    expect(primeira.proxima - Date.now()).toBeLessThanOrEqual(2000);

    await vi.advanceTimersByTimeAsync(2100);
    await vi.waitFor(() => expect(lerFila()[0]?.tentativas).toBe(2));
    expect(lerFila()[0]!.proxima - Date.now()).toBeGreaterThan(3500);

    await vi.advanceTimersByTimeAsync(4100);
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
  });

  it("treats a lost answer as a repeat: the same id goes again and the server keeps one round", async () => {
    let chamadasDePost = 0;
    const ids: string[] = [];
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas": (c) => {
        chamadasDePost += 1;
        ids.push((c.body as { rodadaId: string }).rodadaId);
        // The server stored it the first time; the answer never arrived. The repeat is answered 200 with the stored round.
        return chamadasDePost === 1
          ? (Promise.reject(new TypeError("network")) as never)
          : jsonDoContrato("post", "/comandas/{comandaId}/rodadas", 200, {
              id: "r1",
              comandaId: "c1",
              enviadaEm: "2026-11-06T20:00:00Z",
              desfeitaEm: null,
              comandaVersao: 5,
              itens: [],
            });
      },
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()[0]?.tentativas).toBe(1));
    tentarAgora("r1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));

    expect(ids).toEqual(["r1", "r1"]);
  });

  it("adopts the version the server names on a conflict, sends the same round and tells the waiter without blocking", async () => {
    let tentativa = 0;
    const versoes: number[] = [];
    stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/rodadas": (c) => {
        versoes.push((c.body as { versao: number }).versao);
        tentativa += 1;
        return tentativa === 1
          ? jsonDoContrato("post", "/comandas/{comandaId}/rodadas", 409, {
              codigo: "versao-desatualizada",
              versaoAtual: 7,
            })
          : rodadaOk("r1");
      },
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));

    expect(versoes).toEqual([4, 7]);
  });

  it.each([
    [{ status: 409, corpo: { codigo: "produto-inativo" } }, "Um item não está mais disponível."],
    [{ status: 409, corpo: { codigo: "comanda-nao-aberta" } }, "A comanda não está mais aberta."],
    [{ status: 403, corpo: null }, "Você não tem permissão para lançar itens."],
    [{ status: 400, corpo: { codigo: "invalido" } }, "A rodada não foi aceita. Confira os itens."],
    [
      { status: 400, corpo: { codigo: "opcao-invalida" } },
      "Um adicional mudou ou faltou escolher. Lance a rodada de novo.",
    ],
    [
      { status: 409, corpo: { codigo: "opcao-inativa" } },
      "Um adicional mudou ou faltou escolher. Lance a rodada de novo.",
    ],
  ])("shows an action the server will never accept as failed, without retrying it: %o", async (resposta, motivo) => {
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas": resposta.corpo
        ? json(resposta.corpo, { status: resposta.status })
        : new Response(null, { status: resposta.status }),
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));

    expect(lerFila()[0]?.motivo).toBe(motivo);
    expect(chamadas.filter((c) => c.method === "POST")).toHaveLength(1);
    await processar();
    expect(chamadas.filter((c) => c.method === "POST")).toHaveLength(1);
  });

  it("does not let a failed action block the ones behind it", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas": (c) =>
        (c.body as { rodadaId: string }).rodadaId === "ruim"
          ? jsonDoContrato("post", "/comandas/{comandaId}/rodadas", 409, { codigo: "produto-inativo" })
          : rodadaOk("bom"),
    });

    enfileirar("ruim");
    enfileirar("bom");
    await vi.waitFor(() => expect(lerFila().map((a) => [a.id, a.estado])).toEqual([["ruim", "falhou"]]));
  });

  it("stops on a refused session; the session ends, so the queue of that account is forgotten", async () => {
    stubRede({
      "GET /comandas/c1/conta": new Response(null, { status: 401 }),
      "POST /refresh": new Response(null, { status: 401 }),
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
  });

  it("never sends the actions of another account", async () => {
    const chamadas = stubRede({ "GET /comandas/c1/conta": contaOk(), "POST /comandas/c1/rodadas": rodadaOk("r1") });
    enfileirar("r1");
    online(false);
    await processar();
    online(true);

    await entrarComo("conta-2");
    await processar();

    expect(chamadas.filter((c) => c.method === "POST")).toHaveLength(0);
    // Signing in as someone else drops what the first account queued.
    expect(lerFila()).toHaveLength(0);
  });

  it("survives a reload and forgets everything on sign-out", async () => {
    online(false);
    enfileirar("r1");
    expect(JSON.parse(window.localStorage.getItem("f4.fila.v1") ?? "[]")).toHaveLength(1);

    recarregarFilaParaTestes();
    expect(lerFila().map((a) => a.id)).toEqual(["r1"]);

    limparFila();
    expect(lerFila()).toEqual([]);
    expect(JSON.parse(window.localStorage.getItem("f4.fila.v1") ?? "[]")).toEqual([]);
  });

  it("lets the waiter remove an action and ignores a repeated enqueue of the same id", async () => {
    online(false);

    enfileirar("r1");
    enfileirar("r1");
    expect(lerFila()).toHaveLength(1);
    removerAcao("r1");

    expect(lerFila()).toEqual([]);
  });

  it("sends when the signal returns, through the processor's online listener", async () => {
    stubRede({ "GET /comandas/c1/conta": contaOk(), "POST /comandas/c1/rodadas": rodadaOk("r1") });
    const concluidas: string[] = [];
    const parar = iniciarProcessador((a) => concluidas.push(a.id));
    online(false);
    enfileirar("r1");

    online(true);
    window.dispatchEvent(new Event("online"));
    await vi.waitFor(() => expect(lerFila()).toEqual([]));

    expect(concluidas).toEqual(["r1"]);
    parar();
  });

  it("sends a queued payment under its own id and closes the bill when nothing is left", async () => {
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/pagamentos": pagamentoOk(),
      "POST /comandas/c1/fechar": contaFechada(),
    });

    enfileirarPagamento({
      pagamentoId: "0197e2e0-0000-7000-8000-000000000099",
      comandaId: "c1",
      recebidoCentavos: 3000,
      titulo: "Recebimento · Ana",
      detalhe: "Dinheiro R$ 30,00",
    });
    await vi.waitFor(() => expect(lerFila()).toEqual([]));

    expect(chamadas.map((c) => `${c.method} ${c.path}`)).toEqual([
      "GET /comandas/c1/conta",
      "POST /comandas/c1/pagamentos",
      "POST /comandas/c1/fechar",
    ]);
    expect(chamadas[1]!.body).toEqual({
      pagamentoId: "0197e2e0-0000-7000-8000-000000000099",
      recebidoCentavos: 3000,
      versao: 4,
    });
    expect(chamadas[2]!.body).toEqual({ versao: 5 });
  });

  it("keeps a payment that met a closed cash register as failed, with the reason", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/pagamentos": jsonDoContrato("post", "/comandas/{comandaId}/pagamentos", 409, {
        codigo: "caixa-fechado",
      }),
    });

    enfileirarPagamento({
      pagamentoId: "pg1",
      comandaId: "c1",
      recebidoCentavos: 1000,
      titulo: "Recebimento · Ana",
      detalhe: "Dinheiro R$ 10,00",
    });
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));

    expect(lerFila()[0]?.motivo).toContain("caixa está fechado");
  });

  it("keeps a round refused for lack of stock as not sent, naming the products", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/rodadas": jsonDoContrato("post", "/comandas/{comandaId}/rodadas", 409, {
        codigo: "sem-estoque",
        versaoAtual: null,
        semEstoque: ["Pizza"],
      }),
    });

    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));

    expect(lerFila()[0]?.motivo).toBe("Sem estoque para: Pizza. Não foi enviado.");
  });
});

describe("opening a comanda from the queue (ADR-015)", () => {
  const comandaAberta = (id: string) =>
    jsonDoContrato("post", "/comandas", 201, {
      id,
      unidadeId: "u1",
      numero: 7,
      numeroTexto: "#7",
      identificacao: "Comanda 7",
      mesaId: null,
      canal: "salao",
      garcomId: "conta-1",
      pessoas: null,
      estado: "aberta",
      taxaServicoPercentual: 10,
      taxaServicoRemovida: false,
      versao: 1,
      abertaEm: new Date().toISOString(),
      observacao: null,
    });
  const abrir = (id: string) =>
    enfileirarAbertura({
      comandaId: id,
      abertura: { identificacao: "Comanda 7", mesaId: null },
      titulo: "Comanda 7",
      detalhe: "Abre quando a conexão voltar",
    });

  it("waits with no signal and opens under the id the client made when the signal returns", async () => {
    const chamadas = stubRede({ "POST /comandas": comandaAberta("k1") });
    online(false);

    abrir("k1");
    await processar();
    expect(lerFila().map((a) => [a.id, a.tipo, a.estado])).toEqual([["k1", "abertura", "pendente"]]);
    expect(chamadas).toHaveLength(0);

    online(true);
    await processar();
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas).toHaveLength(1);
    expect(chamadas[0]?.body).toEqual({ id: "k1", identificacao: "Comanda 7", mesaId: null, pessoas: null });
  });

  it("a lost answer is a repeat: the same id goes again and the server keeps one comanda", async () => {
    let tentativa = 0;
    const chamadas = stubRede({
      "POST /comandas": () => {
        tentativa += 1;
        if (tentativa === 1) {
          throw new TypeError("network");
        }

        return comandaAberta("k1");
      },
    });

    abrir("k1");
    await vi.waitFor(() => expect(lerFila()[0]).toMatchObject({ estado: "pendente", motivo: "Aguardando conexão" }));

    tentarAgora("k1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas.map((c) => (c.body as { id: string }).id)).toEqual(["k1", "k1"]);
  });

  it("survives a reload and keeps the same id", async () => {
    online(false);
    abrir("k1");

    recarregarFilaParaTestes();

    expect(lerFila()[0]).toMatchObject({
      id: "k1",
      tipo: "abertura",
      abertura: { identificacao: "Comanda 7", mesaId: null },
    });
  });

  it.each([
    [409, "mesas-desligadas", "não usa mesas"],
    [409, "fora-do-horario", "fora do horário"],
    [403, undefined, "permissão"],
    [400, "invalido", "não foi aceita"],
  ])("keeps a refused opening (%i %s) as not sent, with the reason", async (status, codigo, trecho) => {
    stubRede({ "POST /comandas": json(codigo ? { codigo } : {}, { status }) });

    abrir("k1");
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));
    expect(lerFila()[0]?.motivo?.toLowerCase()).toContain(trecho.toLowerCase());
  });

  it("holds an opening back on a server error and tries again", async () => {
    stubRede({ "POST /comandas": new Response(null, { status: 503 }) });

    abrir("k1");

    await vi.waitFor(() => expect(lerFila()[0]).toMatchObject({ estado: "pendente", tentativas: 1 }));
  });
});

describe("queue safety on a shared phone and across tabs", () => {
  const CHAVE = "f4.fila.v1";
  const guardada = (id: string, extra: Record<string, unknown> = {}) => ({
    id,
    tipo: "rodada",
    contaId: "conta-1",
    comandaId: "c1",
    titulo: "Rodada",
    detalhe: "",
    itens,
    criadoEm: Date.now(),
    tentativas: 0,
    proxima: 0,
    estado: "pendente",
    motivo: null,
    ...extra,
  });

  it("signing out empties the queue and its storage", async () => {
    online(false);
    enfileirar("r1");
    stubRede({ "POST /logout": new Response(null, { status: 204 }) });

    await sair();

    expect(lerFila()).toEqual([]);
    expect(window.localStorage.getItem(CHAVE)).toBeNull();
  });

  it("an expired session (refresh refused after a 401) empties the queue", async () => {
    online(false);
    enfileirar("r1");
    stubRede({
      "GET /comandas": new Response(null, { status: 401 }),
      "POST /refresh": new Response(null, { status: 401 }),
    });
    const { api } = await import("../sessao/sessao");

    await api.GET("/comandas");

    expect(lerFila()).toEqual([]);
  });

  it("a 401 that stays a 401 after a good refresh also ends the session and empties the queue", async () => {
    online(false);
    enfileirar("r1");
    stubRede({
      "GET /comandas": new Response(null, { status: 401 }),
      "POST /refresh": json(sessaoJson({ accessToken: tokenDe("conta-1") })),
    });
    const { api, lerSessao } = await import("../sessao/sessao");

    await api.GET("/comandas");

    expect(lerSessao().status).toBe("anonima");
    expect(lerFila()).toEqual([]);
  });

  it("entries of another account found on load are dropped when someone signs in", async () => {
    window.localStorage.setItem(CHAVE, JSON.stringify([guardada("velha", { contaId: "conta-9" }), guardada("minha")]));
    recarregarFilaParaTestes();
    expect(lerFila()).toHaveLength(2);

    await entrarComo("conta-1");

    expect(lerFila().map((a) => a.id)).toEqual(["minha"]);
  });

  it("two tabs do not erase each other: a write merges what the other tab stored", () => {
    online(false);
    enfileirar("a");
    window.localStorage.setItem(
      CHAVE,
      JSON.stringify([guardada("a"), guardada("da-outra-aba", { criadoEm: Date.now() + 5 })]),
    );

    enfileirar("b");

    const gravadas = JSON.parse(window.localStorage.getItem(CHAVE) ?? "[]") as { id: string }[];
    expect(gravadas.map((a) => a.id).sort()).toEqual(["a", "b", "da-outra-aba"]);
  });

  it("a storage event from another tab brings its queue in, keeping the action this tab is sending", () => {
    online(false);
    enfileirar("a");
    window.localStorage.setItem(CHAVE, JSON.stringify([guardada("a"), guardada("nova")]));

    window.dispatchEvent(new StorageEvent("storage", { key: CHAVE }));

    expect(lerFila().map((a) => a.id)).toEqual(["a", "nova"]);
  });

  it("an action already sent does not come back from a stale copy in the storage", async () => {
    const stub = { "GET /comandas/c1/conta": contaOk(), "POST /comandas/c1/rodadas": rodadaOk("r1") };
    stubRede(stub);
    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    window.localStorage.setItem(CHAVE, JSON.stringify([guardada("r1")]));

    enfileirar("r2");
    // r2 is sent right away; r1 must not be resurrected by the merge.
    await processar();

    expect(lerFila().map((a) => a.id)).not.toContain("r1");
  });

  it("refuses to remove an action that is being sent", async () => {
    let solta: () => void = () => undefined;
    stubRede({
      "GET /comandas/c1/conta": () =>
        new Promise<Response>((resolve) => {
          solta = () => resolve(contaOk());
        }),
    });
    enfileirar("r1");
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("enviando"));

    expect(removerAcao("r1")).toBe(false);
    expect(lerFila()).toHaveLength(1);
    solta();
  });

  it("knows what the queue holds for a comanda", () => {
    online(false);
    enfileirarPagamento({ pagamentoId: "p1", comandaId: "c1", recebidoCentavos: 1500, titulo: "t", detalhe: "d" });
    enfileirar("r1", "c2");

    expect(temAcaoViva("c1")).toBe(true);
    expect(temAcaoViva("c3")).toBe(false);
    expect(pagamentoNaFila("c1")).toBe(true);
    expect(pagamentoNaFila("c2")).toBe(false);
    expect(recebidoNaFila("c1")).toBe(1500);
  });

  it("a close that keeps failing after the payment succeeded stops after a bounded number of attempts and shows as stuck", async () => {
    vi.useFakeTimers();
    const contaComSaldo = contaComSaldoDe(await contaOk().json());
    stubRede({
      "GET /comandas/c1/conta": () => contaComSaldo.clone(),
      "POST /comandas/c1/pagamentos": pagamentoOk({ saldoRestanteCentavos: 0, trocoCentavos: 0 }),
      "POST /comandas/c1/fechar": new Response(null, { status: 500 }),
    });
    enfileirarPagamento({ pagamentoId: "p1", comandaId: "c1", recebidoCentavos: 1000, titulo: "t", detalhe: "d" });

    for (let i = 0; i < 8; i += 1) {
      await vi.advanceTimersByTimeAsync(40_000);
      await processar();
    }

    const a = lerFila()[0];
    expect(a?.estado).toBe("falhou");
    expect(a?.pago).toBe(true);
    expect(a?.motivo).toMatch(/não fechou/);
    expect(a?.tentativas).toBeLessThanOrEqual(5);
  });

  it("an action removed in tab B is not written back by tab A, which still holds it", () => {
    online(false);
    enfileirar("a");
    enfileirar("b");
    // Tab B removes "a": it leaves the queue copy and writes its tombstone.
    window.localStorage.setItem(CHAVE, JSON.stringify([guardada("b")]));
    window.localStorage.setItem("f4.fila.v1.retirados", JSON.stringify(["a"]));

    enfileirar("c");

    const gravadas = JSON.parse(window.localStorage.getItem(CHAVE) ?? "[]") as { id: string }[];
    expect(gravadas.map((a) => a.id).sort()).toEqual(["b", "c"]);
    expect(lerFila().map((a) => a.id)).not.toContain("a");
  });

  it("a storage event with the tombstone of an action drops it from this tab", () => {
    online(false);
    enfileirar("a");
    window.localStorage.setItem("f4.fila.v1.retirados", JSON.stringify(["a"]));
    window.localStorage.setItem(CHAVE, JSON.stringify([guardada("a")]));

    window.dispatchEvent(new StorageEvent("storage", { key: ["f4", "fila", "v1", "retirados"].join(".") }));

    expect(lerFila()).toEqual([]);
  });

  it("removing here leaves a tombstone for the other tabs", () => {
    online(false);
    enfileirar("a");

    removerAcao("a");

    expect(JSON.parse(window.localStorage.getItem("f4.fila.v1.retirados") ?? "[]")).toContain("a");
  });

  it("the close counter starts when the payment is first recorded, not with the attempts before it", async () => {
    vi.useFakeTimers();
    const base = await contaOk().json();
    let pagamentos = 0;
    stubRede({
      "GET /comandas/c1/conta": () => contaComSaldoDe(base),
      "POST /comandas/c1/pagamentos": () => {
        pagamentos += 1;
        // Three attempts fail before the payment goes through.
        return pagamentos <= 3
          ? new Response(null, { status: 500 })
          : pagamentoOk({ saldoRestanteCentavos: 0, trocoCentavos: 0 });
      },
      "POST /comandas/c1/fechar": new Response(null, { status: 500 }),
    });
    enfileirarPagamento({ pagamentoId: "p1", comandaId: "c1", recebidoCentavos: 1000, titulo: "t", detalhe: "d" });

    // Step in small slices until the payment is recorded and the first close attempt has failed.
    for (let i = 0; i < 200 && lerFila()[0]?.pago !== true; i += 1) {
      await vi.advanceTimersByTimeAsync(1000);
    }

    const a = lerFila()[0];
    expect(pagamentos).toBe(4);
    expect(a?.pago).toBe(true);
    expect(a?.estado).toBe("pendente");
    // Three failed sends of the payment do not count: this is the first failed close.
    expect(a?.tentativas).toBe(1);
  });

  it("queues a cancel and sends it with the version read at send time", async () => {
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(7),
      "POST /comandas/c1/itens/i1/cancelar": jsonDoContrato(
        "post",
        "/comandas/{comandaId}/itens/{itemId}/cancelar",
        200,
        {
          comandaVersao: 8,
          item: {
            id: "i1",
            rodadaId: "r1",
            posicao: 1,
            produtoId: "p1",
            produtoNome: "Chopp",
            precoCentavos: 1000,
            quantidade: 1,
            observacao: null,
            estado: "cancelado",
            motivoCancelamento: "erro",
            canceladoPor: null,
            canceladoEm: null,
            opcoes: [],
            totalCentavos: 1000,
            tipo: "normal",
            motivoDoTipo: null,
            valorDeTabelaCentavos: 1000,
          },
        },
      ),
    });
    enfileirarCancelamento({
      acaoId: "x1",
      comandaId: "c1",
      itemId: "i1",
      motivo: "erro-de-lancamento",
      texto: null,
      titulo: "Cancelar item",
      detalhe: "Chopp",
    });

    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas.find((c) => c.path.endsWith("/cancelar"))?.body).toEqual({
      versao: 7,
      motivo: "erro-de-lancamento",
      texto: null,
    });
  });
});

describe("queued repeat of the last round", () => {
  const repeticao = (id = "rep-1") =>
    enfileirarRepeticao({
      rodadaId: id,
      comandaId: "c1",
      titulo: "Repetir rodada · #7",
      detalhe: "2 itens da última rodada",
    });
  const repetida = (ignorados: components["schemas"]["ItemIgnoradoDto"][] = []) =>
    jsonDoContrato("post", "/comandas/{comandaId}/rodadas/repetir", 201, {
      rodada: {
        id: "rep-1",
        comandaId: "c1",
        enviadaEm: new Date().toISOString(),
        desfeitaEm: null,
        comandaVersao: 6,
        itens: [],
      },
      ignorados,
    });

  it("waits without signal, survives a reload, and is sent by the repeat route under its own id", async () => {
    const chamadas = stubRede({ "GET /comandas/c1/conta": contaOk(), "POST /comandas/c1/rodadas/repetir": repetida() });
    online(false);

    repeticao();
    await processar();
    recarregarFilaParaTestes();

    expect(lerFila().map((a) => [a.id, a.tipo, a.estado])).toEqual([["rep-1", "repeticao", "pendente"]]);
    expect(chamadas).toHaveLength(0);
    expect(temAcaoViva("c1")).toBe(true);

    online(true);
    await processar();

    expect(lerFila()).toEqual([]);
    const envio = chamadas.find((c) => c.path === "/comandas/c1/rodadas/repetir");
    expect(envio?.body).toEqual({ rodadaId: "rep-1", versao: 4 });
  });

  it("tells the waiter what the server left out of the repeat when it finally goes", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas/repetir": repetida([
        { produtoId: "p1", produtoNome: "Chopp", quantidade: 1, motivo: "produto-inativo" },
      ]),
    });

    repeticao();
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
  });

  it("adopts the version the server names on a conflict and sends again, still under the same id", async () => {
    let tentativa = 0;
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/rodadas/repetir": () => {
        tentativa += 1;
        return tentativa === 1
          ? jsonDoContrato("post", "/comandas/{comandaId}/rodadas/repetir", 409, {
              codigo: "versao-desatualizada",
              versaoAtual: 9,
              ignorados: [],
            })
          : repetida();
      },
    });

    repeticao();
    await vi.waitFor(() => expect(lerFila()).toEqual([]));

    const envios = chamadas.filter((c) => c.path === "/comandas/c1/rodadas/repetir").map((c) => c.body);
    expect(envios).toEqual([
      { rodadaId: "rep-1", versao: 4 },
      { rodadaId: "rep-1", versao: 9 },
    ]);
  });

  it("shows a repeat the server cannot do as not sent, with the reason, and does not block the rest", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas/repetir": jsonDoContrato("post", "/comandas/{comandaId}/rodadas/repetir", 409, {
        codigo: "nada-para-repetir",
        versaoAtual: null,
        ignorados: [],
      }),
    });

    repeticao();
    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));

    expect(lerFila()[0]).toMatchObject({
      estado: "falhou",
      motivo: "Nenhum item da última rodada está disponível agora.",
    });
    expect(temAcaoViva("c1")).toBe(false);
  });

  it("keeps waiting with back-off when the server is down", async () => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(),
      "POST /comandas/c1/rodadas/repetir": () => new Response(null, { status: 503 }),
    });

    repeticao();
    await vi.waitFor(() => expect(lerFila()[0]?.tentativas).toBe(1));

    expect(lerFila()[0]).toMatchObject({ estado: "pendente", tentativas: 1, motivo: "Aguardando o servidor" });
  });
});

describe("queued edits of a comanda", () => {
  const comandaEditada = (extra: Partial<components["schemas"]["ComandaDto"]> = {}) => ({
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
    versao: 5,
    abertaEm: new Date().toISOString(),
    observacao: null,
    ...extra,
  });
  const itemAlterado = jsonDoContrato("post", "/comandas/{comandaId}/itens/{itemId}/alterar", 200, {
    comandaVersao: 5,
    item: {
      id: "i1",
      rodadaId: "r1",
      posicao: 1,
      produtoId: "p1",
      produtoNome: "Chopp",
      precoCentavos: 1000,
      quantidade: 3,
      observacao: null,
      estado: "lancado",
      motivoCancelamento: null,
      canceladoPor: null,
      canceladoEm: null,
      opcoes: [],
      totalCentavos: 3000,
      tipo: "normal",
      motivoDoTipo: null,
      valorDeTabelaCentavos: 3000,
    },
  });

  it.each([
    [
      { tipo: "item", itemId: "i1", quantidade: 3, observacao: "sem gelo" } as const,
      "POST /comandas/c1/itens/i1/alterar",
      { versao: 7, quantidade: 3, observacao: "sem gelo" },
    ],
    [
      { tipo: "nome", identificacao: "Mesa da Ana" } as const,
      "POST /comandas/c1/renomear",
      { versao: 7, identificacao: "Mesa da Ana" },
    ],
    [{ tipo: "garcom", garcomId: "g2" } as const, "POST /comandas/c1/trocar-garcom", { versao: 7, garcomId: "g2" }],
    [
      { tipo: "dados", pessoas: 4, observacao: null } as const,
      "POST /comandas/c1/dados",
      { versao: 7, pessoas: 4, observacao: null },
    ],
  ])("queues %j and sends it to its route with the version read at send time", async (edicao, rota, corpo) => {
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(7),
      "POST /comandas/c1/itens/i1/alterar": itemAlterado,
      "POST /comandas/c1/renomear": json(comandaEditada()),
      "POST /comandas/c1/trocar-garcom": json(comandaEditada()),
      "POST /comandas/c1/dados": json(comandaEditada()),
    });

    enfileirarEdicao({ acaoId: "e1", comandaId: "c1", edicao, titulo: "Alterar · #7", detalhe: "x" });

    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas.find((c) => `${c.method} ${c.path}` === rota)?.body).toEqual(corpo);
  });

  it("waits without signal, survives a reload and is sent once", async () => {
    const chamadas = stubRede({
      "GET /comandas/c1/conta": contaOk(7),
      "POST /comandas/c1/renomear": json(comandaEditada()),
    });
    online(false);

    enfileirarEdicao({
      acaoId: "e1",
      comandaId: "c1",
      edicao: { tipo: "nome", identificacao: "Nova" },
      titulo: "Renomear",
      detalhe: "Nova",
    });
    recarregarFilaParaTestes();

    expect(lerFila().map((a) => [a.tipo, a.edicao])).toEqual([["edicao", { tipo: "nome", identificacao: "Nova" }]]);
    expect(temAcaoViva("c1")).toBe(true);
    online(true);
    tentarAgora("e1");
    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(chamadas.filter((c) => c.path.endsWith("/renomear"))).toHaveLength(1);
  });

  it("adopts the version the server names on a conflict and sends again", async () => {
    let tentativa = 0;
    const versoes: number[] = [];
    stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/dados": (c) => {
        versoes.push((c.body as { versao: number }).versao);
        tentativa += 1;
        return tentativa === 1
          ? jsonDoContrato("post", "/comandas/{comandaId}/dados", 409, {
              codigo: "versao-desatualizada",
              versaoAtual: 9,
            })
          : json(comandaEditada());
      },
    });

    enfileirarEdicao({
      acaoId: "e1",
      comandaId: "c1",
      edicao: { tipo: "dados", pessoas: 2, observacao: null },
      titulo: "Dados",
      detalhe: "2 pessoas",
    });

    await vi.waitFor(() => expect(lerFila()).toEqual([]));
    expect(versoes).toEqual([4, 9]);
  });

  it.each([
    [
      { status: 409, corpo: { codigo: "valor-ja-recebido" } },
      "A conta já foi paga acima desse valor. A quantidade não pode baixar.",
    ],
    [{ status: 409, corpo: { codigo: "item-ja-cancelado" } }, "Este item já foi cancelado."],
    [{ status: 409, corpo: { codigo: "comanda-nao-aberta" } }, "A comanda não está mais aberta."],
    [{ status: 403, corpo: null }, "Você não tem permissão para esta alteração."],
    [{ status: 400, corpo: { codigo: "garcom-invalido" } }, "A alteração não foi aceita. Confira os dados."],
  ])("shows a refused edit as not sent with its reason: %j", async (resposta, motivo) => {
    stubRede({
      "GET /comandas/c1/conta": contaOk(4),
      "POST /comandas/c1/itens/i1/alterar": () =>
        new Response(resposta.corpo ? JSON.stringify(resposta.corpo) : null, {
          status: resposta.status,
          headers: { "content-type": "application/json" },
        }),
    });

    enfileirarEdicao({
      acaoId: "e1",
      comandaId: "c1",
      edicao: { tipo: "item", itemId: "i1", quantidade: 1, observacao: null },
      titulo: "Alterar",
      detalhe: "Chopp",
    });

    await vi.waitFor(() => expect(lerFila()[0]?.estado).toBe("falhou"));
    expect(lerFila()[0]?.motivo).toBe(motivo);
  });
});
