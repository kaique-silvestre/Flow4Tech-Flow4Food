import { onlineManager } from "@tanstack/react-query";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { lerFila } from "../fila/fila";
import { horaDoEvento, linhaDoHistorico } from "./historico";

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
  Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  onlineManager.setOnline(true);
});

const BASE = ["comanda:ver", "comanda:cancelar-item", "mesa:ver", "produto:ver"];
const TUDO = [
  ...BASE,
  "comanda:alterar-item",
  "comanda:renomear",
  "comanda:alterar-dados",
  "comanda:trocar-garcom",
  "comanda:ver-historico",
  "comanda:cancelar",
];
const comandaJson = {
  id: "c1",
  unidadeId: "u1",
  numero: 7,
  numeroTexto: "#7",
  identificacao: "Ana",
  mesaId: null,
  canal: "salao",
  garcomId: "g1",
  pessoas: 2,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 2,
  abertaEm: new Date(Date.now() - 5 * 60_000).toISOString(),
  observacao: "aniversário",
};
const item = {
  id: "i1",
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
  opcoes: [],
  totalCentavos: 2500,
};
const conta = {
  consumoCentavos: 2500,
  taxaServicoCentavos: 250,
  totalCentavos: 2750,
  pagoCentavos: 0,
  saldoCentavos: 2750,
  taxaServicoRemovida: false,
  taxaServicoPercentual: 10,
  versao: 2,
  estado: "aberta",
};

type Rotas = Record<string, Response | ((c: never) => Response | Promise<Response>)>;

/** The width of the window: 1024 (the computer) unless a test says the phone. */
function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

/** "Mais", then one entry of its list. */
async function noMenu(user: ReturnType<typeof userEvent.setup>, acao: string) {
  await user.click(await screen.findByRole("button", { name: "Mais" }));
  await user.click(within(screen.getByRole("list", { name: "Ações da comanda" })).getByRole("button", { name: acao }));
}

async function abrir(permissoes: string[], extra: Record<string, unknown> = {}) {
  const chamadas = stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /sessao/regras-de-desconto": json({ desconto: false, cortesia: false, brinde: false }),
    "GET /comandas": json([comandaJson]),
    "GET /comandas/c1/conta": json(conta),
    "GET /comandas/c1/itens": json({ itens: [item], consumoCentavos: 2500 }),
    "GET /cardapio/produtos": json([]),
    "GET /cardapio/categorias": json([]),
    "GET /cardapio/produtos/frequentes": json([]),
    "GET /cardapio/produtos/favoritos": json([]),
    ...extra,
  } as Rotas as never);
  await renderEm("/salao/comanda/c1");
  await screen.findByRole("heading", { level: 2, name: "Ana" });
  return chamadas;
}

const corpoDe = (chamadas: { method: string; path: string; body?: unknown }[], fim: string) =>
  chamadas.find((c) => c.method === "POST" && c.path.endsWith(fim))?.body;

describe("what is offered depends on the permission", () => {
  it("shows no edit button and no menu without any of the edit permissions and without a discount rule", async () => {
    await abrir(BASE);

    expect(await screen.findByText("Chopp 300ml")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Alterar Chopp 300ml" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Mais" })).not.toBeInTheDocument();
  });

  it("offers the discount of the comanda in the menu only when the server says the caller has a discount rule", async () => {
    await abrir(BASE, { "GET /sessao/regras-de-desconto": json({ desconto: true, cortesia: false, brinde: false }) });
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Mais" }));
    const lista = within(await screen.findByRole("list", { name: "Ações da comanda" }));
    expect(lista.getAllByRole("button").map((b) => b.textContent)).toEqual(["Desconto na comanda"]);
  });

  it("lists in the menu only the actions the caller holds", async () => {
    await abrir([...BASE, "comanda:renomear", "comanda:ver-historico"]);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Mais" }));

    const lista = within(await screen.findByRole("list", { name: "Ações da comanda" }));
    expect(lista.getAllByRole("button").map((b) => b.textContent)).toEqual(["Renomear comanda", "Histórico"]);
  });

  it("lists every action with every permission", async () => {
    await abrir(TUDO);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Mais" }));

    const lista = within(await screen.findByRole("list", { name: "Ações da comanda" }));
    expect(lista.getAllByRole("button").map((b) => b.textContent)).toEqual([
      "Renomear comanda",
      "Pessoas e observação",
      "Trocar de garçom",
      "Histórico",
      "Cancelar comanda",
    ]);
  });
});

describe("edits go through the queue", () => {
  it("alters an item: quantity and note leave in the queue and are sent with the version read at send time", async () => {
    const chamadas = await abrir(TUDO, {
      "POST /comandas/c1/itens/i1/alterar": json({
        comandaVersao: 3,
        item: { ...item, quantidade: 3, observacao: "sem gelo" },
      }),
    });
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Alterar Chopp 300ml" }));
    const folha = await screen.findByRole("dialog", { name: "Alterar item" });
    expect(within(folha).getByRole("button", { name: "Salvar" })).toBeDisabled();
    await user.click(within(folha).getByRole("button", { name: "Aumentar Chopp 300ml" }));
    await user.type(within(folha).getByLabelText("Observação"), "sem gelo");
    await user.click(within(folha).getByRole("button", { name: "Salvar" }));

    await waitFor(() =>
      expect(corpoDe(chamadas, "/itens/i1/alterar")).toEqual({ versao: 2, quantidade: 3, observacao: "sem gelo" }),
    );
    expect(screen.queryByRole("dialog", { name: "Alterar item" })).not.toBeInTheDocument();
  });

  it("renames in the title, and refuses an empty or unchanged name", async () => {
    const chamadas = await abrir(TUDO, {
      "POST /comandas/c1/renomear": json({ ...comandaJson, identificacao: "Mesa da Ana", versao: 3 }),
    });
    const user = userEvent.setup();

    await noMenu(user, "Renomear comanda");
    const formulario = await screen.findByRole("form", { name: "Renomear comanda" });
    const campo = within(formulario).getByLabelText("Nome da comanda");
    expect(campo).toHaveFocus();
    expect(screen.getByRole("heading", { level: 2, name: "Ana" })).toBeInTheDocument();
    expect(within(formulario).getByRole("button", { name: "Salvar" })).toBeDisabled();
    await user.clear(campo);
    expect(within(formulario).getByRole("button", { name: "Salvar" })).toBeDisabled();
    await user.type(campo, "{Enter}");
    expect(screen.getByRole("form", { name: "Renomear comanda" })).toBeInTheDocument();
    await user.type(campo, "  Mesa   da Ana {Enter}");

    await waitFor(() => expect(corpoDe(chamadas, "/renomear")).toEqual({ versao: 2, identificacao: "Mesa da Ana" }));
    expect(screen.queryByRole("form", { name: "Renomear comanda" })).not.toBeInTheDocument();
    expect(lerFila().filter((a) => a.tipo === "edicao")).toHaveLength(0);
  });

  it("opens the name from the pencil; Escape keeps the window and the name, and the focus returns", async () => {
    const chamadas = await abrir(TUDO);
    const user = userEvent.setup();
    const lapis = await screen.findByRole("button", { name: "Renomear comanda" });

    await user.click(lapis);
    await user.clear(screen.getByLabelText("Nome da comanda"));
    await user.keyboard("{Escape}");

    expect(screen.queryByRole("form", { name: "Renomear comanda" })).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("button", { name: "Renomear comanda" })).toHaveFocus());
    await user.click(screen.getByRole("button", { name: "Renomear comanda" }));
    await user.click(screen.getByRole("button", { name: "Cancelar" }));
    expect(screen.queryByRole("form", { name: "Renomear comanda" })).not.toBeInTheDocument();
    expect(corpoDe(chamadas, "/renomear")).toBeUndefined();
  });

  it("changes the head count and the note together and can clear both", async () => {
    const chamadas = await abrir(TUDO, {
      "POST /comandas/c1/dados": json({ ...comandaJson, pessoas: null, observacao: null, versao: 3 }),
    });
    const user = userEvent.setup();

    await noMenu(user, "Pessoas e observação");
    const folha = await screen.findByRole("dialog", { name: "Pessoas e observação" });
    expect(within(folha).getByLabelText("Número de pessoas")).toHaveValue("2");
    expect(within(folha).getByLabelText("Observação da comanda")).toHaveValue("aniversário");
    await user.clear(within(folha).getByLabelText("Número de pessoas"));
    await user.clear(within(folha).getByLabelText("Observação da comanda"));
    await user.click(within(folha).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(corpoDe(chamadas, "/dados")).toEqual({ versao: 2, pessoas: null, observacao: null }));
  });

  it("hands the comanda to another account: the current waiter is not offered", async () => {
    const chamadas = await abrir(TUDO, {
      "GET /comandas/garcons": json([
        { id: "g1", nome: "Joana" },
        { id: "g2", nome: "Marcos" },
      ]),
      "POST /comandas/c1/trocar-garcom": json({ ...comandaJson, garcomId: "g2", versao: 3 }),
    });
    const user = userEvent.setup();

    await noMenu(user, "Trocar de garçom");
    const folha = await screen.findByRole("dialog", { name: "Trocar de garçom" });
    expect(await within(folha).findByRole("radio", { name: "Marcos" })).toBeInTheDocument();
    expect(within(folha).queryByRole("radio", { name: "Joana" })).not.toBeInTheDocument();
    expect(within(folha).getByRole("button", { name: "Trocar" })).toBeDisabled();
    await user.click(within(folha).getByRole("radio", { name: "Marcos" }));
    await user.click(within(folha).getByRole("button", { name: "Trocar" }));

    await waitFor(() => expect(corpoDe(chamadas, "/trocar-garcom")).toEqual({ versao: 2, garcomId: "g2" }));
  });

  it("tells when the team could not be read and tries again", async () => {
    let tentativa = 0;
    await abrir(TUDO, {
      "GET /comandas/garcons": () => {
        tentativa += 1;
        return tentativa === 1 ? json({}, { status: 500 }) : json([{ id: "g2", nome: "Marcos" }]);
      },
    });
    const user = userEvent.setup();

    await noMenu(user, "Trocar de garçom");
    const folha = await screen.findByRole("dialog", { name: "Trocar de garçom" });
    await user.click(await within(folha).findByRole("button", { name: "Tentar novamente" }));

    expect(await within(folha).findByRole("radio", { name: "Marcos" })).toBeInTheDocument();
  });
});

describe("history", () => {
  /** On the computer the history is a section under the bill. */
  const abrirHistorico = async (historico: Rotas[string]) => {
    await abrir(TUDO, { "GET /comandas/c1/historico": historico });
    const user = userEvent.setup();
    await noMenu(user, "Histórico");
    return { user, folha: await screen.findByRole("region", { name: "Histórico da comanda" }) };
  };

  it("shows the timeline in the words of the floor with who did it, newest first", async () => {
    const { folha } = await abrirHistorico(
      json({
        eventos: [
          {
            id: "e1",
            acao: "comanda:abrir",
            quando: new Date().toISOString(),
            usuarioId: "g1",
            usuarioNome: "Joana",
            antes: {},
            depois: { identificacao: "Ana" },
          },
          {
            id: "e2",
            acao: "comanda:lancar-rodada",
            quando: new Date().toISOString(),
            usuarioId: "g1",
            usuarioNome: "Joana",
            antes: {},
            depois: { itens: "2", valorCentavos: "2500" },
          },
          {
            id: "e3",
            acao: "comanda:renomear",
            quando: new Date().toISOString(),
            usuarioId: "g2",
            usuarioNome: "Marcos",
            antes: { identificacao: "Ana" },
            depois: { identificacao: "Mesa da Ana" },
          },
        ],
      }),
    );

    const linhas = within(await within(folha).findByRole("list", { name: "Linha do tempo da comanda" })).getAllByRole(
      "listitem",
    );
    expect(linhas).toHaveLength(3);
    expect(linhas[2]).toHaveTextContent("Comanda aberta");
    expect(linhas[1]).toHaveTextContent("Rodada enviada");
    expect(linhas[1]).toHaveTextContent("R$ 25,00");
    expect(linhas[0]).toHaveTextContent("Comanda renomeada");
    expect(linhas[0]).toHaveTextContent("Ana → Mesa da Ana");
    expect(linhas[0]).toHaveTextContent("Marcos");
  });

  it("opens and closes from the button in the header, and asks for nothing while closed", async () => {
    const chamadas = await abrir(TUDO, { "GET /comandas/c1/historico": json({ eventos: [] }) });
    const user = userEvent.setup();
    const botao = await screen.findByRole("button", { name: "Histórico" });
    expect(botao).toHaveAttribute("aria-pressed", "false");
    expect(chamadas.some((c) => c.path.endsWith("/historico"))).toBe(false);

    await user.click(botao);
    expect(await screen.findByRole("region", { name: "Histórico da comanda" })).toBeInTheDocument();
    expect(botao).toHaveAttribute("aria-pressed", "true");
    await user.click(botao);

    expect(screen.queryByRole("region", { name: "Histórico da comanda" })).not.toBeInTheDocument();
  });

  it("is a sheet on the phone", async () => {
    larguraDaJanela(390);
    await abrir(TUDO, { "GET /comandas/c1/historico": json({ eventos: [] }) });
    const user = userEvent.setup();

    await noMenu(user, "Histórico");
    const folha = await screen.findByRole("dialog", { name: "Histórico" });
    expect(await within(folha).findByText("Nada registrado ainda.")).toBeInTheDocument();
    await user.click(within(folha).getByRole("button", { name: "Fechar" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("shows an empty state and an error with a way to retry", async () => {
    const vazio = await abrirHistorico(json({ eventos: [] }));
    expect(await within(vazio.folha).findByText("Nada registrado ainda.")).toBeInTheDocument();
  });

  it("offers to try again when the history could not be read", async () => {
    let tentativa = 0;
    const { user, folha } = await abrirHistorico(() => {
      tentativa += 1;
      return tentativa === 1 ? json({}, { status: 500 }) : json({ eventos: [] });
    });

    await user.click(await within(folha).findByRole("button", { name: "Tentar novamente" }));

    expect(await within(folha).findByText("Nada registrado ainda.")).toBeInTheDocument();
  });
});

describe("cancelling the comanda", () => {
  /** On the computer the cancel is a box on top of the bill. */
  async function abrirCancelar(extra: Record<string, unknown> = {}) {
    const chamadas = await abrir(TUDO, extra);
    const user = userEvent.setup();
    await noMenu(user, "Cancelar comanda");
    const caixa = await screen.findByRole("group", { name: "Cancelar comanda" });
    const escolher = (motivo: string) =>
      user.selectOptions(within(caixa).getByLabelText("Motivo do cancelamento"), motivo);
    return { chamadas, user, caixa, escolher };
  }

  const confirmacao = () => screen.findByRole("group", { name: "Cancelar a comanda #7?" });

  it("needs a reason, then an explicit confirmation, and leaves the comanda when the server accepts", async () => {
    const { chamadas, user, caixa, escolher } = await abrirCancelar({
      "POST /comandas/c1/cancelar": json({
        comanda: { ...comandaJson, estado: "cancelada", versao: 3 },
        itensCancelados: 1,
      }),
    });
    expect(within(caixa).getByText(/precisa de conexão/)).toBeInTheDocument();
    expect(within(caixa).getByRole("button", { name: "Continuar" })).toBeDisabled();

    await escolher("Erro de lançamento");
    await user.click(within(caixa).getByRole("button", { name: "Continuar" }));
    const segundo = await confirmacao();
    expect(within(segundo).getByRole("button", { name: "Voltar" })).toHaveFocus();
    expect(chamadas.some((c) => c.path.endsWith("/cancelar"))).toBe(false);
    await user.click(within(segundo).getByRole("button", { name: "Cancelar comanda" }));

    await waitFor(() =>
      expect(corpoDe(chamadas, "/cancelar")).toEqual({ versao: 2, motivo: "erro-de-lancamento", texto: null }),
    );
    await waitFor(() => expect(screen.queryByRole("heading", { level: 2, name: "Ana" })).not.toBeInTheDocument());
  });

  it("asks for the text with 'Outro'", async () => {
    const { user, caixa, escolher } = await abrirCancelar();

    await escolher("Outro");
    expect(within(caixa).getByRole("button", { name: "Continuar" })).toBeDisabled();
    await user.type(within(caixa).getByLabelText("Qual o motivo?"), "mesa errada");

    expect(within(caixa).getByRole("button", { name: "Continuar" })).toBeEnabled();
  });

  it("Escape closes the box, keeps the comanda window and gives the focus back to Mais", async () => {
    const { user } = await abrirCancelar();

    await user.keyboard("{Escape}");

    expect(screen.queryByRole("group", { name: "Cancelar comanda" })).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("button", { name: "Mais" })).toHaveFocus());
  });

  it("is a sheet with stacked reasons on the phone, in the same two steps", async () => {
    larguraDaJanela(390);
    const chamadas = await abrir(TUDO, {
      "POST /comandas/c1/cancelar": json({
        comanda: { ...comandaJson, estado: "cancelada", versao: 3 },
        itensCancelados: 1,
      }),
    });
    const user = userEvent.setup();
    await noMenu(user, "Cancelar comanda");
    const folha = await screen.findByRole("dialog", { name: "Cancelar comanda" });

    await user.click(within(folha).getByRole("radio", { name: "Cliente desistiu" }));
    await user.click(within(folha).getByRole("button", { name: "Continuar" }));
    const segundo = await screen.findByRole("dialog", { name: "Cancelar a comanda #7?" });
    await user.click(within(segundo).getByRole("button", { name: "Cancelar comanda" }));

    await waitFor(() =>
      expect(corpoDe(chamadas, "/cancelar")).toEqual({ versao: 2, motivo: "cliente-desistiu", texto: null }),
    );
  });

  it("says why a comanda with a payment is not cancelled and keeps the box open", async () => {
    const { user, caixa, escolher } = await abrirCancelar({
      "POST /comandas/c1/cancelar": json({ codigo: "com-pagamentos" }, { status: 409 }),
    });

    await escolher("Cliente desistiu");
    await user.click(within(caixa).getByRole("button", { name: "Continuar" }));
    await user.click(within(await confirmacao()).getByRole("button", { name: "Cancelar comanda" }));

    expect(await screen.findByText("Esta comanda já tem pagamento e não pode ser cancelada.")).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 2, name: "Ana", hidden: true })).toBeInTheDocument();
  });

  it("refreshes and says so on a stale version", async () => {
    const { user, caixa, escolher } = await abrirCancelar({
      "POST /comandas/c1/cancelar": json({ codigo: "versao-desatualizada", versaoAtual: 5 }, { status: 409 }),
    });

    await escolher("Cliente desistiu");
    await user.click(within(caixa).getByRole("button", { name: "Continuar" }));
    await user.click(within(await confirmacao()).getByRole("button", { name: "Cancelar comanda" }));

    expect(await screen.findByText(/foi alterada em outro aparelho/)).toBeInTheDocument();
  });

  it("is blocked, and says so, without a connection", async () => {
    await abrir(TUDO);
    const user = userEvent.setup();
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    await noMenu(user, "Cancelar comanda");
    const caixa = await screen.findByRole("group", { name: "Cancelar comanda" });

    await user.selectOptions(within(caixa).getByLabelText("Motivo do cancelamento"), "Cliente desistiu");

    expect(within(caixa).getByText("Sem conexão. Cancelar a comanda precisa do servidor.")).toBeInTheDocument();
    expect(within(caixa).getByRole("button", { name: "Continuar" })).toBeDisabled();
  });
});

describe("the menu of the comanda", () => {
  it("opens as a floating list with the focus on the first entry; the arrows move and Escape returns to Mais", async () => {
    await abrir(TUDO);
    const user = userEvent.setup();
    const mais = await screen.findByRole("button", { name: "Mais" });

    await user.click(mais);
    const itens = within(screen.getByRole("list", { name: "Ações da comanda" })).getAllByRole("button");
    expect(mais).toHaveAttribute("aria-expanded", "true");
    expect(itens[0]).toHaveFocus();
    await user.keyboard("{ArrowDown}");
    expect(itens[1]).toHaveFocus();
    await user.keyboard("{End}");
    expect(itens.at(-1)).toHaveFocus();
    await user.keyboard("{ArrowDown}");
    expect(itens[0]).toHaveFocus();
    await user.keyboard("{ArrowUp}{Home}{Escape}");

    expect(screen.queryByRole("list", { name: "Ações da comanda" })).not.toBeInTheDocument();
    expect(mais).toHaveFocus();
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeInTheDocument();
  });

  it("closes on a press outside, on leaving it and on a second press of Mais", async () => {
    await abrir(TUDO);
    const user = userEvent.setup();
    const mais = await screen.findByRole("button", { name: "Mais" });
    const lista = () => screen.queryByRole("list", { name: "Ações da comanda" });

    await user.click(mais);
    await user.click(screen.getByRole("heading", { level: 2, name: "Ana" }));
    expect(lista()).not.toBeInTheDocument();
    await user.click(mais);
    await user.tab({ shift: true });
    await user.tab({ shift: true });
    expect(lista()).not.toBeInTheDocument();
    await user.click(mais);
    await user.click(mais);
    expect(lista()).not.toBeInTheDocument();
  });
});

describe("the customer of the comanda", () => {
  const COM_CLIENTE = [...BASE, "cliente:ver", "cliente:vincular"];
  const pessoa = (id: string, nome: string, consentimento: Record<string, unknown> = {}) => ({
    id,
    nome,
    telefone: "31998124410",
    email: null,
    documento: null,
    dadosMascarados: false,
    consentimento: { concedido: true, revogadoEm: null, ...consentimento },
    estado: "ativo",
    criadoEm: "2026-11-27T12:00:00Z",
  });
  const rotas = (clienteId: string | null, extra: Record<string, unknown> = {}) => ({
    "GET /comandas": json([{ ...comandaJson, clienteId }]),
    "GET /clientes": json([pessoa("k1", "Dona Maria"), pessoa("k2", "Bruno", { revogadoEm: "2026-11-28T12:00:00Z" })]),
    "GET /clientes/k1": json(pessoa("k1", "Dona Maria")),
    ...extra,
  });
  const gravados = (chamadas: { method: string; path: string; body?: unknown }[]) =>
    chamadas.filter((c) => c.method === "PUT" && c.path.endsWith("/cliente")).map((c) => c.body);

  it("links a customer with the consent in force, with the version of the comanda, and marks the store credit", async () => {
    const chamadas = await abrir(
      [...COM_CLIENTE, "fiado:ver"],
      rotas(null, {
        "GET /clientes/fiado": json([
          { clienteId: "k1", nome: "Dona Maria", limiteCentavos: 1000, dividaCentavos: 0, disponivelCentavos: 1000 },
        ]),
        "PUT /comandas/c1/cliente": json({ ...comandaJson, clienteId: "k1", versao: 3 }),
      }),
    );
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "+ Cliente" }));
    const caixa = await screen.findByRole("region", { name: "Vincular cliente" });
    expect(within(caixa).getByLabelText("Buscar cliente")).toHaveFocus();
    const achado = await within(caixa).findByRole("button", { name: /Dona Maria/ });
    await waitFor(() => expect(achado).toHaveTextContent("(31) 99812-4410 · fiado"));
    expect(within(caixa).queryByRole("button", { name: /Bruno/ })).not.toBeInTheDocument();
    await user.click(achado);

    expect(await screen.findByText("Cliente vinculado à comanda #7.")).toBeInTheDocument();
    expect(gravados(chamadas)).toEqual([{ versao: 2, clienteId: "k1" }]);
    expect(screen.queryByRole("region", { name: "Vincular cliente" })).not.toBeInTheDocument();
  });

  it("shows who is linked and takes it off", async () => {
    const chamadas = await abrir(
      COM_CLIENTE,
      rotas("k1", { "PUT /comandas/c1/cliente": json({ ...comandaJson, clienteId: null, versao: 3 }) }),
    );
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Tirar Dona Maria da comanda" }));

    expect(await screen.findByText("Cliente desvinculado da comanda #7.")).toBeInTheDocument();
    expect(gravados(chamadas)).toEqual([{ versao: 2, clienteId: null }]);
  });

  it("says why the server refused and keeps the search open", async () => {
    await abrir(
      COM_CLIENTE,
      rotas(null, {
        "PUT /comandas/c1/cliente": json({ codigo: "versao-desatualizada", versaoAtual: 6 }, { status: 409 }),
      }),
    );
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "+ Cliente" }));
    await user.click(await screen.findByRole("button", { name: /Dona Maria/ }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Esta comanda foi alterada. Confira e tente de novo.");
    expect(screen.getByRole("region", { name: "Vincular cliente" })).toBeInTheDocument();
  });

  it("words an empty search, a failure with retry and a refusal by right", async () => {
    let tentativa = 0;
    await abrir(COM_CLIENTE, {
      ...rotas(null),
      "GET /clientes": () => {
        tentativa += 1;
        return tentativa === 1 ? json({}, { status: 500 }) : json([]);
      },
    });
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "+ Cliente" }));
    await user.click(await screen.findByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByText("Nenhum cliente para vincular.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Buscar cliente"), "zz");
    expect(await screen.findByText("Nenhum cliente com “zz”.")).toBeInTheDocument();
    await user.keyboard("{Escape}");

    expect(screen.queryByRole("region", { name: "Vincular cliente" })).not.toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Comanda aberta" })).toBeInTheDocument();
  });

  it("is a sheet on the phone", async () => {
    larguraDaJanela(390);
    await abrir(COM_CLIENTE, { ...rotas(null), "GET /clientes": new Response(null, { status: 403 }) });
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "+ Cliente" }));
    const folha = await screen.findByRole("dialog", { name: "Vincular cliente" });
    expect(await within(folha).findByText("Você não tem permissão para isso.")).toBeInTheDocument();
    await user.click(within(folha).getByRole("button", { name: "Fechar" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("offers nothing without cliente:vincular, and asks nothing without cliente:ver", async () => {
    const comVer = await abrir([...BASE, "cliente:ver"], rotas("k1"));
    expect(await screen.findByText("Dona Maria")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Tirar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "+ Cliente" })).not.toBeInTheDocument();
    expect(comVer.some((c) => c.path === "/clientes")).toBe(false);
  });

  it("is absent without cliente:ver", async () => {
    const chamadas = await abrir([...BASE, "cliente:vincular"], rotas("k1"));
    expect(await screen.findByText("Chopp 300ml")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "+ Cliente" })).not.toBeInTheDocument();
    expect(chamadas.some((c) => c.path.startsWith("/clientes"))).toBe(false);
  });
});

describe("the timeline wording", () => {
  it.each([
    [
      "comanda:cancelar-item",
      {},
      { produto: "Chopp", motivo: "erro de lançamento" },
      "Item cancelado",
      "Chopp · erro de lançamento",
    ],
    [
      "comanda:alterar-item",
      { quantidade: "2" },
      { produto: "Chopp", quantidade: "5", observacao: "sem gelo" },
      "Item alterado",
      "Chopp · 2 → 5 un. · sem gelo",
    ],
    ["pagamento:registrar", {}, { aplicadoCentavos: "1000" }, "Pagamento recebido", "R$ 10,00"],
    ["comanda:fechar", {}, { totalCentavos: "2750" }, "Conta fechada", "R$ 27,50"],
    ["comanda:cancelar", {}, { motivo: "cliente desistiu" }, "Comanda cancelada", "cliente desistiu"],
    ["comanda:alterar-dados", {}, { observacao: "bolo" }, "Dados alterados", "sem número de pessoas · bolo"],
    ["comanda:futura", {}, {}, "comanda:futura", null],
  ])("%s reads as %s", (acao, antes, depois, titulo, detalhe) => {
    const linha = linhaDoHistorico({ acao, antes, depois });
    expect(linha.titulo).toBe(titulo);
    const claro = (texto: string | null | undefined) => texto?.replace(/\s/g, " ") ?? null;
    expect(claro(linha.detalhe)).toBe(claro(detalhe));
  });

  it("shows the time of today and the date of another day", () => {
    const agora = new Date(2026, 10, 12, 22, 0);
    expect(horaDoEvento(new Date(2026, 10, 12, 21, 34).toISOString(), agora)).toBe("21:34");
    expect(horaDoEvento(new Date(2026, 10, 11, 9, 5).toISOString(), agora)).toBe("11/11 09:05");
    expect(horaDoEvento("lixo", agora)).toBe("");
  });
});
