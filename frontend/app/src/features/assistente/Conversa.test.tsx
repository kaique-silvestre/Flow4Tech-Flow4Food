import type { components } from "@flow4tech/api-client";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  fluxoControlavel,
  json,
  jsonDoContrato,
  renderEm,
  sessaoJson,
  stubRede,
  TODAS_AS_FUNCIONALIDADES,
  TODAS_AS_PERMISSOES,
} from "../../test-utils";

import { lerFila } from "../fila/fila";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Troca = components["schemas"]["TrocaDoAssistenteDto"];
const ID = "0197e2e0-0000-7000-8000-0000000000c1";
const TROCA = "0197e2e0-0000-7000-8000-0000000000d1";
const TELA = `/salao/assistente?conversa=${ID}`;
const evento = (nome: string, dados: object) => `event: ${nome}\ndata: ${JSON.stringify(dados)}\n\n`;
const inicio = evento("inicio", { conversaId: ID, trocaId: TROCA });
const trocaDe = (extra: Partial<Troca> = {}): Troca => ({
  id: TROCA,
  pergunta: "Como fecho o caixa?",
  resposta: "Abra o Caixa.",
  telas: [],
  propostas: [],
  estado: "completa",
  falha: null,
  ...extra,
});
const conversa = (...trocas: Troca[]) =>
  jsonDoContrato("get", "/assistente/conversas/{conversaId}", 200, { id: ID, titulo: "Como fecho o caixa?", trocas });
const situacao = (pronto: boolean) => jsonDoContrato("get", "/assistente/situacao", 200, { pronto });
const permissoes = (...extra: string[]) => json({ permissoes: [...TODAS_AS_PERMISSOES, "ia:usar", ...extra] });
const base = (extra: Parameters<typeof stubRede>[0] = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": permissoes(),
  "GET /funcionalidades": json({ ligadas: [...TODAS_AS_FUNCIONALIDADES, "assistente"] }),
  "GET /assistente/situacao": situacao(true),
  "GET /assistente/conversas": json([]),
  ...extra,
});
const enviar = async (usuario: ReturnType<typeof userEvent.setup>, texto: string) => {
  await usuario.type(await screen.findByRole("textbox", { name: "Mensagem para o assistente" }), texto);
  await usuario.click(screen.getByRole("button", { name: "Enviar" }));
};

describe("conversa com o assistente", () => {
  it("suggests questions about the house only to who may see the answer", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "ia:usar"] }) }));
    await renderEm("/salao/assistente");

    expect(await screen.findByRole("button", { name: "Que mesas estão abertas?" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Quanto vendi ontem?" })).toBeNull();
    expect(screen.getByRole("button", { name: "Como fecho o caixa?" })).toBeVisible();
  });

  it("writes the answer little by little and offers the button that opens the screen", async () => {
    const usuario = userEvent.setup();
    const fluxo = fluxoControlavel();
    const chamadas = stubRede(base({ "POST /assistente/conversas": fluxo.resposta }));
    const { router } = await renderEm("/salao/assistente");

    await enviar(usuario, "Como fecho o caixa?");
    expect(await screen.findByText("Pensando…")).toBeVisible();
    await act(async () => fluxo.enviar(inicio + evento("texto", { texto: "Abra o " })));
    expect(await screen.findByText("Abra o")).toBeVisible();
    await act(async () => fluxo.enviar(evento("texto", { texto: "Caixa." })));
    expect(await screen.findByText("Abra o Caixa.")).toBeVisible();
    await act(async () => fluxo.enviar(evento("tela", { nome: "Caixa", caminho: "/salao/mais" })));
    await act(async () => fluxo.enviar(evento("fim", { estado: "completa", falha: null })));

    expect(await screen.findByRole("button", { name: "Enviar" })).toBeVisible();
    expect(chamadas.find((c) => c.path === "/assistente/conversas" && c.method === "POST")?.body).toEqual({
      texto: "Como fecho o caixa?",
    });
    // What was just written is not asked for again, and the address finds it after a reload.
    expect(chamadas.some((c) => c.path === `/assistente/conversas/${ID}`)).toBe(false);
    expect(router.state.location.search).toEqual({ conversa: ID });
    await usuario.click(screen.getByRole("button", { name: "Abrir Caixa" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/salao/mais"));
  });

  it("shows HTML, a picture and a link as the characters they are", async () => {
    const hostil = '<img src=x onerror="alert(1)"> [clique](https://fora.example) https://fora.example **a**';
    stubRede(base({ [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ resposta: hostil })) }));
    await renderEm(TELA);

    const falas = await screen.findByRole("log");
    expect(await within(falas).findByText(hostil)).toBeVisible();
    expect(falas.querySelector("img, a, strong, script")).toBeNull();
  });

  it("stops the answer, keeps what was written and goes on in the same conversation", async () => {
    const usuario = userEvent.setup();
    const primeiro = fluxoControlavel();
    const segundo = fluxoControlavel();
    const chamadas = stubRede(
      base({
        "POST /assistente/conversas": primeiro.resposta,
        [`POST /assistente/conversas/${ID}/perguntas`]: segundo.resposta,
      }),
    );
    await renderEm("/salao/assistente");

    await enviar(usuario, "Oi");
    await act(async () => primeiro.enviar(inicio + evento("texto", { texto: "Comecei" })));
    await screen.findByText("Comecei");
    await usuario.click(screen.getByRole("button", { name: "Parar" }));
    // The server closes its side when the browser lets go.
    await act(async () => primeiro.fechar());
    expect(await screen.findByText("Resposta interrompida.")).toBeVisible();
    expect(screen.getByText("Comecei")).toBeVisible();

    await enviar(usuario, "Continue");
    await waitFor(() => expect(chamadas.some((c) => c.path.endsWith("/perguntas"))).toBe(true));
    await act(async () =>
      segundo.enviar(
        evento("inicio", { conversaId: ID, trocaId: "t2" }) +
          evento("texto", { texto: "Pronto" }) +
          evento("fim", { estado: "completa", falha: null }),
      ),
    );
    expect(await screen.findByText("Pronto")).toBeVisible();
    expect(screen.getByText("Comecei")).toBeVisible();
  });

  it.each([
    ["sem-credito", /sem crédito. Avise quem cuida/],
    ["muitos-pedidos", /Espere um minuto/],
    ["provedor-fora", /Tente de novo em alguns minutos/],
    ["recusou", /perguntar de outro jeito/],
    ["chave-recusada", /Avise quem cuida das configurações/],
  ])("explains %s in plain words and offers to ask again", async (falha, frase) => {
    stubRede(
      base({ [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ resposta: "", estado: "falhou", falha })) }),
    );
    await renderEm(TELA);
    expect(await screen.findByText(frase)).toBeVisible();
    expect(screen.getByRole("button", { name: "Perguntar de novo" })).toBeVisible();
    expect(screen.queryByText(falha)).toBeNull();
  });

  it.each([
    ["limite-do-dia", /limite de perguntas de hoje. Amanhã/],
    ["teto-do-mes", /Ele volta no dia 1º/],
  ])("explains %s and does not offer what would be refused again", async (codigo, frase) => {
    const usuario = userEvent.setup();
    stubRede(base({ "POST /assistente/conversas": json({ codigo }, { status: 409 }) }));
    await renderEm("/salao/assistente");
    await usuario.click(await screen.findByRole("button", { name: "Como fecho o caixa?" }));
    expect(await screen.findByText(frase)).toBeVisible();
    expect(screen.queryByRole("button", { name: "Perguntar de novo" })).toBeNull();
    expect(screen.getByRole("button", { name: "Enviar" })).toBeEnabled();
  });

  it("finds the state of a conversation reloaded in the middle of an answer", async () => {
    let leituras = 0;
    stubRede(
      base({
        [`GET /assistente/conversas/${ID}`]: () =>
          conversa(trocaDe({ resposta: "Abra", estado: leituras++ === 0 ? "andamento" : "interrompida" })),
      }),
    );
    await renderEm(TELA);
    expect(await screen.findByText("Abra")).toBeVisible();
    expect(await screen.findByText("Resposta interrompida.", {}, { timeout: 4000 })).toBeVisible();
    expect(screen.getByRole("button", { name: "Enviar" })).toBeEnabled();
  });

  it("lists the kept conversations, opens one and deletes it after asking", async () => {
    const usuario = userEvent.setup();
    const lista = [{ id: ID, titulo: "Como fecho o caixa?", usadaEm: "2026-12-28T12:00:00Z" }];
    const chamadas = stubRede(
      base({
        "GET /assistente/conversas": () => jsonDoContrato("get", "/assistente/conversas", 200, lista),
        [`GET /assistente/conversas/${ID}`]: conversa(trocaDe()),
        [`DELETE /assistente/conversas/${ID}`]: () => {
          lista.length = 0;
          return new Response(null, { status: 204 });
        },
      }),
    );
    await renderEm("/salao/assistente");
    await usuario.click(await screen.findByRole("button", { name: "Conversas" }));
    await usuario.click(await screen.findByRole("button", { name: /^Como fecho o caixa/ }));
    expect(await screen.findByText("Abra o Caixa.")).toBeVisible();

    await usuario.click(screen.getByRole("button", { name: "Conversas" }));
    await usuario.click(await screen.findByRole("button", { name: "Apagar: Como fecho o caixa?" }));
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(false);
    const janela = await screen.findByRole("dialog", { name: "Apagar esta conversa?" });
    await usuario.click(within(janela).getByRole("button", { name: "Apagar" }));
    expect(await screen.findByText("Nenhuma conversa guardada")).toBeVisible();
  });
});

describe("quem vê o assistente", () => {
  it("has a row in Mais on the phone and no floating button over the salão", async () => {
    vi.stubGlobal("innerWidth", 390);
    stubRede(base());
    await renderEm("/salao/mais");
    expect(await screen.findByRole("link", { name: "Assistente" })).toHaveAttribute("href", "/salao/assistente");
    expect(screen.queryByRole("button", { name: "Assistente" })).toBeNull();
  });

  it("opens beside the screen on the computer and stays open from screen to screen", async () => {
    vi.stubGlobal("innerWidth", 1440);
    const usuario = userEvent.setup();
    stubRede(base({ [`GET /assistente/conversas/${ID}`]: conversa(trocaDe()) }));
    const { router } = await renderEm("/salao/mais");
    await usuario.click(await screen.findByRole("button", { name: "Assistente" }));
    const painel = await screen.findByRole("region", { name: "Assistente" });
    const campo = await within(painel).findByRole("textbox", { name: "Mensagem para o assistente" });
    await waitFor(() => expect(campo).toHaveFocus());
    await act(() => router.navigate({ to: "/gestao/agenda/assistente" }));
    expect(screen.getByRole("textbox", { name: "Mensagem para o assistente" })).toBe(campo);

    await usuario.click(campo);
    await usuario.keyboard("{Escape}");
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(screen.getByRole("button", { name: "Assistente" })).toHaveFocus();
  });

  it("without a key, invites only who may set it up", async () => {
    stubRede(
      base({
        "GET /assistente/situacao": situacao(false),
        "GET /sessao/permissoes": permissoes("ia:configurar-chave"),
      }),
    );
    await renderEm("/salao/assistente");
    expect(await screen.findByRole("link", { name: "Configurar" })).toHaveAttribute(
      "href",
      "/gestao/agenda/assistente",
    );
    expect(screen.queryByRole("textbox")).toBeNull();
  });

  it.each([
    ["there is no key and they may not set it up", { "GET /assistente/situacao": situacao(false) }],
    ["they may not use it", { "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }],
    ["the area is off", { "GET /funcionalidades": json({ ligadas: TODAS_AS_FUNCIONALIDADES }) }],
  ])("shows nothing when %s", async (_caso, extra) => {
    stubRede(base(extra));
    await renderEm("/salao/assistente");
    expect(await screen.findByText(/permissão/)).toBeVisible();
    expect(screen.queryByRole("textbox")).toBeNull();
  });
});

type Proposta = components["schemas"]["PropostaDoAssistenteDto"];
const ABRIR = "0197e2e0-0000-7000-8000-0000000000a1";
const LANCAR = "0197e2e0-0000-7000-8000-0000000000a2";
const abrir: Proposta = {
  id: ABRIR,
  acao: "abrir_comanda",
  titulo: "Abrir comanda",
  comanda: "Mesa 12",
  itens: [],
  totalCentavos: null,
  antesCentavos: null,
  depoisCentavos: null,
  avisos: ["Esta mesa já tem uma comanda aberta."],
  motivo: null,
  estado: "pendente",
  venceEm: "2030-01-01T00:00:00Z",
  dependeDe: null,
  comandaId: ABRIR,
};
const lancar: Proposta = {
  ...abrir,
  id: LANCAR,
  acao: "lancar_itens",
  titulo: "Lançar itens",
  comanda: "Mesa 12 · comanda nova",
  itens: [{ quantidade: 3, nome: "Chopp <b>300ml</b>", detalhe: "bem gelado", valorCentavos: 3000 }],
  totalCentavos: 3000,
  antesCentavos: 0,
  depoisCentavos: 3300,
  avisos: [],
  dependeDe: ABRIR,
};
const tocar = (id: string, verbo: string) => `POST /assistente/propostas/${id}/${verbo}`;
const feita = (p: Proposta, estado: string) =>
  jsonDoContrato("post", "/assistente/propostas/{propostaId}/confirmar", 200, { ...p, estado });
const negada = (codigo: string) =>
  jsonDoContrato("post", "/assistente/propostas/{propostaId}/confirmar", 409, { codigo });
const cartao = async (nome: string) => within(await screen.findByRole("region", { name: new RegExp(`^${nome}`) }));

describe("cartões do assistente", () => {
  it("does each thing only when the person confirms it, the opening first", async () => {
    const usuario = userEvent.setup();
    const fluxo = fluxoControlavel();
    const chamadas = stubRede(
      base({
        "POST /assistente/conversas": fluxo.resposta,
        [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ propostas: [abrir, lancar] })),
        [tocar(ABRIR, "confirmar")]: feita(abrir, "confirmada"),
        [tocar(LANCAR, "confirmar")]: feita(lancar, "confirmada"),
      }),
    );
    const { router } = await renderEm("/salao/assistente");
    await enviar(usuario, "abre a mesa 12 e lança 3 chopes");
    await act(async () => fluxo.enviar(inicio + evento("proposta", abrir) + evento("proposta", lancar)));

    const abertura = await cartao("Abrir comanda");
    const itens = await cartao("Lançar itens");
    expect(abertura.getByText("Esta mesa já tem uma comanda aberta.")).toBeVisible();
    expect(itens.getByText(/3x Chopp <b>300ml<\/b>/)).toBeVisible();
    expect(itens.getByText("R$ 33,00")).toBeVisible();
    // Nothing to tap while it is still writing.
    expect(abertura.getByRole("button", { name: "Confirmar" })).toBeDisabled();
    await act(async () => fluxo.enviar(evento("fim", { estado: "completa", falha: null })));

    await waitFor(() => expect(abertura.getByRole("button", { name: "Confirmar" })).toBeEnabled());
    expect(itens.getByRole("button", { name: "Confirmar" })).toBeDisabled();
    expect(itens.getByText("Confirme primeiro a abertura da comanda.")).toBeVisible();
    expect(chamadas.some((c) => c.path.includes("/propostas/"))).toBe(false);

    await usuario.click(abertura.getByRole("button", { name: "Confirmar" }));
    expect(await abertura.findByText("✓ Feito.")).toBeVisible();
    await usuario.click(itens.getByRole("button", { name: "Confirmar" }));
    expect(await itens.findByText("✓ Feito.")).toBeVisible();
    expect(chamadas.filter((c) => c.path.includes("/propostas/")).map((c) => c.path)).toEqual([
      `/assistente/propostas/${ABRIR}/confirmar`,
      `/assistente/propostas/${LANCAR}/confirmar`,
    ]);
    await usuario.click(itens.getByRole("button", { name: "Ver comanda" }));
    await waitFor(() => expect(router.state.location.pathname).toBe(`/salao/comanda/${ABRIR}`));
  });

  it("said no to the opening, the launch falls with it", async () => {
    const usuario = userEvent.setup();
    stubRede(
      base({
        [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ propostas: [abrir, lancar] })),
        [tocar(ABRIR, "descartar")]: feita(abrir, "descartada"),
      }),
    );
    await renderEm(TELA);

    const abertura = await cartao("Abrir comanda");
    await usuario.click(abertura.getByRole("button", { name: "Cancelar" }));
    expect(await abertura.findByText("Cancelado. Nada foi gravado.")).toBeVisible();
    const itens = await cartao("Lançar itens");
    expect(itens.queryByRole("button", { name: "Confirmar" })).toBeNull();
    expect(itens.getByRole("button", { name: "Pedir de novo" })).toBeVisible();
  });

  it.each([
    ["mudou", /mudou depois deste cartão/, false],
    ["vencida", /passou do tempo/, false],
    ["sem-estoque", /não cobre mais/, true],
    ["acima-do-limite", /passa do seu limite/, true],
    ["nao-permitida", /acesso ou uma escolha/, true],
  ])(
    "refused with %s it says why, and a card that is over can only be asked for again",
    async (codigo, frase, continua) => {
      const usuario = userEvent.setup();
      const guardadas = conversa(trocaDe({ propostas: [{ ...lancar, dependeDe: null }] }));
      stubRede(base({ [`GET /assistente/conversas/${ID}`]: guardadas, [tocar(LANCAR, "confirmar")]: negada(codigo) }));
      await renderEm(TELA);

      const itens = await cartao("Lançar itens");
      await usuario.click(itens.getByRole("button", { name: "Confirmar" }));
      expect(await itens.findByText(frase)).toBeVisible();
      expect(itens.queryByRole("button", { name: "Confirmar" }) !== null).toBe(continua);
      expect(itens.queryByRole("button", { name: "Pedir de novo" }) !== null).toBe(!continua);
    },
  );

  it("a discount shows what it takes, the reason and the bill before and after", async () => {
    const desconto: Proposta = {
      ...lancar,
      acao: "dar_desconto",
      titulo: "Dar desconto",
      comanda: "Mesa 12",
      itens: [{ quantidade: null, nome: "Desconto de 10%", detalhe: null, valorCentavos: -1000 }],
      totalCentavos: -1000,
      antesCentavos: 11000,
      depoisCentavos: 9900,
      motivo: "Aniversário",
      dependeDe: null,
    };
    stubRede(base({ [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ propostas: [desconto] })) }));
    await renderEm(TELA);

    const item = await cartao("Dar desconto");
    expect(item.getByText("Desconto de 10%")).toBeVisible();
    expect(item.getByText(/^-\s?R\$\s10,00$/)).toBeVisible();
    expect(item.getByText("Motivo: Aniversário")).toBeVisible();
    expect(item.getByText(/R\$\s110,00 → R\$\s99,00/)).toBeVisible();
  });

  it("the card that cancels an item warns about the kitchen and says no without the word cancel", async () => {
    const usuario = userEvent.setup();
    const cancelar: Proposta = {
      ...lancar,
      acao: "cancelar_item",
      titulo: "Cancelar item",
      itens: [{ quantidade: 1, nome: "Caipirinha", detalhe: "Limão", valorCentavos: -2000 }],
      avisos: ["Este item já está em preparo na cozinha ou no bar."],
      motivo: "cliente desistiu",
      dependeDe: null,
    };
    const chamadas = stubRede(
      base({
        [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ propostas: [cancelar] })),
        [tocar(LANCAR, "descartar")]: feita(cancelar, "descartada"),
      }),
    );
    await renderEm(TELA);

    const item = await cartao("Cancelar item");
    expect(item.getByText("Este item já está em preparo na cozinha ou no bar.")).toBeVisible();
    expect(item.queryByRole("button", { name: "Cancelar" })).toBeNull();
    await usuario.click(item.getByRole("button", { name: "Não cancelar" }));
    expect(await item.findByText("O item continua na comanda.")).toBeVisible();
    expect(chamadas.some((c) => c.path.endsWith("/confirmar"))).toBe(false);
  });

  it("without a connection it waits for one: nothing goes to the queue", async () => {
    stubRede(
      base({ [`GET /assistente/conversas/${ID}`]: conversa(trocaDe({ propostas: [{ ...lancar, dependeDe: null }] })) }),
    );
    await renderEm(TELA);
    const itens = await cartao("Lançar itens");

    act(() => void window.dispatchEvent(new Event("offline")));
    expect(itens.getByRole("button", { name: "Confirmar" })).toBeDisabled();
    expect(itens.getByText("Sem conexão. Confirme quando ela voltar.")).toBeVisible();
    expect(lerFila()).toEqual([]);
    act(() => void window.dispatchEvent(new Event("online")));
    expect(itens.getByRole("button", { name: "Confirmar" })).toBeEnabled();
  });
});
