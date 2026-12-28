import { describe, expect, it } from "vitest";
import {
  comSinal,
  contarComAberta,
  embalagemNaTela,
  emEstoque,
  filtrar,
  type Insumo,
  lerQuantidade,
  medidasDe,
  quantidade,
} from "./logica";

const insumo = (extra: Partial<Insumo>): Insumo => ({
  id: "i",
  nome: "Limão",
  categoria: "Hortifruti",
  unidadeBase: "un",
  codigoDeBarras: null,
  controlaEstoque: true,
  ativo: true,
  versao: 1,
  embalagens: [],
  custo: null,
  saldo: null,
  ...extra,
});

describe("estoque", () => {
  it("adds the closed bottles and the open one, by level or in ml", () => {
    expect(contarComAberta(750, "3", "2", "")).toEqual({ quantidade: 3, aberta: { quartos: 2 }, totalMl: 2625 });
    expect(contarComAberta(750, " ", "1", "")).toEqual({ quantidade: 0, aberta: { quartos: 1 }, totalMl: 187.5 });
    expect(contarComAberta(750, "1", "ml", "120,5")).toEqual({
      quantidade: 1,
      aberta: { ml: 120.5 },
      totalMl: 870.5,
    });
    expect(contarComAberta(750, "0", "ml", "750")?.totalMl).toBe(750);
  });

  it("gives no total while the closed ones or the open one are wrong", () => {
    for (const [fechadas, nivel, ml] of [
      ["1,5", "2", ""],
      ["-1", "2", ""],
      ["1000001", "2", ""],
      ["1", "ml", ""],
      ["1", "ml", "0"],
      ["1", "ml", "751"],
    ] as const) {
      expect(contarComAberta(750, fechadas, nivel, ml)).toBeNull();
    }
  });

  it("writes quantities as people read them", () => {
    expect(quantidade(12, "un")).toBe("12 un");
    expect(quantidade(500, "g")).toBe("500 g");
    expect(quantidade(12500, "g")).toBe("12,5 kg");
    expect(quantidade(1000, "ml")).toBe("1 L");
    expect(quantidade(1000.5, "ml")).toBe("1.000,5 ml");
  });

  it("signs balances and changes", () => {
    expect(comSinal(-2000, "g")).toBe("−2 kg");
    expect(comSinal(3, "un", true)).toBe("+3 un");
    expect(emEstoque(insumo({}))).toBe("0 un");
  });

  it("puts a stored package back in the field without losing a digit", () => {
    expect(embalagemNaTela({ nome: "Saco", quantidade: 25000 }, "g")).toEqual({
      nome: "Saco",
      quantidade: "25",
      medida: "kg",
    });
    expect(embalagemNaTela({ nome: "Pote", quantidade: 1000.125 }, "g")).toEqual({
      nome: "Pote",
      quantidade: "1000,125",
      medida: "g",
    });
    expect(embalagemNaTela({ nome: "Caixa", quantidade: 12 }, "un")).toEqual({
      nome: "Caixa",
      quantidade: "12",
      medida: "un",
    });
  });

  it("reads a quantity typed with a comma and refuses the rest", () => {
    expect(lerQuantidade(" 12,5 ")).toBe(12.5);
    expect(lerQuantidade("0.001")).toBe(0.001);
    expect(lerQuantidade("")).toBeNull();
    expect(lerQuantidade("0")).toBeNull();
    expect(lerQuantidade("-2")).toBeNull();
    expect(lerQuantidade("1,2345")).toBeNull();
    expect(lerQuantidade("doze")).toBeNull();
  });

  it("offers the multiple of the base unit", () => {
    expect(medidasDe("g")).toEqual(["kg", "g"]);
    expect(medidasDe("ml")).toEqual(["L", "ml"]);
    expect(medidasDe("un")).toEqual(["un"]);
  });

  it("finds by name without accents or by barcode, inside the chosen situation and category", () => {
    const lista = [
      insumo({ id: "a", codigoDeBarras: "78912345" }),
      insumo({ id: "b", nome: "Gelo", categoria: "Mercearia", controlaEstoque: false }),
      insumo({ id: "c", nome: "Limão siciliano", ativo: false }),
    ];
    const ids = (busca: string, situacao: Parameters<typeof filtrar>[2] = "ativos", categoria = "") =>
      filtrar(lista, busca, situacao, categoria).map((i) => i.id);

    expect(ids("limao")).toEqual(["a"]);
    expect(ids("78912345")).toEqual(["a"]);
    expect(ids("")).toEqual(["a", "b"]);
    expect(ids("", "sem-controle")).toEqual(["b"]);
    expect(ids("", "inativos")).toEqual(["c"]);
    expect(ids("", "ativos", "Mercearia")).toEqual(["b"]);
  });
});
