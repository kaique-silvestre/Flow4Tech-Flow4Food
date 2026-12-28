import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { abas, abasVisiveis } from "./shell/abas";
import { json, renderEm, sessaoJson, stubRede } from "./test-utils";

/** The factory profiles are read from the backend source itself, so the tests hold exactly what each profile is granted (a profile changed there changes the test, never the other way around). */
const FONTE = readFileSync(
  resolve(__dirname, "../../../backend/src/Permissoes/Application/ModelosDePerfil.cs"),
  "utf8",
);

function permissoesDe(campo: "Garcom" | "Caixa" | "Gerente" | "Estoquista" | "Financeiro" | "Cozinha"): string[] {
  const corpo = new RegExp(`string\\[\\] ${campo}\\s*=\\s*\\[([^;]*?)\\];`).exec(FONTE)?.[1] ?? "";
  return [...corpo.matchAll(/"([a-z-]+:[a-z-]+)"/g)].map((m) => m[1] as string);
}

const rotulosDe = (perfil: string[], faixa?: "celular" | "computador") =>
  abasVisiveis(abas, (p) => perfil.includes(p), true, faixa).map((a) => a.label);

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

beforeEach(() => {
  larguraDaJanela(1440);
  window.localStorage.removeItem("f4t-menu");
});
afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

const pronta = (permissoes: string[]) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
});

describe("the factory profiles read from the backend", () => {
  it("are found with the permissions the decision is about", () => {
    expect(permissoesDe("Financeiro")).toContain("comissao:pagar");
    expect(permissoesDe("Garcom")).toContain("comissao:ver-proprias");
    expect(permissoesDe("Gerente")).toContain("produto:gerenciar");
    expect(permissoesDe("Estoquista")).toContain("estoque:ver");
  });
});

describe("item 1: Equipe e comissões opens for whoever uses a section of it", () => {
  it("shows to Financeiro (pays commissions) and Garçom (sees their own), not to Estoquista or Caixa", () => {
    expect(rotulosDe(permissoesDe("Financeiro"))).toContain("Equipe e comissões");
    expect(rotulosDe(permissoesDe("Garcom"))).toContain("Equipe e comissões");
    expect(rotulosDe(permissoesDe("Gerente"))).toContain("Equipe e comissões");
    expect(rotulosDe(permissoesDe("Estoquista"))).not.toContain("Equipe e comissões");
    expect(rotulosDe(permissoesDe("Caixa"))).not.toContain("Equipe e comissões");
  });
});

describe("item 3: every management screen is reachable from Mais on the phone", () => {
  const TELAS = [
    "Dashboard",
    "Clientes",
    "Resumo do dia",
    "Relatórios",
    "Promoções",
    "Equipe e comissões",
    "Calendário",
  ];

  async function maisDe(perfil: string[]) {
    larguraDaJanela(390);
    stubRede(pronta(perfil));
    await renderEm("/salao/mais");
    const lista = await screen.findByRole("list");
    await vi.waitFor(() => expect(within(lista).getAllByRole("link").length).toBeGreaterThan(0));
    return within(lista)
      .getAllByRole("link")
      .map((l) => l.textContent);
  }

  it("lists for Gerente each screen it may open, with its entries", async () => {
    const itens = await maisDe(permissoesDe("Gerente"));
    for (const tela of TELAS) {
      expect(itens).toContain(tela);
    }
  });

  it("lists for Financeiro its screens and not the ones it lacks", async () => {
    const itens = await maisDe(permissoesDe("Financeiro"));
    for (const tela of ["Dashboard", "Resumo do dia", "Relatórios", "Equipe e comissões", "Calendário"]) {
      expect(itens).toContain(tela);
    }

    expect(itens).not.toContain("Clientes");
    expect(itens).not.toContain("Promoções");
  });

  it("lists for Garçom only Clientes, Equipe e comissões (its own) and Calendário", async () => {
    const itens = await maisDe(permissoesDe("Garcom"));
    expect(itens).toEqual(expect.arrayContaining(["Clientes", "Equipe e comissões", "Calendário"]));
    for (const tela of ["Dashboard", "Resumo do dia", "Relatórios", "Promoções"]) {
      expect(itens).not.toContain(tela);
    }
  });
});

describe("the profit of each product (F4-0356)", () => {
  const comArea = (perfil: string[], ligada: boolean) =>
    abasVisiveis(
      abas,
      (p) => perfil.includes(p),
      true,
      "computador",
      () => true,
      () => ligada,
    ).map((a) => a.label);

  it("opens the menu screen to Financeiro only while the area is on", () => {
    expect(comArea(permissoesDe("Financeiro"), true)).toContain("Cardápio");
    expect(comArea(permissoesDe("Financeiro"), false)).not.toContain("Cardápio");
    expect(comArea(permissoesDe("Garcom"), true)).not.toContain("Cardápio");
  });
});

describe("the kitchen profile", () => {
  it.each([390, 1440])("lands on the queue, with no comandas, at %i px", async (largura) => {
    larguraDaJanela(largura);
    stubRede({
      ...pronta(permissoesDe("Cozinha")),
      "GET /mesas": json([]),
      "GET /cozinha/fila": json({
        usaFila: true,
        versao: 1,
        tempoAlvoMinutos: 15,
        etapas: "completa",
        agora: new Date().toISOString(),
        pracas: [],
        pedidos: [],
        temMais: false,
      }),
    });
    const { router } = await renderEm("/salao");
    expect(await screen.findByText("Nenhum pedido novo")).toBeVisible();
    expect(router.state.location.pathname).toBe("/gestao/cozinha");
    expect(screen.queryByRole("link", { name: "Comandas" })).toBeNull();
  });
});

describe("item 4: the price of an existing product", () => {
  it("is not offered to Gerente, whose profile holds no price permission (the profile stays)", async () => {
    const gerente = permissoesDe("Gerente");
    expect(gerente).toContain("produto:gerenciar");
    expect(gerente).not.toContain("cardapio:preco-alterar");
    stubRede({
      ...pronta(gerente),
      "GET /cardapio/categorias": json([
        { id: "bebidas", nome: "Bebidas", ativa: true, versao: 1, categoriaPaiId: null },
      ]),
      "GET /cardapio/produtos/gestao": json([
        {
          id: "agua",
          categoriaId: "bebidas",
          codigo: "AGUA",
          nome: "Água",
          precoCentavos: 1000,
          moeda: "BRL",
          ativo: true,
          versao: 3,
          indisponivel: false,
          semEstoque: false,
          promocao: null,
          precoDaUnidadeCentavos: null,
          precoEfetivoCentavos: 1000,
        },
      ]),
      "GET /cardapio/produtos/:id/grupos-opcao": json([]),
    });
    larguraDaJanela(390);
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("button", { name: "Editar Água" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Preço de Água" })).toBeNull();
  });
});

describe("item 5: a profile without comandas does not land on a missing-permission notice", () => {
  it.each(["Estoquista", "Financeiro"] as const)(
    "%s has no Comandas entry and is sent to its first screen",
    async (nome) => {
      const perfil = permissoesDe(nome);
      expect(rotulosDe(perfil, "computador")).not.toContain("Comandas");
      stubRede(pronta(perfil));
      const { router } = await renderEm("/");
      await vi.waitFor(() => expect(router.state.location.pathname).not.toBe("/salao"));
      await vi.waitFor(() => expect(screen.queryByText("Você não tem permissão para ver as comandas.")).toBeNull());
    },
  );

  it("keeps Comandas as the landing of who may see them", async () => {
    stubRede(pronta(permissoesDe("Garcom")));
    const { router } = await renderEm("/");
    expect(await screen.findByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
    expect(router.state.location.pathname).toBe("/salao");
  });
});
