import { describe, expect, it } from "vitest";
import { doGrupo, fraseDoLucro, type LucroDoProduto, lerPercentual, origemDoAlvo, porcento } from "./lucro";

const casa = { percentual: 30, origem: "casa", categoriaId: null } as const;
const produto = (nome: string, extra: Partial<LucroDoProduto>): LucroDoProduto => ({
  id: nome,
  codigo: nome,
  nome,
  categoriaId: "c",
  situacao: "no-alvo",
  precoCentavos: 1000,
  custoCentavos: 500,
  lucroCentavos: 500,
  margem: 50,
  alvo: casa,
  herdado: casa,
  maisPesa: null,
  ...extra,
});
const abaixo = (nome: string, margem: number, alvo = 30) =>
  produto(nome, { situacao: "abaixo", margem, alvo: { ...casa, percentual: alvo } });

describe("the profit of each product", () => {
  it("answers first, in one sentence", () => {
    expect(fraseDoLucro([abaixo("a", 10), abaixo("b", 5)])).toBe("2 produtos dão menos lucro do que deveriam");
    expect(fraseDoLucro([abaixo("a", 10), produto("b", {})])).toBe("1 produto dá menos lucro do que deveria");
    expect(fraseDoLucro([produto("b", {})])).toBe("Nenhum produto está abaixo do lucro esperado");
    expect(fraseDoLucro([produto("b", { situacao: "sem-ficha", margem: null })])).toBe(
      "Ainda não dá para calcular o lucro dos produtos",
    );
  });

  it("lists the farthest from its own target first, and keeps apart what has no full cost", () => {
    const todos = [
      abaixo("Perto", 28),
      abaixo("Longe", 40, 70),
      produto("Zebra", { situacao: "sem-preco", margem: null }),
      produto("Arroz", { situacao: "custo-incompleto", margem: null }),
      produto("Certo", {}),
    ];
    expect(doGrupo(todos, "abaixo").map((p) => p.nome)).toEqual(["Longe", "Perto"]);
    expect(doGrupo(todos, "no-alvo").map((p) => p.nome)).toEqual(["Certo"]);
    expect(doGrupo(todos, "sem-custo").map((p) => p.nome)).toEqual(["Arroz", "Zebra"]);
  });

  it("says where a target came from", () => {
    const categorias = [{ id: "c", nome: "Bebidas" }];
    expect(origemDoAlvo(casa, categorias)).toBe("da casa");
    expect(origemDoAlvo({ percentual: 1, origem: "categoria", categoriaId: "c" }, categorias)).toBe(
      "da categoria Bebidas",
    );
    expect(origemDoAlvo({ percentual: 1, origem: "produto", categoriaId: null }, categorias)).toBe(
      "próprio do produto",
    );
  });

  it("reads only a whole percent from 0 to 99", () => {
    expect(["0", "99", " 30 "].map(lerPercentual)).toEqual([0, 99, 30]);
    expect(["", "100", "-1", "3,5", "abc"].map(lerPercentual)).toEqual([null, null, null, null, null]);
    expect(porcento(29.9)).toBe("29,9%");
  });
});
