import { describe, expect, it } from "vitest";
import {
  dataLonga,
  duracao,
  num,
  pontosBaseEmPorcento,
  prepararMapa,
  prepararPendencias,
  rotaSegura,
  variacao,
} from "./logica";

const pend = (tipo: string, quantidade: number, rota = "/gestao/estoque") => ({
  tipo,
  quantidade,
  valorCentavos: null,
  rota,
  desde: null,
});

describe("pendencias", () => {
  it("uses the singular for one and the plural for many", () => {
    const [um, varios] = prepararPendencias([
      pend("contas-atrasadas", 1, "/gestao/financeiro"),
      pend("estoque-baixo", 3),
    ]);
    expect(um?.texto).toBe("conta atrasada");
    expect(varios?.texto).toBe("insumos abaixo do mínimo");
  });

  it("lists the urgent ones first and drops empty ones", () => {
    const lista = prepararPendencias([
      pend("comissoes-a-pagar", 2, "/gestao/equipe"),
      pend("estoque-baixo", 1),
      pend("contas-vencendo", 0),
    ]);
    expect(lista.map((p) => p.chave)).toEqual(["estoque-baixo", "comissoes-a-pagar"]);
  });

  it("links only to a path of this app", () => {
    expect(rotaSegura("/gestao/estoque")).toBe("/gestao/estoque");
    expect(rotaSegura("//evil.example")).toBeNull();
    expect(rotaSegura("https://evil.example")).toBeNull();
    expect(rotaSegura("/\thost")).toBeNull();
    expect(rotaSegura("/a b")).toBeNull();
    expect(rotaSegura("/gestao/financeiro?aba=vencidas")).toBe("/gestao/financeiro?aba=vencidas");
    expect(prepararPendencias([pend("estoque-baixo", 1, "https://x.test")])[0]?.rota).toBeNull();
  });

  it("keeps an unknown kind, in neutral words", () => {
    expect(prepararPendencias([pend("coisa-nova", 2)])[0]?.texto).toBe("pendências");
  });
});

describe("numbers and words", () => {
  it("reads int64 strings", () => {
    expect(num("12345")).toBe(12345);
    expect(num(null)).toBe(0);
  });

  it("formats a duration", () => {
    expect(duracao(0)).toBe("agora");
    expect(duracao(45)).toBe("45min");
    expect(duracao(72)).toBe("1h 12min");
    expect(duracao(120)).toBe("2h");
  });

  it("compares with a base, and says nothing against zero", () => {
    expect(variacao(112, 100, "ontem")).toBe("+12% sobre ontem");
    expect(variacao(50, 100, "ontem")).toBe("−50% sobre ontem");
    expect(variacao(100, 100, "ontem")).toBe("Igual a ontem");
    expect(variacao(10, 0, "ontem")).toBeNull();
  });

  it("shows the CMV as a percentage", () => {
    expect(pontosBaseEmPorcento(3000)).toBe("30%");
    expect(pontosBaseEmPorcento(2750)).toBe("27,5%");
  });

  it("writes the long date", () => {
    expect(dataLonga("2026-12-09")).toBe("quarta-feira, 9 de dezembro");
  });
});

describe("mapa de calor", () => {
  it("cuts to the hours sold and scales against the busiest cell", () => {
    const mapa = prepararMapa([
      { diaDaSemana: 5, hora: 20, comandas: 10 },
      { diaDaSemana: 6, hora: 22, comandas: 5 },
      { diaDaSemana: 1, hora: 21, comandas: 0 },
    ]);
    expect(mapa.horas).toEqual([20, 21, 22]);
    expect(mapa.linhas).toHaveLength(7);
    expect(mapa.maior).toMatchObject({ dia: 5, hora: 20, comandas: 10 });
    expect(mapa.linhas[6]?.celulas[2]?.intensidade).toBe(0.5);
  });

  it("is empty without data", () => {
    expect(prepararMapa([]).linhas).toEqual([]);
  });
});
