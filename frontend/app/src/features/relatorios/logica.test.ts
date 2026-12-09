import { describe, expect, it } from "vitest";
import { buscaDeRelatorios, dataCurta, diaSemMovimento, nomeDoOperador, porcento, rotuloDoMetodo } from "./logica";

describe("sales screen rules", () => {
  it("words a method key, spelling out one it does not know", () => {
    expect(rotuloDoMetodo("pix")).toBe("Pix");
    expect(rotuloDoMetodo("vale-refeicao")).toBe("Vale-refeição");
    expect(rotuloDoMetodo("cartao_da_casa")).toBe("Cartao da casa");
  });

  it("names the operator from the accounts, or by a short id when the list is not readable", () => {
    const nomes = new Map([["aaaa1111", "Marina"]]);
    expect(nomeDoOperador("aaaa1111", nomes)).toBe("Marina");
    expect(nomeDoOperador("bbbb2222", nomes)).toBe("Operador bbbb");
    expect(nomeDoOperador(null, nomes)).toBe("—");
  });

  it("keeps only a real date in the address", () => {
    expect(buscaDeRelatorios({ dia: "2026-12-09" })).toEqual({ dia: "2026-12-09" });
    expect(buscaDeRelatorios({ dia: "2026-02-31" })).toEqual({});
    expect(buscaDeRelatorios({ dia: "20" })).toEqual({});
    expect(buscaDeRelatorios({})).toEqual({});
  });

  it("clamps a share between 0 and 100", () => {
    expect(porcento(1, 4)).toBe(25);
    expect(porcento(5, 0)).toBe(0);
    expect(porcento(-3, 10)).toBe(0);
    expect(porcento(20, 10)).toBe(100);
  });

  it("writes a date the Brazilian way", () => {
    expect(dataCurta("2026-12-09")).toBe("09/12/2026");
  });

  it("tells a day with no movement from one with any", () => {
    const zero = { pagamentos: 0, estornos: 0, comandasFechadas: 0, comandasCanceladas: 0 };
    expect(diaSemMovimento({ totais: zero, porMetodo: [], porOperador: [] })).toBe(true);
    expect(diaSemMovimento({ totais: { ...zero, comandasCanceladas: 1 }, porMetodo: [], porOperador: [] })).toBe(false);
    expect(diaSemMovimento({ totais: zero, porMetodo: [{}], porOperador: [] })).toBe(false);
  });
});
