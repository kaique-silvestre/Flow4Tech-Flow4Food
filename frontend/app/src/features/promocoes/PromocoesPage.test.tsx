import type { components } from "@flow4tech/api-client";
import { act, fireEvent, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Dto = components["schemas"]["PromocaoRegraDto"];
type Produto = components["schemas"]["ProdutoDto"];

const VER = [...TODAS_AS_PERMISSOES, "produto:ver", "promocao:ver"];
const GERENCIAR = [...VER, "promocao:gerenciar"];
const TODOS = [0, 1, 2, 3, 4, 5, 6];

const regra = (id: string, nome: string, extra: Partial<Dto> = {}): Dto => ({
  id,
  unidadeId: null,
  todasAsUnidades: true,
  nome,
  tipo: "percentual",
  percentual: 20,
  valorCentavos: null,
  ativo: true,
  validoDe: null,
  validoAte: null,
  diasDaSemana: TODOS,
  horaInicio: null,
  horaFim: null,
  versao: 1,
  produtos: [{ produtoId: "chope", quantidade: 1 }],
  criadoPor: "conta-1",
  criadoEm: "2026-11-01T12:00:00Z",
  atualizadoPor: "conta-1",
  atualizadoEm: "2026-11-01T12:00:00Z",
  ...extra,
});

const produto = (id: string, nome: string, preco: number): Produto => ({
  id,
  categoriaId: "bebidas",
  codigo: id,
  nome,
  precoCentavos: preco,
  moeda: "BRL",
  ativo: true,
  versao: 1,
  indisponivel: false,
  acabouNaUnidade: false,
  semEstoque: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: preco,
});

const happy = regra("happy", "Happy hour de chope");
const combo = regra("combo", "Dobradinha", {
  tipo: "combo",
  percentual: null,
  valorCentavos: 4400,
  todasAsUnidades: false,
  unidadeId: "0197e2e0-0000-7000-8000-0000000000a1",
  validoDe: "2099-01-01T03:00:00Z",
  produtos: [
    { produtoId: "agua", quantidade: 2 },
    { produtoId: "batata", quantidade: 1 },
  ],
});
const antiga = regra("antiga", "Verão passado", {
  ativo: false,
  produtos: [{ produtoId: "batata", quantidade: 1 }],
});

const lista = (...regras: Dto[]) => jsonDoContrato("get", "/promocoes", 200, regras);
const cardapio = jsonDoContrato("get", "/cardapio/produtos", 200, [
  produto("chope", "Chope 300 ml", 1200),
  produto("agua", "Água", 500),
  produto("batata", "Batata frita", 4000),
]);

type Stubs = Parameters<typeof stubRede>[0];

const categorias = jsonDoContrato("get", "/cardapio/categorias", 200, [
  { id: "bebidas", nome: "Bebidas", ativa: true, versao: 1, categoriaPaiId: null },
  { id: "comidas", nome: "Comidas", ativa: true, versao: 1, categoriaPaiId: null },
]);

const base = (extra: Stubs = {}, permissoes = GERENCIAR): Stubs => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /promocoes": lista(happy, combo, antiga),
  "GET /cardapio/produtos": cardapio,
  "GET /cardapio/categorias": () => categorias.clone(),
  ...extra,
});

const erro = (status: number, codigo: string) => json({ codigo }, { status });
const linha = async (nome: string) => {
  const tabela = await screen.findByRole("table", { name: "Promoções e combos" });
  const achada = within(tabela)
    .getAllByRole("row")
    .find((tr) => tr.querySelector("strong")?.textContent === nome);
  if (!achada) {
    throw new Error(`sem linha ${nome}`);
  }

  return within(achada);
};

describe("lista de promoções e combos", () => {
  it("reads each rule: products, offer, when and where, and its situation in words", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");

    const h = await linha("Happy hour de chope");
    expect(await h.findByText("1 produto: Chope 300 ml")).toBeVisible();
    expect(h.getByText("20%")).toBeVisible();
    expect(h.getByRole("cell", { name: "Promoção" })).toBeVisible();
    expect(h.getByText("Recorrente · todos os dias · o dia todo · sem data final")).toBeVisible();
    expect(h.getByText("Todas as unidades")).toBeVisible();
    expect(h.getByText("Ativa agora")).toBeVisible();

    const c = await linha("Dobradinha");
    expect(c.getByText("2× Água + Batata frita")).toBeVisible();
    expect(c.getByText("R$ 44,00")).toBeVisible();
    expect(c.getByText("economiza R$ 6,00")).toBeVisible();
    expect(c.getByText("Agendada")).toBeVisible();
    expect(await c.findByText("Só em Unidade Centro")).toBeVisible();

    expect((await linha("Verão passado")).getByText("Desativada")).toBeVisible();
  });

  it("counts the situations in four indicators and filters by type and by situation", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    const tipo = within(await screen.findByRole("group", { name: "Tipo" }));
    const situacoes = within(screen.getByRole("group", { name: "Situação" }));
    expect(tipo.getByRole("button", { name: "Todas 3" })).toHaveAttribute("aria-pressed", "true");
    const resumo = within(screen.getByRole("region", { name: "Resumo" }));
    for (const [nome, quantas] of [
      ["Ativas agora", "1"],
      ["Agendadas", "1"],
      ["Fora da janela", "0"],
      ["Desativadas ou encerradas", "1"],
    ] as const) {
      expect(resumo.getByText(nome).nextElementSibling).toHaveTextContent(quantas);
    }

    await userEvent.click(tipo.getByRole("button", { name: "Combos 1" }));
    expect(screen.getByText("Dobradinha")).toBeVisible();
    expect(screen.queryByText("Happy hour de chope")).toBeNull();

    await userEvent.click(situacoes.getByRole("button", { name: "Ativas agora" }));
    expect(screen.getByText("Nada por aqui com esse filtro.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(screen.getByText("Happy hour de chope")).toBeVisible();
    await userEvent.click(situacoes.getByRole("button", { name: "Desativadas" }));
    expect(screen.getByText("Verão passado")).toBeVisible();
    expect(screen.queryByText("Dobradinha")).toBeNull();
  });

  it("shows one card per rule on the phone, the counts on the chips and no indicators", async () => {
    vi.stubGlobal("innerWidth", 390);
    stubRede(base());
    await renderEm("/gestao/promocoes");

    const regras = await screen.findByRole("list", { name: "Promoções e combos" });
    expect(within(regras).getAllByRole("listitem")).toHaveLength(3);
    expect(await within(regras).findByText("1 produto: Chope 300 ml")).toBeVisible();
    expect(
      within(regras).getByText("Combo · Recorrente · todos os dias · o dia todo · desde 01/01/2099 · sem data final"),
    ).toBeVisible();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
    const situacoes = within(screen.getByRole("group", { name: "Situação" }));
    expect(situacoes.getByRole("button", { name: "Ativas agora 1" })).toBeVisible();
    await userEvent.click(situacoes.getByRole("button", { name: "Desativadas ou encerradas 1" }));
    const filtradas = within(screen.getByRole("list", { name: "Promoções e combos" }));
    expect(filtradas.getAllByRole("listitem")).toHaveLength(1);
    expect(filtradas.getByRole("button", { name: "Ativar Verão passado" })).toBeVisible();
  });

  it("warns which rules dispute the same product at the same time", async () => {
    stubRede(base({ "GET /promocoes": lista(happy, regra("outra", "Terça do chope"), antiga) }));
    await renderEm("/gestao/promocoes");

    expect((await linha("Happy hour de chope")).getByText(/com “Terça do chope”/)).toBeVisible();
    expect((await linha("Terça do chope")).getByText(/com “Happy hour de chope”/)).toBeVisible();
    expect((await linha("Verão passado")).queryByText("Conflito")).toBeNull();
    expect(screen.getByText(/Cada item recebe uma promoção só/)).toBeVisible();
  });

  it("shows no conflict warning when the rules do not meet", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    await linha("Happy hour de chope");
    expect(screen.queryByText("Conflito")).toBeNull();
    expect(screen.queryByText(/Cada item recebe uma promoção só/)).toBeNull();
  });

  it("invites to create the first rule when there is none", async () => {
    stubRede(base({ "GET /promocoes": lista() }));
    await renderEm("/gestao/promocoes");

    expect(await screen.findByText(/Nenhuma promoção ou combo ainda/)).toBeVisible();
    expect(screen.getByRole("button", { name: "Nova promoção" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Novo combo" })).toBeVisible();
    expect(screen.queryByRole("group", { name: "Situação" })).toBeNull();
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("shows a skeleton while the list loads", async () => {
    stubRede(base({ "GET /promocoes": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/promocoes");
    expect(await screen.findByRole("status", { name: "Carregando as promoções" })).toBeVisible();
  });

  it("offers to try again when the list does not load", async () => {
    let vez = 0;
    stubRede(base({ "GET /promocoes": () => (vez++ === 0 ? new Response("{}", { status: 500 }) : lista(happy)) }));
    await renderEm("/gestao/promocoes");

    expect(await screen.findByText("Não foi possível carregar as promoções.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByText("Happy hour de chope")).toBeVisible();
  });

  it("keeps one offline banner, which says the list may be stale", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    await linha("Happy hour de chope");
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });
    expect(screen.getByText(/A lista pode estar desatualizada\./)).toBeVisible();
    expect(screen.getAllByText("Sem conexão")).toHaveLength(1);
    expect(screen.getByText("Happy hour de chope")).toBeVisible();
    act(() => {
      window.dispatchEvent(new Event("online"));
    });
  });

  it("says there is no connection, not an endless load, when it starts offline", async () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    stubRede(base({ "GET /promocoes": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/promocoes");
    expect(await screen.findByText("As promoções aparecem quando a conexão voltar.")).toBeVisible();
    expect(screen.getAllByText("Sem conexão")).toHaveLength(1);
    vi.restoreAllMocks();
  });

  it("still lists the rules when the menu cannot be read, without inventing names", async () => {
    stubRede(
      base(
        {},
        GERENCIAR.filter((p) => p !== "produto:ver"),
      ),
    );
    await renderEm("/gestao/promocoes");
    expect((await linha("Happy hour de chope")).getByText("1 produto")).toBeVisible();
  });
});

describe("quem pode", () => {
  it("is the menu item of who may see promotions", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    expect(await screen.findByRole("link", { name: "Promoções" })).toHaveAttribute("aria-current", "page");
  });

  it("has no menu item without promocao:ver, and the route says no without asking the server", async () => {
    const chamadas = stubRede(base({}, TODAS_AS_PERMISSOES));
    await renderEm("/gestao/promocoes");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Promoções" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/promocoes")).toBe(false);
  });

  it("answers a bare 403 as no permission", async () => {
    stubRede(base({ "GET /promocoes": new Response(null, { status: 403 }) }));
    await renderEm("/gestao/promocoes");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("is read only without promocao:gerenciar: no create, edit or activate", async () => {
    stubRede(base({}, VER));
    await renderEm("/gestao/promocoes");
    await linha("Happy hour de chope");
    expect(screen.getByText("Você só consulta as promoções e os combos.")).toBeVisible();
    expect(screen.queryByRole("button", { name: /Nova promoção|Novo combo|Editar|Ativar|Desativar/ })).toBeNull();
  });
});

describe("ativar e desativar", () => {
  it("turns a rule off in one tap, sending it as stored with the version seen", async () => {
    let ligada = true;
    const chamadas = stubRede(
      base({
        "GET /promocoes": () => lista({ ...happy, ativo: ligada, versao: ligada ? 1 : 2 }),
        "PUT /promocoes/happy": () => {
          ligada = false;
          return jsonDoContrato("put", "/promocoes/{promocaoId}", 200, { ...happy, ativo: false, versao: 2 });
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Desativar Happy hour de chope" }));

    expect(await screen.findByText("“Happy hour de chope” desativada.")).toBeVisible();
    expect(await screen.findByRole("button", { name: "Ativar Happy hour de chope" })).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      versao: 1,
      nome: "Happy hour de chope",
      percentual: 20,
      valorCentavos: null,
      todasAsUnidades: true,
      ativo: false,
      validoDe: null,
      validoAte: null,
      diasDaSemana: TODOS,
      horaInicio: null,
      horaFim: null,
    });
  });

  it("refreshes the list and says so when the rule changed on another device (409)", async () => {
    const chamadas = stubRede(base({ "PUT /promocoes/antiga": erro(409, "versao-desatualizada") }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Ativar Verão passado" }));

    expect(await screen.findByText(/alterada em outro aparelho. A lista foi atualizada/)).toBeVisible();
    await vi.waitFor(() =>
      expect(chamadas.filter((c) => c.method === "GET" && c.path === "/promocoes")).toHaveLength(2),
    );
  });

  it("does not claim the list is fresh when it cannot be read after a conflict", async () => {
    let vez = 0;
    stubRede(
      base({
        "GET /promocoes": () => (vez++ === 0 ? lista(antiga) : new Response("{}", { status: 500 })),
        "PUT /promocoes/antiga": erro(409, "versao-desatualizada"),
      }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Ativar Verão passado" }));
    expect(await screen.findByText(/não deu para atualizar a lista/)).toBeVisible();
  });

  it.each([
    ["a refusal by right", new Response(null, { status: 403 }), "Você não tem permissão para isso."],
    ["a server failure", new Response("{}", { status: 500 }), "Não foi possível salvar. Tente de novo."],
  ])("says what happened on %s", async (_, resposta, texto) => {
    stubRede(base({ "PUT /promocoes/antiga": resposta }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Ativar Verão passado" }));
    expect(await screen.findByText(texto)).toBeVisible();
  });

  it("says there is no connection when the request does not leave", async () => {
    stubRede(
      base({
        "PUT /promocoes/antiga": () => {
          throw new TypeError("Failed to fetch");
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Ativar Verão passado" }));
    expect(await screen.findByText("Sem conexão. Tente de novo.")).toBeVisible();
  });
});

const folha = async (titulo: string) => within(await screen.findByRole("dialog", { name: titulo }));
const mudar = (campo: HTMLElement, valor: string) => fireEvent.change(campo, { target: { value: valor } });

describe("criar e agendar", () => {
  const criada = () => jsonDoContrato("post", "/promocoes", 201, regra("nova", "Quinta do chope"));

  it("creates a recurring discount on chosen days and hours, for this unit only", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");

    await userEvent.type(f.getByLabelText("Nome"), "Quinta do chope");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "15");
    const dias = within(f.getByRole("group", { name: "Dias da semana" }));
    for (const d of ["seg", "ter", "qua", "sex"]) {
      await userEvent.click(dias.getByRole("checkbox", { name: d }));
    }
    await userEvent.click(f.getByRole("radio", { name: "Só em um horário" }));
    mudar(f.getByLabelText("Das"), "17:00");
    mudar(f.getByLabelText("Às"), "19:00");
    await userEvent.click(await f.findByRole("radio", { name: "Só em Unidade Centro" }));
    await userEvent.click(await f.findByRole("checkbox", { name: /Chope 300 ml/ }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    expect(await screen.findByText("“Quinta do chope” criada.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/promocoes")?.body).toEqual({
      nome: "Quinta do chope",
      tipo: "percentual",
      percentual: 15,
      valorCentavos: null,
      todasAsUnidades: false,
      ativo: true,
      validoDe: null,
      validoAte: null,
      diasDaSemana: [4],
      horaInicio: "17:00",
      horaFim: "19:00",
      produtos: [{ produtoId: "chope", quantidade: 1 }],
    });
  });

  it("creates a fixed amount off, scheduled for one day and left off", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");

    await userEvent.type(f.getByLabelText("Nome"), "Réveillon");
    await userEvent.selectOptions(f.getByLabelText("Tipo de desconto"), "Valor fixo (R$)");
    await userEvent.type(f.getByLabelText("Desconto por unidade"), "200");
    await userEvent.click(f.getByRole("radio", { name: "Pontual" }));
    mudar(f.getByLabelText("Dia"), "2099-12-31");
    expect(f.queryByRole("group", { name: "Dias da semana" })).toBeNull();
    await userEvent.click(f.getByRole("switch", { name: "Ligada" }));
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    await screen.findByText(/criada\./);
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/promocoes")?.body).toMatchObject({
      tipo: "valor",
      percentual: null,
      valorCentavos: 200,
      ativo: false,
      validoDe: new Date(2099, 11, 31).toISOString(),
      validoAte: new Date(2100, 0, 1).toISOString(),
      diasDaSemana: TODOS,
      produtos: [{ produtoId: "agua", quantidade: 1 }],
    });
  });

  it("creates a combo with quantities, shows what it saves and uses the day shortcuts", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Novo combo" }));
    const f = await folha("Novo combo");

    await userEvent.type(f.getByLabelText("Nome"), "Torre");
    await userEvent.type(f.getByLabelText("Preço do combo"), "4500");
    expect(f.getByText("Nenhum produto no combo")).toBeVisible();
    await userEvent.type(await f.findByLabelText("Quantidade de Água"), "2");
    await userEvent.type(f.getByLabelText("Quantidade de Batata frita"), "1");
    expect(f.getByText("2 produtos no combo")).toBeVisible();
    await userEvent.click(f.getByRole("button", { name: "Sáb e dom" }));
    expect(f.getByText(/^Combo por/)).toHaveTextContent(
      "Combo por R$ 45,00 (soma dos itens R$ 50,00, economiza R$ 5,00)",
    );
    await userEvent.click(f.getByRole("button", { name: "Criar combo" }));

    await screen.findByText(/criada|criado/);
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/promocoes")?.body).toMatchObject({
      tipo: "combo",
      valorCentavos: 4500,
      diasDaSemana: [0, 6],
      produtos: [
        { produtoId: "agua", quantidade: 2 },
        { produtoId: "batata", quantidade: 1 },
      ],
    });
  });

  it("keeps the units of a combo between 0 and 20, digits only", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Novo combo" }));
    const f = await folha("Novo combo");

    const agua = await f.findByLabelText("Quantidade de Água");
    await userEvent.type(agua, "35");
    expect(agua).toHaveValue("20");
    mudar(agua, "-2x");
    expect(agua).toHaveValue("2");
    mudar(agua, "");
    expect(agua).toHaveValue("0");
  });

  it("marks what is on screen by category, shows each new price and clears", async () => {
    stubRede(
      base({
        "GET /cardapio/produtos": jsonDoContrato("get", "/cardapio/produtos", 200, [
          produto("chope", "Chope 300 ml", 1200),
          produto("agua", "Água", 505),
          { ...produto("batata", "Batata frita", 4000), categoriaId: "comidas" },
        ]),
      }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await f.findByRole("option", { name: "Comidas" });
    await userEvent.selectOptions(f.getByLabelText("Categoria"), "Bebidas");
    expect(f.queryByRole("checkbox", { name: /Batata/ })).toBeNull();
    await userEvent.click(f.getByRole("button", { name: "Marcar os que aparecem" }));
    expect(f.getByText("2 produtos marcados")).toBeVisible();
    // Half a cent goes up, as on the server: 10% of R$ 5,05 takes 51 cents.
    expect(f.getByRole("checkbox", { name: /Água/ })).toHaveAccessibleName(/de R\$\s5,05 por R\$\s4,54/);
    expect(f.getByText(/de desconto em/)).toHaveTextContent("10% de desconto em 2 produtos");
    await userEvent.click(f.getByRole("button", { name: "Limpar" }));
    expect(f.getByText("Nenhum produto marcado")).toBeVisible();
  });

  it("asks for the last day when told to end on a date, and forgets it when told to go on", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Nome"), "Quinta");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    expect(f.queryByLabelText("Última data")).toBeNull();
    await userEvent.click(f.getByRole("radio", { name: "Termina em uma data" }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));
    expect(f.getByText("Informe a última data, ou escolha “Continua, sem data final”.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/promocoes")).toBe(false);

    mudar(f.getByLabelText("Última data"), "2099-12-31");
    await userEvent.click(f.getByRole("radio", { name: "Continua, sem data final" }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));
    await screen.findByText(/criada\./);
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/promocoes")?.body).toMatchObject({
      validoAte: null,
    });
  });

  it("holds one day, not the stretch typed before, once a one-off rule is told so", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Nome"), "Festa");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    await userEvent.click(f.getByRole("radio", { name: "Pontual" }));
    await userEvent.click(f.getByRole("radio", { name: "De uma data até outra" }));
    mudar(f.getByLabelText("De"), "2099-12-30");
    mudar(f.getByLabelText("Até"), "2099-12-31");
    await userEvent.click(f.getByRole("radio", { name: "Um dia específico" }));
    expect(f.queryByLabelText("Até")).toBeNull();
    expect(f.getByLabelText("Dia")).toHaveValue("2099-12-30");
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));
    await screen.findByText(/criada\./);
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/promocoes")?.body).toMatchObject({
      validoDe: new Date(2099, 11, 30).toISOString(),
      validoAte: new Date(2099, 11, 31).toISOString(),
    });
  });

  it("finds products by name and keeps the marked ones counted", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");

    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    await userEvent.type(f.getByLabelText("Buscar produto"), "batata");
    expect(f.queryByRole("checkbox", { name: /Água/ })).toBeNull();
    expect(f.getByText("1 produto marcado")).toBeVisible();
    await userEvent.clear(f.getByLabelText("Buscar produto"));
    await userEvent.type(f.getByLabelText("Buscar produto"), "xyz");
    expect(f.getByText("Nada com “xyz”.")).toBeVisible();
  });

  it("points at what is missing and sends nothing", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    expect(f.getByText("Dê um nome à regra.")).toBeVisible();
    expect(f.getByText("Escolha ao menos um produto.")).toBeVisible();
    expect(f.getByText("Corrija os campos marcados.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/promocoes")).toBe(false);
  });

  it("drops each message as soon as its value is fixed", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    await userEvent.type(f.getByLabelText("Nome"), "Quinta");
    expect(f.queryByText("Dê um nome à regra.")).toBeNull();
    expect(f.getByText("Escolha ao menos um produto.")).toBeVisible();
    expect(f.getByText("Corrija os campos marcados.")).toBeVisible();

    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    expect(f.queryByText("Escolha ao menos um produto.")).toBeNull();
    expect(f.queryByText("Corrija os campos marcados.")).toBeNull();
    expect(f.getByText(/de desconto em/)).toHaveTextContent("10% de desconto em 1 produto");
  });

  it("warns about a conflict before saving, without blocking", async () => {
    const chamadas = stubRede(base({ "POST /promocoes": criada }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Nome"), "Quinta do chope");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Chope 300 ml/ }));

    expect(f.getByText(/Conflito com “Happy hour de chope”/)).toBeVisible();
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));
    await screen.findByText(/criada\./);
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/promocoes")).toBe(true);
  });

  it("keeps the form and words the refusal of the server", async () => {
    stubRede(base({ "POST /promocoes": erro(400, "produto-invalido") }));
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Nome"), "Quinta");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    expect(await f.findByText(/não existe mais no cardápio/)).toBeVisible();
    expect(f.getByLabelText("Nome")).toHaveValue("Quinta");
  });

  it("drops a product that left the menu, so the next try can go through", async () => {
    let saiu = false;
    const chamadas = stubRede(
      base({
        "GET /cardapio/produtos": () =>
          saiu
            ? jsonDoContrato("get", "/cardapio/produtos", 200, [produto("chope", "Chope 300 ml", 1200)])
            : cardapio.clone(),
        "POST /promocoes": () => {
          if (!saiu) {
            saiu = true;
            return erro(400, "produto-invalido");
          }

          return criada();
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    await userEvent.type(f.getByLabelText("Nome"), "Quinta");
    await userEvent.type(f.getByLabelText("Percentual (%)"), "10");
    await userEvent.click(await f.findByRole("checkbox", { name: /Água/ }));
    await userEvent.click(f.getByRole("checkbox", { name: /Chope/ }));
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));
    await vi.waitFor(() => expect(f.queryByRole("checkbox", { name: /Água/ })).toBeNull());
    expect(f.getByText("1 produto marcado")).toBeVisible();
    await userEvent.click(f.getByRole("button", { name: "Criar promoção" }));

    await screen.findByText(/criada\./);
    const envios = chamadas.filter((c) => c.method === "POST" && c.path === "/promocoes");
    expect(envios[1]?.body).toMatchObject({ produtos: [{ produtoId: "chope", quantidade: 1 }] });
  });

  it("says when the menu does not load and offers to try again", async () => {
    let vez = 0;
    stubRede(
      base({ "GET /cardapio/produtos": () => (vez++ === 0 ? new Response("{}", { status: 500 }) : cardapio.clone()) }),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");

    expect(await f.findByText("Não foi possível carregar o cardápio.")).toBeVisible();
    await userEvent.click(f.getByRole("button", { name: "Tentar novamente" }));
    expect(await f.findByRole("checkbox", { name: /Água/ })).toBeVisible();
  });

  it("says that creating needs the menu, for a profile that cannot read it", async () => {
    stubRede(
      base(
        {},
        GERENCIAR.filter((p) => p !== "produto:ver"),
      ),
    );
    await renderEm("/gestao/promocoes");
    await userEvent.click(await screen.findByRole("button", { name: "Nova promoção" }));
    const f = await folha("Nova promoção");
    expect(f.getByText(/Seu perfil não vê o cardápio/)).toBeVisible();
  });
});

describe("editar", () => {
  const abrir = async () => {
    await userEvent.click(await screen.findByRole("button", { name: "Editar Happy hour de chope" }));
    return folha("Editar promoção");
  };

  it("changes a rule with the version seen; type and products stay as they are", async () => {
    const chamadas = stubRede(
      base({ "PUT /promocoes/happy": jsonDoContrato("put", "/promocoes/{promocaoId}", 200, happy) }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();

    expect(f.getByText(/Tipo e produtos não mudam depois de criados/)).toBeVisible();
    const daRegra = within(await f.findByRole("list", { name: "Produtos da regra" }));
    expect(daRegra.getByRole("listitem")).toHaveTextContent("Chope 300 ml");
    expect(daRegra.queryByRole("checkbox")).toBeNull();
    expect(f.queryByLabelText("Tipo de desconto")).toBeNull();
    expect(f.queryByRole("searchbox")).toBeNull();
    mudar(f.getByLabelText("Percentual (%)"), "25");
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));

    expect(await screen.findByText("“Happy hour de chope” salva.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ versao: 1, percentual: 25 });
  });

  it("on a version conflict keeps what was typed, shows the rule as it is now and saves over it with the new version", async () => {
    let atual = happy;
    let vez = 0;
    const chamadas = stubRede(
      base({
        "GET /promocoes": () => lista(atual),
        "PUT /promocoes/happy": () => {
          if (vez++ === 0) {
            atual = { ...happy, percentual: 30, versao: 4 };
            return erro(409, "versao-desatualizada");
          }

          return jsonDoContrato("put", "/promocoes/{promocaoId}", 200, atual);
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    mudar(f.getByLabelText("Percentual (%)"), "25");
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));

    expect(await f.findByText(/Esta regra foi alterada em outro aparelho/)).toBeVisible();
    expect(f.getByText(/Agora: 30% · Recorrente/)).toBeVisible();
    expect(f.getByLabelText("Percentual (%)")).toHaveValue("25");

    await userEvent.click(f.getByRole("button", { name: "Salvar" }));
    await screen.findByText(/salva\./);
    const envios = chamadas.filter((c) => c.method === "PUT").map((c) => c.body);
    expect(envios).toMatchObject([
      { versao: 1, percentual: 25 },
      { versao: 4, percentual: 25 },
    ]);
  });

  it("brings the conflict warning into view, however far down the form was", async () => {
    const trazidos: string[] = [];
    Element.prototype.scrollIntoView = function (this: Element) {
      trazidos.push(this.textContent ?? "");
    };
    stubRede(base({ "PUT /promocoes/happy": erro(409, "versao-desatualizada") }));
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));
    await f.findByText(/Esta regra foi alterada em outro aparelho/);

    expect(trazidos).toContainEqual(expect.stringMatching(/Esta regra foi alterada em outro aparelho\. Agora:/));
    Reflect.deleteProperty(Element.prototype, "scrollIntoView");
  });

  it("can drop what was typed and load the current version", async () => {
    let atual = happy;
    stubRede(
      base({
        "GET /promocoes": () => lista(atual),
        "PUT /promocoes/happy": () => {
          atual = { ...happy, percentual: 30, versao: 4 };
          return erro(409, "versao-desatualizada");
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    mudar(f.getByLabelText("Percentual (%)"), "25");
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));
    await userEvent.click(await f.findByRole("button", { name: "Carregar a versão atual" }));

    expect(f.getByLabelText("Percentual (%)")).toHaveValue("30");
    expect(f.queryByText(/alterada em outro aparelho/)).toBeNull();
  });

  it("does not pretend to know the current rule when the list cannot be read after a conflict", async () => {
    let vez = 0;
    stubRede(
      base({
        "GET /promocoes": () => (vez++ === 0 ? lista(happy) : new Response("{}", { status: 500 })),
        "PUT /promocoes/happy": erro(409, "versao-desatualizada"),
      }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    mudar(f.getByLabelText("Percentual (%)"), "25");
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));

    expect(await f.findByText(/não deu para ler como ela está agora/)).toBeVisible();
    expect(f.queryByRole("button", { name: "Carregar a versão atual" })).toBeNull();
    expect(f.getByLabelText("Percentual (%)")).toHaveValue("25");
  });

  it("closes when the conflicting rule moved to another unit", async () => {
    let vez = 0;
    stubRede(
      base({
        "GET /promocoes": () => (vez++ === 0 ? lista(happy) : lista()),
        "PUT /promocoes/happy": erro(409, "versao-desatualizada"),
      }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));

    expect(await screen.findByText("Esta regra não está mais disponível nesta unidade.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("closes and refreshes when the rule is no longer there (404)", async () => {
    let some = false;
    stubRede(
      base({
        "GET /promocoes": () => (some ? lista(antiga) : lista(happy, antiga)),
        "PUT /promocoes/happy": () => {
          some = true;
          return erro(404, "nao-encontrada");
        },
      }),
    );
    await renderEm("/gestao/promocoes");
    const f = await abrir();
    await userEvent.click(f.getByRole("button", { name: "Salvar" }));

    expect(await screen.findByText("Esta regra não está mais disponível nesta unidade.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
    await vi.waitFor(() => expect(screen.queryByText("Happy hour de chope")).toBeNull());
  });

  it("starts clean every time it opens", async () => {
    stubRede(base());
    await renderEm("/gestao/promocoes");
    let f = await abrir();
    mudar(f.getByLabelText("Percentual (%)"), "99");
    await userEvent.click(f.getByRole("button", { name: "Cancelar" }));
    f = await abrir();
    expect(f.getByLabelText("Percentual (%)")).toHaveValue("20");
  });
});
