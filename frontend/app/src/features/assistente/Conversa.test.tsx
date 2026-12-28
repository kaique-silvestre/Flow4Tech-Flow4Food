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
