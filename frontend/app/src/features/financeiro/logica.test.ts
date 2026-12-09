import { describe, expect, it } from "vitest";
import {
  type Conta,
  corpoDaNovaConta,
  dia,
  diasEntre,
  hojeIso,
  parcelasDe,
  resumoDaRepeticao,
  situacaoDaConta,
} from "./logica";

const conta = (extra: Partial<Conta>): Conta => ({
  id: "c1",
  grupoId: "g1",
  parcela: 1,
  parcelas: 1,
  tipo: "avulsa",
  descricao: "Energia",
  categoriaId: "k1",
  categoria: "Energia",
  valorCentavos: 10000,
  pagoCentavos: 0,
  saldoCentavos: 10000,
  venceEm: "2026-12-20",
  situacao: "aberta",
  versao: 1,
  motivoDoCancelamento: null,
  ...extra,
});

describe("datas", () => {
  it("writes a date as dia/mês/ano", () => {
    expect(dia("2026-12-09")).toBe("09/12/2026");
  });

  it("counts whole days across a month end", () => {
    expect(diasEntre("2026-12-30", "2027-01-02")).toBe(3);
    expect(hojeIso(new Date(2026, 0, 5))).toBe("2026-01-05");
  });
});

describe("situacaoDaConta", () => {
  it("says days to due, today and days late, with the word", () => {
    expect(situacaoDaConta(conta({ venceEm: "2026-12-20" }), "2026-12-09")).toEqual({
      tom: "neutral",
      texto: "Vence em 11 dias",
    });
    expect(situacaoDaConta(conta({ venceEm: "2026-12-12" }), "2026-12-09")).toEqual({
      tom: "warning",
      texto: "Vence em 3 dias",
    });
    expect(situacaoDaConta(conta({ venceEm: "2026-12-09" }), "2026-12-09").texto).toBe("Vence hoje");
    expect(situacaoDaConta(conta({ venceEm: "2026-12-08", situacao: "atrasada" }), "2026-12-09")).toEqual({
      tom: "alert",
      texto: "Vencida há 1 dia",
    });
  });

  it("marks a part payment and the closed ones", () => {
    expect(situacaoDaConta(conta({ pagoCentavos: 500, venceEm: "2026-12-01" }), "2026-12-09").texto).toBe(
      "Vencida há 8 dias (em parte)",
    );
    expect(situacaoDaConta(conta({ situacao: "paga" }), "2026-12-09").texto).toBe("Paga");
    expect(situacaoDaConta(conta({ situacao: "cancelada" }), "2026-12-09").texto).toBe("Cancelada");
  });
});

describe("parcelas", () => {
  it("splits the total in cents and the installments add up to it", () => {
    for (const [total, n] of [
      [10000, 3],
      [1, 1],
      [100, 7],
      [999999, 60],
    ] as const) {
      const partes = parcelasDe(total, n);
      expect(partes).toHaveLength(n);
      expect(partes.reduce((a, b) => a + b, 0)).toBe(total);
    }
    expect(parcelasDe(10000, 3)).toEqual([3334, 3333, 3333]);
  });
});

describe("corpoDaNovaConta", () => {
  const base = {
    descricao: " Aluguel ",
    categoriaId: "k1",
    valor: "650000",
    venceEm: "2026-12-30",
    repeticao: "uma" as const,
    quantas: "",
  };

  it("builds a single bill", () => {
    expect(corpoDaNovaConta(base)).toEqual({
      categoriaId: "k1",
      valorCentavos: 650000,
      venceEm: "2026-12-30",
      descricao: "Aluguel",
    });
  });

  it("asks for what is missing", () => {
    expect(corpoDaNovaConta({ ...base, categoriaId: "" })).toBe("Escolha a categoria.");
    expect(corpoDaNovaConta({ ...base, valor: "" })).toBe("Informe um valor maior que zero.");
    expect(corpoDaNovaConta({ ...base, venceEm: "" })).toBe("Informe o vencimento.");
  });

  it("splits or repeats within the limits the server takes", () => {
    expect(corpoDaNovaConta({ ...base, repeticao: "parcelas", quantas: "3" })).toMatchObject({ parcelas: 3 });
    expect(corpoDaNovaConta({ ...base, repeticao: "mensal", quantas: "12" })).toMatchObject({ repetirMensalmente: 12 });
    expect(corpoDaNovaConta({ ...base, repeticao: "parcelas", quantas: "1" })).toBe("Informe de 2 a 60 parcelas.");
    expect(corpoDaNovaConta({ ...base, repeticao: "mensal", quantas: "25" })).toBe("Informe de 2 a 24 meses.");
  });

  it("says what will be created", () => {
    const limpo = (t: string | null) => t?.replace(/\s/g, " ");
    expect(limpo(resumoDaRepeticao({ ...base, valor: "10000", repeticao: "parcelas", quantas: "3" }))).toContain(
      "3 parcelas de R$ 33,34 (a última de R$ 33,33)",
    );
    expect(limpo(resumoDaRepeticao({ ...base, valor: "10000", repeticao: "mensal", quantas: "12" }))).toContain(
      "12 contas de R$ 100,00",
    );
    expect(resumoDaRepeticao(base)).toBeNull();
    // Half typed: nothing to say yet, and no division by zero.
    expect(resumoDaRepeticao({ ...base, valor: "10000", repeticao: "parcelas", quantas: "" })).toBeNull();
    expect(resumoDaRepeticao({ ...base, valor: "10000", repeticao: "parcelas", quantas: "1" })).toBeNull();
  });
});
