import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const GERE = [...TODAS_AS_PERMISSOES, "produto:gerenciar", "cardapio:preco-alterar"];
const COM = [...GERE, "cozinha:configurar-pracas"];
const produto = (id: string, nome: string) => ({
  id,
  categoriaId: "bebidas",
  codigo: id.toUpperCase(),
  nome,
  precoCentavos: 1000,
  moeda: "BRL",
  ativo: true,
  versao: 3,
  indisponivel: false,
  semEstoque: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: 1000,
});
const praca = (id: string, nome: string, padrao: boolean, ativa = true) => ({
  id,
  nome,
  ordem: 1,
  ativa,
  naUnidade: ativa,
  padrao,
});
const herda = { modo: "herdar", pracaId: null, herdadoModo: "praca", herdadoPracaId: "cozinha" };
const base = (extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: COM }),
  "GET /cardapio/categorias": json([{ id: "bebidas", nome: "Bebidas", ativa: true, versao: 1, categoriaPaiId: null }]),
  "GET /cardapio/produtos/gestao": json([produto("agua", "Água")]),
  "GET /cozinha/pracas": json([
    praca("cozinha", "Cozinha", true),
    praca("bar", "Bar", false),
    praca("copa", "Copa", false, false),
  ]),
  "GET /cozinha/destinos/produtos/:id": json(herda),
  "GET /cozinha/destinos/categorias/:id": json(herda),
  ...extra,
});
const enviados = (chamadas: Chamada[], trecho: string) =>
  chamadas.filter((c) => c.method !== "GET" && c.path.includes(trecho)).map((c) => [c.method, c.path, c.body]);
const abrir = async (nome: string) => {
  await renderEm("/salao/cardapio");
  await userEvent.click(await screen.findByRole("button", { name: nome }));
  return within(await screen.findByRole("dialog"));
};
const PRACA = { name: "Sai em qual praça" };

describe("where a product is prepared", () => {
  it("shows what the product inherits, hides retired stations and saves the choice with the product", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/agua": json(produto("agua", "Água")),
        "PUT /cozinha/destinos/produtos/agua": json({ ...herda, modo: "nao-passa" }),
      }) as never,
    );
    const janela = await abrir("Abrir Água");

    const campo = janela.getByRole("combobox", PRACA);
    await waitFor(() => expect(campo).toBeEnabled());
    expect(
      within(campo)
        .getAllByRole("option")
        .map((o) => o.textContent),
    ).toEqual(["Seguir a categoria (Cozinha)", "Cozinha", "Bar", "Não passa pela praça"]);
    await userEvent.selectOptions(campo, "nao-passa");
    await userEvent.click(janela.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(enviados(chamadas, "destinos")).toEqual([
      ["PUT", "/cozinha/destinos/produtos/agua", { modo: "nao-passa", pracaId: null }],
    ]);
  });

  it("does not create the product again when only its station failed to save", async () => {
    let vezes = 0;
    const chamadas = stubRede(
      base({
        "POST /cardapio/produtos": json(produto("suco", "Suco"), { status: 201 }),
        "PUT /cozinha/destinos/produtos/suco": () =>
          ++vezes === 1 ? json({}, { status: 500 }) : json({ ...herda, modo: "praca", pracaId: "bar" }),
      }) as never,
    );
    const janela = await abrir("Novo produto");
    await userEvent.type(janela.getByRole("textbox", { name: "Nome" }), "Suco");
    await userEvent.type(janela.getByRole("textbox", { name: "Código curto" }), "SUCO");
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Categoria" }), "bebidas");
    await userEvent.type(janela.getByRole("textbox", { name: "Preço normal" }), "1000");
    await userEvent.selectOptions(janela.getByRole("combobox", PRACA), "bar");
    await userEvent.click(janela.getByRole("button", { name: "Criar produto" }));
    expect(await janela.findByText(/O produto foi salvo, mas a praça não/)).toBeVisible();
    await userEvent.click(janela.getByRole("button", { name: "Criar produto" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

    expect(enviados(chamadas, "/cardapio/produtos")).toHaveLength(1);
    expect(enviados(chamadas, "destinos").map(([, , corpo]) => corpo)).toEqual([
      { modo: "praca", pracaId: "bar" },
      { modo: "praca", pracaId: "bar" },
    ]);
  });

  it("sets the station of a whole category", async () => {
    const chamadas = stubRede(
      base({ "PUT /cozinha/destinos/categorias/bebidas": json({ ...herda, modo: "praca", pracaId: "bar" }) }) as never,
    );
    await renderEm("/salao/cardapio?aba=categorias");
    await userEvent.click(await screen.findByRole("button", { name: "Praça de Bebidas" }));
    const campo = await screen.findByRole("combobox", { name: "Praça dos produtos desta categoria" });
    await waitFor(() => expect(campo).toBeEnabled());
    await userEvent.selectOptions(campo, "bar");
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(enviados(chamadas, "destinos")).toEqual([
      ["PUT", "/cozinha/destinos/categorias/bebidas", { modo: "praca", pracaId: "bar" }],
    ]);
  });

  it("is absent for who may not set stations, and nothing of the kitchen is asked", async () => {
    const chamadas = stubRede(base({ "GET /sessao/permissoes": json({ permissoes: GERE }) }) as never);
    const janela = await abrir("Abrir Água");
    expect(janela.queryByRole("combobox", PRACA)).toBeNull();
    expect(chamadas.filter((c) => c.path.startsWith("/cozinha"))).toEqual([]);
  });
});
