import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

beforeEach(() => larguraDaJanela(1440));
afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

const CASA = { percentual: 30, origem: "casa", categoriaId: null };
const DA_CATEGORIA = { percentual: 60, origem: "categoria", categoriaId: "bebidas" };
const produto = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  produtoId: id,
  codigo: id.toUpperCase(),
  nome,
  categoriaId: "comidas",
  situacao: "no-alvo",
  precoCentavos: 2000,
  custoCentavos: 800,
  lucroCentavos: 1200,
  margemPercentual: 60,
  alvo: CASA,
  herdado: CASA,
  maisPesa: { insumoId: "i", nome: "Carne", custoCentavos: 700 },
  ...extra,
});
const semCusto = { custoCentavos: null, lucroCentavos: null, margemPercentual: null, maisPesa: null };
const PAINEL = {
  alvoDaCasa: 30,
  produtos: [
    produto("chopp", "Chopp", {
      categoriaId: "bebidas",
      situacao: "abaixo",
      precoCentavos: 1000,
      custoCentavos: 600,
      lucroCentavos: 400,
      margemPercentual: 40,
      alvo: { percentual: 70, origem: "produto", categoriaId: null },
      herdado: DA_CATEGORIA,
      maisPesa: { insumoId: "b", nome: "Barril de chopp", custoCentavos: 600 },
    }),
    produto("burger", "Burger"),
    produto("agua", "Água", { situacao: "custo-incompleto", ...semCusto }),
  ],
  categorias: [
    { id: "bebidas", nome: "Bebidas", categoriaPaiId: null, ativa: true, alvo: DA_CATEGORIA, herdado: CASA },
    { id: "comidas", nome: "Comidas", categoriaPaiId: null, ativa: true, alvo: CASA, herdado: CASA },
  ],
};
const TUDO = ["produto:ver", "produto:gerenciar", "margem:ver", "margem:configurar-alvo", "organizacao:configurar"];
const base = (permissoes: string[], ligadas = ["cardapio", "margem"], extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /funcionalidades": json({ ligadas }),
  "GET /cardapio/categorias": json([]),
  "GET /cardapio/produtos/gestao": json([]),
  "GET /cardapio/margem": json(PAINEL),
  ...extra,
});
const casaJson = (extra: Record<string, unknown> = {}) =>
  json([
    {
      chave: "estoque.margem-minima",
      tipo: "Inteiro",
      descricao: "",
      camadas: ["sistema", "organizacao", "unidade"],
      exigeVigencia: false,
      padrao: "30",
      valor: "30",
      origem: "sistema",
      travadaPelaOrganizacao: false,
      valorDaOrganizacao: null,
      valorDaUnidade: null,
      ...extra,
    },
  ]);

describe("the tab Lucro por produto", () => {
  it("opens with the answer and lists who is below, with the target and where it came from", async () => {
    stubRede(base(TUDO));
    await renderEm("/salao/cardapio?aba=lucro");
    expect(await screen.findByRole("heading", { name: "1 produto dá menos lucro do que deveria" })).toBeVisible();
    const linha = within(await screen.findByRole("row", { name: /Chopp/ }));
    expect(linha.getByText("40% do preço")).toBeVisible();
    expect(linha.getByText("70%")).toBeVisible();
    expect(linha.getByText("próprio do produto")).toBeVisible();
    expect(linha.getByText("Barril de chopp")).toBeVisible();
    expect(screen.queryByRole("row", { name: /Burger/ })).toBeNull();
  });

  it("sets apart what has no full cost, with the reason and no profit", async () => {
    stubRede(base(TUDO));
    await renderEm("/salao/cardapio?aba=lucro");
    await userEvent.click(await screen.findByRole("button", { name: /Sem custo completo/ }));
    const linha = await screen.findByRole("row", { name: /Água/ });
    expect(linha).toHaveTextContent("Falta o custo de um insumo");
    expect(linha).not.toHaveTextContent("%");
    expect(screen.queryByRole("columnheader", { name: "Lucro por venda" })).toBeNull();
  });

  it("saves the target of a product and gives it back to its category", async () => {
    const chamadas = stubRede(
      base(TUDO, undefined, {
        "PUT /cardapio/margem/alvos/produtos/chopp": () => new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/salao/cardapio?aba=lucro");
    const gravacoes = () => chamadas.filter((c) => c.method === "PUT").map((c) => c.body);
    await userEvent.click(await screen.findByRole("button", { name: "Mudar alvo de Chopp" }));
    const campo = await screen.findByRole("textbox", { name: "Margem-alvo (%)" });
    await userEvent.clear(campo);
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText("Use um número inteiro de 0 a 99.")).toBeVisible();
    expect(gravacoes()).toEqual([]);

    await userEvent.type(campo, "50");
    expect(screen.getByText(/De cada venda de .*10,00, devem sobrar pelo menos .*5,00/)).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(gravacoes()).toEqual([{ percentual: 50 }]));

    await userEvent.click(await screen.findByRole("button", { name: "Mudar alvo de Chopp" }));
    await userEvent.click(
      await screen.findByRole("button", { name: "Voltar a seguir o alvo da categoria Bebidas (60%)" }),
    );
    await waitFor(() => expect(gravacoes()).toEqual([{ percentual: 50 }, { percentual: null }]));
  });

  it.each([
    ["the organization", {}, "organizacao", false],
    ["the unit that has its own value", { origem: "unidade", valorDaUnidade: "30" }, "unidade", null],
  ])("changes the target of the house in %s", async (_, extra, camada, travado) => {
    const chamadas = stubRede(
      base(TUDO, undefined, {
        "GET /configuracoes": casaJson(extra),
        "PUT /configuracoes/estoque.margem-minima": () => new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/salao/cardapio?aba=lucro");
    await userEvent.click(await screen.findByRole("button", { name: "Lucro esperado" }));
    const campo = await screen.findByRole("textbox", { name: "Margem-alvo da casa (%)" });
    await userEvent.clear(campo);
    await userEvent.type(campo, "45");
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ camada, valor: "45", travado }),
    );
  });

  it("changes the target of a category, without the house for who does not configure the organization", async () => {
    const chamadas = stubRede(
      base(
        TUDO.filter((p) => p !== "organizacao:configurar"),
        undefined,
        { "PUT /cardapio/margem/alvos/categorias/comidas": () => new Response(null, { status: 204 }) },
      ),
    );
    await renderEm("/salao/cardapio?aba=lucro");
    await userEvent.click(await screen.findByRole("button", { name: "Lucro esperado" }));
    const valePara = await screen.findByRole("combobox", { name: "Vale para" });
    expect(within(valePara).queryByRole("option", { name: "A casa toda" })).toBeNull();
    await userEvent.selectOptions(valePara, "Comidas");
    const campo = await screen.findByRole("textbox", { name: "Margem-alvo (%)" });
    await userEvent.clear(campo);
    await userEvent.type(campo, "55");
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ percentual: 55 }));
  });

  it("shows the numbers without any change to who only sees the profit", async () => {
    stubRede(base(["margem:ver"]));
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("row", { name: /Chopp/ })).toBeVisible();
    expect(screen.queryByRole("button", { name: /Mudar alvo|Lucro esperado|Abrir/ })).toBeNull();
    expect(screen.queryByRole("tab")).toBeNull();
  });

  it.each([
    ["the area is off", TUDO, ["cardapio"]],
    ["the permission is missing", ["produto:ver", "produto:gerenciar"], ["cardapio", "margem"]],
  ])("does not exist when %s", async (_, permissoes, ligadas) => {
    const chamadas = stubRede(base(permissoes, ligadas));
    await renderEm("/salao/cardapio?aba=lucro");
    expect(await screen.findByRole("tab", { name: "Produtos" })).toHaveAttribute("aria-selected", "true");
    expect(screen.queryByRole("tab", { name: "Lucro por produto" })).toBeNull();
    expect(chamadas.map((c) => c.path)).not.toContain("/cardapio/margem");
  });

  it("offers another try when the numbers do not come", async () => {
    let vezes = 0;
    stubRede(
      base(TUDO, undefined, {
        "GET /cardapio/margem": () => (vezes++ === 0 ? new Response("", { status: 500 }) : json(PAINEL)),
      }),
    );
    await renderEm("/salao/cardapio?aba=lucro");
    await userEvent.click(await screen.findByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByRole("row", { name: /Chopp/ })).toBeVisible();
  });

  it("shows the same as cards on the phone", async () => {
    larguraDaJanela(390);
    stubRede(base(TUDO));
    await renderEm("/salao/cardapio?aba=lucro");
    const lista = within(await screen.findByRole("list", { name: "Lucro por produto" }));
    expect(lista.getByText(/Alvo 70%, próprio do produto\. Mais pesa: Barril de chopp/)).toBeVisible();
    expect(lista.getByRole("button", { name: "Mudar alvo de Chopp" })).toBeVisible();
  });
});
