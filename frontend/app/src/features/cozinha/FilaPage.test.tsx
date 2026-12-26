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
  avancarComanda,
  colunaDoPedido,
  comToques,
  etapaDoPedido,
  type ItemDePreparo,
  nomeDaComanda,
  type PedidoDePreparo,
  porComanda,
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
  motivoDaRecusa: null,
  textoDaRecusa: null,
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
  reenviadoEm: null,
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

  it("refuses an item with a reason, tells what the waiter was told and takes it back", async () => {
    const recusadoAgora = pedido("1", [
      item("a", "recusado", { motivoDaRecusa: "outro", textoDaRecusa: "queimou" }),
      item("b"),
    ]);
    const chamadas = rede(
      {
        "GET /cozinha/fila": json(fila([pedido("1", [item("a"), item("b")])])),
        "POST /cozinha/itens/a/recusar": json(recusadoAgora),
        "POST /cozinha/itens/a/voltar": json(pedido("1", [item("a"), item("b")])),
      },
      [...COZINHA, "cardapio:marcar-indisponivel"],
    );
    await renderEm("/gestao/cozinha");

    await userEvent.click(await screen.findByRole("button", { name: "Recusar item: Nº 12 · Mesa 1" }));
    const janela = within(await screen.findByRole("dialog", { name: "Recusar item" }));
    const recusar = janela.getByRole("button", { name: "Recusar item" });
    await userEvent.click(janela.getByRole("radio", { name: /Prato a/ }));
    expect(janela.getByText(/sai do cardápio desta unidade/)).toBeVisible();
    await userEvent.click(janela.getByRole("radio", { name: /Outro motivo/ }));
    expect(recusar).toBeDisabled();
    await userEvent.type(janela.getByLabelText("Recado para o garçom"), "queimou");
    await userEvent.click(recusar);

    expect(await screen.findByText("Outro motivo: queimou. Avisamos o garçom.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: /Prato a.*Desfazer a recusa/ }));
    await waitFor(() => expect(screen.queryByText(/Avisamos o garçom/)).toBeNull());
    expect(toques(chamadas)).toEqual([
      ["/cozinha/itens/a/recusar", { acaoId: expect.any(String), de: "novo", motivo: "outro", texto: "queimou" }],
      ["/cozinha/itens/a/voltar", { acaoId: expect.any(String), de: "recusado" }],
    ]);
  });

  it("keeps a cancelled item struck through until somebody says they saw it, also for who only watches", async () => {
    const chamadas = rede(
      {
        "GET /cozinha/fila": json(fila([pedido("1", [item("a", "cancelado", { ciente: false }), item("b")])])),
        "POST /cozinha/itens/a/ciente": json(pedido("1", [item("a", "cancelado", { ciente: true }), item("b")])),
      },
      ["cozinha:ver-fila"],
    );
    await renderEm("/gestao/cozinha");

    await userEvent.click(await screen.findByRole("button", { name: "Ciente: Prato a cancelado, Nº 12 · Mesa 1" }));
    await waitFor(() => expect(screen.queryByRole("button", { name: /Ciente/ })).toBeNull());
    expect(screen.getByText("Cancelado")).toBeVisible();
    expect(toques(chamadas).map(([c]) => c)).toEqual(["/cozinha/itens/a/ciente"]);
  });

  it("sends an order again: it goes to the top, marked, and cannot be sent again once ready", async () => {
    const doisMin = pedido("2", [item("c")], { enviadoEm: haMinutos(2) });
    const chamadas = rede(
      {
        "GET /cozinha/fila": json(fila([pedido("1", [item("a")]), doisMin, pedido("3", [item("d", "pronto")])])),
        "POST /cozinha/pedidos/2/reenviar": json({ ...doisMin, reenviadoEm: haMinutos(0) }),
      },
      [...COZINHA, "cozinha:reenviar-pedido"],
    );
    await renderEm("/gestao/cozinha");

    await userEvent.click(await screen.findByRole("button", { name: "Reenviar: Nº 12 · Mesa 2" }));
    expect(await screen.findByText("Reenvio")).toBeVisible();
    const novos = screen.getByRole("region", { name: "Novos" });
    expect(within(novos).getAllByRole("heading", { level: 3 })[0]).toHaveTextContent("Mesa 2");
    expect(screen.queryByRole("button", { name: "Reenviar: Nº 12 · Mesa 3" })).toBeNull();
    expect(toques(chamadas)).toEqual([["/cozinha/pedidos/2/reenviar", { acaoId: expect.any(String) }]]);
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

describe("the queue by comanda", () => {
  const DUAS = [
    pedido("1", [item("a"), item("b")], { comandaId: "x", comandaIdentificacao: "Mesa 7", enviadoEm: haMinutos(20.5) }),
    pedido("2", [item("c")], { comandaId: "x", comandaIdentificacao: "Mesa 7", pracaId: "bar" }),
    pedido("3", [item("d", "pronto")], { comandaIdentificacao: "Mesa 9" }),
  ];
  const abrir = async () => {
    await userEvent.click(await screen.findByRole("button", { name: "Por comanda" }));
  };

  it("moves the whole comanda from its row, all its stations, and takes it back", async () => {
    const chamadas = rede({
      "GET /cozinha/fila": json(fila(DUAS)),
      "POST /cozinha/pedidos/1/comecar": json({
        ...DUAS[0],
        itens: [item("a", "em-preparo"), item("b", "em-preparo")],
      }),
      "POST /cozinha/pedidos/2/comecar": json({ ...DUAS[1], itens: [item("c", "em-preparo")] }),
      "POST /cozinha/pedidos/1/voltar": json(DUAS[0]),
      "POST /cozinha/pedidos/2/voltar": json(DUAS[1]),
    });
    const { unmount } = await renderEm("/gestao/cozinha");
    await abrir();

    const linha = within(screen.getByRole("list", { name: "Comandas a preparar" })).getByRole("listitem");
    expect(linha).toHaveTextContent("20 min");
    expect(linha).toHaveTextContent("Atrasado");
    expect(within(screen.getByRole("list", { name: "Prontas, esperando o garçom" })).getByText(/Mesa 9/)).toBeVisible();
    await userEvent.click(within(linha).getByRole("button", { name: "Começar: Nº 12 · Mesa 7" }));
    expect(await screen.findByRole("button", { name: "Tudo pronto: Nº 12 · Mesa 7" })).toBeEnabled();
    await userEvent.click(screen.getByRole("button", { name: "Desfazer" }));
    expect(await screen.findByRole("button", { name: "Começar: Nº 12 · Mesa 7" })).toBeVisible();
    expect(toques(chamadas).map(([caminho]) => caminho)).toEqual([
      "/cozinha/pedidos/1/comecar",
      "/cozinha/pedidos/2/comecar",
      "/cozinha/pedidos/1/voltar",
      "/cozinha/pedidos/2/voltar",
    ]);
    unmount();

    // The choice is of this device.
    await renderEm("/gestao/cozinha");
    expect(await screen.findByRole("button", { name: "Por comanda" })).toHaveAttribute("aria-pressed", "true");
  });

  it("opens the items of a comanda to move one by one, and one already ready goes back", async () => {
    const mista = pedido("1", [item("a", "pronto"), item("b", "em-preparo"), item("c", "cancelado")]);
    const chamadas = rede({
      "GET /cozinha/fila": json(fila([mista])),
      "POST /cozinha/itens/a/voltar": json({ ...mista, itens: [item("a", "em-preparo"), item("b", "em-preparo")] }),
      "POST /cozinha/pedidos/1/voltar": json({ ...mista, itens: [item("a"), item("b")] }),
    });
    await renderEm("/gestao/cozinha");
    await abrir();
    const nome = await screen.findByRole("button", { name: "Nº 12 · Mesa 1" });
    expect(nome).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(nome);
    await userEvent.click(await screen.findByRole("button", { name: /Prato a.*Voltar/ }));
    await waitFor(() =>
      expect(toques(chamadas)).toEqual([["/cozinha/itens/a/voltar", { acaoId: expect.any(String), de: "pronto" }]]),
    );
    expect(await screen.findByRole("button", { name: /Prato a.*Marcar pronto/ })).toBeVisible();
    // The items also take back a comanda begun by mistake.
    await userEvent.click(screen.getByRole("button", { name: "Voltar: Nº 12 · Mesa 1" }));
    expect(await screen.findByRole("button", { name: /Prato a.*Começar/ })).toBeVisible();
    expect(toques(chamadas).at(-1)).toEqual([
      "/cozinha/pedidos/1/voltar",
      { acaoId: expect.any(String), de: "em-preparo" },
    ]);
  });

  it("stops at the first refusal and says why", async () => {
    const chamadas = rede({
      "GET /cozinha/fila": json(fila(DUAS)),
      "POST /cozinha/pedidos/1/comecar": json({ codigo: "etapa-mudou", etapaAtual: "pronto" }, { status: 409 }),
    });
    await renderEm("/gestao/cozinha");
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Começar: Nº 12 · Mesa 7" }));
    expect(await screen.findByText(/Outra pessoa já mexeu/)).toBeVisible();
    expect(toques(chamadas)).toHaveLength(1);
  });

  it("knows the step of the whole comanda", () => {
    const de = (...pedidos: PedidoDePreparo[]) => porComanda(pedidos.map((p) => ({ ...p, comandaId: "x" })))[0]!;
    const passos = (c: ReturnType<typeof de>, curta = false) => {
      const passo = avancarComanda(c, curta);
      return [passo?.nome, passo?.toques.map((t) => `${t.pedidoId}:${t.acao}:${t.de}`)];
    };
    const [novo, meio, pronto] = [
      pedido("1", [item("a")]),
      pedido("2", [item("b", "em-preparo")]),
      pedido("3", [item("c", "pronto")]),
    ];
    expect(passos(de(novo, pronto))).toEqual(["Começar", ["1:comecar:novo"]]);
    expect(passos(de(novo, meio, pronto))).toEqual([
      "Tudo pronto",
      ["1:comecar:novo", "1:pronto:em-preparo", "2:pronto:em-preparo"],
    ]);
    expect(passos(de(novo), true)).toEqual(["Tudo pronto", ["1:pronto:novo"]]);
    expect(passos(de(pronto))).toEqual(["Entregue", ["3:entregue:pronto"]]);
    expect(avancarComanda(de(pedido("4", [item("d", "cancelado")])), false)).toBeNull();
    expect(avancarComanda(de(novo, meio), false)?.permissoes).toEqual([
      "cozinha:marcar-pronto",
      "cozinha:marcar-preparo",
    ]);
  });
});

describe("the screen of the wall", () => {
  it("covers the app, keeps what is behind out of reach, is remembered and leaves by Esc", async () => {
    rede({ "GET /cozinha/fila": json(fila([])) });
    const primeira = await renderEm("/gestao/cozinha");
    await userEvent.click(await screen.findByRole("button", { name: "Tela cheia" }));
    expect(
      within(screen.getByRole("region", { name: /Cozinha e bar/ })).getByRole("heading", { level: 1 }),
    ).toBeVisible();
    expect(screen.getByRole("link", { name: "Comandas" }).closest("[inert]")).not.toBeNull();
    primeira.unmount();

    await renderEm("/gestao/cozinha");
    expect(await screen.findByRole("button", { name: "Sair da tela cheia" })).toBeVisible();
    await userEvent.keyboard("{Escape}");
    expect(await screen.findByRole("button", { name: "Tela cheia" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Comandas" }).closest("[inert]")).toBeNull();
  });

  it("sounds once for each new order of the station, never for the ones already there, and can be turned off", async () => {
    const tons = vi.fn();
    class Audio extends EventTarget {
      state = "suspended";
      currentTime = 0;
      destination = {};
      resume() {
        this.state = "running";
        this.dispatchEvent(new Event("statechange"));
        return Promise.resolve();
      }
      close = () => Promise.resolve();
      createOscillator = () => ({ frequency: {}, connect: (x: unknown) => x, start: tons, stop: () => undefined });
      createGain = () => ({
        gain: { setValueAtTime: () => undefined, exponentialRampToValueAtTime: () => undefined },
        connect: (x: unknown) => x,
      });
    }
    vi.stubGlobal("AudioContext", Audio);
    window.localStorage.setItem("f4t-cozinha-praca", '"bar"');
    const fluxo = fluxoControlavel();
    let atual = fila([pedido("1", [item("a")], { pracaId: "bar" })]);
    rede({ "GET /cozinha/fila": () => Response.json(atual), "GET /cozinha/fluxo": fluxo.resposta });
    await renderEm("/gestao/cozinha");
    const chegar = async (versao: number, novo: PedidoDePreparo) => {
      atual = fila([...atual.pedidos, novo], { versao });
      act(() => fluxo.enviar(`event: pedido\ndata: {"pedidoId":"n","versao":${versao},"comandaId":"c"}\n\n`));
      await waitFor(() => expect(screen.getByRole("button", { name: `Todas ${atual.pedidos.length}` })).toBeVisible());
    };

    // The page is silent until its first touch, and says so; that touch does not turn the sound off.
    await userEvent.click(await screen.findByRole("button", { name: "Toque para ouvir o som" }));
    expect(await screen.findByRole("button", { name: "Som ligado" })).toBeVisible();
    expect(tons).not.toHaveBeenCalled();
    await chegar(2, pedido("2", [item("b")]));
    expect(tons).not.toHaveBeenCalled();
    await chegar(3, pedido("3", [item("c")], { pracaId: "bar" }));
    expect(tons).toHaveBeenCalledTimes(2);

    await userEvent.click(screen.getByRole("button", { name: "Som ligado" }));
    expect(screen.getByRole("button", { name: "Som desligado" })).toBeVisible();
    await chegar(4, pedido("4", [item("d")], { pracaId: "bar" }));
    expect(tons).toHaveBeenCalledTimes(2);
  });
});

describe("the queue on the phone", () => {
  const larguraDaJanela = (px: number) =>
    Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
  beforeEach(() => larguraDaJanela(390));
  afterEach(() => larguraDaJanela(1024));

  it("has a chip per station and a tab per step, with the counts, and the orders of one step at a time", async () => {
    window.localStorage.setItem("f4t-cozinha-visao", '"comandas"');
    window.localStorage.setItem("f4t-cozinha-monitor", "true");
    rede({
      "GET /cozinha/fila": json(
        fila([
          pedido("1", [item("a")], { enviadoEm: haMinutos(20.5) }),
          pedido("2", [item("b", "em-preparo")], { pracaId: "bar" }),
        ]),
      ),
    });
    await renderEm("/gestao/cozinha");

    expect(await screen.findByRole("tab", { name: "Novos 1" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("heading", { name: "Nº 12 · Mesa 1" })).toBeVisible();
    expect(screen.getByText("Atrasado")).toBeVisible();
    expect(screen.queryByRole("heading", { name: "Nº 12 · Mesa 2" })).toBeNull();
    // The screen of the wall and the list by comanda are not for the phone, whatever this device remembers.
    expect(screen.queryByRole("button", { name: /tela cheia|Por comanda/i })).toBeNull();
    expect(screen.getByRole("link", { name: "Mais" })).toHaveAttribute("aria-current", "page");

    await userEvent.click(screen.getByRole("tab", { name: "Em preparo 1" }));
    expect(screen.getByRole("button", { name: "Marcar pronto: Nº 12 · Mesa 2" })).toBeVisible();
    await userEvent.click(
      within(screen.getByRole("group", { name: "Praça" })).getByRole("button", { name: "Cozinha 1" }),
    );
    expect(screen.getByRole("tab", { name: "Em preparo 0" })).toBeVisible();
    expect(screen.getByText("Nada em preparo")).toBeVisible();
  });

  it("keeps the touches of a lost connection, shows them done and sends each one once, in order", async () => {
    let semRede = true;
    let servidor = pedido("1", [item("a")]);
    const aplicados = new Set<string>();
    const responder =
      (etapa: string) =>
      ({ body }: Chamada) => {
        const { acaoId } = body as { acaoId: string };
        // The first touch arrives and only its answer is lost.
        if (!aplicados.has(acaoId)) {
          aplicados.add(acaoId);
          servidor = pedido("1", [item("a", etapa)]);
        }

        if (semRede) {
          throw new TypeError("rede");
        }

        return Response.json(servidor);
      };
    const chamadas = rede({
      "GET /cozinha/fila": () => Response.json(fila([servidor])),
      "POST /cozinha/pedidos/1/comecar": responder("em-preparo"),
      "POST /cozinha/pedidos/1/pronto": responder("pronto"),
    });
    await renderEm("/gestao/cozinha");

    await userEvent.click(await screen.findByRole("button", { name: "Começar: Nº 12 · Mesa 1" }));
    await userEvent.click(await screen.findByRole("tab", { name: "Em preparo 1" }));
    await userEvent.click(screen.getByRole("button", { name: "Marcar pronto: Nº 12 · Mesa 1" }));
    expect(await screen.findByRole("tab", { name: "Prontos 1" })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: /2 ações pendentes/ }));
    expect(screen.getByText("Começar · Nº 12 · Mesa 1")).toBeVisible();
    expect(screen.queryByText(/Sem conexão. Toque de novo/)).toBeNull();

    semRede = false;
    await userEvent.click(screen.getAllByRole("button", { name: /Tentar/ })[0] as HTMLElement);
    await waitFor(() => expect(screen.queryByText(/pendente/)).toBeNull());
    expect(screen.getByRole("tab", { name: "Prontos 1" })).toBeVisible();
    const enviados = toques(chamadas);
    const ids = (rota: string) =>
      new Set(enviados.filter(([c]) => c.endsWith(rota)).map(([, b]) => (b as { acaoId: string }).acaoId));
    expect(ids("/comecar").size).toBe(1);
    expect(ids("/pronto").size).toBe(1);
    expect(enviados.at(-1)?.[0]).toBe("/cozinha/pedidos/1/pronto");
  });

  it("refuses an item only with a connection: the refusal never waits in the queue of the phone", async () => {
    let semRede = true;
    const chamadas = rede({
      "GET /cozinha/fila": json(fila([pedido("1", [item("a")])])),
      "POST /cozinha/itens/a/recusar": () => {
        if (semRede) {
          throw new TypeError("rede");
        }

        return Response.json(pedido("1", [item("a", "recusado", { motivoDaRecusa: "problema" })]));
      },
    });
    await renderEm("/gestao/cozinha");
    const recusar = async () => {
      await userEvent.click(await screen.findByRole("button", { name: "Recusar item: Nº 12 · Mesa 1" }));
      const janela = within(await screen.findByRole("dialog"));
      await userEvent.click(janela.getByRole("radio", { name: /Problema no preparo/ }));
      await userEvent.click(janela.getByRole("button", { name: "Recusar item" }));
    };

    await recusar();
    expect(await screen.findByText("Sem conexão. Toque de novo para repetir.")).toBeVisible();
    expect(screen.queryByText(/pendente/)).toBeNull();
    semRede = false;
    await recusar();
    expect(await screen.findByText(/Avisamos o garçom/)).toBeVisible();
    // The answer that was lost is asked for again as the same act.
    expect(new Set(toques(chamadas).map(([, b]) => (b as { acaoId: string }).acaoId)).size).toBe(1);
  });

  it("is reached from Mais, which counts the orders still to make ready", async () => {
    rede({
      "GET /cozinha/fila": json(fila([])),
      "GET /cozinha/resumo": json({
        usaFila: true,
        versao: 1,
        tempoAlvoMinutos: 15,
        agora: new Date().toISOString(),
        naoProntos: [haMinutos(1), haMinutos(2)],
        prontos: 1,
        comandas: [],
      }),
    });
    const { router } = await renderEm("/salao/mais");
    await userEvent.click(await screen.findByRole("link", { name: "Cozinha e bar 2 pedidos na fila" }));
    expect(router.state.location.pathname).toBe("/gestao/cozinha");
  });
});

describe("rules of the board", () => {
  it("draws the queue as the waiting touches will leave it, and only from the step they were given", () => {
    const dois = pedido("1", [item("a"), item("b", "em-preparo")]);
    const etapas = (toques: Parameters<typeof comToques>[1], curta = false, de = dois) =>
      comToques([de], toques, curta)[0]?.itens.map((i) => i.etapa);
    expect(etapas([{ pedidoId: "1", acao: "comecar", de: "novo" }])).toEqual(["em-preparo", "em-preparo"]);
    expect(
      etapas([
        { pedidoId: "1", acao: "comecar", de: "novo" },
        { pedidoId: "1", acao: "pronto", de: "em-preparo" },
      ]),
    ).toEqual(["pronto", "pronto"]);
    expect(etapas([{ pedidoId: "1", itemId: "b", acao: "pronto", de: "em-preparo" }])).toEqual(["novo", "pronto"]);
    // Already past that step, or of another order: nothing moves.
    expect(etapas([{ pedidoId: "1", acao: "pronto", de: "em-preparo" }])).toEqual(["novo", "em-preparo"]);
    expect(etapas([{ pedidoId: "2", acao: "comecar", de: "novo" }])).toEqual(["novo", "em-preparo"]);
    const pronto = pedido("1", [item("a", "pronto")]);
    expect(etapas([{ pedidoId: "1", acao: "voltar", de: "pronto" }], false, pronto)).toEqual(["em-preparo"]);
    expect(etapas([{ pedidoId: "1", acao: "voltar", de: "pronto" }], true, pronto)).toEqual(["novo"]);
    // Delivered leaves the queue, unless a cancellation still waits to be seen.
    const entregar = { pedidoId: "1", acao: "entregue", de: "pronto" } as const;
    expect(etapas([entregar], false, pronto)).toBeUndefined();
    const comCancelado = pedido("1", [item("a", "pronto"), item("b", "cancelado", { ciente: false })]);
    expect(etapas([entregar], false, comCancelado)).toEqual(["entregue", "cancelado"]);
    const ciente = { pedidoId: "1", itemId: "b", acao: "ciente", de: "cancelado" } as const;
    expect(etapas([entregar, ciente], false, comCancelado)).toBeUndefined();
  });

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
