import { describe, expect, it } from "vitest";
import { conexaoEmPalavras, horaDeLeitura, itemCritico, secoesDoPainel, valorDoAtalho } from "./logica";

describe("connection in words", () => {
  it("says what is true, with text, never by color alone", () => {
    expect(conexaoEmPalavras("ao-vivo")).toEqual({ texto: "Ao vivo", tom: "success" });
    expect(conexaoEmPalavras("conectando")).toEqual({ texto: "Conectando", tom: "neutral" });
    expect(conexaoEmPalavras("reconectando")).toEqual({ texto: "Reconectando", tom: "warning" });
    expect(conexaoEmPalavras("sem-rede")).toEqual({ texto: "Sem conexão", tom: "alert" });
  });
});

describe("sections", () => {
  it("lists only the sections that came; absent is not for the caller, never zero", () => {
    expect(secoesDoPainel({ faturamento: { diaCentavos: 0 }, caixa: null })).toEqual(["faturamento"]);
    expect(secoesDoPainel({})).toEqual([]);
  });
});

describe("critical stock item", () => {
  it("is empty when none is left and low otherwise", () => {
    expect(itemCritico(0)).toEqual({ texto: "Zerado", tom: "alert" });
    expect(itemCritico(-2)).toEqual({ texto: "Zerado", tom: "alert" });
    expect(itemCritico(3)).toEqual({ texto: "Baixo", tom: "warning" });
  });
});

describe("shortcut", () => {
  it("is drawn only for a path of this app", () => {
    expect(valorDoAtalho("/salao/caixa")).toBe("/salao/caixa");
    expect(valorDoAtalho("https://evil.example")).toBeNull();
    expect(valorDoAtalho(null)).toBeNull();
    expect(valorDoAtalho(undefined)).toBeNull();
  });
});

describe("reading time", () => {
  it("shows hours, minutes and seconds in the local clock", () => {
    expect(horaDeLeitura(new Date(2026, 11, 9, 8, 5, 3))).toBe("08:05:03");
  });
});
