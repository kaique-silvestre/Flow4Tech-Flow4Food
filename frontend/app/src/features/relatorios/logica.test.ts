import { describe, expect, it } from "vitest";
import {
  buscaDeRelatorios,
  cmvEmPorcento,
  consultaDeVendas,
  dataCurta,
  diaSemMovimento,
  filtrosLigados,
  intervaloDoPeriodo,
  nomeDoOperador,
  periodoEmPalavras,
  porcento,
  quantidadeComUnidade,
  rotuloDoMetodo,
  SEM_FILTROS,
  variacaoEmPalavras,
  variacaoEmPontos,
  veredictoDaDiferenca,
} from "./logica";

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

describe("cash, loss and CMV rules", () => {
  it("builds the period ending today, and nothing for today (the server's operating day)", () => {
    const agora = new Date(2026, 11, 9, 15, 0);
    expect(intervaloDoPeriodo("hoje", agora)).toEqual({});
    expect(intervaloDoPeriodo("7", agora)).toEqual({ de: "2026-12-03", ate: "2026-12-09" });
    expect(intervaloDoPeriodo("30", agora)).toEqual({ de: "2026-11-10", ate: "2026-12-09" });
    expect(intervaloDoPeriodo("mes", agora)).toEqual({ de: "2026-12-01", ate: "2026-12-09" });
  });

  it("says the cash difference in words", () => {
    expect(veredictoDaDiferenca(0).rotulo).toBe("Confere");
    expect(veredictoDaDiferenca(-100).rotulo).toBe("Falta");
    expect(veredictoDaDiferenca("250").rotulo).toBe("Sobra");
  });

  it("writes CMV, quantities and periods", () => {
    expect(cmvEmPorcento(3000)).toBe("30,0%");
    expect(cmvEmPorcento(3333)).toBe("33,3%");
    expect(quantidadeComUnidade(2.5, "kg")).toBe("2,5 kg");
    expect(quantidadeComUnidade(3, null)).toBe("3");
    expect(periodoEmPalavras("2026-12-09", "2026-12-09")).toBe("09/12/2026");
    expect(periodoEmPalavras("2026-12-03", "2026-12-09")).toBe("03/12/2026 a 09/12/2026");
  });
});

describe("sales reports rules", () => {
  const anterior = { de: "2026-12-02", ate: "2026-12-08" };

  it("says the change in words, never by sign alone", () => {
    expect(variacaoEmPalavras(1250, anterior)).toBe("12,5% a mais que 02/12/2026 a 08/12/2026.");
    expect(variacaoEmPalavras(-800, anterior)).toBe("8,0% a menos que 02/12/2026 a 08/12/2026.");
    expect(variacaoEmPalavras(0, anterior)).toBe("Igual a 02/12/2026 a 08/12/2026.");
    expect(variacaoEmPalavras(null, anterior)).toBe("Sem vendas em 02/12/2026 a 08/12/2026 para comparar.");
  });

  it("computes the change in basis points and refuses a base of zero", () => {
    expect(variacaoEmPontos(150, 100)).toBe(5000);
    expect(variacaoEmPontos(50, 100)).toBe(-5000);
    expect(variacaoEmPontos(10, 0)).toBeNull();
  });

  it("sends only the filters that are on", () => {
    expect(consultaDeVendas({ de: "2026-12-01", ate: "2026-12-09" }, { ...SEM_FILTROS, metodo: "pix" })).toEqual({
      de: "2026-12-01",
      ate: "2026-12-09",
      metodo: "pix",
    });
    expect(consultaDeVendas({}, SEM_FILTROS)).toEqual({});
    expect(filtrosLigados({ ...SEM_FILTROS, ordem: "receita" })).toBe(0);
    expect(filtrosLigados({ garcomId: "g", metodo: "pix", categoriaId: "", ordem: "quantidade" })).toBe(2);
  });
});
