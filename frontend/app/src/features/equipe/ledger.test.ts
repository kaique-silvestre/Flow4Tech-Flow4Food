import { describe, expect, it } from "vitest";
import { contar, filtrar, type Lancamento, motivoValido, totais } from "./ledger";

const l = (id: string, extra: Partial<Lancamento>): Lancamento => ({
  id,
  comandaNumero: 1,
  garcomId: "g1",
  garcomNome: "Rafael Souza",
  tipo: "venda",
  baseCentavos: 10000,
  percentual: 5,
  valorCentavos: 500,
  valorOriginalCentavos: 500,
  situacao: "aberta",
  motivo: null,
  fechadaEm: "2026-11-20T20:00:00Z",
  pagaEm: null,
  versao: 1,
  ...extra,
});

const todos = [
  l("a", { comandaNumero: 12 }),
  l("b", { situacao: "paga", fechadaEm: "2026-11-21T20:00:00Z" }),
  l("c", { situacao: "revertida", garcomId: "g2", garcomNome: "Lívia Teles" }),
  l("d", { situacao: "excluida" }),
  l("e", { tipo: "estorno", valorCentavos: -150 }),
];

describe("livro de comissões", () => {
  it("counts and filters by situation, grouping reverted and deleted", () => {
    expect(contar(todos, "aberta")).toBe(2);
    expect(contar(todos, "encerradas")).toBe(2);
    expect(contar(todos, "todas")).toBe(5);
    expect(filtrar(todos, "paga", "", "").map((x) => x.id)).toEqual(["b"]);
  });

  it("filters by person and by text without caring for accents, newest first", () => {
    expect(filtrar(todos, "todas", "g2", "").map((x) => x.id)).toEqual(["c"]);
    expect(filtrar(todos, "todas", "", "livia").map((x) => x.id)).toEqual(["c"]);
    expect(filtrar(todos, "todas", "", "comanda 12").map((x) => x.id)).toEqual(["a"]);
    expect(filtrar(todos, "aberta", "", "")[0]?.id).toBe("a");
  });

  it("sums the net figures of the summary, refunds included", () => {
    expect(
      totais([
        { garcomId: "g1", nome: "R", vendas: 2, vendidoCentavos: 20000, abertaCentavos: 350, pagaCentavos: 500 },
        { garcomId: "g2", nome: "L", vendas: 1, vendidoCentavos: 5000, abertaCentavos: -50, pagaCentavos: 0 },
      ]),
    ).toEqual({ aberta: 300, paga: 500, vendido: 25000, vendas: 3 });
  });

  it("asks for a reason of 3 to 200 characters", () => {
    expect(motivoValido("  ab ")).toBe(false);
    expect(motivoValido("abc")).toBe(true);
    expect(motivoValido("x".repeat(201))).toBe(false);
  });
});
