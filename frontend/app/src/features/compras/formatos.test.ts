import { describe, expect, it } from "vitest";
import { chegaEm, dura, jaPedido, pedirAte, sugestao } from "./formatos";

const p = (emDias: number, dia: string, horarioLimite: string | null) => ({
  prazoEm: "2026-12-28T19:00:00Z",
  pedirAte: dia,
  horarioLimite,
  emDias,
  entregaEm: "2027-01-01",
});

describe("prazo do pedido", () => {
  it.each([
    [p(0, "2026-12-28", "16:00"), "Pedir até hoje, 16h"],
    [p(1, "2026-12-29", "07:30"), "Pedir até amanhã, 7h30"],
    [p(3, "2026-12-31", "16:00"), "Pedir até quinta, 16h"],
    [p(3, "2026-12-31", null), "Pedir até quinta"],
    [p(7, "2027-01-04", "16:00"), "Pedir até segunda, 04/01, 16h"],
  ])("is said the way people speak (%#)", (proximo, texto) => expect(pedirAte(proximo)).toBe(texto));

  it("says the suggestion in the package, or in the measure of the item", () => {
    const item = {
      insumoId: "i1",
      insumo: "Batata",
      unidadeBase: "g",
      disponivel: 0,
      minimo: 1,
      duraDias: null,
      quantidade: 3,
      medida: "Saco" as string | null,
      quantidadeNaBase: 15000,
      aChegar: [],
    };
    expect(sugestao(item)).toBe("3 × Saco (15 kg)");
    expect(sugestao({ ...item, medida: "kg" })).toBe("15 kg");
    expect(sugestao({ ...item, medida: null })).toBe("15 kg");
  });

  it("says how long it lasts only when that is known", () =>
    expect([null, 0, 1, 9].map(dura)).toEqual([null, "dura menos de 1 dia", "dura 1 dia", "dura 9 dias"]));

  it("points out a delivery that is late", () => {
    const compra = { compraId: "c1", numero: 7, previstoPara: "2026-12-20T15:00:00Z", quantidadeNaBase: 5 };
    expect(jaPedido(compra, "un", new Date("2026-12-28T12:00:00Z"))).toBe(
      "Já pedido: 5 un na compra #7, devia ter chegado em 20/12",
    );
    expect(jaPedido({ ...compra, previstoPara: null }, "un", new Date())).toBe("Já pedido: 5 un na compra #7");
  });

  it("names the delivery day", () => expect(chegaEm(p(0, "2026-12-28", null))).toBe("sexta, 01/01"));
});
