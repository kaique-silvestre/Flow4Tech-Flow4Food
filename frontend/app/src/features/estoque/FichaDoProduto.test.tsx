import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Fichas = components["schemas"]["FichasDto"];

const VE = [...TODAS_AS_PERMISSOES, "produto:ver", "produto:gerenciar", "cardapio:ficha-ver"];
const TUDO = [...VE, "cardapio:ficha-editar", "cardapio:custo-ver"];

const queijo = { id: "i1", nome: "Queijo", unidadeBase: "g", ativo: true, controlaEstoque: true, disponivel: 500 };
const ficha = (comCusto: boolean): Fichas => ({
  insumos: [queijo],
  fichas: [
    {
      id: "pizza",
      tipo: "produto",
      nome: null,
      medida: null,
      rendimento: 1,
      versao: 2,
      itens: [
        { insumoId: "i1", receitaId: null, quantidade: 200, perdaPercentual: 0, custoCentavos: comCusto ? 900 : null },
      ],
      producao: 2,
      custoCentavos: comCusto ? 900 : null,
      custoIncompleto: false,
      margemPercentual: comCusto ? 10 : null,
      margemBaixa: comCusto ? true : null,
    },
  ],
});

const produto = (id: string, nome: string) => ({
  id,
  categoriaId: "c",
  codigo: id.toUpperCase(),
  nome,
  precoCentavos: 1000,
  moeda: "BRL",
  ativo: true,
  versao: 1,
  indisponivel: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: 1000,
});

function rede(permissoes: string[], extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /comandas": json([]),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /cardapio/categorias": json([{ id: "c", nome: "Pratos", ativa: true, versao: 1, categoriaPaiId: null }]),
    "GET /cardapio/produtos/gestao": json([produto("pizza", "Pizza"), produto("agua", "Água")]),
    "GET /cardapio/produtos/:id/grupos-opcao": json([]),
    "GET /estoque/fichas": jsonDoContrato("get", "/estoque/fichas", 200, ficha(permissoes === TUDO)),
    ...extra,
  });
}

async function abrirFicha() {
  const pessoa = userEvent.setup();
  await pessoa.click(await screen.findByRole("button", { name: "Abrir Pizza" }));
  const janela = within(await screen.findByRole("dialog"));
  await pessoa.click(janela.getByRole("tab", { name: "Ficha técnica" }));
  await janela.findByLabelText("Item 1");
  return { pessoa, janela };
}

describe("Ficha técnica", () => {
  it("shows production, margin and 'sem ficha' in the list", async () => {
    rede(TUDO);
    await renderEm("/salao/cardapio");

    expect(await screen.findByText("2 un")).toBeVisible();
    expect(screen.getByText("Sem ficha", { selector: "small, span" })).toBeVisible();
    expect(screen.getByText("Margem baixa")).toBeVisible();
  });

  it("saves the lines with the version read, and warns about a low margin", async () => {
    const chamadas = rede(TUDO, {
      "PUT /estoque/fichas/produtos/pizza": json({ id: "pizza", versao: 3 }),
    });
    await renderEm("/salao/cardapio");
    const { pessoa, janela } = await abrirFicha();

    expect(janela.getByText("Margem baixa")).toBeVisible();
    await pessoa.clear(janela.getByLabelText("Quantidade 1 (g)"));
    await pessoa.type(janela.getByLabelText("Quantidade 1 (g)"), "150,5");
    await pessoa.click(janela.getByRole("button", { name: "Salvar ficha" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
        versao: 2,
        rendimento: 1,
        itens: [{ insumoId: "i1", quantidade: 150.5, perdaPercentual: 0 }],
      }),
    );
  });

  it("shows no cost, no margin and no editing to who may only look", async () => {
    rede(VE);
    await renderEm("/salao/cardapio");
    const { janela } = await abrirFicha();

    expect(janela.queryByText(/Custo|Margem/)).toBeNull();
    expect(janela.queryByRole("button", { name: "Salvar ficha" })).toBeNull();
    expect(janela.getByLabelText("Quantidade 1 (g)")).toBeDisabled();
  });

  it("says why a cycle was refused", async () => {
    rede(TUDO, {
      "PUT /estoque/fichas/produtos/pizza": () => new Response('{"codigo":"ciclo"}', { status: 409 }),
    });
    await renderEm("/salao/cardapio");
    const { pessoa, janela } = await abrirFicha();

    await pessoa.click(janela.getByRole("button", { name: "Salvar ficha" }));

    expect(await janela.findByRole("alert")).toHaveTextContent("Uma receita não pode usar a si mesma.");
  });

  it("says plainly that the save was refused because sales are in flight", async () => {
    rede(TUDO, {
      "PUT /estoque/fichas/produtos/pizza": () => new Response('{"codigo":"fichas-ocupadas"}', { status: 409 }),
    });
    await renderEm("/salao/cardapio");
    const { pessoa, janela } = await abrirFicha();

    await pessoa.click(janela.getByRole("button", { name: "Salvar ficha" }));

    const alerta = await janela.findByRole("alert");
    expect(alerta).toHaveTextContent("Há vendas em andamento agora. Nada foi salvo");
    expect(alerta.textContent).not.toContain("fichas-ocupadas");
  });
});
