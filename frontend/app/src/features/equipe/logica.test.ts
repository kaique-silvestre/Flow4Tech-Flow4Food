import { describe, expect, it } from "vitest";
import {
  busca,
  type Colaborador,
  lerPercentual,
  mensagemDeErro,
  textoDaBase,
  textoDoPercentual,
  validar,
} from "./logica";

const col = (nome: string, funcao = "garcom"): Colaborador => ({
  id: nome,
  nome,
  funcao,
  telefone: null,
  usuarioId: null,
  excecao: null,
  ativo: true,
  versao: 1,
  unidadeIds: ["u1"],
});

describe("lerPercentual", () => {
  it.each([
    ["6", 6],
    ["6,5", 6.5],
    ["6.25", 6.25],
    [" 0 ", 0],
    ["100", 100],
  ])("reads %s", (texto, esperado) => expect(lerPercentual(texto)).toBe(esperado));

  it.each(["", "abc", "101", "-1", "6,255", "1e2"])("refuses %s", (texto) =>
    expect(lerPercentual(texto)).toBeUndefined(),
  );
});

describe("textos", () => {
  it("writes the percentage with a comma", () => expect(textoDoPercentual(6.5)).toBe("6,5%"));
  it("words the base", () => {
    expect(textoDaBase({ incluirTaxaDeServico: false, abaterDescontos: false })).toBe(
      "sobre a venda sem taxa de serviço",
    );
    expect(textoDaBase({ incluirTaxaDeServico: true, abaterDescontos: true })).toContain("com taxa de serviço");
  });
});

describe("validar", () => {
  it("asks for a name and a unit", () => {
    expect(validar({ nome: " a ", funcao: "caixa", telefone: "", unidadeIds: [], ativo: true })).toEqual({
      nome: expect.any(String),
      unidades: expect.any(String),
    });
    expect(validar({ nome: "Ana", funcao: "caixa", telefone: "", unidadeIds: ["u1"], ativo: true })).toEqual({});
  });
});

describe("busca", () => {
  it("finds by name or role ignoring accents", () => {
    const lista = [col("Lívia Teles"), col("Paula Nunes", "caixa")];
    expect(busca(lista, "livia").map((c) => c.nome)).toEqual(["Lívia Teles"]);
    expect(busca(lista, "CAIXA").map((c) => c.nome)).toEqual(["Paula Nunes"]);
    expect(busca(lista, "")).toHaveLength(2);
  });
});

describe("mensagemDeErro", () => {
  it("words the codes", () => {
    expect(mensagemDeErro(403, undefined)).toMatch(/permissão/);
    expect(mensagemDeErro(409, "nome-em-uso")).toMatch(/mesmo nome|Já existe/);
    expect(mensagemDeErro(500, undefined)).toMatch(/Tente de novo/);
  });
});
