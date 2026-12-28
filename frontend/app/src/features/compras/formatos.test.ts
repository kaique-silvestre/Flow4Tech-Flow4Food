import { describe, expect, it } from "vitest";
import { chegaEm, pedirAte } from "./formatos";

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

  it("names the delivery day", () => expect(chegaEm(p(0, "2026-12-28", null))).toBe("sexta, 01/01"));
});
