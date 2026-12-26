import { describe, expect, it } from "vitest";
import { type Dre, estadoDoDre, linhasDoDre, type PeriodoDoDre, parteDaReceita, variacao } from "./dre";

const periodo = (extra: Record<string, unknown> = {}): PeriodoDoDre =>
  ({
    de: "2026-12-01",
    ate: "2026-12-09",
    receitaBrutaCentavos: 7600,
    estornosCentavos: 1000,
    receitaLiquidaCentavos: 6600,
    comandasFechadas: 4,
    cmvCentavos: 1000,
    custoCompleto: true,
    lucroBrutoCentavos: 5600,
    despesasCentavos: 2700,
    despesas: [
      { categoriaId: "c1", categoria: "Aluguel", totalCentavos: 2000, pagamentos: 1 },
      { categoriaId: "c2", categoria: "Energia", totalCentavos: 700, pagamentos: 1 },
    ],
    resultadoCentavos: 2900,
    ...extra,
  }) as unknown as PeriodoDoDre;

const dre = (atual = periodo(), anterior = periodo({ receitaLiquidaCentavos: 3000 })): Dre => ({
  unidadeId: "u",
  regimeDaReceita: "competencia",
  regimeDasDespesas: "caixa",
  atual,
  anterior,
  anoAnterior: anterior,
  unidades: [],
  porUnidade: [],
});

/** The server leaves cost fields out for a caller without the right to see costs. */
const SEM_CUSTOS = {
  cmvCentavos: undefined,
  custoCompleto: undefined,
  lucroBrutoCentavos: undefined,
  resultadoCentavos: undefined,
};
const INCOMPLETO = { custoCompleto: false, lucroBrutoCentavos: undefined, resultadoCentavos: undefined };

describe("DRE rules", () => {
  it("lists the statement with the known day's figures and expenses by category, biggest first", () => {
    const l = linhasDoDre(dre());
    expect(l.map((x) => x.chave)).toEqual([
      "bruta",
      "estornos",
      "liquida",
      "cmv",
      "lucro",
      "despesa-c1",
      "despesa-c2",
      "despesas",
      "resultado",
    ]);
    expect(l.find((x) => x.chave === "resultado")?.atual).toBe(2900);
  });

  it("joins the categories of both periods, with zero where one period paid nothing", () => {
    const anterior = periodo({
      despesas: [{ categoriaId: "c9", categoria: "Gás", totalCentavos: 500, pagamentos: 1 }],
    });
    const gas = linhasDoDre(dre(periodo(), anterior)).find((x) => x.chave === "despesa-c9");
    expect(gas).toMatchObject({ atual: 0, anterior: 500 });
  });

  it("leaves the cost lines out without the right to see costs and never invents a result", () => {
    const l = linhasDoDre(dre(periodo(SEM_CUSTOS), periodo(SEM_CUSTOS)));
    expect(l.map((x) => x.chave)).not.toContain("cmv");
    expect(l.map((x) => x.chave)).not.toContain("resultado");
    expect(estadoDoDre(dre(periodo(SEM_CUSTOS), periodo(SEM_CUSTOS)))).toBe("custo-oculto");
  });

  it("marks gross profit and result as incomplete cost, keeping the partial CMV", () => {
    const d = dre(periodo(INCOMPLETO));
    const l = linhasDoDre(d);
    expect(estadoDoDre(d)).toBe("custo-incompleto");
    expect(l.find((x) => x.chave === "lucro")?.atual).toBe("custo-incompleto");
    expect(l.find((x) => x.chave === "resultado")?.atual).toBe("custo-incompleto");
    expect(l.find((x) => x.chave === "cmv")).toMatchObject({ atual: 1000, parcial: true });
  });

  it("is empty only when nothing was sold, refunded or paid", () => {
    const vazio = periodo({
      receitaBrutaCentavos: 0,
      estornosCentavos: 0,
      receitaLiquidaCentavos: 0,
      comandasFechadas: 0,
      despesasCentavos: 0,
      despesas: [],
    });
    expect(estadoDoDre(dre(vazio))).toBe("vazio");
    expect(estadoDoDre(dre(periodo({ ...vazio, despesasCentavos: 100 })))).not.toBe("vazio");
  });

  it("compares with the previous period: a rise in a cost is worse, no base is a dash", () => {
    expect(variacao(6600, 3000, false)).toEqual({ texto: "+120,0%", sentido: "melhor" });
    expect(variacao(2700, 1000, true)).toEqual({ texto: "+170,0%", sentido: "pior" });
    expect(variacao(500, 1000, true)).toEqual({ texto: "−50,0%", sentido: "melhor" });
    expect(variacao(10, 0, false)).toEqual({ texto: "—", sentido: null });
    expect(variacao("custo-incompleto", 10, false)).toEqual({ texto: "—", sentido: null });
    expect(variacao(1000, 1000, false).sentido).toBe("igual");
  });

  it("takes a part of the net revenue, or a dash without revenue or figure", () => {
    expect(parteDaReceita(2700, 6600)).toBe("40,9%");
    expect(parteDaReceita(100, 0)).toBe("—");
    expect(parteDaReceita("sem-permissao", 6600)).toBe("—");
  });
});
