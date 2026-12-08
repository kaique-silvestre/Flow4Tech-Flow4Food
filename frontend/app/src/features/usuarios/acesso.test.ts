import { describe, expect, it } from "vitest";
import { aparelho, comRegra, concede, type Regra, semRegra } from "./acesso";

const regra = (efeito: "allow" | "deny", permissao: string, extra: Partial<Regra> = {}): Regra => ({
  efeito,
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
  ...extra,
});

describe("concede: what only hides or shows an action", () => {
  const P = "usuario:redefinir-acesso";
  it("needs an allow, and any deny that applies beats it", () => {
    expect(concede([], P, "u1")).toBe(false);
    expect(concede([regra("allow", P)], P, "u1")).toBe(true);
    expect(concede([regra("allow", P), regra("deny", P)], P, "u1")).toBe(false);
  });

  it("ignores the rules of another unit", () => {
    expect(concede([regra("allow", P, { unidadeDaRegraId: "u2" })], P, "u1")).toBe(false);
    expect(concede([regra("allow", P), regra("deny", P, { unidadeDaRegraId: "u2" })], P, "u1")).toBe(true);
  });
});

describe("the extra permissions are sent as a whole set", () => {
  const desconto = regra("allow", "comanda:desconto", { maxPercentual: 10 });
  const naUnidade = regra("deny", "caixa:abrir", { unidadeDaRegraId: "u1" });
  const geral = regra("allow", "caixa:abrir");
  const antes = [desconto, naUnidade, geral];

  it("a new one replaces only the organization-wide rule of that permission and keeps the others as they were", () => {
    expect(comRegra(antes, "deny", "caixa:abrir")).toEqual([desconto, naUnidade, regra("deny", "caixa:abrir")]);
  });

  it("removing takes one rule, matched by value, not every rule of the permission", () => {
    expect(semRegra(antes, { ...naUnidade })).toEqual([desconto, geral]);
  });
});

describe("aparelho", () => {
  it("names the browser and the system", () => {
    expect(aparelho("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit Version/18.0 Safari")).toBe(
      "Safari no iPhone",
    );
    expect(aparelho("Mozilla/5.0 (Windows NT 10.0) AppleWebKit Chrome/140.0 Safari/537.36 Edg/140.0")).toBe(
      "Edge no Windows",
    );
    expect(aparelho(null)).toBe("Aparelho não identificado");
  });
});
