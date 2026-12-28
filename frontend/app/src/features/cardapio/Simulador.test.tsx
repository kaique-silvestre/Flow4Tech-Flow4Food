import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { fraseDaSimulacao, fraseDoRisco, lerAumento } from "./simulacao";

type Simulacao = components["schemas"]["SimulacaoDePrecosDto"];
type Produto = components["schemas"]["ProdutoSimuladoDto"];
type Efeito = components["schemas"]["EfeitoNoPeriodoDto"];

beforeEach(() => Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: 1440 }));
afterEach(() => vi.unstubAllGlobals());

const CASA = { percentual: 30, origem: "casa", categoriaId: null };
const doPainel = (id: string, nome: string, situacao: string, margem: number | null) => ({
  produtoId: id,
  codigo: id,
  nome,
  categoriaId: "bebidas",
  situacao,
  precoCentavos: 1000,
  custoCentavos: margem === null ? null : 600,
  lucroCentavos: margem === null ? null : 400,
  margemPercentual: margem,
  alvo: CASA,
  herdado: CASA,
  maisPesa: null,
});
const PAINEL = {
  alvoDaCasa: 30,
  produtos: [
    doPainel("chopp", "Chopp", "abaixo", 20),
    doPainel("gin", "Gin", "no-alvo", 40),
    doPainel("agua", "Água", "sem-ficha", null),
  ],
  categorias: [{ id: "bebidas", nome: "Bebidas", categoriaPaiId: null, ativa: true, alvo: CASA, herdado: CASA }],
};
const efeito = (antes: number, depois: number, queda: number | null): Efeito => ({
  quantidade: 100,
  antes: { receitaCentavos: 100_000, custoCentavos: 100_000 - antes, lucroCentavos: antes, cmvPontosBase: 6000 },
  depois: { receitaCentavos: 119_000, custoCentavos: 119_000 - depois, lucroCentavos: depois, cmvPontosBase: 5042 },
  quedaMaximaPercentual: queda,
});
const simulado = (id: string, nome: string, extra: Partial<Produto> = {}): Produto => ({
  produtoId: id,
  codigo: id,
  nome,
  alvoPercentual: 30,
  precoAntesCentavos: 1000,
  precoDepoisCentavos: 1190,
  custoCentavos: 600,
  margemAntesPercentual: 40,
  margemDepoisPercentual: 49.6,
  quantidade: 100,
  efeito: efeito(40_000, 59_000, 32.2),
  ...extra,
});
const simulacao = (produtos: Produto[], total: Efeito | null, extra: Partial<Simulacao> = {}): Simulacao => ({
  de: "2026-11-28",
  ate: "2026-12-27",
  terminacao: "90",
  terminacaoDaCasa: "90",
  produtos,
  total,
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
  ...extra,
});
const resposta = (corpo: Simulacao) => jsonDoContrato("post", "/cardapio/margem/simulacao", 200, corpo);

const TUDO = ["produto:ver", "produto:gerenciar", "margem:ver", "margem:simular", "organizacao:configurar"];
const base = (permissoes: string[], extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /funcionalidades": json({ ligadas: ["cardapio", "margem"] }),
  "GET /cardapio/categorias": json([]),
  "GET /cardapio/produtos/gestao": json([]),
  "GET /cardapio/margem": json(PAINEL),
  "POST /cardapio/margem/simulacao": resposta(simulacao([simulado("chopp", "Chopp")], efeito(40_000, 59_000, 32.2))),
  ...extra,
});
const abrir = async (botao: string) => {
  await renderEm("/salao/cardapio?aba=lucro");
  await userEvent.click(await screen.findByRole("button", { name: botao }));
  return within(await screen.findByRole("dialog"));
};
type Chamadas = ReturnType<typeof stubRede>;
const pedidos = (chamadas: Chamadas) =>
  chamadas.filter((c) => c.path === "/cardapio/margem/simulacao").map((c) => c.body as Record<string, unknown>);

describe("the price simulator", () => {
  it("opens on who is below the target and answers in a sentence, with before and after", async () => {
    const chamadas = stubRede(base(TUDO));
    const janela = await abrir("Simular preço");
    expect(await janela.findByRole("heading", { name: /R\$\s190,00 a mais de lucro no período/ })).toBeVisible();
    expect(janela.getByText(/não caírem mais de 32,2%/)).toBeVisible();
    const linha = within(janela.getByRole("list", { name: "Preços simulados" })).getByRole("listitem");
    expect(linha).toHaveTextContent(/R\$\s10,00 →para R\$\s11,90/);
    expect(linha).toHaveTextContent(/40% →para 49,6%/);
    expect(linha).toHaveTextContent(/100 vendidos/);
    expect(pedidos(chamadas)).toEqual([
      {
        produtoIds: ["chopp"],
        categoriaId: null,
        modo: "alvo",
        percentual: null,
        precoCentavos: null,
        terminacao: null,
        quedaPercentual: 0,
        dias: 30,
      },
    ]);
  });

  it("asks for a rise of a category with a drop, a period and an ending", async () => {
    const chamadas = stubRede(base(TUDO));
    const janela = await abrir("Simular preço");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Quais produtos" }), "Bebidas");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "O que fazer" }), "Subir um percentual");
    const campo = janela.getByRole("textbox", { name: "Subir quanto (%)" });
    await userEvent.clear(campo);
    expect(janela.getByText("Diga quanto subir para ver o resultado.")).toBeVisible();
    await userEvent.type(campo, "7,5");
    await userEvent.click(janela.getByText("Mais opções"));
    await userEvent.type(janela.getByRole("textbox", { name: "Queda nas vendas (%)" }), "10");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Vendas de" }), "Últimos 90 dias");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Preço termina em" }), ",50");
    await waitFor(() =>
      expect(pedidos(chamadas).at(-1)).toEqual({
        produtoIds: null,
        categoriaId: "bebidas",
        modo: "percentual",
        percentual: 7.5,
        precoCentavos: null,
        terminacao: "50",
        quedaPercentual: 10,
        dias: 90,
      }),
    );
  });

  it("simulates only the products that were ticked, at a typed price", async () => {
    const chamadas = stubRede(base(TUDO));
    const janela = await abrir("Simular preço");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Quais produtos" }), "Escolher produtos");
    expect(janela.getByText("Marque os produtos para ver o resultado.")).toBeVisible();
    await userEvent.click(janela.getByRole("checkbox", { name: "Gin" }));
    await userEvent.click(janela.getByRole("checkbox", { name: "Água" }));
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "O que fazer" }), "Usar um preço novo");
    expect(janela.getByText("Digite o preço novo para ver o resultado.")).toBeVisible();
    await userEvent.type(janela.getByRole("textbox", { name: "Preço novo" }), "1590");
    await waitFor(() =>
      expect(pedidos(chamadas).at(-1)).toMatchObject({
        produtoIds: ["gin", "agua"],
        modo: "preco",
        precoCentavos: 1590,
      }),
    );
  });

  it("opens on one product from its row and makes up no profit without sales or cost", async () => {
    const chamadas = stubRede(
      base(TUDO, {
        "POST /cardapio/margem/simulacao": resposta(
          simulacao([simulado("chopp", "Chopp", { quantidade: 0, efeito: null })], null),
        ),
      }),
    );
    const janela = await abrir("Simular preço de Chopp");
    expect(janela.queryByRole("combobox", { name: "Quais produtos" })).toBeNull();
    expect(await janela.findByText("Sem vendas no período para medir o lucro")).toBeVisible();
    expect(janela.getByText("Sem venda no período.")).toBeVisible();
    expect(janela.queryByText(/Lucro:/)).toBeNull();
    expect(pedidos(chamadas).at(-1)).toMatchObject({ produtoIds: ["chopp"], modo: "alvo" });
  });

  it("keeps the chosen ending for the house", async () => {
    const opcao = {
      chave: "margem.terminacao-do-preco",
      valor: "90",
      travadaPelaOrganizacao: false,
      valorDaUnidade: null,
    };
    const chamadas = stubRede(
      base(TUDO, {
        "GET /configuracoes": json([opcao]),
        "PUT /configuracoes/margem.terminacao-do-preco": () => new Response(null, { status: 204 }),
      }),
    );
    const janela = await abrir("Simular preço");
    await janela.findByRole("list", { name: "Preços simulados" });
    await userEvent.click(janela.getByText("Mais opções"));
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Preço termina em" }), ",00");
    await userEvent.click(janela.getByRole("button", { name: "Usar sempre esta terminação" }));
    expect(await janela.findByText("Pronto: as próximas simulações já abrem assim.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ camada: "organizacao", valor: "00" });
  });

  it("offers another try when the answer does not come", async () => {
    let vezes = 0;
    stubRede(
      base(TUDO, {
        "POST /cardapio/margem/simulacao": () =>
          vezes++ === 0
            ? new Response("", { status: 500 })
            : json(simulacao([simulado("chopp", "Chopp")], efeito(40_000, 59_000, 32.2))),
      }),
    );
    const janela = await abrir("Simular preço");
    await userEvent.click(await janela.findByRole("button", { name: "Tentar novamente" }));
    expect(await janela.findByRole("list", { name: "Preços simulados" })).toBeVisible();
  });

  it("is not offered to who only sees the profit", async () => {
    stubRede(base(["produto:ver", "produto:gerenciar", "margem:ver"]));
    await renderEm("/salao/cardapio?aba=lucro");
    expect(await screen.findByRole("row", { name: /Chopp/ })).toBeVisible();
    expect(screen.queryByRole("button", { name: /Simular/ })).toBeNull();
  });
});

describe("the words of a simulation", () => {
  const com = (total: Efeito | null) => simulacao([simulado("a", "A")], total);
  it("says what happens to the profit", () => {
    expect(fraseDaSimulacao(simulacao([simulado("a", "A", { precoDepoisCentavos: 1000 })], null))).toBe(
      "Nenhum preço muda",
    );
    expect(fraseDaSimulacao(com(efeito(100, 100, 0)))).toBe("O lucro ficaria igual");
    expect(fraseDaSimulacao(com(efeito(500, 100, null)))).toMatch(/4,00 a menos de lucro/);
  });

  it("says how much can be lost, or why nothing can", () => {
    expect(fraseDoRisco(com(null))).toBeNull();
    expect(fraseDoRisco(com(efeito(500, 100, null)))).toMatch(/^Mesmo sem perder vendas/);
    expect(fraseDoRisco(com(efeito(-500, -100, null)))).toMatch(/ainda não cobre o custo/);
    expect(fraseDoRisco(com(efeito(-500, 100, 100)))).toMatch(/qualquer venda já compensa/);
  });

  it.each([
    ["5", 5],
    ["7,5", 7.5],
    ["100", 100],
    ["0", null],
    ["101", null],
    ["abc", null],
    ["", null],
  ])("reads %j as %j", (texto, valor) => expect(lerAumento(texto)).toBe(valor));
});
