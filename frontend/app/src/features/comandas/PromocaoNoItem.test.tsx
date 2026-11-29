import { screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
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
  pessoas: 2,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 2,
  abertaEm: new Date(Date.now() - 5 * 60_000).toISOString(),
  observacao: null,
};
const item = (id: string, produtoNome: string, extra: Record<string, unknown> = {}) => ({
  id,
  rodadaId: "r1",
  posicao: 1,
  produtoId: `p-${id}`,
  produtoNome,
  precoCentavos: 1250,
  quantidade: 2,
  observacao: null,
  estado: "lancado",
  motivoCancelamento: null,
  canceladoPor: null,
  canceladoEm: null,
  opcoes: [],
  totalCentavos: 2500,
  tipo: "normal",
  motivoDoTipo: null,
  valorDeTabelaCentavos: 2500,
  promocaoId: null,
  promocaoNome: null,
  promocaoCentavos: null,
  ...extra,
});
const emPromocao = { promocaoId: "promo-1", promocaoNome: "Happy hour", promocaoCentavos: 500 };
const conta = {
  consumoCentavos: 5000,
  taxaServicoCentavos: 450,
  totalCentavos: 4950,
  pagoCentavos: 0,
  saldoCentavos: 4950,
  taxaServicoRemovida: false,
  taxaServicoPercentual: 10,
  versao: 2,
  estado: "aberta",
  descontoCentavos: 500,
};

async function abrir(itens: unknown[], permissoes: string[] = ["comanda:ver"]) {
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /sessao/regras-de-desconto": json({ desconto: false, cortesia: false, brinde: false }),
    "GET /comandas": json([comandaJson]),
    "GET /comandas/c1/conta": json(conta),
    "GET /comandas/c1/itens": json({ itens, consumoCentavos: 5000 }),
    "GET /cardapio/produtos": json([]),
    "GET /cardapio/categorias": json([]),
    "GET /cardapio/produtos/frequentes": json([]),
    "GET /cardapio/produtos/favoritos": json([]),
  });
  await renderEm("/salao/comanda/c1");
  return within(await screen.findByRole("list", { name: "Itens da conta" }));
}

const linha = (lista: ReturnType<typeof within>, nome: string) => {
  const achada = lista.getAllByRole("listitem").find((li: HTMLElement) => li.textContent?.includes(nome));
  if (!achada) {
    throw new Error(nome);
  }

  return achada;
};

describe("promotion on a comanda item", () => {
  it("says on the item which promotion was applied and what it took off, and nothing on the other items", async () => {
    const lista = await abrir([item("i1", "Chopp 300ml", emPromocao), item("i2", "Batata frita")]);

    expect(await lista.findByText("Chopp 300ml")).toBeVisible();
    expect(linha(lista, "Chopp 300ml")).toHaveTextContent(/Promoção: Happy hour · −R\$\s*5,00/);
    expect(linha(lista, "Batata frita")).not.toHaveTextContent("Promoção");
  });

  it("keeps the note and the table price of the line, and is there for who can only read the bill", async () => {
    const lista = await abrir([item("i1", "Chopp 300ml", { ...emPromocao, observacao: "sem colarinho" })]);

    await lista.findByText("sem colarinho");
    expect(linha(lista, "Chopp 300ml")).toHaveTextContent(/R\$\s*25,00/);
    expect(linha(lista, "Chopp 300ml")).toHaveTextContent("Promoção: Happy hour");
    expect(lista.queryByRole("button")).toBeNull();
  });

  it("never says it took off more than the line is worth, after the quantity was lowered", async () => {
    const lista = await abrir([
      item("i1", "Chopp 300ml", { ...emPromocao, promocaoCentavos: 2000, quantidade: 1, totalCentavos: 1250 }),
    ]);

    await lista.findByText(/Promoção: Happy hour/);
    expect(linha(lista, "Chopp 300ml")).toHaveTextContent(/−R\$\s*12,50/);
  });

  it("does not announce a discount on a line that became courtesy and charges nothing", async () => {
    const lista = await abrir([
      item("i1", "Chopp 300ml", { ...emPromocao, tipo: "cortesia", motivoDoTipo: "Aniversário", totalCentavos: 0 }),
    ]);

    await lista.findByText("Cortesia");
    expect(linha(lista, "Chopp 300ml")).not.toHaveTextContent("Promoção");
  });
});
