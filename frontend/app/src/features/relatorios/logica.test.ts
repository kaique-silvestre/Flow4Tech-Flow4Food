import { describe, expect, it } from "vitest";
import {
  avisoDeOrigem,
  buscaDeRelatorios,
  chaveDoGarcom,
  chaveDoProduto,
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
    expect(buscaDeRelatorios({ exportar: "1", mes: "2026-03" })).toEqual({ mes: "2026-03" });
    expect(buscaDeRelatorios({ exportar: "1", mes: "2026-13" })).toEqual({});
    expect(buscaDeRelatorios({ mes: "2026-03" })).toEqual({});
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

describe("origem dos números (F4-0254)", () => {
  const novo = { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: null };
  const importado = { origem: "legado", diasImportados: 3, incluiLegado: true, completo: true, motivo: null };
  const incompleto = (motivo: string | null) => ({
    origem: "misto",
    diasImportados: 2,
    incluiLegado: false,
    completo: false,
    motivo,
  });

  it("says nothing when nothing came from the old system", () => {
    expect(avisoDeOrigem(novo, novo)).toBeNull();
  });

  it("tells a complete period with imported days, as information", () => {
    const aviso = avisoDeOrigem(importado);
    expect(aviso?.tom).toBe("info");
    expect(aviso?.frases.join(" ")).toMatch(/3 dias importados do sistema antigo/);
  });

  it("never calls an incomplete number complete, whatever the reason", () => {
    for (const motivo of [
      "filtro",
      "legado-sem-dados",
      "sem-abertura",
      "sem-comandas",
      "dia-em-conflito",
      "motivo-do-futuro",
      null,
    ]) {
      const aviso = avisoDeOrigem(incompleto(motivo));
      expect(aviso?.tom).toBe("warning");
      expect(aviso?.titulo).toMatch(/incompleto/);
      expect(aviso?.frases.join(" ")).toMatch(/2 dias importados/);
    }
  });

  it("words each reason differently and tells the way out of a filter", () => {
    expect(avisoDeOrigem(incompleto("filtro"))?.frases[1]).toMatch(/tire os filtros/);
    expect(avisoDeOrigem(incompleto("sem-comandas"))?.frases[1]).toMatch(/ticket médio/);
    expect(avisoDeOrigem(incompleto("sem-abertura"))?.frases[1]).toMatch(/sem a divisão/);
    expect(avisoDeOrigem(incompleto("dia-em-conflito"))?.frases[1]).toMatch(/Só as vendas do sistema novo/);
    expect(avisoDeOrigem(incompleto("legado-sem-dados"))?.frases[1]).toMatch(/não traz este dado/);
  });

  it("says every reason the server gives, and the days in conflict", () => {
    const aviso = avisoDeOrigem({
      ...incompleto("dia-em-conflito"),
      motivos: ["dia-em-conflito", "sem-comandas", "motivo-do-futuro"],
      diasEmConflito: ["2025-11-15", "2025-11-16"],
    });
    const texto = aviso?.frases.join(" ") ?? "";
    expect(texto).toMatch(/Os dias 15\/11\/2025, 16\/11\/2025 têm vendas no sistema novo/);
    expect(texto).toMatch(/ticket médio/);
    expect(texto).toMatch(/Este relatório não cobre tudo/);
  });

  it("speaks of the day, not of a count of days, when the report is of one day", () => {
    const aviso = avisoDeOrigem({ ...incompleto("sem-comandas"), diasImportados: 1 }, undefined, true);
    const texto = aviso?.frases.join(" ") ?? "";
    expect(texto).toMatch(/^Este dia veio do sistema antigo\./);
    expect(texto).not.toMatch(/dias importados|1 dia importado|O período/);
    expect(avisoDeOrigem({ ...importado, diasImportados: 1 }, undefined, true)?.frases[0]).toMatch(
      /^Este dia veio do sistema antigo/,
    );
  });

  it("never says a day in conflict came from the old system: only the new sales are on screen", () => {
    const conflito = { ...incompleto("dia-em-conflito"), diasImportados: 1, diasEmConflito: ["2025-11-15"] };
    const umDia = avisoDeOrigem(conflito, undefined, true)?.frases.join(" ") ?? "";
    expect(umDia).not.toMatch(/Este dia veio/);
    expect(umDia).toMatch(
      /15\/11\/2025 .*total importado do sistema antigo\. Só as vendas do sistema novo aparecem aqui\./,
    );
    expect(avisoDeOrigem(conflito)?.frases.join(" ")).toMatch(/foram contadas nesse dia\./);
  });

  it("says, neutrally, that the origin could not be confirmed when the answer carries none", () => {
    const aviso = avisoDeOrigem(undefined);
    expect(aviso?.tom).toBe("info");
    expect(aviso?.frases.join(" ")).toMatch(/Não foi possível confirmar/);
  });

  it("says a previous period that is incomplete makes the comparison incomplete", () => {
    const aviso = avisoDeOrigem(novo, incompleto("filtro"));
    expect(aviso?.tom).toBe("warning");
    expect(aviso?.frases[0]).toMatch(/O período anterior/);
  });

  it("keys a text-only product by its name, with an all-zeros, empty or missing id", () => {
    const zeros = "00000000-0000-0000-0000-000000000000";
    expect(chaveDoProduto(zeros, "Chopp antigo")).toBe("nome:Chopp antigo");
    expect(chaveDoProduto(null, "Porção antiga")).toBe("nome:Porção antiga");
    expect(chaveDoProduto("", "X")).toBe("nome:X");
    expect(chaveDoProduto("0197e2e0-0000-7000-8000-0000000000b1", "Chope")).toBe(
      "0197e2e0-0000-7000-8000-0000000000b1",
    );
  });

  it("keys a waiter without account by the name the old system gave", () => {
    expect(chaveDoGarcom(null, "Zé")).toBe("nome:Zé");
    expect(chaveDoGarcom("abc", "Zé")).toBe("abc");
  });
});
