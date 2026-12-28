import { describe, expect, it } from "vitest";
import { abas, abasVisiveis } from "./abas";

/** F4-0380: the areas of phase 8 are born off, and a house that switches none of them on keeps the menu it had. */
const NASCEM_DESLIGADAS = ["orcamento", "margem", "resultado-de-evento", "assistente"];

const rotulos = (pode: (p: string) => boolean, ligadas: readonly string[]) => {
  const ligada = (area: string) => !NASCEM_DESLIGADAS.includes(area) || ligadas.includes(area);
  return abasVisiveis(abas, pode, true, "computador", ligada, ligada).map((a) => a.label);
};

describe("the menu with the optional areas", () => {
  // The menu of the owner before the phase, name by name.
  const ANTES = [
    "Dashboard",
    "Painel ao vivo",
    "Comandas",
    "Mesas",
    "Cozinha e bar",
    "Cardápio",
    "Clientes",
    "Reservas",
    "Estoque",
    "Compras",
    "Financeiro",
    "Caixa",
    "Resumo do dia",
    "Relatórios",
    "Importação",
    "Promoções",
    "Equipe e comissões",
    "Calendário",
    "Usuários",
    "Perfis e permissões",
    "Horário de funcionamento",
    "Praças e preparo",
  ];

  it("is the one from before while they are off, and gets no new entry when they are on", () => {
    expect(rotulos(() => true, [])).toEqual(ANTES);
    expect(rotulos(() => true, NASCEM_DESLIGADAS)).toEqual(
      ANTES.map((nome) => (nome === "Horário de funcionamento" ? "Configurações" : nome)),
    );
  });

  it("shows nothing to whoever only has permissions of an area that is off", () => {
    const soDaFase = (p: string) => p.startsWith("ia:") || p.startsWith("margem:") || p.startsWith("orcamento:");
    expect(rotulos(soDaFase, [])).toEqual([]);
    expect(rotulos(soDaFase, NASCEM_DESLIGADAS)).toEqual(["Cardápio", "Configurações"]);
  });
});
