import { describe, expect, it } from "vitest";
import { menuFiltrado, pode, telas } from "./menu";

const titulos = (permissoes: string[]) => menuFiltrado(permissoes).flatMap((g) => g.telas.map((t) => t.titulo));

describe("menu filtrado pelas permissoes", () => {
  it("shows every screen, in three groups, to a profile with every permission", () => {
    const todas = telas.flatMap((t) => t.permissoes);
    const menu = menuFiltrado(todas);
    expect(menu.map((g) => g.grupo)).toEqual(["Plataforma", "Produto", "Operação e segurança"]);
    expect(titulos(todas)).toHaveLength(10);
  });

  it("hides the screens a profile has no permission for and drops an empty group", () => {
    expect(titulos(["plataforma:ver", "organizacao:ver"])).toEqual([
      "Visão geral",
      "Organizações",
      "Funcionalidades",
      "Comunicados",
      "Configurações",
    ]);
    expect(menuFiltrado(["cobranca:ver"]).map((g) => g.grupo)).toEqual(["Plataforma"]);
  });

  it("opens Planos with either of its two permissions", () => {
    const planos = telas.find((t) => t.id === "planos");
    if (!planos) {
      throw new Error("planos");
    }
    expect(pode(["plano:gerenciar"], planos)).toBe(true);
    expect(pode(["cobranca:ver"], planos)).toBe(true);
    expect(pode(["plataforma:ver"], planos)).toBe(false);
  });

  it("shows nothing to a profile with no permission", () => {
    expect(menuFiltrado([])).toEqual([]);
  });
});
