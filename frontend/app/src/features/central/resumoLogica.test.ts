import { describe, expect, it } from "vitest";
import { mudancaEmPalavras } from "../relatorios/logica";
import {
  CONTRA_A_MEDIA,
  CONTRA_A_SEMANA_PASSADA,
  escolhaEmFrase,
  geradoEmFrase,
  nomeDaPessoa,
  opcoesDeDias,
  secoesEmOrdem,
  secoesPresentes,
} from "./resumoLogica";

describe("mudancaEmPalavras with the summary's wording", () => {
  it("says more, less and equal in words that read as Portuguese", () => {
    expect(mudancaEmPalavras(2500, CONTRA_A_SEMANA_PASSADA)).toBe("25,0% a mais que o mesmo dia da semana passada.");
    expect(mudancaEmPalavras(-1250, CONTRA_A_MEDIA)).toBe("12,5% a menos que a média das quatro semanas anteriores.");
    expect(mudancaEmPalavras(0, CONTRA_A_SEMANA_PASSADA)).toBe("Igual ao mesmo dia da semana passada.");
    expect(mudancaEmPalavras(0, CONTRA_A_MEDIA)).toBe("Igual à média das quatro semanas anteriores.");
  });

  it("never invents a number when there is no base", () => {
    expect(mudancaEmPalavras(null, CONTRA_A_SEMANA_PASSADA)).toBe(
      "Sem vendas no mesmo dia da semana passada para comparar.",
    );
    expect(mudancaEmPalavras(undefined, CONTRA_A_MEDIA)).toBe(
      "Sem vendas na média das quatro semanas anteriores para comparar.",
    );
  });
});

describe("secoes", () => {
  it("lists only the sections that came, so an absent one is not zero", () => {
    expect(secoesPresentes({ vendas: {}, cmv: null, caixa: undefined, estoque: { total: 0 } })).toEqual([
      "vendas",
      "estoque-critico",
    ]);
    expect(secoesPresentes({})).toEqual([]);
  });

  it("orders the choice by the catalog and drops keys it does not know", () => {
    expect(secoesEmOrdem(new Set(["caixa", "vendas", "nada"]))).toEqual(["vendas", "caixa"]);
  });

  it("says the choice in words", () => {
    expect(escolhaEmFrase(["caixa", "vendas"])).toBe("Vendas e comparações, Caixa");
    expect(escolhaEmFrase([])).toBe("Nenhuma seção");
  });
});

describe("days and names", () => {
  it("marks the newest day", () => {
    const [novo, velho] = opcoesDeDias(["2026-12-08", "2026-12-07"]);
    expect(novo?.texto).toBe("ter., 8 de dez. (mais recente)");
    expect(velho?.texto).toBe("seg., 7 de dez.");
    expect(velho?.texto).not.toMatch(/mais recente/);
    expect(velho?.valor).toBe("2026-12-07");
  });

  it("gives a name to whoever has none and tolerates a bad instant", () => {
    expect(nomeDaPessoa(null)).toBe("Pessoa sem nome");
    expect(nomeDaPessoa("  ")).toBe("Pessoa sem nome");
    expect(nomeDaPessoa("Marina")).toBe("Marina");
    expect(geradoEmFrase("lixo")).toBe("");
    expect(geradoEmFrase("2026-12-10T05:05:00Z")).toMatch(/^\d{2}\/\d{2}/);
  });
});
