import { describe, expect, it } from "vitest";
import type { Coluna } from "./matriz";
import { emUso, textoDoUso, usoDoPerfil } from "./uso";

const coluna = (id: string, extra: Partial<Coluna> = {}): Coluna => ({
  chave: id,
  nome: id,
  id,
  editavel: true,
  modelo: null,
  acompanhaModelo: false,
  regras: [],
  ativo: true,
  bloqueado: false,
  ...extra,
});

describe("use of a profile", () => {
  it("counts the profiles that follow it", () => {
    const base = coluna("a");
    const seguem = [coluna("b", { modelo: "a", acompanhaModelo: true }), coluna("c", { modelo: "a" })];
    expect(usoDoPerfil(base, [base, ...seguem], 0).seguidores).toBe(1);
  });

  it("is in use by people or followers, and unknown people count as none", () => {
    expect(emUso({ pessoas: 2, seguidores: 0 })).toBe(true);
    expect(emUso({ pessoas: 0, seguidores: 1 })).toBe(true);
    expect(emUso({ pessoas: undefined, seguidores: 0 })).toBe(false);
  });

  it("says it in singular and plural", () => {
    expect(textoDoUso({ pessoas: 1, seguidores: 0 })).toBe("1 pessoa");
    expect(textoDoUso({ pessoas: 3, seguidores: 2 })).toBe("3 pessoas e 2 perfis que o acompanham");
    expect(textoDoUso({ pessoas: 0, seguidores: 1 })).toBe("1 perfil que o acompanha");
  });
});
